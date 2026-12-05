using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

[AddComponentMenu("Weapons/WeaponBase")]
[RequireComponent(typeof(AudioSource))]
public abstract class WeaponBase : MonoBehaviour
{
	[Serializable]
	public class SoundsInfo
	{
		public AudioClip SoundShow;

		public AudioClip SoundReload;

		public AudioClip[] SoundFire = new AudioClip[0];
	}

	public int MaxAmmoInClip;

	public int MaxAmmoInWeapon;

	public float FireTime;

	public float Damage;

	public float Speed;

	public float CriticalChance;

	public float Impuls;

	public float Dispersion;

	public SoundsInfo SoundsSetupAI = new SoundsInfo();

	public SoundsInfo SoundsSetupPlayer = new SoundsInfo();

	public GameObject Muzzle;

	// Sound played when the player changes this weapon's fire mode (assign per weapon prefab)
	public AudioClip SoundModeSwitch;

	public ParticleSystem Shells;

	protected AgentHuman Owner;

	protected int _AmmoInClip;

	protected int _AmmoInWeapon;

	protected Transform TransformShot;

	protected GameObject GameObject;

	protected Transform Transform;

	protected AudioSource Audio;

	protected Quaternion Temp = default(Quaternion);

	protected float TimeReload;

	protected float TimeArm;

	protected float TimeDisarm;

	protected Projectile.InitSettings InitProjSettings;

	private float Busy;

	// ---- Fire modes ---------------------------------------------------------------------------
	// Player weapons can have several fire modes, cycled with Triangle (T in the editor) through
	// ComponentPlayer.CycleFireMode. Each mode scales the weapon's own stats per shot, and mode 0 is
	// the weapon's original behaviour. Modes are set in each weapon's Awake with SetFireModes.
	[Serializable]
	public class FireMode
	{
		public string Name;

		public float FireTimeMul = 1f;

		public float DamageMul = 1f;

		public float DispersionMul = 1f;

		public float ProjectileCountMul = 1f; // shotgun pellets per shot

		public int AmmoPerShot = 1;

		public float ZoomFov; // camera field of view while this mode is active; 0 = no zoom

		public int ProjectileMode; // passed to the projectile (Projectile.InitSettings.Mode)

		public int ShotsPerAmmo = 1; // >1: one ammo every this many shots (beam ticks)

		// Damage falloff with distance travelled (0 end = none): full damage up to FalloffStart,
		// easing down to FalloffMinMul x damage at FalloffEnd and beyond. Bullet projectiles only.
		public float FalloffStart;

		public float FalloffEnd;

		public float FalloffMinMul = 1f;

		// Continuous hitscan beam instead of projectiles (plasma LIGHTNING); handled by the weapon.
		public bool Beam;

		public float BeamRange = 22f;

		public float Pitch = 1f; // fire sound pitch in this mode (the weapon's own audio source)

		public FireMode(string name)
		{
			Name = name;
		}
	}

	private const float ZoomSpeed = 100f; // field-of-view degrees per second

	private int m_ShotCounter;

	// Skin class stats (PlayerSkins.SkinStats) for the player's weapons; 1 for everyone else
	protected bool IsHeldByPlayer
	{
		get
		{
			return Owner != null && Owner.IsPlayer;
		}
	}

	private PlayerSkins.SkinStats PlayerStats
	{
		get
		{
			return IsHeldByPlayer ? PlayerSkins.ActiveStats : null;
		}
	}

	// Projectile settings copy for weapons without fire modes, when the player's damage is scaled
	private Projectile.InitSettings m_PlainProjSettings;

	private float m_ProjSettingsDamageMul = 1f;

	// MaxAmmoInWeapon as set on the prefab, before any skin's ammo capacity
	private int m_BaseMaxAmmoInWeapon = int.MinValue;

