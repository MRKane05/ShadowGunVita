using System.Collections.Generic;
using UnityEngine;

// Optional first-person view (GuiOptions.cameraMode, "CAMERA" in the options: third person / hybrid / first person).
//
// Added to the game camera by GameCamera.Start and run at the end of GameCamera.LateUpdate, after the
// normal third-person camera has been placed:
//   - The camera sits at a steady eye height above the player, not on the head bone (the third-person
//     animations would shake it), and looks where the player aims.
//   - The player's own body and gun are hidden from the camera (moved to HiddenLayer, which the camera
//     stops drawing), and a copy of the current weapon is drawn at the bottom right instead. The copy
//     is moved by code only - sway, walk bob, firing kick, reloads and weapon switches - so no new
//     animations are needed. Each weapon's placement and reload style is in the Weapons list.
//   - Whenever first person doesn't suit (use animations, cutscene animations, death - and in hybrid
//     mode also cover and rolls), the view blends to the normal third-person camera and back.
//   - First person mode keeps the view in low cover: the eye sits just below the top of the cover,
//     rises over it when firing (or partway when peeking), and leans out at the cover's
//     ends. High cover stays in first person too: standing eye height, shuffling along the wall, and
//     leaning out past the edge to fire. Rolls stay in first person with a dip.
// The camera's game logic is unchanged: shots already aim from the camera along the crosshair.
//
// Tuning: the public fields below can be adjusted on the game camera's FirstPersonView component
// while playing (it's added at runtime, so copy any values you like back into this file).
public class FirstPersonView : MonoBehaviour
{
	public enum ReloadStyle
	{
		TiltJolt,   // rolls sideways, a sharp jolt as the magazine seats, rolls back (SMG, Gatling)
		ShellKicks, // tilts, with a small kick per shell (shotgun)
		MuzzleUp,   // muzzle tips up, a solid jolt as the round goes in (grenade, rocket)
		DipTwist    // dips most of the way out with a twist, like swapping a cell (plasma)
	}

	[System.Serializable]
	public class WeaponSetup
	{
		public E_WeaponType Weapon;

		public Vector3 Offset = new Vector3(0.231f, -0.27f, 0f); // grip position, camera space (metres)

		public Vector3 Euler = new Vector3(0f, 0f, -20.4f); // extra rotation (degrees) after the barrel is lined up

		public float Scale = 1f;

		public float FireShake = 1f; // camera shake per shot, times FireShakePitch / FireShakeYaw

		// Optional hand-set Pivot (the child that lines the model up): when on, these replace the
		// automatic barrel alignment. Copy them from the Pivot's Transform in the Inspector.
		public bool OverridePivot;

		public Vector3 PivotPosition = Vector3.zero;

		public Vector3 PivotEuler = Vector3.zero;

		public ReloadStyle Reload = ReloadStyle.TiltJolt;

		public WeaponSetup(E_WeaponType weapon, ReloadStyle reload)
		{
			Weapon = weapon;
			Reload = reload;
		}
	}

	public float EyeHeight = 1.85f;

	public float EyeForward = 0.12f; // just ahead of where the head would be

	public float EyeSmoothing = 12f; // vertical smoothing (stairs, slopes)

	public float Fov = 79f; // held steady in first person (it used to widen while running, which caused motion sickness)

	public float BlendSpeed = 4f; // first/third person blends per second

	public float NearClip = 0.05f;

	public float SwayAmount = 0.35f; // degrees of lag per degree turned this frame

	public float SwayMax = 5f;

	public float SwaySmoothing = 10f;

	public float BobAmount = 0.012f; // gun bob while moving

	// Footsteps: the camera dips on each footfall and sways side to side
	// Head bob on a timer: a fixed number of steps per second, graduated by the player's speed
	// (slow walk -> WalkStepRate, full run -> RunStepRate). Direction plays no part in it.
	public float WalkStepRate = 1.6f; // steps per second at the slowest moving speed

	public float RunStepRate = 2.4f; // steps per second at full run

	public float MinBobScale = 0.5f; // bob strength at the slowest speed (1 at full run)

	public float StrafeSideScale = 0.35f; // side sway and roll are reduced when moving sideways

	public float StepBobHeight = 0.035f;

	public float StepBobSide = 0.012f;

	public float StepRoll = 0.5f; // degrees


	// The player's kick in first person: no animation, a quick camera jolt instead
	public float KickJoltPitch = 4f;

	public float KickJoltForward = 0.06f;

	public float KickJoltTime = 0.35f;

	// Kick legs (test): the kick animation plays on the hidden body, which is shown during the kick with
	// everything from the chest up shrunk away (arms, head and gun hang off the chest bone), so mainly
	// the legs are seen. The view dips further so the kicking leg comes into sight.
	public bool KickShowsLegs = true;

	public float KickLegsPitch = 12f;

	public string KickHideBone = "pelvis/stomach/Ribs/chest"; // shoulders, arms, neck, head and gun hang off it

	// During the kick the whole body (from KickBodyBone) is also pushed back and scaled up, so the leg
	// reaches further into view and most of the body sits behind the camera. The push is in the same
	// units as that bone's Position in the Inspector, straight back from the way the player faces.
	public string KickBodyBone = "pelvis";

	public float KickBodyBack = 0.133f;

	public float KickBodyScale = 1.25f;

	// ...and swung around the camera by the player's look pitch, so looking down (or up) the body keeps
	// the same place relative to the view and the torso stays behind the camera. 1 = fully follows,
	// 0 = off; KickBodyPitchMax limits the swing (degrees). The kick's own camera dip isn't followed,
	// so the leg still comes into view.
	public float KickBodyPitchFollow = 1f;

	public float KickBodyPitchMax = 70f;

	// Low cover (first person mode)
	public float CoverEyeBelowTop = 0.0f; //0.12f; // hiding: eye this far below the top of the cover

	public float CoverPopAbove = 0.3f; // firing over the top: eye this far above it

	public float CoverPeekAbove = 0.06f; // peeking fully: eyes just over the top

	public float CoverLeanOut = 0.85f; // firing from the end of a cover: sideways lean

	public float CoverEdgePeek = 0.35f; // hiding at the end of a cover: already leaning out this far, to see past it

	public float CoverShotForward = 0.25f; // in cover, shots start this far ahead of the eye (screen centre)

	public float CoverLeanRoll = 7f; // degrees the view tilts when leaning out of either kind of cover

	public float CoverPeekLean = 0.3f; // peeking at the end of a low cover: smaller lean

	public float CoverEyeForward = 0.05f;

	public float CoverPopTime = 0.3f; // seconds to rise or drop when firing starts or ends

	public float CoverEyeSmoothing = 6f; // getting into and out of cover

	// Hiding in cover (and during rolls) the gun moves to this "down" pose, so it doesn't poke through
	// the wall: an offset (metres, camera space) and a rotation (degrees; positive X tips the muzzle down,
	// Y turns it left/right, Z rolls it). Peeking lowers it less, firing brings it fully up.
	public Vector3 CoverGunOffset = new Vector3(0.3f, -0.09f, 0f);

	public Vector3 CoverGunEuler = new Vector3(12f, -60f, 0f);

	// Talking on the comlink (dialogue that makes the player walk): the gun is raised muzzle-up and
	// pulled in towards the chest, then lowered back when the dialogue ends
	public Vector3 ComlinkGunOffset = new Vector3(0.1f, -0.03f, 0.1f);

	public Vector3 ComlinkGunEuler = new Vector3(-55f, -12f, 10f); // negative X tips the muzzle up

	public float ComlinkBlendTime = 0.4f;

