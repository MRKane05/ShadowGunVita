using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

[RequireComponent(typeof(AnimSetPlayer))]
[RequireComponent(typeof(AgentHuman))]
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(Animation))]
[RequireComponent(typeof(ComponentSensors))]
[RequireComponent(typeof(CameraBehaviour))]
[RequireComponent(typeof(AnimComponent))]
[RequireComponent(typeof(ComponentWeaponsPlayer))]
public class ComponentPlayer : MonoBehaviour
{
	private enum E_TouchCommandType
	{
		E_TC_UNKNOWN = 0,
		E_TC_TAP = 1,
		E_TC_DOUBLE_TAP = 2,
		E_TC_LEFT_TO_RIGHT = 3,
		E_TC_RIGHT_TO_LEFT = 4,
		E_TC_UP = 5,
		E_TC_DOWN = 6,
		E_TC_TOUCH_START = 7,
		E_TC_MOVING = 8
	}

	[Serializable]
	public class SoundInfo
	{
		public AudioClip[] TakeAmmo = new AudioClip[0];

		public AudioClip TakeAmmoBox = null;

		public AudioClip Roll = null;
	}

	public SoundInfo SoundSetup = new SoundInfo();

	public float HeightStand = 1.72f;

	public float HeightCover = 1.3f;

	public float HeightRoll = 1f;

	private int Experience;

	private float LastInjuryTime;

	private float NextUpdateTime;

	private float SendStepEventTime;

	private bool UseMode;

	private AgentActionRoll AgentActionRoll;

	public PlayerControlStates Controls = new PlayerControlStates();

	public AudioClip SoundTakeAmmo
	{
		get
		{
			if (SoundSetup.TakeAmmo.Length == 0)
			{
				return null;
			}
			return SoundSetup.TakeAmmo[Random.Range(0, SoundSetup.TakeAmmo.Length)];
		}
	}

	public AudioClip SoundTakeAmmoFromBox
	{
		get
		{
			return SoundSetup.TakeAmmoBox;
		}
	}

	public AudioClip SoundRoll
	{
		get
		{
			return SoundSetup.Roll;
		}
	}

	public AgentHuman Owner { get; private set; }

	public bool InUseMode
	{
		get
		{
			return UseMode;
		}
	}

	// The player's own model, recorded by PlayerSkins the first time a skin is applied
	private PlayerSkins.OriginalModel m_OriginalModel;

	private void Awake()
	{
		Player.Instance = this;
		Owner = GetComponent<AgentHuman>();
		Controls.Start();
		Owner.BlackBoard.AimAnimationsEnabled = true;
	}

	private void OnDestroy()
	{
		SoundSetup = null;
		UnityEngine.Object.Destroy(base.gameObject);
	}

	private void Start()
	{
		Owner.BlackBoard.IsPlayer = true;
		Owner.BlackBoard.Rage = 0f;
		Owner.BlackBoard.Dodge = 0f;
		Owner.BlackBoard.Fear = 0f;
		Owner.SensorsComponent.AddSensor(E_SensorType.CoverPlayer, true);
		Owner.AddGOAPAction(E_GOAPAction.Goto);
		Owner.AddGOAPAction(E_GOAPAction.Move);
		Owner.AddGOAPAction(E_GOAPAction.CoverEnter);
		Owner.AddGOAPAction(E_GOAPAction.CoverMove);
		Owner.AddGOAPAction(E_GOAPAction.CoverLeave);
		Owner.AddGOAPAction(E_GOAPAction.CoverFire);
		Owner.AddGOAPAction(E_GOAPAction.CoverJumpOverPlayer);
		Owner.AddGOAPAction(E_GOAPAction.CoverLeaveRightLeft);
		Owner.AddGOAPAction(E_GOAPAction.Use);
		Owner.AddGOAPAction(E_GOAPAction.WeaponReload);
		Owner.AddGOAPAction(E_GOAPAction.WeaponChange);
		Owner.AddGOAPAction(E_GOAPAction.Roll);
		Owner.AddGOAPGoal(E_GOAPGoals.Move);
		Owner.AddGOAPGoal(E_GOAPGoals.CoverEnter);
		Owner.AddGOAPGoal(E_GOAPGoals.CoverLeave);
		Owner.AddGOAPGoal(E_GOAPGoals.CoverFire);
		Owner.AddGOAPGoal(E_GOAPGoals.CoverMove);
		Owner.AddGOAPGoal(E_GOAPGoals.UseWorldObject);
		Owner.AddGOAPGoal(E_GOAPGoals.WeaponReload);
		Owner.AddGOAPGoal(E_GOAPGoals.WeaponChange);
		Owner.AddGOAPGoal(E_GOAPGoals.Roll);
		Owner.InitializeGOAP();
		Controls.FireDownDelegate = ActionBeginFire;
		Controls.FireUpDelegate = ActionEndFire;
		Controls.UseDelegate = ActionUse;
		Controls.UseObjectDelegate = ActionUseObject;
		Controls.ReloadDelegate = ActionReload;
		Controls.RollDelegate = ActionRoll;
		Controls.ChangeWeaponDelegate = ActionChangeWeapon;
		BlackBoard blackBoard = Owner.BlackBoard;
		blackBoard.ActionHandler = (BlackBoard.AgentActionHandler)Delegate.Combine(blackBoard.ActionHandler, new BlackBoard.AgentActionHandler(HandleAction));
		// A saved skin that's locked (e.g. the save was reset) falls back to the player's own
		if (!PlayerSkins.IsUnlocked(GuiOptions.playerSkin))
		{
			GuiOptions.playerSkin = 0;
			GuiOptions.Save();
		}
		if (GuiOptions.playerSkin != 0)
		{
			PlayerSkins.Apply(Owner, ref m_OriginalModel, GuiOptions.playerSkin);
		}
		ApplySkinStats();
	}

	// The player's own stats before any skin's multipliers, recorded the first time
	private bool m_BaseStatsStored;

	private float m_BaseMaxHealth;

	private float m_BaseRunSpeed;

	private float m_BaseWalkSpeed;

	private float m_BaseCoverSpeed;

	private float m_BaseRollDistance;