	public void ApplyAmmoCapacity(float multiplier)
	{
		if (m_BaseMaxAmmoInWeapon == int.MinValue)
		{
			m_BaseMaxAmmoInWeapon = MaxAmmoInWeapon;
		}
		if (m_BaseMaxAmmoInWeapon <= 0) // 0 = clip only (plasma), -1 = unlimited
		{
			return;
		}
		MaxAmmoInWeapon = Mathf.Max(1, Mathf.RoundToInt(m_BaseMaxAmmoInWeapon * multiplier));
		_AmmoInWeapon = Mathf.Min(_AmmoInWeapon, MaxAmmoInWeapon);
	}

	protected FireMode[] FireModes;

	// One projectile settings object per mode, so changing mode never alters shots already in flight
	private Projectile.InitSettings[] m_ModeProjSettings;

	public int FireModeIndex { get; private set; }

	public bool HasFireModes
	{
		get
		{
			return FireModes != null && FireModes.Length > 1;
		}
	}

	public FireMode CurrentFireMode
	{
		get
		{
			return (FireModes == null || FireModes.Length == 0) ? null : FireModes[FireModeIndex];
		}
	}

	public string FireModeName
	{
		get
		{
			FireMode mode = CurrentFireMode;
			return (mode == null) ? string.Empty : mode.Name;
		}
	}

	protected void SetFireModes(params FireMode[] modes)
	{
		FireModes = modes;
		FireModeIndex = 0;
		m_ModeProjSettings = null;
	}

	// Switches to the next fire mode. Returns false if the weapon has only one.
	public bool NextFireMode()
	{
		if (!HasFireModes)
		{
			return false;
		}
		FireModeIndex = (FireModeIndex + 1) % FireModes.Length;
		if ((bool)Owner && (bool)SoundModeSwitch)
		{
			Owner.SoundPlay(SoundModeSwitch);
		}
		ApplyZoom(true);
		return true;
	}

	// Zooms the game camera for modes with ZoomFov (while the weapon is in the player's hands), and
	// puts it back when the mode or weapon changes
	protected void ApplyZoom(bool inHands)
	{
		if (!Owner || !Owner.IsPlayer || GameCamera.Instance == null)
		{
			return;
		}
		FireMode mode = CurrentFireMode;
		// Held in GameCamera separately from the game's own FOV changes, so taking a shot from
		// cover (which zooms in and back out) keeps the sniper zoom.
		GameCamera.Instance.SetWeaponZoom((inHands && mode != null && mode.ZoomFov > 0f) ? mode.ZoomFov : 0f, ZoomSpeed);
	}

	protected float ModeFireTime
	{
		get
		{
			FireMode mode = CurrentFireMode;
			return (mode == null) ? FireTime : (FireTime * mode.FireTimeMul);
		}
	}

	protected float ModeDispersion
	{
		get
		{
			FireMode mode = CurrentFireMode;
			float dispersion = (mode == null) ? Dispersion : (Dispersion * mode.DispersionMul);
			PlayerSkins.SkinStats stats = PlayerStats;
			return (stats == null) ? dispersion : (dispersion * stats.Dispersion);
		}
	}

	protected Projectile.InitSettings CurrentProjSettings
	{
		get
		{
			FireMode mode = CurrentFireMode;
			PlayerSkins.SkinStats stats = PlayerStats;
			float damageMul = (stats == null) ? 1f : stats.DamageDealt;
			if (damageMul != m_ProjSettingsDamageMul)
			{
				// The owner or the player's skin changed: rebuild the cached copies
				m_ProjSettingsDamageMul = damageMul;
				m_ModeProjSettings = null;
				m_PlainProjSettings = null;
			}
			if (mode == null)
			{
				if (damageMul == 1f)
				{
					return InitProjSettings;
				}
				if (m_PlainProjSettings == null)
				{
					m_PlainProjSettings = new Projectile.InitSettings(InitProjSettings);
					m_PlainProjSettings.Damage = InitProjSettings.Damage * damageMul;
				}
				return m_PlainProjSettings;
			}
			if (m_ModeProjSettings == null)
			{
				m_ModeProjSettings = new Projectile.InitSettings[FireModes.Length];
			}
			Projectile.InitSettings settings = m_ModeProjSettings[FireModeIndex];
			if (settings == null)
			{
				settings = new Projectile.InitSettings(InitProjSettings);
				settings.Damage = InitProjSettings.Damage * mode.DamageMul * damageMul;
				settings.Mode = mode.ProjectileMode;
				settings.FalloffStart = mode.FalloffStart;
				settings.FalloffEnd = mode.FalloffEnd;
				settings.FalloffMinMul = mode.FalloffMinMul;
				m_ModeProjSettings[FireModeIndex] = settings;
			}
			return settings;
		}
	}