	// Fire mode change: a quick clockwise twitch of the gun
	public float FireModeTwitchRoll = 4f; // degrees clockwise at the peak

	public float FireModeTwitchLift = 0.015f;

	public float FireModeTwitchTime = 0.22f;

	public float RollDip = 0.75f; // first person mode: how far the eye drops during a roll

	// Camera shake when firing (first person): a small kick up and to a random side per shot, settling
	// back at FireShakeRecover per second. Scaled per weapon by its FireShake in the Weapons list.
	public float FireShakePitch = 0.5f;

	public float FireShakeYaw = 0.25f;

	public float FireShakeRecover = 10f;

	// Continuous-beam weapons (the plasma rifle's LIGHTNING mode): a steady rumble while the beam is on
	// instead of a kick per tick, stronger for the first moment
	public float BeamShake = 0.3f; // degrees

	public float BeamShakeStart = 1.2f; // extra at the start (1.2 = 2.2x), fading over BeamShakeStartTime

	public float BeamShakeStartTime = 0.3f;

	public float BeamShakeFrequency = 18f;

	// Taking damage (first person): the view is punched away from where the hit came from - hit from
	// the right, it snaps left and tilts; from the front, it snaps up; from behind, it lurches forward.
	public float DamageShakeYaw = 5f;

	public float DamageShakePitch = 5f;

	public float DamageShakeRoll = 6f;

	public float DamageShakeShove = 0.05f; // metres the eye is pushed away

	public float DamageShakeTime = 0.35f;

	public float DamageShakeReference = 25f; // hits this strong give the full shake (weaker ones less, down to half)

	// Switching from FPS Hybrid to FPS Pure: the view widens and settles back, to show the change
	public float ModeFovPulse = 10f;

	public float ModeFovPulseTime = 0.5f;

	public float KickBack = 0.045f;

	public float KickPitch = 4f;

	public float KickRecover = 9f;

	// Weapon switch: the gun drops to this "down" pose while the switch plays (the model swaps out of
	// sight), then comes back up. Offset in metres (camera space); rotation in degrees (positive X tips
	// the muzzle down, Y turns it, Z rolls it).
	public Vector3 SwitchGunOffset = new Vector3(0f, -0.32f, 0f);

	public Vector3 SwitchGunEuler = new Vector3(20f, 0f, 0f);

	public int HiddenLayer = 25; // an unused layer: the player's body and third-person gun go here

	public List<WeaponSetup> Weapons = new List<WeaponSetup>
	{
		new WeaponSetup(E_WeaponType.SMG, ReloadStyle.TiltJolt),
		new WeaponSetup(E_WeaponType.Shotgun, ReloadStyle.ShellKicks) { FireShake = 2.2f },
		new WeaponSetup(E_WeaponType.GrenadeLauncher, ReloadStyle.MuzzleUp) { FireShake = 2.5f },
		new WeaponSetup(E_WeaponType.RocketLauncher, ReloadStyle.MuzzleUp) { FireShake = 3f, Offset = new Vector3(0.251f, -0.25f, -0.04f), OverridePivot = true, PivotPosition = new Vector3(0.1f, -0.15f, -0.1f), PivotEuler = new Vector3(-0.294f, 9.961f, -0.052f) },
		new WeaponSetup(E_WeaponType.PlasmaRifle, ReloadStyle.DipTwist),
		new WeaponSetup(E_WeaponType.Gatling, ReloadStyle.TiltJolt) { FireShake = 0.6f, Offset = new Vector3(0.241f, -0.31f, -0.04f), Scale = 0.85f, OverridePivot = true, PivotPosition = new Vector3(0.01f, 0.05f, 0f), PivotEuler = new Vector3(-6.18f, 5.02f, 11.42f) }
	};

	private float m_Blend;

	private float m_EyeY;

	private bool m_EyeYSet;

	private Camera m_Camera;

	private int m_CullingMaskBefore = -1;

	private Dictionary<GameObject, int> m_HiddenObjects = new Dictionary<GameObject, int>();

	private float m_NextHideRefresh;

	// view model
	private Transform m_ViewRoot;  // camera space: offset and motions, pivot at the grip

	private Transform m_ViewPivot; // lines the weapon's barrel up with the view, and scales it

	// ---- Animated reload / fire-mode change (added) ----------------------------------------------
	// Between the root (code motion: sway, bob, kick...) and the pivot sits "AnimBone", at the grip.
	// Two legacy clips from Resources animate it, the same for every weapon:
	//   FirstPerson/FP_Reload    sampled by reload progress, so it fits any weapon's reload time
	//   FirstPerson/FP_FireMode  played at its own speed when the fire mode changes
	// Key only AnimBone's position/rotation, starting and ending at rest (zero/identity). Without a
	// clip the old procedural motion is used. Tools > First Person > Create Animation Rig makes a rig
	// and the two empty clips to key.
	public const string AnimBoneName = "AnimBone";

	// Shelved for now: off = the procedural reload and fire-mode twitch (preferred in testing). On =
	// the clips below drive them. Everything else (AnimBone, the rig tool, the clips) stays in place.
	// Per-weapon versions: FP_Reload_<weapon> / FP_FireMode_<weapon> (E_WeaponType name, e.g.
	// FP_Reload_Shotgun) are used for that weapon when present, otherwise the shared clips.
	public static bool UseViewClips = true;

	public const string ReloadClipResource = "FirstPerson/FP_Reload";

	public const string FireModeClipResource = "FirstPerson/FP_FireMode";

	private Transform m_ViewAnim;

	private AnimationClip m_ReloadClip;

	private AnimationClip m_FireModeClip;

	private bool m_ClipsLoaded;

	private E_WeaponType m_ClipsFor = E_WeaponType.None;

	// The clips may be keyed on the rig's root (FirstPersonWeapon) as well as on AnimBone. The code
	// sets the real root every frame, so clips are sampled on a hidden copy of the rig instead, and
	// the root's movement away from its rest pose (the clip's last frame) is applied to AnimBone,
	// with any AnimBone keys on top.
	private Transform m_ProxyRoot;

	private Transform m_ProxyBone;

	// A reload clip that doesn't start at rest can be eased in over this share of the reload
	// (0: the clip plays exactly as keyed; the current FP_Reload starts at rest)
	public float ReloadAnimBlendIn = 0f;

	private void EnsureProxy()
	{
		if (m_ProxyRoot != null)
		{
			return;
		}
		GameObject root = new GameObject("FirstPersonAnimProxy");
		root.hideFlags = HideFlags.HideAndDontSave;
		GameObject bone = new GameObject(AnimBoneName);
		bone.hideFlags = HideFlags.HideAndDontSave;
		bone.transform.SetParent(root.transform, false);
		m_ProxyRoot = root.transform;
		m_ProxyBone = bone.transform;
	}

	// The clip's pose at a time, as a local offset for AnimBone (weight 0 = rest, 1 = full)
	private void SampleViewClip(AnimationClip clip, float time, float weight, out Vector3 position, out Quaternion rotation)
	{
		EnsureProxy();
		m_ProxyRoot.localPosition = Vector3.zero;
		m_ProxyRoot.localRotation = Quaternion.identity;
		m_ProxyBone.localPosition = Vector3.zero;
		m_ProxyBone.localRotation = Quaternion.identity;
		clip.SampleAnimation(m_ProxyRoot.gameObject, clip.length);
		Vector3 restPos = m_ProxyRoot.localPosition;
		Quaternion restRot = m_ProxyRoot.localRotation;
		Quaternion restInv = Quaternion.Inverse(restRot);
		clip.SampleAnimation(m_ProxyRoot.gameObject, Mathf.Clamp(time, 0f, clip.length));
		Vector3 rootPos = restInv * (m_ProxyRoot.localPosition - restPos);
		Quaternion rootRot = restInv * m_ProxyRoot.localRotation;
		position = rootPos + rootRot * m_ProxyBone.localPosition;
		rotation = rootRot * m_ProxyBone.localRotation;
		if (weight < 1f)
		{
			position = Vector3.Lerp(Vector3.zero, position, weight);
			rotation = Quaternion.Slerp(Quaternion.identity, rotation, weight);
		}
	}