	// Applies the worn skin's class stats (PlayerSkins.SkinStats). Health, speed and roll live on
	// the blackboard; damage, reload, accuracy, ammo and healing are read from
	// PlayerSkins.ActiveStats where they are used.
	public void ApplySkinStats()
	{
		BlackBoard.BaseSettings setup = Owner.BlackBoard.BaseSetup;
		if (!m_BaseStatsStored)
		{
			m_BaseStatsStored = true;
			m_BaseMaxHealth = setup.MaxHealth;
			m_BaseRunSpeed = setup.MaxRunSpeed;
			m_BaseWalkSpeed = setup.MaxWalkSpeed;
			m_BaseCoverSpeed = setup.MaxCoverSpeed;
			m_BaseRollDistance = setup.RollDistance;
		}
		PlayerSkins.SkinStats stats = PlayerSkins.ActiveStats;
		float oldMax = setup.MaxHealth;
		setup.MaxHealth = m_BaseMaxHealth * stats.Health;
		if (oldMax > 0f)
		{
			Owner.BlackBoard.Health = Mathf.Min(Owner.BlackBoard.Health * setup.MaxHealth / oldMax, setup.MaxHealth);
		}
		setup.MaxRunSpeed = m_BaseRunSpeed * stats.Speed;
		setup.MaxWalkSpeed = m_BaseWalkSpeed * stats.Speed;
		setup.MaxCoverSpeed = m_BaseCoverSpeed * stats.Speed;
		setup.RollDistance = m_BaseRollDistance * stats.Roll;
		// Weapons: only once the level has handed them out (ComponentWeaponsPlayer.Initialize applies
		// them itself at level start), otherwise the inventory would collide with the extra weapons
		if (Owner.WeaponComponent != null && Owner.WeaponComponent.CurrentWeapon != E_WeaponType.None)
		{
			Owner.WeaponComponent.ApplySkinStats();
		}
	}

	private void Activate(SpawnPoint spawn)
	{
		Owner.CharacterController.center = new Vector3(0f, HeightStand * 0.5f + 0.08f, 0f);
		Owner.CharacterController.height = HeightStand;
		AgentActionRoll = null;
		Controls.SwitchToCombatMode();
		NextUpdateTime = 0f;
	}

	private void Deactivate()
	{
		StopCoroutine("KickRoutine");
		ReleaseKick();
		UseMode = false;
		AgentActionRoll = null;
	}

	// ---- Switching weapons on the move (added) -------------------------------------------------
	// Originally a switch was a full-body animation state that stopped the player dead. Out of cover
	// it now plays the hide/draw animations additively on the upper body (as reloading does) while
	// the player keeps moving. In cover the original switch is used.
	public bool SwitchWhileMoving = true;

	// On: the player is held to walking pace while switching
	public bool SwitchWalkOnly = false;

	private enum E_MovingSwitch
	{
		None = 0,
		Hide = 1,
		Show = 2
	}

	private E_MovingSwitch m_MovingSwitch;

	private E_WeaponType m_MovingSwitchTo;

	private float m_MovingSwitchTime;

	private string m_MovingSwitchAnim;

	private Animation m_Animation;

	public bool IsSwitchingWeapon
	{
		get
		{
			return m_MovingSwitch != E_MovingSwitch.None;
		}
	}

	// Called by the move and idle states when a switch arrives. False: use the original switch.
	public bool TryStartMovingSwitch(E_WeaponType weapon)
	{
		if (!SwitchWhileMoving || IsSwitchingWeapon || Owner.IsInCover || Owner.WeaponComponent == null || Owner.WeaponComponent.GetCurrentWeapon() == null)
		{
			return false;
		}
		if (m_Animation == null)
		{
			m_Animation = GetComponent<Animation>();
		}
		string anim = Owner.AnimSet.GetWeaponAnim(E_WeaponAction.Disarm);
		if (m_Animation == null || string.IsNullOrEmpty(anim) || m_Animation[anim] == null)
		{
			return false;
		}
		m_MovingSwitchTo = weapon;
		PlayMovingSwitchAnim(anim, 0.2f);
		m_MovingSwitchTime = Time.timeSinceLevelLoad + m_Animation[anim].length;
		Owner.WeaponComponent.GetCurrentWeapon().SetBusy(m_Animation[anim].length + 0.1f);
		m_MovingSwitch = E_MovingSwitch.Hide;
		return true;
	}

	// Upper body bone the switch overlay is limited to (the legs keep the move animation)
	public string SwitchUpperBodyBone = "pelvis/stomach";

	// The hide/draw clips are played as an overlay on the upper body rather than additively (additive
	// stacked the draw's arm swing on top of the run's, so the arm swung out wide). Limiting a clip to
	// some bones is permanent in Unity, and the original full-body switch still uses these clips, so
	// the overlay uses its own copy of each clip ("<name>_UpperBody").
	private string UpperBodyCopy(string anim)
	{
		string copy = anim + "_UpperBody";
		if (m_Animation[copy] == null)
		{
			m_Animation.AddClip(m_Animation[anim].clip, copy);
			AnimationState state = m_Animation[copy];
			Transform bone = base.transform.Find(SwitchUpperBodyBone);
			if (bone != null)
			{
				state.AddMixingTransform(bone, true);
			}
			else
			{
				Debug.LogWarning("[Switch] upper body bone not found: " + SwitchUpperBodyBone);
			}
			state.layer = 2;
			state.blendMode = AnimationBlendMode.Blend;
			state.wrapMode = WrapMode.ClampForever; // holds its last pose until faded out
		}
		return copy;
	}

	private void PlayMovingSwitchAnim(string anim, float fade)
	{
		string copy = UpperBodyCopy(anim);
		if (!string.IsNullOrEmpty(m_MovingSwitchAnim) && m_MovingSwitchAnim != copy && m_Animation[m_MovingSwitchAnim] != null)
		{
			m_Animation.Blend(m_MovingSwitchAnim, 0f, fade);
		}
		m_MovingSwitchAnim = copy;
		AnimationState state = m_Animation[copy];
		state.time = 0f;
		state.enabled = true;
		m_Animation.Blend(copy, 1f, fade);
	}

	private void UpdateMovingSwitch()
	{
		if (m_MovingSwitch == E_MovingSwitch.None)
		{
			return;
		}
		if (!Owner.IsAlive)
		{
			StopMovingSwitch();
			return;
		}
		if (m_MovingSwitchTime > Time.timeSinceLevelLoad)
		{
			return;
		}
		if (m_MovingSwitch == E_MovingSwitch.Hide)
		{
			Owner.WeaponComponent.SwitchWeapons(m_MovingSwitchTo);
			string anim = Owner.AnimSet.GetWeaponAnim(E_WeaponAction.Arm);
			if (string.IsNullOrEmpty(anim) || m_Animation[anim] == null)
			{
				StopMovingSwitch();
				return;
			}
			PlayMovingSwitchAnim(anim, 0.1f);
			m_MovingSwitchTime = Time.timeSinceLevelLoad + m_Animation[anim].length - 0.1f;
			if (Owner.WeaponComponent.GetCurrentWeapon() != null)
			{
				Owner.WeaponComponent.GetCurrentWeapon().SetBusy(m_Animation[anim].length);
			}
			m_MovingSwitch = E_MovingSwitch.Show;
		}
		else
		{
			StopMovingSwitch();
		}
	}