	public E_WeaponType WeaponType { get; private set; }

	public bool IsPlayerWeapon { get; protected set; }

	public E_ProjectileType ProjectileType { get; private set; }

	public int ClipAmmo
	{
		get
		{
			return _AmmoInClip;
		}
		protected set
		{
			_AmmoInClip = Mathf.Clamp(value, 0, MaxAmmoInClip);
		}
	}

	public int WeaponAmmo
	{
		get
		{
			return _AmmoInWeapon;
		}
		protected set
		{
			_AmmoInWeapon = Mathf.Clamp(value, 0, MaxAmmoInWeapon);
		}
	}

	public virtual bool IsFull
	{
		get
		{
			return WeaponAmmo == MaxAmmoInWeapon;
		}
	}

	public bool IsFullyLoaded
	{
		get
		{
			return ClipAmmo == MaxAmmoInClip;
		}
	}

	public bool HasAnyAmmo
	{
		get
		{
			return ClipAmmo + WeaponAmmo > 0;
		}
	}

	public Vector3 ShotPos
	{
		get
		{
			return ShotOrigin;
		}
	}

	// The third-person gun's muzzle point
	public Transform ShotTransform
	{
		get
		{
			return TransformShot;
		}
	}

	// Where shots start: the muzzle, or in first person the on-screen gun's muzzle (FirstPersonView)
	protected Vector3 ShotOrigin
	{
		get
		{
			Vector3 origin;
			if (Owner != null && Owner.IsPlayer && GameCamera.Instance != null && GameCamera.Instance.FirstPerson != null && GameCamera.Instance.FirstPerson.TryGetShotOrigin(this, out origin))
			{
				return origin;
			}
			return TransformShot.position;
		}
	}

	public bool IsBusy()
	{
		return Busy > Time.timeSinceLevelLoad;
	}

	public void SetBusy(float busyTime)
	{
		Busy = Time.timeSinceLevelLoad + busyTime;
	}

	// Busy for at least busyTime from now (never shortens a longer busy time, such as a reload)
	public void SetBusyAtLeast(float busyTime)
	{
		Busy = Mathf.Max(Busy, Time.timeSinceLevelLoad + busyTime);
	}

	private float m_ReloadEndTime;

	private float m_ReloadDuration;

	public float ReloadEndTime
	{
		get
		{
			return m_ReloadEndTime;
		}
	}

	public float ReloadDuration
	{
		get
		{
			return m_ReloadDuration;
		}
	}

	public bool IsReloading
	{
		get
		{
			return Time.timeSinceLevelLoad < m_ReloadEndTime;
		}
	}

	public void Initialize(E_WeaponType type, E_ProjectileType projType)
	{
		WeaponType = type;
		ProjectileType = projType;
		_AmmoInClip = MaxAmmoInClip;
		_AmmoInWeapon = MaxAmmoInWeapon;
		GameObject = base.gameObject;
		Audio = base.GetComponent<AudioSource>();
		Transform = GameObject.transform;
		TransformShot = base.transform.Find("Shoot");
		if (TransformShot == null)
		{
			// Weapons with an adjustable "Model" child keep the shoot point under it (WeaponGatlingPlayer)
			TransformShot = base.transform.Find("Model/Shoot");
		}
		InitProjSettings = new Projectile.InitSettings();
		InitProjSettings.Weapon = WeaponType;
		InitProjSettings.Speed = Speed;
		InitProjSettings.Damage = Damage;
		InitProjSettings.Impuls = Impuls;
	}

	private void OnDestroy()
	{
		SoundsSetupAI = null;
		SoundsSetupPlayer = null;
		Muzzle = null;
		Shells = null;
	}

