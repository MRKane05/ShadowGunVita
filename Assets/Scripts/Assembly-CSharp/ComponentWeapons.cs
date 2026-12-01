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
			if (!weaponBase.IsBusy() && Owner.BlackBoard.Desires.WeaponTriggerOn && weaponBase.ClipAmmo > 0)
			{
				AgentActionAttack agentActionAttack = AgentActionFactory.Create(AgentActionFactory.E_Type.Attack) as AgentActionAttack;
				agentActionAttack.AttackDir = Owner.BlackBoard.FireDir;
				Owner.BlackBoard.ActionAdd(agentActionAttack);
			}
		}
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