	private void StopMovingSwitch()
	{
		if (!string.IsNullOrEmpty(m_MovingSwitchAnim) && m_Animation != null && m_Animation[m_MovingSwitchAnim] != null)
		{
			m_Animation.Blend(m_MovingSwitchAnim, 0f, 0.2f); // eases back into the move animation's arms
		}
		m_MovingSwitchAnim = null;
		m_MovingSwitch = E_MovingSwitch.None;
	}

	private void Update()
	{
		// [AI] diagnostic (editor only): F10 logs what every enemy in the zone is doing
		if (Application.isEditor && Input.GetKeyDown(KeyCode.F10) && Mission.Instance != null && Mission.Instance.CurrentGameZone != null)
		{
			Debug.Log("[AI] ---- enemies in " + Mission.Instance.CurrentGameZone.name + " ----");
			foreach (Agent agent in Mission.Instance.CurrentGameZone.Enemies)
			{
				AgentHuman enemy = agent as AgentHuman;
				if (enemy != null)
				{
					Debug.Log("[AI] " + EnemyDanger.Describe(enemy) + " at " + enemy.Position.ToString("F2") + " alive " + enemy.IsAlive + " | " + enemy.DebugAIState());
				}
			}
		}
		UpdateMovingSwitch();
		GameTrophies.NoteCameraMode(GuiOptions.cameraMode); // for the FPS Pure trophies
		// Skin test: F8 in the editor, or Select on the Vita, cycles the player skins and saves the
		// choice for later levels. Select is otherwise unused in game. Vita builds can't be debug
		// builds, so this is active in every Vita build until removed.
		if ((Application.isEditor && Input.GetKeyDown(KeyCode.F8))) //|| (VitaInput.IsVita && Input.GetKeyDown(VitaInput.BTN_SELECT)))
		{
			int next = (GuiOptions.playerSkin + 1) % PlayerSkins.Skins.Length;
			if (PlayerSkins.Apply(Owner, ref m_OriginalModel, next))
			{
				GuiOptions.playerSkin = next;
				GuiOptions.Save();
				ApplySkinStats();
				Debug.Log("[PlayerSkin] " + PlayerSkins.Skins[next].Name);
			}
		}
		if (NextUpdateTime < Time.timeSinceLevelLoad)
		{
			SlowUpdate();
			NextUpdateTime = Time.timeSinceLevelLoad + 0.1f;
		}
		if (Owner.BlackBoard.Stop)
		{
			Controls.Update();
			return;
		}
		if (AgentActionRoll != null && !AgentActionRoll.IsActive())
		{
			Owner.CharacterController.center = new Vector3(0f, HeightStand * 0.5f + 0.08f, 0f);
			Owner.CharacterController.height = HeightStand;
			AgentActionRoll = null;
		}
		Controls.Update();
		// A button handled in Controls.Update can hold the player (the kick): don't send a move order
		// in the same frame, it would cut the new animation off straight away
		if (Owner.BlackBoard.Stop)
		{
			return;
		}
		if (!Owner.IsAlive || Camera.main == null)
		{
			return;
		}
		if (Controls.Use)
		{
			CreateOrderUse();
		}
		CoverPeek = 0f;
		if (Controls.Move.Enabled && Controls.Move.Direction != Vector3.zero)
		{
			bool flag = true;
			if (Owner.IsEnteringToCover)
			{
				flag = false;
			}
			else if (Owner.IsInCover)
			{
				float num = Vector3.Dot(Owner.BlackBoard.Cover.Right, Controls.Move.Direction);
				float num2 = Vector3.Dot(Owner.BlackBoard.Cover.Forward, Controls.Move.Direction);
				flag = false;
				if (num2 > 0.75f)
				{
					flag = true;
				}
				else if (num2 < -0.75f)
				{
					flag = true;
				}
				else if (num > 0f)
				{
					// Measured along the cover, so sideways drift off the wall can't keep this open.
					Vector3 rightEdge = Owner.BlackBoard.Cover.RightEdge;
					rightEdge.y = Owner.Position.y;
					if (Vector3.Dot(rightEdge - Owner.Position, Owner.BlackBoard.Cover.Right) > 0.01f)
					{
						flag = true;
					}
				}
				else if (num < 0f)
				{
					Vector3 leftEdge = Owner.BlackBoard.Cover.LeftEdge;
					leftEdge.y = Owner.Position.y;
					if (Vector3.Dot(leftEdge - Owner.Position, Owner.BlackBoard.Cover.Left) > 0.01f)
					{
						flag = true;
					}
				}
			}
			else if (Owner.BlackBoard.MotionType == E_MotionType.Roll)
			{
				flag = false;
			}
			if (flag)
			{
				Owner.BlackBoard.Desires.MoveDirection = Controls.Move.Direction;
				Owner.BlackBoard.Desires.MoveSpeedModifier = Controls.Move.Force;
				Owner.WorldState.SetWSProperty(E_PropKey.AtTargetPos, false);
			}
			else
			{
				Owner.BlackBoard.Desires.MoveDirection = Vector3.zero;
				Owner.BlackBoard.Desires.MoveSpeedModifier = 0f;
				Owner.WorldState.SetWSProperty(E_PropKey.AtTargetPos, true);
			}
		}
		else
		{
			Owner.BlackBoard.Desires.MoveDirection = Vector3.zero;
			Owner.BlackBoard.Desires.MoveSpeedModifier = 0f;
			Owner.WorldState.SetWSProperty(E_PropKey.AtTargetPos, true);
		}
		if (Owner.BlackBoard.MotionType != E_MotionType.Roll)
		{
			Vector3 vector = new Vector3(Controls.View.PitchAdd, Controls.View.YawAdd);
			if (Owner.BlackBoard.Desires.WeaponTriggerOn || Owner.IsInCover)
			{
				vector *= 0.7f;
			}
			Owner.BlackBoard.Desires.Rotation.eulerAngles += vector;
			ClipRotation();
		}
		UpdateIdealFireDir();
		AmmoBox nearestDroppedAmmoClip = Mission.Instance.CurrentGameZone.GetNearestDroppedAmmoClip(Owner, 0.1f);
		if (nearestDroppedAmmoClip != null)
		{
			Owner.WeaponComponent.AddAmmoToWeapon(nearestDroppedAmmoClip);
		}
	}