	public virtual void Reset(bool unlink)
	{
		Busy = 0f;
		_AmmoInClip = MaxAmmoInClip;
		_AmmoInWeapon = MaxAmmoInWeapon;
		if (unlink)
		{
			UnlinkFromOwner();
		}
		ShowWeapon(false);
	}

	public virtual void LinkToOwner(AgentHuman owner, Transform linkTo)
	{
		Owner = owner;
		Transform.parent = linkTo;
		Transform.localPosition = Vector3.zero;
		Transform.localRotation = Quaternion.identity;
		TimeReload = Owner.AnimSet.GetWeaponAnimTime(WeaponType, E_WeaponAction.Reload);
		TimeArm = Owner.AnimSet.GetWeaponAnimTime(WeaponType, E_WeaponAction.Arm);
		TimeDisarm = Owner.AnimSet.GetWeaponAnimTime(WeaponType, E_WeaponAction.Disarm);
		ShowWeapon(true);
		ApplyZoom(true);
		if (Owner.IsPlayer && (bool)GuiHUD.Instance)
		{
			// Show the mode of the weapon just switched to; weapons with a single mode clear the label
			if (HasFireModes)
			{
				GuiHUD.Instance.ShowFireMode(FireModeName);
			}
			else
			{
				GuiHUD.Instance.HideFireMode();
			}
		}
	}

	public virtual void UnlinkFromOwner()
	{
		ApplyZoom(false);
		Owner = null;
		Transform.parent = null;
		Transform.localPosition = Vector3.zero;
		Transform.localRotation = Quaternion.identity;
		ShowWeapon(false);
	}

	public virtual void Fire(Vector3 direction)
	{
		if (ClipAmmo != 0 && !IsBusy())
		{
			PlaySoundFire();
			SpawnProjectile(direction);
			if ((bool)Muzzle)
			{
				float num = Random.Range(0.95f, 1.1f);
				Muzzle.transform.localScale = new Vector3(num, num, num);
				Muzzle.transform.localEulerAngles = new Vector3(Muzzle.transform.localEulerAngles.x, Muzzle.transform.localEulerAngles.y, Random.Range(0, 50));
				Muzzle.SetActiveRecursively(true);
			}
			if ((bool)Shells)
			{
				Shells.Emit(1);
			}
			int ammoCost = (CurrentFireMode == null) ? 1 : CurrentFireMode.AmmoPerShot;
			if (CurrentFireMode != null && CurrentFireMode.ShotsPerAmmo > 1)
			{
				m_ShotCounter++;
				if (m_ShotCounter < CurrentFireMode.ShotsPerAmmo)
				{
					ammoCost = 0;
				}
				else
				{
					m_ShotCounter = 0;
				}
			}
			for (int i = 0; i < ammoCost; i++)
			{
				DecreaseAmmo();
				if (ClipAmmo <= 0)
				{
					break;
				}
			}
			SetBusy(ModeFireTime);
			if (Mission.Instance.CurrentGameZone != null && Owner.IsPlayer)
			{
				Mission.Instance.CurrentGameZone.SendFactToEnemies(Owner, Owner, E_EventTypes.EnemyFire, 30f, 10f, false);
			}
		}
	}

	protected virtual void SpawnProjectile(Vector3 direction)
	{
		float dispersion = ModeDispersion;
		float num = (Owner.IsPlayer ? ((!Owner.IsInCover) ? dispersion : (dispersion * 0.5f)) : ((Game.Instance.GameDifficulty != E_GameDifficulty.Hard) ? dispersion : (dispersion * 0.5f)));
		Temp.SetLookRotation(direction);
		Temp.eulerAngles = new Vector3(Temp.eulerAngles.x + Random.Range(0f - num, num), Temp.eulerAngles.y + Random.Range(0f - num, num), 0f);
		Projectile.InitSettings settings = CurrentProjSettings;
		settings.Agent = Owner;
		ProjectileManager.Instance.SpawnProjectile(ProjectileType, ShotOrigin, Temp * Vector3.forward, settings);
	}