	private void OnDestroy()
	{
		if (m_ProxyRoot != null)
		{
			Destroy(m_ProxyRoot.gameObject);
		}
	}

	private void LoadViewClips(E_WeaponType weapon)
	{
		if (m_ClipsLoaded && m_ClipsFor == weapon)
		{
			return;
		}
		m_ClipsLoaded = true;
		m_ClipsFor = weapon;
		m_ReloadClip = null;
		m_FireModeClip = null;
		if (!UseViewClips)
		{
			return; // shelved: no clips, so the procedural motion is used
		}
		m_ReloadClip = LoadClip(ReloadClipResource, weapon);
		m_FireModeClip = LoadClip(FireModeClipResource, weapon);
	}

	// The weapon's own version of a clip if there is one, otherwise the shared clip
	private static AnimationClip LoadClip(string resource, E_WeaponType weapon)
	{
		AnimationClip own = Resources.Load(resource + "_" + weapon, typeof(AnimationClip)) as AnimationClip;
		return (own != null) ? own : (Resources.Load(resource, typeof(AnimationClip)) as AnimationClip);
	}

	private WeaponBase m_ViewWeapon;

	private GameObject m_ViewMuzzle;

	private Transform m_ViewShot; // the on-screen gun's muzzle point, where shots start in first person

	private WeaponSetup m_ViewSetup;

	private int m_LastAmmo;

	private float m_LastYaw;

	private float m_LastPitch;

	private Vector2 m_Sway;

	private float m_BobPhase;

	private float m_Kick;

	private float m_Switch;

	private float m_KickAction;

	private float m_AppliedFov; // 0 = not applied

	private float m_BobSide = 1f;

	private float m_StepAmount; // fades the step bob in and out

	private float m_KickJoltStart = -10f;

	private float m_FireShake;

	private float m_FireShakeSide = 1f;

	private bool m_BeamFiring;

	private float m_BeamStart;

	private float m_DamageStart = -10f;

	private Vector3 m_DamageFrom; // world direction from the player towards the hit's source (flat)

	private float m_DamageStrength;

	private float m_ModePulseStart = -10f;

	private int m_LastCameraMode = -1;

	// Called when the player takes damage. 'from' is the world direction towards the source.
	public void PlayDamage(Vector3 from, float damage)
	{
		from.y = 0f;
		if (from.sqrMagnitude < 0.0001f || !IsFirstPerson)
		{
			return;
		}
		m_DamageFrom = from.normalized;
		m_DamageStrength = Mathf.Clamp(damage / Mathf.Max(1f, DamageShakeReference), 0.5f, 1.5f);
		m_DamageStart = Time.time;
	}

	// low cover and rolls
	private bool m_InCover;

	private float m_CoverBlend;

	private float m_CoverAim;

	private float m_Peek;

	private float m_GunLower;

	private float m_Roll;

	private float m_EdgeLean; // current sideways lean at a cover's end (metres)

	private float m_EdgeSide = 1f; // +1 right end, -1 left end

	private float m_Comlink;

	private bool m_LegsShown;

	private AnimState m_KickState; // the kick's PlayAnim state, held until the animation has finished

	private Transform m_LegsHiddenBone;

	private Vector3 m_LegsHiddenBoneScale;

	private Transform m_BodyBone;

	private Vector3 m_BodyBoneScale;

	private Vector3 m_BodyBoneBase; // its position before the push

	private Vector3 m_BodyBoneWritten; // what was last written (to tell whether the animation set it since)

	private Quaternion m_BodyBoneBaseRot;

	private Quaternion m_BodyBoneWrittenRot;

	private Transform m_KickCamera;

	private float m_KickPitch;

	private int m_LastFireMode = -1;

	private float m_FireModeTwitchStart = -10f;

	private Cover m_TopCover;

	private float m_CoverTopY;

	private float m_NextTopCheck;

	private Vector3 m_TopCheckPos;

	// True while the first-person view is on and the player is in (low) cover
	public bool IsCoverFirstPerson
	{
		get
		{
			return m_Blend > 0.5f && m_InCover;
		}
	}

	public void PlayKick()
	{
		m_KickJoltStart = Time.time;
	}

	public bool IsFirstPerson
	{
		get
		{
			return m_Blend > 0.5f;
		}
	}