	// First person in low cover: how far to peek over the top (0-1). Forward is the vault, so this
	// has no input yet - FirstPersonView already raises the view by it.
	public float CoverPeek { get; private set; }

	private void SlowUpdate()
	{
		bool useMode = UseMode;
		if (Owner.BlackBoard.ComlinkOn)
		{
			UseMode = false;
		}
		else
		{
			UseMode = Mission.Instance.CurrentGameZone.IsInteractionObjectInRange(Owner.Position, 2f);
		}
		if (UseMode != useMode)
		{
			if (UseMode)
			{
				Controls.SwitchToUseMode();
			}
			else
			{
				Controls.SwitchToCombatMode();
			}
		}
		if (Owner.IsInCover && Owner.BlackBoard.CoverPosition == E_CoverDirection.Middle && !Owner.BlackBoard.Cover.CoverFlags.Get(Cover.E_CoverFlags.UpCrouch))
		{
			GuiHUD.Instance.EnableCrosshair(false);
		}
		else
		{
			GuiHUD.Instance.EnableCrosshair(true);
		}
		if (SendStepEventTime < Time.timeSinceLevelLoad && (Owner.BlackBoard.MotionType == E_MotionType.Run || Owner.BlackBoard.MotionType == E_MotionType.Walk))
		{
			Mission.Instance.CurrentGameZone.SendFactToEnemies(Owner, Owner, E_EventTypes.EnemyStep, 12f, 1f, false);
			SendStepEventTime = Time.timeSinceLevelLoad + 1f;
		}
	}

	private void LateUpdate()
	{
		if ((bool)BloodFXManager.Instance)
		{
			BloodFXManager.Instance.SetHealthNormalized(Owner.BlackBoard.Health / Owner.BlackBoard.RealMaxHealth);
		}
		PlayerSkins.SkinStats stats = PlayerSkins.ActiveStats;
		if (Owner.IsAlive && !(LastInjuryTime + Game.Instance.DontHealTime * stats.RegenDelay > Time.timeSinceLevelLoad) && Owner.BlackBoard.Health != Owner.BlackBoard.RealMaxHealth)
		{
			Owner.BlackBoard.Health = Mathf.Min(Owner.BlackBoard.Health + Game.Instance.HealingModificator * stats.RegenRate * Time.deltaTime, Owner.BlackBoard.RealMaxHealth);
		}
	}

	public void LoadAllWeapon()
	{
		Owner.WeaponComponent.AddAmmoToAllWeapon();
	}

	// Next fire mode for the weapon in hand (Triangle / T); the HUD shows the new mode's name
	public void CycleFireMode()
	{
		if (!Owner.IsAlive || Owner.WeaponComponent == null)
		{
			return;
		}
		WeaponBase weapon = Owner.WeaponComponent.GetCurrentWeapon();
		if (weapon != null && weapon.NextFireMode())
		{
			if ((bool)GuiHUD.Instance)
			{
				GuiHUD.Instance.ShowFireMode(weapon.FireModeName);
			}
			if (!weapon.IsBusy()) // not mid-reload, mid-shot or mid-switch
			{
				StopCoroutine("FireModeHandling");
				StartCoroutine("FireModeHandling", weapon);
			}
		}
	}

	// Small "hands on the gun" movement when the fire mode changes. There's no animation made for
	// it, so it borrows the start of the weapon's reload animation (the hands moving to the gun),
	// played additively at low strength over the current pose and faded back out before the
	// reload proper would begin. It picks the reload clip for the current stance (standing,
	// running, in cover), like a real reload does.
	public float FireModeMoveStrength = 0.12f; // 0 = off, 1 = the full reload movement

	public float FireModeMoveTime = 0.3f; // seconds before it fades back out

	public float FireModeMoveSpeed = 1.3f; // playback speed of the borrowed clip

	private System.Collections.IEnumerator FireModeHandling(WeaponBase weapon)
	{
		Animation animation = GetComponent<Animation>();
		string clip = Owner.AnimSet.GetWeaponAnim(E_WeaponAction.Reload);
		if (FireModeMoveStrength <= 0f || animation == null || string.IsNullOrEmpty(clip) || animation[clip] == null)
		{
			yield break;
		}
		float start = Time.timeSinceLevelLoad;
		AnimationState state = animation[clip];
		state.layer = 2;
		state.blendMode = AnimationBlendMode.Additive;
		state.speed = FireModeMoveSpeed;
		animation.Rewind(clip);
		animation.Blend(clip, FireModeMoveStrength, 0.08f);
		yield return new WaitForSeconds(FireModeMoveTime);
		// If a real reload started meanwhile it owns the clip now (full weight, its own speed)
		if (weapon.LastReloadTime < start)
		{
			animation.Blend(clip, 0f, 0.15f);
		}
	}

	// ---- Kick ------------------------------------------------------------------------------------
	// A short-range snap attack on Circle (V on a keyboard), using the player's unused "Kick"
	// animation. Only while standing (not in cover, rolling, reloading, using or changing weapon).
	// It does a little damage and staggers the enemies in front of the player, cutting off their
	// attack for a moment and pushing them back; heavier enemies resist. Shielders and Elites get
	// their critical reaction (the Shielder drops its shield cover, the Elite loses its energy
	// shield), which opens their defence. Tuning values are below.
	public string KickAnim = "Kick";

	public float KickDamage = 0f; // 0 = one SMG bullet's damage

	public float KickRange = 2f; // metres in front of the player

	// Kick impact sounds, played at the moment of the hit (KickHitTime): KickHitSound when an enemy is
	// struck, KickWallSound when nothing is but something solid is within KickWallRange in front (a
	// wall, a crate). Either one is used for both if only one is assigned. Set them on the player.
	public AudioClip KickHitSound;

	public AudioClip KickWallSound;

	public float KickWallRange = 1.2f;



	public float KickHalfAngle = 55f; // degrees either side of where the player faces

	public float KickHitTime = 0.3f; // seconds into the animation when the kick lands

	public float KickDuration = 0.7f; // seconds the player is held in the kick

	public float KickCooldown = 1f;

	public float KickStunTime = 1f; // how long a staggered enemy can't shoot

	public float KickPush = 1f; // knockback in metres for light enemies (scaled down for heavier ones)

	private float m_NextKickTime;

	private bool m_KickHoldingStop;

	private float m_KickEndTime;

	public bool IsKicking
	{
		get
		{
			return m_KickHoldingStop || Time.timeSinceLevelLoad < m_KickEndTime;
		}
	}