	protected virtual void PlaySoundFire()
	{
		AudioClip[] array = ((!Owner.IsPlayer) ? SoundsSetupAI.SoundFire : SoundsSetupPlayer.SoundFire);
		if (array.Length <= 0)
		{
			return;
		}
		AudioClip audioClip = array[Random.Range(0, array.Length)];
		Audio.pitch = (CurrentFireMode != null) ? CurrentFireMode.Pitch : 1f;
		if (Audio.isPlaying)
		{
			if (Audio.clip == audioClip)
			{
				Audio.time = 0f;
				return;
			}
			Audio.Stop();
			Audio.clip = audioClip;
			Audio.Play();
		}
		else
		{
			Audio.clip = audioClip;
			Audio.Play();
		}
	}

	// When Reload last ran (Time.timeSinceLevelLoad); ComponentPlayer's fire-mode movement checks it
	public float LastReloadTime { get; private set; }

	public virtual void Reload()
	{
		LastReloadTime = Time.timeSinceLevelLoad;
		Owner.SoundPlay((!Owner.IsPlayer) ? SoundsSetupAI.SoundReload : SoundsSetupPlayer.SoundReload);
		if (MaxAmmoInWeapon == -1)
		{
			_AmmoInClip = MaxAmmoInClip;
		}
		else if (_AmmoInWeapon > 0)
		{
			int a = MaxAmmoInClip - _AmmoInClip;
			int num = Mathf.Min(a, _AmmoInWeapon);
			_AmmoInClip += num;
			_AmmoInWeapon -= num;
		}
		PlayerSkins.SkinStats stats = PlayerStats;
		float reloadMul = (stats == null) ? 1f : Mathf.Max(0.1f, stats.Reload);
		SetBusy(TimeReload * reloadMul);
		m_ReloadDuration = TimeReload * reloadMul;
		m_ReloadEndTime = Time.timeSinceLevelLoad + m_ReloadDuration;
		if (IsHeldByPlayer)
		{
			// Play the reload animation at the matching speed (it's re-set each reload, so a skin
			// change or an AI using the same animation set isn't left with the wrong speed)
			Animation animation = Owner.GetComponent<Animation>();
			string reloadAnim = Owner.AnimSet.GetWeaponAnim(E_WeaponAction.Reload);
			if (animation != null && !string.IsNullOrEmpty(reloadAnim) && animation[reloadAnim] != null)
			{
				animation[reloadAnim].speed = 1f / reloadMul;
			}
		}
	}

	public virtual void WeaponArm()
	{
		Owner.SoundPlay((!Owner.IsPlayer) ? SoundsSetupAI.SoundShow : SoundsSetupPlayer.SoundShow);
		SetBusy(TimeArm);
	}

	public virtual void DecreaseAmmo()
	{
		_AmmoInClip--;
	}

	public virtual void AddAmmo(int ammo)
	{
		if (ammo == -1)
		{
			_AmmoInClip = MaxAmmoInClip;
			_AmmoInWeapon = MaxAmmoInWeapon;
		}
		else if (_AmmoInWeapon + ammo > MaxAmmoInWeapon)
		{
			_AmmoInWeapon = MaxAmmoInWeapon;
		}
		else
		{
			_AmmoInWeapon += ammo;
		}
	}

	public void SetAmmo(int ammoInClip, int ammoInWeapon)
	{
		_AmmoInClip = ammoInClip;
		_AmmoInWeapon = ammoInWeapon;
	}

	public void ShowWeapon(bool show)
	{
		GameObject.SetActiveRecursively(show);
		if ((bool)Muzzle)
		{
			Muzzle.SetActiveRecursively(false);
		}
		if (show)
		{
			StartCoroutine(UpdateFireEffect());
		}
		else
		{
			StopCoroutine("UpdateFireEffect");
		}
		if ((bool)Shells)
		{
			if (show)
			{
				Shells.Play();
			}
			else
			{
				Shells.Stop();
			}
		}
	}

	protected virtual IEnumerator UpdateFireEffect()
	{
		while (true)
		{
			if ((bool)Muzzle && Muzzle.active)
			{
				yield return new WaitForSeconds(Random.Range(0f, 0.05f));
				Muzzle.SetActiveRecursively(false);
			}
			yield return new WaitForEndOfFrame();
		}
	}
}