	// Called by GameCamera at the end of its LateUpdate
	public void Apply(Transform cameraRig, Camera camera)
	{
		m_Camera = camera;
		// Test toggle: F9 in the editor, or Select on the Vita (the setting is on the Sounds page of the options).
		// PROBLEM: Select camera cycling is for testing - remove or keep deliberately for the final build
		if ((Application.isEditor && Input.GetKeyDown(KeyCode.F9)) || (VitaInput.IsVita && Input.GetKeyDown(VitaInput.BTN_SELECT)))
		{
			GuiOptions.cameraMode = (GuiOptions.cameraMode + 1) % 3; // third -> hybrid -> first
			GuiOptions.Save();
			Debug.Log("Camera mode: " + GuiOptions.cameraMode);
			if (GuiHUD.Instance != null)
			{
				string[] names = { "THIRD PERSON", "FPS HYBRID", "FPS PURE" }; // as in the options
				GuiHUD.Instance.ShowViewModeMessage(names[Mathf.Clamp(GuiOptions.cameraMode, 0, 2)]);
			}
		}
		if (m_LastCameraMode == GuiOptions.CameraHybrid && GuiOptions.cameraMode == GuiOptions.CameraFirstPerson)
		{
			m_ModePulseStart = Time.time; // FPS Hybrid -> FPS Pure
		}
		m_LastCameraMode = GuiOptions.cameraMode;
		AgentHuman owner = (Player.Instance != null) ? Player.Instance.Owner : null;
		bool want = GuiOptions.firstPerson && owner != null && Allowed(owner);
		float before = m_Blend;
		m_Blend = Mathf.MoveTowards(m_Blend, want ? 1f : 0f, BlendSpeed * Time.deltaTime);
		float s = Mathf.SmoothStep(0f, 1f, m_Blend);

		// Field of view: eases between the normal camera's and Fov along with the first/third person blend
		float fovTarget = 0f;
		if (owner != null && s > 0f && GameCamera.Instance != null)
		{
			fovTarget = Mathf.Lerp(GameCamera.Instance.DefaultFov, Fov, s);
			float pulseT = (Time.time - m_ModePulseStart) / Mathf.Max(0.05f, ModeFovPulseTime);
			if (pulseT >= 0f && pulseT < 1f)
			{
				fovTarget += ModeFovPulse * Mathf.Sin(Mathf.Sqrt(pulseT) * Mathf.PI) * s; // quick out, slower back
			}
		}
		if (Mathf.Abs(fovTarget - m_AppliedFov) > 0.05f && GameCamera.Instance != null)
		{
			m_AppliedFov = fovTarget;
			GameCamera.Instance.SetFirstPersonFov(fovTarget);
		}

		if (s <= 0f || owner == null)
		{
			if (owner != null)
			{
				ShowKickLegs(owner, false);
			}
			RestoreHidden();
			ShowViewModel(false);
			m_EyeYSet = false;
			return;
		}

		// Steady eye: above the player's position (not the head bone), facing the aim direction
		Transform body = owner.Transform;
		AnimState animState = (owner.AnimComponent != null) ? owner.AnimComponent.CurrentAnimState : null;
		Cover cover = CurrentCover(owner);
		m_InCover = cover != null && !(animState is AnimStateCoverLeave);
		float feet = body.position.y;
		float hideY = feet + EyeHeight;
		if (m_InCover && !cover.IsStandAllowed)
		{
			// low cover: just below its top (high cover keeps the standing eye height)
			hideY = Mathf.Clamp(CoverTop(owner, cover) - CoverEyeBelowTop, feet + 0.75f, feet + EyeHeight);
		}
		if (!m_EyeYSet || before <= 0f)
		{
			m_EyeY = hideY;
			m_EyeYSet = true;
		}
		m_CoverBlend = Mathf.MoveTowards(m_CoverBlend, m_InCover ? 1f : 0f, 3f * Time.deltaTime);
		float smoothing = (m_CoverBlend > 0f) ? CoverEyeSmoothing : EyeSmoothing;
		m_EyeY = Mathf.Lerp(m_EyeY, hideY, Mathf.Clamp01(smoothing * Time.deltaTime));
		Vector3 eye = body.position;
		eye.y = m_EyeY;
		Vector3 aim = owner.BlackBoard.Desires.Rotation.eulerAngles;
		Quaternion look = Quaternion.Euler(aim.x, aim.y, 0f);
		Vector3 flatForward = Quaternion.Euler(0f, aim.y, 0f) * Vector3.forward;
		Vector3 coverForward = (cover != null) ? cover.Forward : flatForward;
		eye += Vector3.Lerp(flatForward * EyeForward, coverForward * CoverEyeForward, Mathf.SmoothStep(0f, 1f, m_CoverBlend));

		// Low cover: rise over the top to fire (or partway to peek), lean out at the ends
		bool coverAiming = m_InCover && animState is AnimStateCoverFire;
		m_CoverAim = Mathf.MoveTowards(m_CoverAim, coverAiming ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, CoverPopTime));
		float peekInput = (m_InCover && Player.Instance != null) ? Player.Instance.CoverPeek : 0f;
		m_Peek = Mathf.MoveTowards(m_Peek, peekInput, 3f * Time.deltaTime);
		float aimS = Mathf.SmoothStep(0f, 1f, m_CoverAim);
		float peekS = Mathf.SmoothStep(0f, 1f, m_Peek);
		E_CoverDirection coverPosition = (cover != null) ? owner.BlackBoard.CoverPosition : E_CoverDirection.Unknown;
		bool atEdge = m_InCover && (coverPosition == E_CoverDirection.Left || coverPosition == E_CoverDirection.Right);
		float leanTarget = 0f;
		if (atEdge)
		{
			// At either end of low or high cover: a little way out already, all the way out to fire
			m_EdgeSide = (coverPosition == E_CoverDirection.Left) ? -1f : 1f;
			leanTarget = Mathf.Lerp(Mathf.Max(CoverEdgePeek, CoverPeekLean * peekS), CoverLeanOut, aimS);
		}
		m_EdgeLean = Mathf.MoveTowards(m_EdgeLean, leanTarget, 3f * Time.deltaTime);
		if (m_EdgeLean > 0f && cover != null)
		{
			eye += cover.Right * (m_EdgeSide * m_EdgeLean);
			float tilt = CoverLeanRoll * Mathf.Clamp01(m_EdgeLean / Mathf.Max(0.01f, CoverLeanOut));
			look = look * Quaternion.Euler(0f, 0f, -m_EdgeSide * tilt); // tilt into the lean
		}
		if (m_InCover && !atEdge && !cover.IsStandAllowed && (m_CoverAim > 0f || m_Peek > 0f))
		{
			// Middle of low cover: rise over the top
			float top = CoverTop(owner, cover);
			float popY = Mathf.Min(top + CoverPopAbove, feet + EyeHeight);
			float peekY = Mathf.Min(top + CoverPeekAbove, feet + EyeHeight);
			eye.y += Mathf.Lerp(Mathf.Max(0f, peekY - m_EyeY) * peekS, Mathf.Max(0f, popY - m_EyeY), aimS);
		}

		// Rolls (first person mode): the eye drops low and comes back up
		m_Roll = Mathf.MoveTowards(m_Roll, (animState is AnimStateRoll) ? 1f : 0f, 5f * Time.deltaTime);
		eye.y -= Mathf.SmoothStep(0f, 1f, m_Roll) * RollDip;

		// Footsteps: a single step cycle advanced by speed. One full cycle (2 PI) is two steps; the camera
		// sways once to each side per cycle and dips smoothly on each footfall (twice per cycle).
		float move = MoveFactor(owner);
		bool moving = move > 0.05f && owner.BlackBoard.Desires.MoveDirection != Vector3.zero;
		float bobTarget = moving ? Mathf.Lerp(MinBobScale, 1f, move) : 0f;
		m_StepAmount = Mathf.MoveTowards(m_StepAmount, bobTarget, 4f * Time.deltaTime);
		if (moving)
		{
			float stepRate = Mathf.Lerp(WalkStepRate, RunStepRate, move);
			m_BobPhase += Time.deltaTime * stepRate * Mathf.PI; // PI per step
		}
		else if (m_StepAmount <= 0f)
		{
			m_BobPhase = 0f; // start the next walk from a neutral pose
		}
		m_BobPhase = Mathf.Repeat(m_BobPhase, 2f * Mathf.PI);
		float sway = Mathf.Sin(m_BobPhase);
		float dip = (Mathf.Cos(2f * m_BobPhase) - 1f) * 0.5f; // 0 mid-stride, -1 on footfall, no sharp corners
		// Moving sideways already shifts the view sideways; adding a side sway on top reads as a double step
		Vector3 moveDir = owner.BlackBoard.Desires.MoveDirection;
		moveDir.y = 0f;
		float forwardness = (moveDir.sqrMagnitude > 0.001f) ? Mathf.Abs(Vector3.Dot(moveDir.normalized, flatForward)) : 1f;
		float side = Mathf.Lerp(StrafeSideScale, 1f, forwardness) * m_StepAmount;
		Vector3 right = Quaternion.Euler(0f, aim.y, 0f) * Vector3.right;
		eye.y += dip * StepBobHeight * m_StepAmount;
		eye += right * (sway * StepBobSide * side);
		look = look * Quaternion.Euler(0f, 0f, sway * StepRoll * side);
		m_BobSide = side;

		// Firing shake
		m_FireShake = Mathf.MoveTowards(m_FireShake, 0f, FireShakeRecover * Time.deltaTime);
		if (m_FireShake > 0f)
		{
			float shake = m_FireShake * m_FireShake * ((m_ViewSetup != null) ? m_ViewSetup.FireShake : 1f);
			look = look * Quaternion.Euler(-FireShakePitch * shake, FireShakeYaw * m_FireShakeSide * shake, 0f);
		}

		// Beam rumble
		if (m_BeamFiring)
		{
			float beamT = Time.time - m_BeamStart;
			float amp = BeamShake * (1f + BeamShakeStart * Mathf.Exp(-beamT / Mathf.Max(0.01f, BeamShakeStartTime)));
			float n = Time.time * BeamShakeFrequency;
			look = look * Quaternion.Euler((Mathf.PerlinNoise(n, 0.3f) * 2f - 1f) * amp, (Mathf.PerlinNoise(0.7f, n) * 2f - 1f) * amp, 0f);
		}