	public bool CanKick()
	{
		if (!Owner.IsAlive || Owner.BlackBoard.Stop || Owner.BlackBoard.ComlinkOn || Owner.BlackBoard.BusyAction)
		{
			return false;
		}
		if (Owner.IsInCover || Owner.IsEnteringToCover || UseMode || AgentActionRoll != null || Time.timeSinceLevelLoad < m_NextKickTime)
		{
			return false;
		}
		E_MotionType motion = Owner.BlackBoard.MotionType;
		if (motion != E_MotionType.None && motion != E_MotionType.Walk && motion != E_MotionType.Run)
		{
			return false;
		}
		WeaponBase weapon = Owner.WeaponComponent.GetCurrentWeapon();
		return weapon == null || !weapon.IsReloading;
	}

	public void ActionKick()
	{
		if (!CanKick())
		{
			return;
		}
		Animation animation = GetComponent<Animation>();
		if (animation == null || animation[KickAnim] == null)
		{
			Debug.LogWarning("[Kick] The player has no animation called " + KickAnim);
			return;
		}
		m_NextKickTime = Time.timeSinceLevelLoad + KickCooldown;
		m_KickEndTime = Time.timeSinceLevelLoad + KickDuration;
		Owner.BlackBoard.Desires.WeaponTriggerOn = false;
		// First person: the camera jolt. With KickShowsLegs the animation plays as normal and the view
		// shows the legs only (FirstPersonView); without it there's no animation and no hold.
		FirstPersonView firstPerson = (GameCamera.Instance != null) ? GameCamera.Instance.FirstPerson : null;
		if (firstPerson != null && firstPerson.IsFirstPerson)
		{
			firstPerson.PlayKick();
			if (!firstPerson.KickShowsLegs)
			{
				StopCoroutine("KickRoutine");
				StartCoroutine("KickRoutine");
				return;
			}
		}
		AgentActionPlayAnim action = AgentActionFactory.Create(AgentActionFactory.E_Type.PlayAnim) as AgentActionPlayAnim;
		action.AnimName = KickAnim;
		action.IgnoreInterrupts = true;
		action.KeepGrounded = true; // rides lifts during the kick
		Owner.BlackBoard.ActionAdd(action);
		// Hold the player in place for the kick (movement input would otherwise cut the animation)
		if (!Owner.BlackBoard.Stop)
		{
			Owner.Stop(true);
			m_KickHoldingStop = true;
		}
		StopCoroutine("KickRoutine");
		StartCoroutine("KickRoutine");
	}

	private System.Collections.IEnumerator KickRoutine()
	{
		yield return new WaitForSeconds(KickHitTime);
		if (Owner.IsAlive)
		{
			KickHit();
		}
		yield return new WaitForSeconds(Mathf.Max(0f, KickDuration - KickHitTime));
		ReleaseKick();
	}

	private void ReleaseKick()
	{
		if (m_KickHoldingStop)
		{
			m_KickHoldingStop = false;
			if (Owner.BlackBoard.Stop)
			{
				Owner.Stop(false);
			}
		}
	}

	private void KickHit()
	{
		if (Mission.Instance == null || Mission.Instance.CurrentGameZone == null)
		{
			return;
		}
		float damage = KickDamage;
		if (damage <= 0f)
		{
			WeaponBase smg = Owner.WeaponComponent.GetWeapon(E_WeaponType.SMG);
			damage = (smg != null) ? smg.Damage : 20f;
		}
		damage *= PlayerSkins.ActiveStats.DamageDealt;
		// Where the player is looking, not where the body faces: in first person the body can lag the
		// view, so the kick could miss an enemy right in the middle of the screen
		Vector3 forward = Owner.BlackBoard.Desires.Rotation * Vector3.forward;
		forward.y = 0f;
		if (forward.sqrMagnitude < 0.0001f)
		{
			forward = Owner.Forward;
			forward.y = 0f;
		}
		forward.Normalize();
		List<Agent> enemies = Mission.Instance.CurrentGameZone.Enemies;
		bool hitEnemy = false;
		bool voiced = false;
		// Copy: damage can kill enemies and change the list
		Agent[] targets = (enemies != null) ? enemies.ToArray() : new Agent[0];
		foreach (Agent agent in targets)
		{
			AgentHuman enemy = agent as AgentHuman;
			if (enemy == null || !enemy.IsAlive || enemy.IsFriend(Owner))
			{
				continue;
			}
			Vector3 toEnemy = enemy.Position - Owner.Position;
			toEnemy.y = 0f;
			if (toEnemy.magnitude > KickRange || Vector3.Angle(forward, toEnemy) > KickHalfAngle)
			{
				continue;
			}
			Vector3 direction = (toEnemy.sqrMagnitude > 0.0001f) ? toEnemy.normalized : forward;
			GameTrophies.KickDamageInProgress = true;
			try
			{
				enemy.OnReceiveRangeDamage(Owner, damage, direction * 2f, E_WeaponType.None);
			}
			finally
			{
				GameTrophies.KickDamageInProgress = false;
			}
			hitEnemy = true;
			if (!enemy.IsAlive)
			{
				GameTrophies.KickKill();
			}
			if (enemy.IsAlive)
			{
				// A voice line from the kicked enemy, on the enemy (ComponentEnemy.PlayKickedVoice). An
				// enemy killed by the kick plays its death sound as usual.
				ComponentEnemy voice = enemy.GetComponent<ComponentEnemy>();
				if (voice != null)
				{
					voice.PlayKickedVoice();
					voiced = true;
				}
				StaggerEnemy(enemy, direction);
			}
		}
		bool hitWall = !hitEnemy && KickHitsWall(forward);
		if (hitEnemy)
		{
			Owner.SoundPlay((KickHitSound != null) ? KickHitSound : KickWallSound);
		}
		else if (hitWall)
		{
			Owner.SoundPlay((KickWallSound != null) ? KickWallSound : KickHitSound);
		}
		if (Application.isEditor)
		{
			// Kick diagnostics: what the kick could see and what it played
			string report = "[Kick] enemies in zone " + targets.Length + "; ";
			foreach (Agent agent in targets)
			{
				AgentHuman e = agent as AgentHuman;
				if (e == null)
				{
					continue;
				}
				Vector3 to = e.Position - Owner.Position;
				to.y = 0f;
				report += string.Format("{0}: {1:F1} m, {2:F0} deg{3}; ", e.name, to.magnitude, Vector3.Angle(forward, to), e.IsAlive ? "" : " (dead)");
			}
			report += hitEnemy ? ("hit -> " + (KickHitSound != null ? KickHitSound.name : "no clip")) : (hitWall ? ("wall -> " + (KickWallSound != null ? KickWallSound.name : "no clip")) : "nothing hit");
			if (hitEnemy)
			{
				report += voiced ? ", enemy voice played" : ", no enemy voice (killed, or not a voiced enemy)";
			}
			report += (Owner.Audio == null) ? " (player has no AudioSource!)" : "";
			Debug.Log(report);
		}
	}

