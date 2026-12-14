using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class ComponentWeapons : MonoBehaviour
{
	public E_WeaponType[] WeaponStart = new E_WeaponType[0];

	public Transform Hand;

	protected AgentHuman Owner;

	public Dictionary<E_WeaponType, WeaponBase> Weapons { get; protected set; }

	public E_WeaponType CurrentWeapon { get; protected set; }

	protected WeaponBase DefaultWeapon
	{
		get
		{
			return Weapons[WeaponStart[0]];
		}
	}

	public WeaponBase GetCurrentWeapon()
	{
		return (CurrentWeapon == E_WeaponType.None) ? null : Weapons[CurrentWeapon];
	}

	public WeaponBase GetWeapon(E_WeaponType t)
	{
		return (!Weapons.ContainsKey(t)) ? null : Weapons[t];
	}

	private void Awake()
	{
		Owner = GetComponent<AgentHuman>();
		BlackBoard blackBoard = Owner.BlackBoard;
		blackBoard.ActionHandler = (BlackBoard.AgentActionHandler)Delegate.Combine(blackBoard.ActionHandler, new BlackBoard.AgentActionHandler(HandleAction));
		Weapons = new Dictionary<E_WeaponType, WeaponBase>();
	}

	public virtual void Initialize()
	{
		CurrentWeapon = E_WeaponType.None;
	}

	private void LateUpdate()
	{
		// The dead don't shoot (the trigger could be pressed again after death)
		if (CurrentWeapon != E_WeaponType.None && Owner.IsAlive)
		{
			WeaponBase weaponBase = Weapons[CurrentWeapon];
			// A panic burst at a spider mine (EnemyDanger.PanicFire): fires at it while it's in front
			if (!Owner.IsPlayer && Owner.BlackBoard.PanicFireUntil > Time.timeSinceLevelLoad)
			{
				Vector3 at = Owner.BlackBoard.PanicFireAt - weaponBase.ShotPos;
				Vector3 flat = new Vector3(at.x, 0f, at.z);
				Vector3 facing = new Vector3(Owner.Forward.x, 0f, Owner.Forward.z);
				float angle = Vector3.Angle(flat, facing);
				bool shot = false;
				bool ducked = Owner.IsInCover && !EnemyDanger.IsAimingFromCover(Owner as AgentHuman);
				if (ducked)
				{
					PanicLog(angle, false, weaponBase, true); // ducked behind cover: waits for the pop-up
					return;
				}
				if (flat.sqrMagnitude > 0.01f && angle < 75f)
				{
					if (!weaponBase.IsBusy() && weaponBase.ClipAmmo > 0)
					{
						AgentActionAttack panicShot = AgentActionFactory.Create(AgentActionFactory.E_Type.Attack) as AgentActionAttack;
						panicShot.AttackDir = at.normalized;
						Owner.BlackBoard.ActionAdd(panicShot);
						shot = true;
						EnemyDanger.PanicShotFired(Owner); // may "hit" the spider and set it off early
					}
					PanicLog(angle, shot, weaponBase, false);
					return;
				}
				PanicLog(angle, false, weaponBase, false);
			}
			if (!weaponBase.IsBusy() && Owner.BlackBoard.Desires.WeaponTriggerOn && weaponBase.ClipAmmo > 0)
			{
				AgentActionAttack agentActionAttack = AgentActionFactory.Create(AgentActionFactory.E_Type.Attack) as AgentActionAttack;
				agentActionAttack.AttackDir = Owner.BlackBoard.FireDir;
				Owner.BlackBoard.ActionAdd(agentActionAttack);
			}
		}
	}

	// [Panic] diagnostic (editor only, a few times a second): what a panic burst at a spider does
	private float m_NextPanicLog;

	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	private void PanicLog(float angle, bool shot, WeaponBase weapon, bool ducked)
	{
		if (Time.time < m_NextPanicLog)
		{
			return;
		}
		m_NextPanicLog = Time.time + 0.2f;
		string state = ducked ? "ducked in cover (waits for the pop-up)" : (shot ? "SHOT at the spider" : ((angle >= 75f) ? "not facing it (" + angle.ToString("F0") + " deg): normal fire" : (weapon.IsBusy() ? "weapon busy" : "clip empty")));
		Debug.Log("[Roll] [Panic] " + Owner.name + " burst: " + state + " | trigger " + Owner.BlackBoard.Desires.WeaponTriggerOn + " ammo " + weapon.ClipAmmo);
	}

	public void AddWeapon(E_WeaponType weapon)
	{
		if (Weapons.ContainsKey(weapon))
		{
			Weapons[weapon].AddAmmo(-1);
			return;
		}
		WeaponBase weapon2 = WeaponManager.Instance.GetWeapon(weapon);
		Weapons.Add(weapon2.WeaponType, weapon2);
		if (Owner.IsPlayer)
		{
			weapon2.ApplyAmmoCapacity(PlayerSkins.ActiveStats.AmmoCapacity);
		}
		Owner.BlackBoard.Desires.Weapon = weapon;
	}

	// Player only: applies the worn skin's ammo capacity to every weapon held and gives the skin's
	// starting weapons if they're missing (without switching to them)
	public void ApplySkinStats()
	{
		if (Weapons == null || !Owner.IsPlayer)
		{
			return;
		}
		PlayerSkins.SkinStats stats = PlayerSkins.ActiveStats;
		foreach (E_WeaponType type in stats.StartWeapons)
		{
			if (!Weapons.ContainsKey(type))
			{
				WeaponBase weapon = WeaponManager.Instance.GetWeapon(type);
				if (weapon != null)
				{
					Weapons.Add(type, weapon);
				}
			}
		}
		foreach (KeyValuePair<E_WeaponType, WeaponBase> weapon in Weapons)
		{
			weapon.Value.ApplyAmmoCapacity(stats.AmmoCapacity);
		}
	}

	protected void AddWeaponToOwnerHand(WeaponBase weapon)
	{
		CurrentWeapon = weapon.WeaponType;
		Owner.WorldState.SetWSProperty(E_PropKey.WeaponLoaded, weapon.ClipAmmo > 0);
		weapon.LinkToOwner(Owner, Hand);
	}

	public void SwitchWeapons(E_WeaponType weaponType)
	{
		if (Weapons.ContainsKey(weaponType))
		{
			Weapons[CurrentWeapon].UnlinkFromOwner();
			CurrentWeapon = weaponType;
			Weapons[weaponType].LinkToOwner(Owner, Hand);
			Owner.WorldState.SetWSProperty(E_PropKey.WeaponLoaded, Weapons[weaponType].ClipAmmo > 0);
			Weapons[weaponType].WeaponArm();
		}
	}

	public void HandleAction(AgentAction action)
	{
		if (action.IsFailed())
		{
			return;
		}
		if (action is AgentActionAttack)
		{
			WeaponBase weaponBase = Weapons[CurrentWeapon];
			weaponBase.Fire((action as AgentActionAttack).AttackDir);
			if (weaponBase.ClipAmmo == 0)
			{
				Owner.WorldState.SetWSProperty(E_PropKey.WeaponLoaded, false);
			}
		}
		else if (action is AgentActionReload)
		{
			WeaponBase weaponBase2 = Weapons[CurrentWeapon];
			weaponBase2.Reload();
			Owner.WorldState.SetWSProperty(E_PropKey.WeaponLoaded, true);
		}
	}

	public void DropAmmo()
	{
		if (Owner.IsInCover)
		{
			Mission.Instance.CurrentGameZone.RegisterDroppedAmmoClip(CurrentWeapon, Owner.Position + Owner.BlackBoard.Cover.Forward * -0.5f + Vector3.up * 0.7f);
		}
		else
		{
			Mission.Instance.CurrentGameZone.RegisterDroppedAmmoClip(CurrentWeapon, Owner.Position + Vector3.up * 0.7f);
		}
	}

	public void AddAmmoToWeapon(AmmoBox a)
	{
		// SMG ammo also feeds the Gatling. The box is used if either weapon can take ammo.
		bool smgAmmo = a.ForWeaponType == E_WeaponType.SMG;
		bool forOwnType = Weapons.ContainsKey(a.ForWeaponType) && !Weapons[a.ForWeaponType].IsFull;
		bool forGatling = smgAmmo && Weapons.ContainsKey(E_WeaponType.Gatling) && !Weapons[E_WeaponType.Gatling].IsFull;
		if (forOwnType || forGatling)
		{
			if (forOwnType)
			{
				Weapons[a.ForWeaponType].AddAmmo(a.Ammo);
			}
			if (forGatling)
			{
				Weapons[E_WeaponType.Gatling].AddAmmo(a.Ammo);
			}
			a.Disable();
			if (a.Dropped)
			{
				Mission.Instance.CurrentGameZone.UnRegisterDroppedAmmoClip(a);
			}
			Owner.SoundPlay(Player.Instance.SoundTakeAmmo);
			if ((bool)GuiHUD.Instance)
			{
				GuiHUD.Instance.ShowMessageTimed(GuiHUD.WeaponAmmoMessage(a.ForWeaponType), GuiHUD.InfoMessageTime);
			}
		}
	}

	public void AddAmmoToAllWeapon()
	{
		foreach (KeyValuePair<E_WeaponType, WeaponBase> weapon in Weapons)
		{
			weapon.Value.AddAmmo(-1);
		}
		Owner.SoundPlay(Player.Instance.SoundTakeAmmoFromBox);
	}

	public void DisableCurrentWeapon(float disableTime)
	{
		if (CurrentWeapon != E_WeaponType.None)
		{
			Weapons[CurrentWeapon].SetBusy(disableTime);
		}
	}
}