		// Damage punch, away from the source
		float hitT = (Time.time - m_DamageStart) / Mathf.Max(0.05f, DamageShakeTime);
		if (hitT >= 0f && hitT < 1f)
		{
			float punch = Mathf.Sin(Mathf.Sqrt(hitT) * Mathf.PI) * m_DamageStrength; // snaps away, eases back
			Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, aim.y, 0f)) * m_DamageFrom; // x right, z ahead
			look = look * Quaternion.Euler(-local.z * DamageShakePitch * punch, -local.x * DamageShakeYaw * punch, local.x * DamageShakeRoll * punch);
			eye -= m_DamageFrom * (DamageShakeShove * punch);
		}

		// Kick jolt: a quick dip and lunge forward, then back
		float jolt = Time.time - m_KickJoltStart;
		if (jolt >= 0f && jolt < KickJoltTime)
		{
			float punch = Mathf.Sin(jolt / KickJoltTime * Mathf.PI);
			look = look * Quaternion.Euler((KickShowsLegs ? KickLegsPitch : KickJoltPitch) * punch, 0f, 0f);
			eye += flatForward * (KickJoltForward * punch);
		}

		cameraRig.position = Vector3.Lerp(cameraRig.position, eye, s);
		cameraRig.rotation = Quaternion.Slerp(cameraRig.rotation, look, s);

		if (m_Blend > 0.5f)
		{
			camera.nearClipPlane = NearClip;
			HideBody(owner, camera);
			m_KickCamera = cameraRig;
			m_KickPitch = Mathf.DeltaAngle(0f, aim.x); // looking down is positive
			ShowKickLegs(owner, KickShowsLegs && IsKickAnim(animState));
		}
		else
		{
			ShowKickLegs(owner, false);
			RestoreHidden();
		}
		UpdateViewModel(owner, camera, aim, m_Blend >= 0.999f);
	}

	// Hybrid: first person only while walking, standing, flinching, switching weapons or kicking.
	// First person mode adds rolls and cover, low and high (getting in, moving along it, firing, getting out).
	private bool Allowed(AgentHuman owner)
	{
		if (!owner.IsAlive)
		{
			return false;
		}
		bool full = GuiOptions.cameraMode == GuiOptions.CameraFirstPerson;
		AnimState state = (owner.AnimComponent != null) ? owner.AnimComponent.CurrentAnimState : null;
		Cover cover = CurrentCover(owner);
		if (cover != null || owner.IsEnteringToCover)
		{
			if (!full || cover == null)
			{
				return false; // hybrid mode: third person in cover
			}
			return state == null || state is AnimStateCoverEnter || state is AnimStateCoverMove || state is AnimStateCoverFire || state is AnimStateCoverLeave || state is AnimStateIdle || state is AnimStateMove || state is AnimStateGoTo || state is AnimStateGoToWithoutNavmesh || state is AnimStateInjury || state is AnimStateWeaponChange;
		}
		if (state == null)
		{
			return true;
		}
		if (state is AnimStateIdle || state is AnimStateMove || state is AnimStateInjury || state is AnimStateWeaponChange || state is AnimStateGoToWithoutNavmesh)
		{
			return true;
		}
		if (full && (state is AnimStateRoll || state is AnimStateCoverLeave))
		{
			return true;
		}
		return IsKickAnim(state);
	}

	// The kick animation is running. The kick's timer can end before the animation does, so once a kick
	// has started in a PlayAnim state it counts until the state changes (that gap pulled the view out
	// to third person and back at the end of every kick).
	private bool IsKickAnim(AnimState state)
	{
		if (!(state is AnimStatePlayAnim))
		{
			m_KickState = null;
			return false;
		}
		if (Player.Instance != null && Player.Instance.IsKicking)
		{
			m_KickState = state;
		}
		return state == m_KickState;
	}

	// The cover the player is in, or heading into
	private Cover CurrentCover(AgentHuman owner)
	{
		if (owner.BlackBoard.Cover != null)
		{
			return owner.BlackBoard.Cover;
		}
		if (owner.IsEnteringToCover && owner.BlackBoard.Desires.CoverNear != null)
		{
			return owner.BlackBoard.Desires.CoverNear.Cover;
		}
		return null;
	}

	// Height (world y) of the top of the cover in front of the player: finds the cover's face straight
	// ahead, then looks down onto it just past the face. Checked a few times a second.
	private float CoverTop(AgentHuman owner, Cover cover)
	{
		Vector3 position = owner.Transform.position;
		if (cover == m_TopCover && Time.time < m_NextTopCheck && (position - m_TopCheckPos).sqrMagnitude < 0.04f)
		{
			return m_CoverTopY;
		}
		m_TopCover = cover;
		m_TopCheckPos = position;
		m_NextTopCheck = Time.time + 0.25f;
		m_CoverTopY = position.y + 1.05f; // typical low cover, if nothing is found
		Vector3 forward = cover.Forward;
		forward.y = 0f;
		forward.Normalize();
		RaycastHit hit;
		if (RaycastWorld(position + Vector3.up * 0.5f, forward, 1.6f, out hit))
		{
			float lowest = position.y + 0.5f;
			float highest = position.y + EyeHeight + 0.3f;
			if (!(hit.collider is MeshCollider))
			{
				// A box (or other simple) collider: its top is known exactly, however thin it is
				float top = hit.collider.bounds.max.y;
				if (top > lowest && top < highest)
				{
					m_CoverTopY = top;
					return m_CoverTopY;
				}
			}
			// A mesh collider (usually the level's combined geometry): look down onto it just past the
			// face. Several distances, nearest first, so a thin wall or panel isn't stepped over (a
			// single look 8 cm past the face missed thin crate panels and fell back to 1.05 m).
			float[] steps = { 0.02f, 0.08f, 0.2f };
			for (int i = 0; i < steps.Length; i++)
			{
				Vector3 above = position + forward * (hit.distance + steps[i]);
				above.y = position.y + 2.2f;
				RaycastHit topHit;
				if (RaycastWorld(above, Vector3.down, 2.2f, out topHit) && topHit.point.y > lowest && topHit.point.y < highest)
				{
					m_CoverTopY = topHit.point.y;
					break;
				}
			}
		}
		return m_CoverTopY;
	}

	// Nearest solid, non-character hit
	private static bool RaycastWorld(Vector3 origin, Vector3 direction, float distance, out RaycastHit best)
	{
		best = default(RaycastHit);
		bool found = false;
		RaycastHit[] hits = Physics.RaycastAll(origin, direction, distance, ~0, QueryTriggerInteraction.Ignore);
		for (int i = 0; i < hits.Length; i++)
		{
			if ((found && hits[i].distance >= best.distance) || hits[i].collider.GetComponentInParent<AgentHuman>() != null)
			{
				continue;
			}
			best = hits[i];
			found = true;
		}
		return found;
	}

	private float MoveFactor(AgentHuman owner)
	{
		float run = Mathf.Max(0.1f, owner.BlackBoard.BaseSetup.MaxRunSpeed);
		return Mathf.Clamp01(owner.BlackBoard.Speed / run);
	}

	// ---- hiding the third-person body -------------------------------------------------------------

	private void HideBody(AgentHuman owner, Camera camera)
	{
		if (m_CullingMaskBefore == -1)
		{
			m_CullingMaskBefore = camera.cullingMask;
		}
		camera.cullingMask = m_CullingMaskBefore & ~(1 << HiddenLayer);
		// Refresh now and then: the gun in the hand changes with weapon switches
		if (Time.time < m_NextHideRefresh)
		{
			return;
		}
		m_NextHideRefresh = Time.time + 0.25f;
		foreach (Renderer r in owner.GetComponentsInChildren<Renderer>(true))
		{
			GameObject go = r.gameObject;
			// Never move anything with a collider to another layer: it would change its physics
			// (Line renderers are effects drawn in the world, like the lightning beam: keep them visible)
			if (r is LineRenderer || go.layer == HiddenLayer || m_HiddenObjects.ContainsKey(go) || go.GetComponent<Collider>() != null)
			{
				continue;
			}
			m_HiddenObjects.Add(go, go.layer);
			go.layer = HiddenLayer;
		}
	}

	// During a first-person kick: the body's skinned meshes go back on their own layer and the upper
	// body bone is shrunk to almost nothing (re-applied every frame after the animation), so just the
	// legs show. Put back when the kick ends.
	private void ShowKickLegs(AgentHuman owner, bool show)
	{
		if (show)
		{
			if (!m_LegsShown)
			{
				m_LegsShown = true;
				m_LegsHiddenBone = owner.Transform.Find(KickHideBone);
				if (m_LegsHiddenBone != null)
				{
					m_LegsHiddenBoneScale = m_LegsHiddenBone.localScale;
				}
				m_BodyBone = owner.Transform.Find(KickBodyBone);
				if (m_BodyBone != null)
				{
					m_BodyBoneScale = m_BodyBone.localScale;
					m_BodyBoneBase = m_BodyBone.localPosition;
					m_BodyBoneWritten = new Vector3(float.NaN, 0f, 0f); // nothing written yet
					m_BodyBoneBaseRot = m_BodyBone.localRotation;
					m_BodyBoneWrittenRot = new Quaternion(0f, 0f, 0f, 0f);
				}
				foreach (KeyValuePair<GameObject, int> pair in m_HiddenObjects)
				{
					if (pair.Key != null && pair.Key.GetComponent<SkinnedMeshRenderer>() != null)
					{
						pair.Key.layer = pair.Value;
					}
				}
			}
			if (m_LegsHiddenBone != null)
			{
				m_LegsHiddenBone.localScale = Vector3.one * 0.001f;
			}
			if (m_BodyBone != null)
			{
				// If the animation set the position this frame, that's the new base; if not (no curve
				// for it), keep the old base so the push doesn't build up frame on frame
				Vector3 current = m_BodyBone.localPosition;
				if (current != m_BodyBoneWritten)
				{
					m_BodyBoneBase = current;
				}
				Quaternion currentRot = m_BodyBone.localRotation;
				if (currentRot != m_BodyBoneWrittenRot)
				{
					m_BodyBoneBaseRot = currentRot;
				}
				m_BodyBone.localRotation = m_BodyBoneBaseRot;
				Vector3 back = -owner.Transform.forward;
				if (m_BodyBone.parent != null)
				{
					back = m_BodyBone.parent.InverseTransformDirection(back);
				}
				back.Normalize();
				m_BodyBone.localPosition = m_BodyBoneBase + back * KickBodyBack;
				m_BodyBone.localScale = m_BodyBoneScale * KickBodyScale;
				// Swing the body around the camera by the look pitch
				if (m_KickCamera != null && KickBodyPitchFollow != 0f)
				{
					float pitch = Mathf.Clamp(m_KickPitch * KickBodyPitchFollow, -KickBodyPitchMax, KickBodyPitchMax);
					Vector3 right = Vector3.Cross(Vector3.up, owner.Transform.forward);
					if (right.sqrMagnitude > 0.0001f)
					{
						Quaternion swing = Quaternion.AngleAxis(pitch, right.normalized);
						Vector3 pivot = m_KickCamera.position;
						m_BodyBone.position = pivot + swing * (m_BodyBone.position - pivot);
						m_BodyBone.rotation = swing * m_BodyBone.rotation;
					}
				}
				m_BodyBoneWritten = m_BodyBone.localPosition;
				m_BodyBoneWrittenRot = m_BodyBone.localRotation;
			}
		}
		else if (m_LegsShown)
		{
			m_LegsShown = false;
			if (m_LegsHiddenBone != null)
			{
				m_LegsHiddenBone.localScale = m_LegsHiddenBoneScale;
			}
			m_LegsHiddenBone = null;
			if (m_BodyBone != null)
			{
				m_BodyBone.localScale = m_BodyBoneScale;
				m_BodyBone.localPosition = m_BodyBoneBase;
				m_BodyBone.localRotation = m_BodyBoneBaseRot;
			}
			m_BodyBone = null;
			foreach (KeyValuePair<GameObject, int> pair in m_HiddenObjects)
			{
				if (pair.Key != null && pair.Key.GetComponent<SkinnedMeshRenderer>() != null)
				{
					pair.Key.layer = HiddenLayer;
				}
			}
		}
	}

	private void RestoreHidden()
	{
		if (m_CullingMaskBefore != -1 && m_Camera != null)
		{
			m_Camera.cullingMask = m_CullingMaskBefore;
		}
		m_CullingMaskBefore = -1;
		if (m_HiddenObjects.Count == 0)
		{
			return;
		}
		foreach (KeyValuePair<GameObject, int> pair in m_HiddenObjects)
		{
			if (pair.Key != null)
			{
				pair.Key.layer = pair.Value;
			}
		}
		m_HiddenObjects.Clear();
		m_NextHideRefresh = 0f;
	}

	private void OnDisable()
	{
		AgentHuman owner = (Player.Instance != null) ? Player.Instance.Owner : null;
		if (owner != null)
		{
			ShowKickLegs(owner, false);
		}
		RestoreHidden();
		ShowViewModel(false);
	}

	// ---- the weapon on screen ------------------------------------------------------------------------

	// In first person, shots start from the on-screen gun's muzzle instead of the hidden body's gun,
	// so they come from where they're seen (and clear low cover when popped up). The on-screen gun
	// isn't part of the world, so if its muzzle is inside a wall or the cover, the shot starts from
	// just short of it along the line from the eye.
	public bool TryGetShotOrigin(WeaponBase weapon, out Vector3 origin)
	{
		origin = Vector3.zero;
		if (m_Blend < 0.999f || weapon == null || weapon != m_ViewWeapon || m_ViewShot == null || m_Camera == null || !m_ViewRoot.gameObject.activeInHierarchy)
		{
			return false;
		}
		Vector3 eye = m_Camera.transform.position;
		if (m_InCover)
		{
			// In cover the on-screen gun can be behind the wall (especially leaning out to the left), so
			// shots start from the centre of the screen instead, a little ahead of the eye
			Vector3 ahead = m_Camera.transform.forward;
			origin = eye + ahead * CoverShotForward;
			RaycastHit blocked;
			if (RaycastWorld(eye, ahead, CoverShotForward, out blocked))
			{
				origin = eye + ahead * Mathf.Max(0f, blocked.distance - 0.05f);
			}
			return true;
		}
		Vector3 toMuzzle = m_ViewShot.position - eye;
		float distance = toMuzzle.magnitude;
		origin = m_ViewShot.position;
		if (distance > 0.001f)
		{
			RaycastHit hit;
			if (RaycastWorld(eye, toMuzzle / distance, distance, out hit))
			{
				origin = eye + toMuzzle / distance * Mathf.Max(0f, hit.distance - 0.05f);
			}
		}
		return true;
	}

	private void ShowViewModel(bool show)
	{
		if (m_ViewRoot != null && m_ViewRoot.gameObject.activeSelf != show)
		{
			m_ViewRoot.gameObject.SetActive(show);
		}
	}

	private WeaponSetup SetupFor(E_WeaponType type)
	{
		foreach (WeaponSetup setup in Weapons)
		{
			if (setup.Weapon == type)
			{
				return setup;
			}
		}
		return new WeaponSetup(type, ReloadStyle.TiltJolt);
	}

	private void UpdateViewModel(AgentHuman owner, Camera camera, Vector3 aim, bool visible)
	{
		WeaponBase weapon = (owner.WeaponComponent != null) ? owner.WeaponComponent.GetCurrentWeapon() : null;
		if (weapon != m_ViewWeapon)
		{
			BuildViewModel(weapon, camera, owner.gameObject.layer);
		}
		if (m_ViewRoot == null || weapon == null)
		{
			return;
		}
		ShowViewModel(visible);
		if (!visible)
		{
			m_BeamFiring = false;
			m_LastYaw = aim.y;
			m_LastPitch = aim.x;
			return;
		}
		float dt = Time.deltaTime;

		// Sway: lags behind turning
		float yawDelta = Mathf.DeltaAngle(m_LastYaw, aim.y);
		float pitchDelta = Mathf.DeltaAngle(m_LastPitch, aim.x);
		m_LastYaw = aim.y;
		m_LastPitch = aim.x;
		Vector2 swayTarget = new Vector2(Mathf.Clamp(pitchDelta * SwayAmount, -SwayMax, SwayMax), Mathf.Clamp(-yawDelta * SwayAmount, -SwayMax, SwayMax));
		m_Sway = Vector2.Lerp(m_Sway, swayTarget, Mathf.Clamp01(SwaySmoothing * dt));

		// Walk bob, in step with the camera's footsteps
		Vector3 bob = new Vector3(Mathf.Sin(m_BobPhase) * BobAmount * m_BobSide, (Mathf.Cos(2f * m_BobPhase) - 1f) * 0.5f * BobAmount * m_StepAmount, 0f);

		// Firing kick: a round left the clip, or the muzzle flash came on
		int ammo = weapon.ClipAmmo;
		bool flash = weapon.Muzzle != null && weapon.Muzzle.activeSelf;
		WeaponPlasma plasma = weapon as WeaponPlasma;
		bool beam = plasma != null && plasma.IsBeamFiring;
		if (beam && !m_BeamFiring)
		{
			m_BeamStart = Time.time;
		}
		m_BeamFiring = beam;
		if (beam)
		{
			m_Kick = Mathf.Max(m_Kick, 0.3f); // held back a little while the beam runs, no per-tick kicks
		}
		else if (ammo < m_LastAmmo || (flash && m_ViewMuzzle != null && !m_ViewMuzzle.activeSelf))
		{
			m_Kick = 1f;
			m_FireShake = 1f;
			m_FireShakeSide = (Random.value < 0.5f) ? -1f : 1f;
		}
		m_LastAmmo = ammo;
		m_Kick = Mathf.MoveTowards(m_Kick, 0f, KickRecover * dt);
		float kick = Mathf.SmoothStep(0f, 1f, m_Kick);

		// Weapon switch: down while the switch plays, back up after (the model swaps while lowered)
		AnimState state = (owner.AnimComponent != null) ? owner.AnimComponent.CurrentAnimState : null;
		m_Switch = Mathf.MoveTowards(m_Switch, (state is AnimStateWeaponChange || (Player.Instance != null && Player.Instance.IsSwitchingWeapon)) ? 1f : 0f, 5f * dt);
		float switchDown = Mathf.SmoothStep(0f, 1f, m_Switch);

		// The player's kick: tucks the gun down a little
		m_KickAction = Mathf.MoveTowards(m_KickAction, (Player.Instance != null && Player.Instance.IsKicking) ? 1f : 0f, 6f * dt);

		Vector3 reloadPos;
		Vector3 reloadEuler;
		ReloadMotion(weapon, out reloadPos, out reloadEuler);

		// Held low while hiding in cover (less so when peeking, up when firing), and during rolls
		float lowerTarget = 0f;
		if (m_InCover)
		{
			lowerTarget = (1f - m_CoverAim) * (1f - 0.6f * m_Peek);
		}
		lowerTarget = Mathf.Max(lowerTarget, m_Roll * 2f);
		m_GunLower = Mathf.MoveTowards(m_GunLower, lowerTarget, 4f * dt);
		float lower = Mathf.SmoothStep(0f, 1f, Mathf.Min(m_GunLower, 1f)) + Mathf.Max(0f, m_GunLower - 1f);
		// Fire mode change: twitch clockwise (a fast roll out, settling back)
		if (weapon.FireModeIndex != m_LastFireMode)
		{
			m_LastFireMode = weapon.FireModeIndex;
			m_FireModeTwitchStart = Time.time;
		}
		float twitchT = (Time.time - m_FireModeTwitchStart) / Mathf.Max(0.05f, FireModeTwitchTime);
		float twitch = (twitchT >= 0f && twitchT < 1f) ? Mathf.Sin(Mathf.Sqrt(twitchT) * Mathf.PI) : 0f; // quick out, slower back
		// Animated versions (clips in Resources) replace the procedural reload and twitch
		LoadViewClips(weapon.WeaponType);
		if (m_ViewAnim != null)
		{
			float modeTime = Time.time - m_FireModeTwitchStart;
			Vector3 animPos;
			Quaternion animRot;
			if (m_ReloadClip != null && weapon.IsReloading && weapon.ReloadDuration > 0f)
			{
				float p = Mathf.Clamp01(1f - (weapon.ReloadEndTime - Time.timeSinceLevelLoad) / weapon.ReloadDuration);
				float weight = (ReloadAnimBlendIn > 0f) ? Mathf.SmoothStep(0f, 1f, p / ReloadAnimBlendIn) : 1f;
				SampleViewClip(m_ReloadClip, p * m_ReloadClip.length, weight, out animPos, out animRot);
				m_ViewAnim.localPosition = animPos;
				m_ViewAnim.localRotation = animRot;
			}
			else if (m_FireModeClip != null && modeTime >= 0f && modeTime < m_FireModeClip.length)
			{
				SampleViewClip(m_FireModeClip, modeTime, 1f, out animPos, out animRot);
				m_ViewAnim.localPosition = animPos;
				m_ViewAnim.localRotation = animRot;
			}
			else
			{
				m_ViewAnim.localPosition = Vector3.zero;
				m_ViewAnim.localRotation = Quaternion.identity;
			}
			if (m_ReloadClip != null)
			{
				reloadPos = Vector3.zero;
				reloadEuler = Vector3.zero;
			}
			if (m_FireModeClip != null)
			{
				twitch = 0f;
			}
		}

		// Comlink dialogue: gun held upright
		m_Comlink = Mathf.MoveTowards(m_Comlink, owner.BlackBoard.ComlinkOn ? 1f : 0f, dt / Mathf.Max(0.05f, ComlinkBlendTime));
		float comlink = Mathf.SmoothStep(0f, 1f, m_Comlink);
		Vector3 position = m_ViewSetup.Offset + bob + reloadPos + ComlinkGunOffset * comlink;
		position.y += FireModeTwitchLift * twitch;
		position.z -= KickBack * kick;
		position.y -= 0.08f * Mathf.SmoothStep(0f, 1f, m_KickAction);
		position += SwitchGunOffset * switchDown;
		position += CoverGunOffset * lower;
		Quaternion rotation = Quaternion.Euler(m_ViewSetup.Euler) * Quaternion.Euler(m_Sway.x, m_Sway.y, 0f) * Quaternion.Euler(-KickPitch * kick, 0f, 0f) * Quaternion.Euler(CoverGunEuler * lower) * Quaternion.Euler(SwitchGunEuler * switchDown) * Quaternion.Euler(reloadEuler) * Quaternion.Euler(ComlinkGunEuler * comlink) * Quaternion.Euler(0f, 0f, -FireModeTwitchRoll * twitch);
		m_ViewRoot.localPosition = position;
		m_ViewRoot.localRotation = rotation;
		m_ViewPivot.localScale = Vector3.one * m_ViewSetup.Scale;

		// Muzzle flash follows the third-person gun's
		if (m_ViewMuzzle != null)
		{
			if (m_ViewMuzzle.activeSelf != flash)
			{
				m_ViewMuzzle.SetActive(flash);
			}
			if (flash)
			{
				Transform muzzle = weapon.Muzzle.transform;
				Transform root = weapon.transform;
				m_ViewMuzzle.transform.localRotation = Quaternion.Inverse(root.rotation) * muzzle.rotation;
				m_ViewMuzzle.transform.localScale = Divide(muzzle.lossyScale, root.lossyScale);
			}
		}
	}

	// Reload movement for the weapon's style, from how far through its reload it is
	private void ReloadMotion(WeaponBase weapon, out Vector3 position, out Vector3 euler)
	{
		position = Vector3.zero;
		euler = Vector3.zero;
		if (!weapon.IsReloading || weapon.ReloadDuration <= 0f)
		{
			return;
		}
		float p = Mathf.Clamp01(1f - (weapon.ReloadEndTime - Time.timeSinceLevelLoad) / weapon.ReloadDuration);
		float e = Mathf.SmoothStep(0f, 1f, p / 0.2f) * Mathf.SmoothStep(0f, 1f, (1f - p) / 0.2f); // in, hold, out
		switch (m_ViewSetup.Reload)
		{
		case ReloadStyle.ShellKicks:
		{
			float kicks = Bump(p, 0.32f, 0.06f) + Bump(p, 0.46f, 0.06f) + Bump(p, 0.6f, 0.06f);
			euler = new Vector3(-4f * kicks, 0f, 20f * e);
			position = new Vector3(0.01f * e, -0.05f * e, -0.02f * kicks);
			break;
		}
		case ReloadStyle.MuzzleUp:
		{
			float jolt = Bump(p, 0.6f, 0.07f);
			euler = new Vector3(-30f * e + 8f * jolt, 0f, 6f * e);
			position = new Vector3(0f, -0.03f * e, -0.03f * jolt);
			break;
		}
		case ReloadStyle.DipTwist:
		{
			euler = new Vector3(10f * e, 25f * e, 12f * e);
			position = new Vector3(0.02f * e, -0.22f * e, 0f);
			break;
		}
		default:
		{
			float jolt = Bump(p, 0.55f, 0.06f);
			euler = new Vector3(-6f * jolt, 0f, 35f * e);
			position = new Vector3(0.02f * e, -0.06f * e, -0.02f * e + 0.015f * jolt);
			break;
		}
		}
	}

	private static float Bump(float p, float centre, float width)
	{
		return Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(p - centre) / width);
	}

	private static Vector3 Divide(Vector3 a, Vector3 b)
	{
		return new Vector3(a.x / Mathf.Max(0.0001f, b.x), a.y / Mathf.Max(0.0001f, b.y), a.z / Mathf.Max(0.0001f, b.z));
	}

	// A plain copy of the current weapon's meshes under the camera, the barrel pointing forward
	private void BuildViewModel(WeaponBase weapon, Camera camera, int ownerLayer)
	{
		if (m_ViewRoot != null)
		{
			Destroy(m_ViewRoot.gameObject);
		}
		m_ViewRoot = null;
		m_ViewAnim = null;
		m_ViewPivot = null;
		m_ViewMuzzle = null;
		m_ViewShot = null;
		m_ViewWeapon = weapon;
		if (weapon == null || camera == null)
		{
			return;
		}
		m_ViewSetup = SetupFor(weapon.WeaponType);
		m_LastAmmo = weapon.ClipAmmo;
		m_LastFireMode = weapon.FireModeIndex;

		GameObject rootObject = new GameObject("FirstPersonWeapon");
		m_ViewRoot = rootObject.transform;
		m_ViewRoot.parent = camera.transform;
		m_ViewRoot.localPosition = m_ViewSetup.Offset;
		m_ViewRoot.localRotation = Quaternion.identity;
		GameObject animObject = new GameObject(AnimBoneName);
		m_ViewAnim = animObject.transform;
		m_ViewAnim.parent = m_ViewRoot;
		m_ViewAnim.localPosition = Vector3.zero;
		m_ViewAnim.localRotation = Quaternion.identity;
		GameObject pivotObject = new GameObject("Pivot");
		m_ViewPivot = pivotObject.transform;
		m_ViewPivot.parent = m_ViewAnim;
		m_ViewPivot.localPosition = Vector3.zero;

		Transform weaponRoot = weapon.transform;
		// On the player's own layer, so it's lit exactly like the player and the third-person gun.
		// (It was on the camera's layer, Default. Level 06's sun only lights the player/enemy layers,
		// not Default, so the on-screen gun got no sun at all and the weapon shader broke: flat or
		// blown-out, with no visible texture or bumps.)
		int layer = (ownerLayer != HiddenLayer) ? ownerLayer : camera.gameObject.layer;
		Transform muzzle = (weapon.Muzzle != null) ? weapon.Muzzle.transform : null;
		foreach (MeshFilter filter in weapon.GetComponentsInChildren<MeshFilter>(true))
		{
			MeshRenderer source = filter.GetComponent<MeshRenderer>();
			if (filter.sharedMesh == null || source == null)
			{
				continue;
			}
			bool isMuzzle = muzzle != null && (filter.transform == muzzle || filter.transform.IsChildOf(muzzle));
			GameObject copy = new GameObject(isMuzzle ? "Muzzle" : filter.name);
			copy.layer = layer;
			copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
			MeshRenderer renderer = copy.AddComponent<MeshRenderer>();
			renderer.sharedMaterials = source.sharedMaterials;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			Transform t = copy.transform;
			t.parent = m_ViewPivot;
			t.localPosition = weaponRoot.InverseTransformPoint(filter.transform.position);
			t.localRotation = Quaternion.Inverse(weaponRoot.rotation) * filter.transform.rotation;
			t.localScale = Divide(filter.transform.lossyScale, weaponRoot.lossyScale);
			if (isMuzzle)
			{
				m_ViewMuzzle = copy;
				copy.SetActive(false);
			}
		}

		// Line the barrel (grip -> muzzle) up with the view, keeping the gun's top up
		Vector3 barrel = (muzzle != null) ? weaponRoot.InverseTransformPoint(muzzle.position) : Vector3.forward;
		if (barrel.sqrMagnitude < 0.0001f)
		{
			barrel = Vector3.forward;
		}
		m_ViewPivot.localRotation = Quaternion.Inverse(Quaternion.LookRotation(barrel.normalized, Vector3.up));
		if (m_ViewSetup.OverridePivot)
		{
			m_ViewPivot.localPosition = m_ViewSetup.PivotPosition;
			m_ViewPivot.localRotation = Quaternion.Euler(m_ViewSetup.PivotEuler);
		}
		m_ViewPivot.localScale = Vector3.one * m_ViewSetup.Scale;
		Transform shot = weapon.ShotTransform;
		if (shot != null)
		{
			m_ViewShot = new GameObject("Shoot").transform;
			m_ViewShot.parent = m_ViewPivot;
			m_ViewShot.localPosition = weaponRoot.InverseTransformPoint(shot.position);
			m_ViewShot.localRotation = Quaternion.identity;
		}
		rootObject.SetActive(false);
	}
}