	// Something solid (not a character, not a trigger) just in front of the player at kicking height
	private bool KickHitsWall(Vector3 forward)
	{
		Vector3[] heights = { Vector3.up * 0.5f, Vector3.up * 1f };
		foreach (Vector3 height in heights)
		{
			foreach (RaycastHit hit in Physics.RaycastAll(Owner.Position + height, forward, KickWallRange, ~0, QueryTriggerInteraction.Ignore))
			{
				if (hit.collider.transform.IsChildOf(Owner.Transform) || hit.collider.GetComponentInParent<Agent>() != null)
				{
					continue;
				}
				return true;
			}
		}
		return false;
	}

	// How each enemy type reacts: chance of being staggered and how far it's pushed
	private void StaggerEnemy(AgentHuman enemy, Vector3 direction)
	{
		float chance = 1f;
		float push = KickPush;
		bool critical = false;
		if (enemy.GetComponent<ComponentEnemyShield>() != null)
		{
			critical = true; // drops its shield cover: the opening to get past it
			push *= 0.4f;
		}
		else if (enemy.GetComponent<ComponentEnemyElite>() != null)
		{
			critical = true; // loses its energy shield for the reaction
			chance = 0.5f;
			push *= 0.5f;
		}
		else if (enemy.GetComponent<ComponentEnemyHeavy>() != null)
		{
			chance = 0.25f;
			push *= 0.25f;
		}
		bool staggered = Random.value < chance;
		if (staggered)
		{
			enemy.BlackBoard.Desires.WeaponTriggerOn = false;
			WeaponBase weapon = (enemy.WeaponComponent != null) ? enemy.WeaponComponent.GetCurrentWeapon() : null;
			if (weapon != null)
			{
				weapon.SetBusyAtLeast(KickStunTime);
			}
			if (critical)
			{
				// The same route the game uses when they take enough damage (their GOAP plays it)
				enemy.WorldState.SetWSProperty(E_PropKey.CriticalInjury, true);
				if (enemy.GetComponent<ComponentEnemyShield>() != null)
				{
					GameTrophies.Award(GameTrophies.ShieldBreaker);
				}
			}
			else
			{
				Animation enemyAnimation = enemy.GetComponent<Animation>();
				string clip = "InjuryIdleFront1";
				if (enemyAnimation != null && enemyAnimation[clip] != null)
				{
					AgentActionPlayAnim stagger = AgentActionFactory.Create(AgentActionFactory.E_Type.PlayAnim) as AgentActionPlayAnim;
					stagger.AnimName = clip;
					enemy.BlackBoard.ActionAdd(stagger);
				}
			}
		}
		else
		{
			push *= 0.5f; // shrugged it off, but still rocked back a little
		}
		if (push > 0.01f)
		{
			StartCoroutine(KnockBack(enemy, direction * push, 0.2f));
		}
	}

	// Slides an enemy along the navmesh (so it can't be pushed through walls or off ledges)
	private System.Collections.IEnumerator KnockBack(AgentHuman enemy, Vector3 offset, float time)
	{
		NavMeshHit hit;
		Vector3 start = enemy.Position;
		if (NavMesh.Raycast(start, start + offset, out hit, NavMesh.AllAreas))
		{
			offset = hit.position - start;
			offset.y = 0f;
		}
		float elapsed = 0f;
		Vector3 moved = Vector3.zero;
		while (elapsed < time && enemy != null && enemy.IsAlive)
		{
			elapsed += Time.deltaTime;
			Vector3 target = offset * Mathf.Clamp01(elapsed / time);
			Vector3 step = target - moved;
			moved = target;
			NavMeshAgent agent = enemy.NavMeshAgent;
			if (agent != null && agent.enabled && agent.isOnNavMesh)
			{
				agent.Move(step);
				if (!agent.updatePosition)
				{
					enemy.Transform.position += step;
				}
			}
			else
			{
				enemy.Transform.position += step;
			}
			yield return null;
		}
	}

	public void AddWeaponToInventory(E_WeaponType weapon)
	{
		Owner.WeaponComponent.AddWeapon(weapon);
	}

	public void UpdateUseModeHACK()
	{
		if (UseMode)
		{
			Controls.SwitchToUseMode();
		}
		else
		{
			Controls.SwitchToCombatMode();
		}
	}

	private void OnTriggerEnter(Collider other)
	{
	}

	public void HandleAction(AgentAction a)
	{
		if (a is AgentActionInjury)
		{
			LastInjuryTime = Time.timeSinceLevelLoad;
		}
		else if (a is AgentActionDeath)
		{
			GameTrophies.PlayerDied();
			Mission.Instance.EndOfMissionFail(GuiHUD.E_HudMessageType.E_DEATH);
		}
		else if (a is AgentActionRoll)
		{
			Owner.CharacterController.height = HeightRoll;
			Owner.CharacterController.center = new Vector3(0f, Owner.CharacterController.height * 0.5f, 0f);
			AgentActionRoll = a as AgentActionRoll;
			if ((bool)SoundRoll)
			{
				Owner.SoundPlay(SoundRoll);
			}
		}
		else if (a is AgentActionCoverEnter)
		{
			if ((a as AgentActionCoverEnter).Cover.IsStandAllowed)
			{
				Owner.CharacterController.height = HeightStand;
			}
			else
			{
				Owner.CharacterController.height = HeightCover;
			}
			Owner.CharacterController.center = new Vector3(0f, Owner.CharacterController.height * 0.5f, 0f);
		}
		else if (a is AgentActionCoverTerminated)
		{
			Owner.CharacterController.center = new Vector3(0f, HeightStand * 0.5f + 0.08f, 0f);
			Owner.CharacterController.height = HeightStand;
		}
		else if (a is AgentActionCoverLeave)
		{
			Owner.CharacterController.center = new Vector3(0f, HeightStand * 0.5f + 0.08f, 0f);
			Owner.CharacterController.height = HeightStand;
		}
		else if (a is AgentActionCoverFire)
		{
			if (Owner.BlackBoard.CoverPosition == E_CoverDirection.Middle)
			{
				Owner.CharacterController.height = HeightStand;
				Owner.CharacterController.center = new Vector3(0f, Owner.CharacterController.height * 0.5f, 0f);
			}
			else if (Owner.BlackBoard.CoverPosition == E_CoverDirection.Left)
			{
				Owner.CharacterController.center = new Vector3(-0.4f, Owner.CharacterController.height * 0.5f, 0f);
			}
			else
			{
				Owner.CharacterController.center = new Vector3(0.4f, Owner.CharacterController.height * 0.5f, 0f);
			}
		}
		else if (a is AgentActionCoverFireCancel)
		{
			if (Owner.BlackBoard.CoverPose == E_CoverPose.Crouch)
			{
				Owner.CharacterController.height = HeightCover;
			}
			else
			{
				Owner.CharacterController.height = HeightStand;
			}
			Owner.CharacterController.center = new Vector3(0f, Owner.CharacterController.height * 0.5f, 0f);
		}
	}

	public void CreateOrderUse()
	{
		Owner.BlackBoard.Desires.InteractionObject = Mission.Instance.CurrentGameZone.GetNearestInteractionObject(Owner.Position, 2f);
		if ((bool)Owner.BlackBoard.Desires.InteractionObject)
		{
			Owner.WorldState.SetWSProperty(E_PropKey.UseWorldObject, true);
		}
	}

	public void HandleBadUse()
	{
	}

	public void StopMove(bool stop)
	{
		Owner.Stop(stop);
		if (stop)
		{
			Controls.DisableInput();
		}
		else
		{
			Controls.EnableInput();
		}
		Owner.WorldState.SetWSProperty(E_PropKey.AtTargetPos, true);
		Owner.WorldState.SetWSProperty(E_PropKey.KillTarget, false);
	}

	public void AddExperience(int exp, float scoreModifier)
	{
	}

	private void ActionBeginFire()
	{
		if (!Owner.BlackBoard.Stop)
		{
			if (Owner.CanFire())
			{
				Owner.BlackBoard.Desires.WeaponTriggerOn = true;
			}
			Controls.Fire = true;
		}
	}

	private void ActionEndFire()
	{
		Controls.Fire = false;
		Owner.BlackBoard.Desires.WeaponTriggerOn = false;
	}

	private void ActionUse()
	{
		if (!Owner.BlackBoard.Stop && !Owner.BlackBoard.ComlinkOn)
		{
			Controls.Use = true;
			CreateOrderUse();
		}
	}

	private void ActionUseObject(InteractionObject obj)
	{
		if (!Owner.BlackBoard.Stop && !Owner.BlackBoard.ComlinkOn)
		{
			Controls.Use = true;
			Owner.BlackBoard.Desires.InteractionObject = obj;
			if ((bool)Owner.BlackBoard.Desires.InteractionObject)
			{
				Owner.WorldState.SetWSProperty(E_PropKey.UseWorldObject, true);
			}
		}
	}

	private void ActionReload()
	{
		if (!Owner.BlackBoard.Stop && !Owner.BlackBoard.ComlinkOn && !Owner.WeaponComponent.GetCurrentWeapon().IsFullyLoaded && Owner.WeaponComponent.GetCurrentWeapon().WeaponAmmo > 0)
		{
			Owner.WorldState.SetWSProperty(E_PropKey.WeaponLoaded, false);
		}
	}

	private void ActionRoll()
	{
		if (Owner.BlackBoard.Stop || Owner.BlackBoard.ComlinkOn)
		{
			return;
		}
		Cover coverForPlayer = Mission.Instance.CurrentGameZone.GetCoverForPlayer(Owner.Position, Owner.Forward, 3f);
		if (coverForPlayer != null)
		{
			Owner.BlackBoard.Desires.CoverNear.Cover = coverForPlayer;
			return;
		}
		Vector3 targetPosition;
		switch (Owner.GetMoveDirectionType(Owner.BlackBoard.Desires.MoveDirection))
		{
		case E_Direction.Forward:
			targetPosition = Owner.Position + Owner.Forward * 2f;
			break;
		case E_Direction.Right:
			targetPosition = Owner.Position + Owner.Right * 2f;
			break;
		case E_Direction.Left:
			targetPosition = Owner.Position - Owner.Right * 2f;
			break;
		default:
			targetPosition = Owner.Position - Owner.Forward * 2f;
			break;
		}
		NavMeshHit hit;
		if (!NavMesh.Raycast(Owner.Position, targetPosition, out hit, int.MaxValue))
		{
			Owner.WorldState.SetWSProperty(E_PropKey.InDodge, true);
		}
	}

	public bool CanChangeWeapon()
	{
		if (Owner.BlackBoard.Stop || Owner.BlackBoard.ComlinkOn || Owner.BlackBoard.BusyAction || IsSwitchingWeapon)
		{
			return false;
		}
		return true;
	}

	private void ActionChangeWeapon(E_WeaponType weaponType)
	{
		if (CanChangeWeapon())
		{
			Owner.BlackBoard.Desires.Weapon = weaponType;
			Owner.WorldState.SetWSProperty(E_PropKey.WeaponChange, true);
		}
	}

	public void OnGuiPrepared()
	{
		Controls.EnableInput();
	}

	private void ClipRotation()
	{
		if ((bool)Owner.BlackBoard.Cover)
		{
			Vector3 eulerAngles = Owner.BlackBoard.Cover.Transform.rotation.eulerAngles;
			Quaternion quaternion = new Quaternion(0f - Owner.BlackBoard.Cover.Transform.rotation.x, 0f - Owner.BlackBoard.Cover.Transform.rotation.y, 0f - Owner.BlackBoard.Cover.Transform.rotation.z, Owner.BlackBoard.Cover.Transform.rotation.w);
			Quaternion quaternion2 = quaternion * Owner.BlackBoard.Cover.Transform.rotation;
			Quaternion quaternion3 = new Quaternion(0f - Owner.Transform.rotation.x, 0f - Owner.Transform.rotation.y, 0f - Owner.Transform.rotation.z, Owner.Transform.rotation.w);
			Quaternion quaternion4 = quaternion3 * Owner.BlackBoard.Desires.Rotation;
			Vector3 eulerAngles2 = Owner.BlackBoard.Desires.Rotation.eulerAngles;
			Vector3 eulerAngles3 = Quaternion.FromToRotation(quaternion4 * Vector3.forward, quaternion2 * Vector3.forward).eulerAngles;
			if (Owner.BlackBoard.CoverPosition == E_CoverDirection.Right)
			{
				if (eulerAngles3.x > 180f && eulerAngles3.x < 360f)
				{
					if (360f - eulerAngles3.x > Owner.BlackBoard.CoverSetup.RightMaxDown)
					{
						eulerAngles2.x = eulerAngles.x + Owner.BlackBoard.CoverSetup.RightMaxDown;
					}
				}
				else if (eulerAngles3.x > Owner.BlackBoard.CoverSetup.RightMaxUp)
				{
					eulerAngles2.x = eulerAngles.x - Owner.BlackBoard.CoverSetup.RightMaxUp;
				}
				if (eulerAngles3.y > 180f && eulerAngles3.y < 360f)
				{
					if (360f - eulerAngles3.y > Owner.BlackBoard.CoverSetup.RightMaxRight)
					{
						eulerAngles2.y = eulerAngles.y + Owner.BlackBoard.CoverSetup.RightMaxRight;
					}
				}
				else if (eulerAngles3.y > Owner.BlackBoard.CoverSetup.RightMaxLeft)
				{
					eulerAngles2.y = eulerAngles.y - Owner.BlackBoard.CoverSetup.RightMaxLeft;
				}
			}
			else if (Owner.BlackBoard.CoverPosition == E_CoverDirection.Left)
			{
				if (eulerAngles3.x > 180f && eulerAngles3.x < 360f)
				{
					if (360f - eulerAngles3.x > Owner.BlackBoard.CoverSetup.LeftMaxDown)
					{
						eulerAngles2.x = eulerAngles.x + Owner.BlackBoard.CoverSetup.LeftMaxDown;
					}
				}
				else if (eulerAngles3.x > Owner.BlackBoard.CoverSetup.LeftMaxUp)
				{
					eulerAngles2.x = eulerAngles.x - Owner.BlackBoard.CoverSetup.LeftMaxUp;
				}
				if (eulerAngles3.y > 180f && eulerAngles3.y < 360f)
				{
					if (360f - eulerAngles3.y > Owner.BlackBoard.CoverSetup.LeftMaxRight)
					{
						eulerAngles2.y = eulerAngles.y + Owner.BlackBoard.CoverSetup.LeftMaxRight;
					}
				}
				else if (eulerAngles3.y > Owner.BlackBoard.CoverSetup.LeftMaxLeft)
				{
					eulerAngles2.y = eulerAngles.y - Owner.BlackBoard.CoverSetup.LeftMaxLeft;
				}
			}
			else
			{
				if (eulerAngles3.x > 180f && eulerAngles3.x < 360f)
				{
					if (360f - eulerAngles3.x > Owner.BlackBoard.CoverSetup.CenterMaxDown)
					{
						eulerAngles2.x = eulerAngles.x + Owner.BlackBoard.CoverSetup.CenterMaxDown;
					}
				}
				else if (eulerAngles3.x > Owner.BlackBoard.CoverSetup.CenterMaxUp)
				{
					eulerAngles2.x = eulerAngles.x - Owner.BlackBoard.CoverSetup.CenterMaxUp;
				}
				if (eulerAngles3.y > 180f && eulerAngles3.y < 360f)
				{
					if (360f - eulerAngles3.y > Owner.BlackBoard.CoverSetup.CenterMaxRight)
					{
						eulerAngles2.y = eulerAngles.y + Owner.BlackBoard.CoverSetup.CenterMaxRight;
					}
				}
				else if (eulerAngles3.y > Owner.BlackBoard.CoverSetup.CenterMaxLeft)
				{
					eulerAngles2.y = eulerAngles.y - Owner.BlackBoard.CoverSetup.CenterMaxLeft;
				}
			}
			Owner.BlackBoard.Desires.Rotation.eulerAngles = eulerAngles2;
		}
		else
		{
			Vector3 eulerAngles4 = Owner.BlackBoard.Desires.Rotation.eulerAngles;
			if (eulerAngles4.x >= 180f)
			{
				eulerAngles4.x -= 360f;
			}
			// Up to 60 degrees up and 50 down, or in first person 60 down too (positive x is down)
			FirstPersonView firstPerson = (GameCamera.Instance != null) ? GameCamera.Instance.FirstPerson : null;
			float maxDown = (firstPerson != null && firstPerson.IsFirstPerson) ? 60f : 50f;
			if (eulerAngles4.x < -60f)
			{
				eulerAngles4.x = -60f;
			}
			else if (eulerAngles4.x > maxDown)
			{
				eulerAngles4.x = maxDown;
			}
			Owner.BlackBoard.Desires.Rotation.eulerAngles = eulerAngles4;
		}
	}

	private void UpdateIdealFireDir()
	{
		if (Owner.IsInCover)
		{
			Owner.BlackBoard.Desires.FireDirection = GameCamera.Instance.CameraForward;
		}
		else
		{
			Owner.BlackBoard.Desires.FireDirection = Owner.BlackBoard.Desires.Rotation * Vector3.forward;
		}
		if (Owner.WeaponComponent.GetCurrentWeapon() == null)
		{
			return;
		}
		Vector3 shotPos = Owner.WeaponComponent.GetCurrentWeapon().ShotPos;
		RaycastHit[] array = Physics.RaycastAll(Camera.main.transform.position, Owner.BlackBoard.Desires.FireDirection, 60f);
		if (array.Length > 1)
		{
			Array.Sort(array, CollisionUtils.CompareHits);
		}
		Vector3 vector = shotPos + Owner.BlackBoard.Desires.FireDirection * 30f;
		RaycastHit[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			RaycastHit raycastHit = array2[i];
			if (!(raycastHit.transform == Owner.Transform) && !raycastHit.collider.isTrigger)
			{
				vector = raycastHit.point;
				break;
			}
		}
		if (Owner.WeaponComponent.CurrentWeapon == E_WeaponType.GrenadeLauncher)
		{
			Vector3 vector2 = vector - Owner.WeaponComponent.GetCurrentWeapon().ShotPos;
			float num = Mathf.Max(1f, vector2.magnitude - 1f);
			vector2.Normalize();
			float speed = Owner.WeaponComponent.GetCurrentWeapon().Speed;
			float num2 = 0.5f * Mathf.Asin(num * (0f - Physics.gravity.y) / (speed * speed));
			if (float.IsNaN(num2))
			{
				num2 = (float)Math.PI / 6f;
			}
			num2 += Mathf.Atan2(vector2.y, Mathf.Sqrt(vector2.x * vector2.x + vector2.z * vector2.z));
			num2 *= 57.29578f;
			float y = Mathf.Atan2(vector2.x, vector2.z) * 57.29578f;
			Vector3 euler = new Vector3(0f - num2, y, 0f);
			Owner.BlackBoard.Desires.FireDirection = Quaternion.Euler(euler) * Vector3.forward;
			Owner.BlackBoard.Desires.FireDirection.Normalize();
		}
		else
		{
			Owner.BlackBoard.Desires.FireDirection = (vector - shotPos).normalized;
		}
	}
}
