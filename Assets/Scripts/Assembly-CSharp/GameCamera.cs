using System;
using System.Collections;
using UnityEngine;

public class GameCamera : MonoBehaviour
{
	public enum ShakingEffect
	{
		None = -1,
		Small = 0,
		Medium = 1,
		Big = 2
	}

	public enum ShakingLoopEffect
	{
		Stop = -1,
		Play_1 = 0
	}

	public static GameCamera Instance;

	public CameraBehaviour CameraBehaviour;

	public Transform CameraOrigin;

	private Animation Animation;

	private Animation ParentAnimation;

	private Transform CameraTransform;

	private Camera Camera;

	private float DisabledTime;

	private float DefaultFOV;

	private float ChangeFOVSpeed;

	private float DesiredFov;

	// FOV asked for by the game (cover aiming, cutscenes). The weapon zoom below is layered on top.
	private float m_GameFov;

	// FOV held by a weapon fire mode (SMG sniper); 0 = none. While set, the camera never goes wider
	// than this, so cover aiming and leaving cover don't drop the zoom.
	private float m_WeaponZoomFov;

	// First-person view's wider field of view (0 = off); replaces the default, not cover zooms
	private float m_FirstPersonFov;

	// Optional first-person view, applied after the normal camera each LateUpdate
	public FirstPersonView FirstPerson { get; private set; }

	private Collider IgnoredCollider;

	private float m_LoopShakingIntensity;

	public Vector3 CameraForward
	{
		get
		{
			return CameraTransform.forward;
		}
	}

	private void Awake()
	{
		Instance = this;
		Camera = Camera.main;
		Animation = Camera.GetComponent<Animation>();
		ParentAnimation = base.GetComponent<Animation>();
		CameraTransform = base.transform;
		if (Screen.width == 1024 && Screen.height == 768)
		{
			Camera.fieldOfView = 70f;
		}
		else
		{
			Camera.fieldOfView = 55f;
		}
		DesiredFov = (DefaultFOV = Camera.fieldOfView);
		m_GameFov = DefaultFOV;
	}

	private void Start()
	{
		DisabledTime = 0f;
		IgnoredCollider = Player.Instance.Owner.CharacterController;

		SetupPlayerCamera();
		FirstPerson = base.gameObject.AddComponent<FirstPersonView>();
		SetupBloom();

	}

	// Bloom (added): put on the rendering camera from code in every level, set by the Bloom option
	private FasterMobileBloom m_Bloom;

	private int m_BloomLevel = -1;

	private void SetupBloom()
	{
		// Bloom placed on this object by hand (an image effect needs to sit on the camera that renders,
		// and its RequireComponent added a second camera here, drawing the scene twice): switch it off
		if (Camera != null && base.gameObject != Camera.gameObject)
		{
			FasterMobileBloom stray = GetComponent<FasterMobileBloom>();
			if (stray != null)
			{
				stray.enabled = false;
			}
			// A Camera on this object (not the real one, its child) draws the whole scene a second
			// time; the stray bloom's RequireComponent left one in level 10, which stays even with
			// the bloom script removed
			Camera extra = GetComponent<Camera>();
			if (extra != null && extra != Camera)
			{
				extra.enabled = false;
				Debug.LogWarning("GameCamera: switched off a second Camera on " + base.name + " (it would draw the scene twice); remove it from the scene");
			}
			MobileBloomSettingsHandler handler = GetComponent<MobileBloomSettingsHandler>();
			if (handler != null)
			{
				handler.enabled = false;
			}
		}
		m_Bloom = FasterMobileBloom.AttachTo(Camera);
		m_BloomLevel = -1;
		UpdateBloom();
	}

	private void UpdateBloom()
	{
		if (m_Bloom != null && GuiOptions.bloomLevel != m_BloomLevel)
		{
			m_BloomLevel = GuiOptions.bloomLevel;
			m_Bloom.ApplyLevel(m_BloomLevel);
		}
	}

	void SetupPlayerCamera()
    {
		if (!CameraBehaviour)   //Try to get this based off of what we know
		{
			if (Player.Instance)
			{
				if (Player.Instance.gameObject.GetComponent<CameraBehaviour>() != null)
				{
					CameraBehaviour = Player.Instance.gameObject.GetComponent<CameraBehaviour>();
					//desiredCameraTransform = CameraBehaviour.GetDesiredCameraTransform();
					//We can get our head location from our player setup too
					CameraOrigin = Player.Instance.gameObject.GetComponent<AgentHuman>().TransformEye;
				}
			}
		}
	}

	private void LateUpdate()
	{
		if (DisabledTime >= Time.timeSinceLevelLoad || Time.deltaTime == 0f)
		{
			return;
		}
		Transform desiredCameraTransform = CameraBehaviour.GetDesiredCameraTransform();
		if (!desiredCameraTransform)
		{
			return;
		}
		Vector3 vector = desiredCameraTransform.position - CameraOrigin.position;
		RaycastHit[] array = Physics.SphereCastAll(CameraOrigin.position, 0.2f, vector.normalized, vector.magnitude);
		if (array.Length > 1)
		{
			Array.Sort(array, CollisionUtils.CompareHits);
		}
		CameraTransform.position = desiredCameraTransform.position;
		Camera.nearClipPlane = 0.3f;
		RaycastHit[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			RaycastHit raycastHit = array2[i];
			if (raycastHit.collider.gameObject.layer != InteractionObject.UseLayer && !raycastHit.collider.isTrigger && !(raycastHit.collider == IgnoredCollider))
			{
				// A collider already touching the cast's start (the head) is reported with distance 0
				// and point (0,0,0): using it put the camera at the world origin, outside the level
				// (seen during the kick, when the head comes close to a kicked enemy or a wall).
				// Skip those.
				if (raycastHit.distance <= 0f && raycastHit.point == Vector3.zero)
				{
					LogCameraOverlap(raycastHit.collider);
					continue;
				}
				CameraTransform.position = raycastHit.point + raycastHit.normal * 0.3f;
				Camera.nearClipPlane = 0.05f;
				// The hits are sorted nearest first: stop at the first one. Going on let a farther
				// hit win and put the camera behind the nearer wall.
				break;
			}
		}
		CameraTransform.rotation = desiredCameraTransform.rotation;
		if (FirstPerson != null)
		{
			FirstPerson.Apply(CameraTransform, Camera);
		}
	}

	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	private void LogCameraOverlap(Collider collider)
	{
		Debug.Log("[Camera] cast start overlaps " + collider.name + " (layer " + LayerMask.LayerToName(collider.gameObject.layer) + "), skipped");
	}

	private void Update()
	{
		UpdateBloom(); // follows the option, also when changed from the pause menu
		if (Camera.fieldOfView < DesiredFov)
		{
			Camera.fieldOfView = Mathf.Min(DesiredFov, Camera.fieldOfView + ChangeFOVSpeed * Time.deltaTime);
		}
		else if (Camera.fieldOfView > DesiredFov)
		{
			Camera.fieldOfView = Mathf.Max(DesiredFov, Camera.fieldOfView - ChangeFOVSpeed * Time.deltaTime);
		}
	}

	public void StoreShakingState()
	{
	}

	public void ReStoreShakingState()
	{
		RunBlendBackGroundAnim();
		if (m_LoopShakingIntensity > 0.01f)
		{
			ShakingLoopAction(ShakingLoopEffect.Play_1, m_LoopShakingIntensity);
		}
	}

	public void PlayShakingAnim(ShakingEffect inShakingEffect, float inIntensity)
	{
		if (inShakingEffect >= ShakingEffect.Small && inShakingEffect <= ShakingEffect.Big)
		{
			string[] array = new string[3] { "cameraShakeOnceSmall", "cameraShakeOnce", "cameraShakeOnceBig" };
			string text = array[(int)inShakingEffect];
			float targetWeight = Mathf.Max(0f, inIntensity);
			if (!(Animation[text] == null) && !(inIntensity <= 0f))
			{
				Animation[text].blendMode = AnimationBlendMode.Blend;
				Animation[text].layer = 2;
				Animation.Blend(text, targetWeight);
			}
		}
	}

	public void ShakingLoopAction(ShakingLoopEffect inShakingEffect, float inIntensity)
	{
		switch (inShakingEffect)
		{
		case ShakingLoopEffect.Stop:
			m_LoopShakingIntensity = 0f;
			{
				foreach (AnimationState item in Animation)
				{
					if (item.layer == 1)
					{
						item.enabled = false;
					}
				}
				break;
			}
		case ShakingLoopEffect.Play_1:
		{
			string text = "cameraShakeLoop";
			if (!(Animation[text] == null) && !(inIntensity <= 0f))
			{
				Animation[text].blendMode = AnimationBlendMode.Blend;
				Animation[text].wrapMode = WrapMode.Loop;
				Animation[text].layer = 1;
				float num = Mathf.Max(0f, inIntensity);
				Animation.Blend(text, num);
				m_LoopShakingIntensity = num;
			}
			break;
		}
		default:
			Debug.LogError("Unknown Shaking Loop Effect");
			break;
		}
	}

	public void Reset()
	{
		m_GameFov = DefaultFOV;
		UpdateDesiredFov();
		Camera.fieldOfView = DesiredFov;
		foreach (AnimationState item in Animation)
		{
			item.enabled = false;
		}
		RunBlendBackGroundAnim();
	}

	public void Activate(Vector3 pos, Vector3 lookAt)
	{
		DisabledTime = 0f;
		CameraTransform.position = pos;
		CameraTransform.LookAt(lookAt);
	}

	// Look sensitivity multiplier while zoomed (e.g. SMG sniper mode): 1 at the normal view, smaller
	// as the field of view narrows, so aiming doesn't become twitchy
	public float ZoomSensitivityScale
	{
		get
		{
			if (Camera == null || DefaultFOV <= 0f)
			{
				return 1f;
			}
			return Mathf.Clamp(Camera.fieldOfView / DefaultFOV, 0.2f, 1f);
		}
	}

	public void SetFov(float fov, float speed)
	{
		m_GameFov = fov;
		ChangeFOVSpeed = speed;
		UpdateDesiredFov();
	}

	// Weapon fire-mode zoom (0 clears it). Kept separate from SetFov so the game's own FOV changes
	// can't cancel it.
	public void SetWeaponZoom(float fov, float speed)
	{
		m_WeaponZoomFov = fov;
		ChangeFOVSpeed = speed;
		UpdateDesiredFov();
	}

	// The normal (third-person) field of view
	public float DefaultFov
	{
		get
		{
			return DefaultFOV;
		}
	}

	// Set every frame while the first-person view blends in or out, so the camera follows it closely
	public void SetFirstPersonFov(float fov)
	{
		m_FirstPersonFov = fov;
		ChangeFOVSpeed = Mathf.Max(ChangeFOVSpeed, 150f);
		UpdateDesiredFov();
	}

	private void UpdateDesiredFov()
	{
		float baseFov = m_GameFov;
		if (m_FirstPersonFov > 0f)
		{
			// First person: the game's own zoom (cover aiming) is milder - about a third of the way to it
			baseFov = Mathf.Approximately(m_GameFov, DefaultFOV) ? m_FirstPersonFov : ((m_GameFov < DefaultFOV) ? Mathf.Lerp(m_FirstPersonFov, m_GameFov, 0.35f) : m_GameFov);
		}
		DesiredFov = (m_WeaponZoomFov > 0f) ? Mathf.Min(baseFov, m_WeaponZoomFov) : baseFov;
	}

	public void SetDefaultFov(float speed)
	{
		SetFov(DefaultFOV, speed);
	}

	private IEnumerator FadeInOutAndCameraPlay(string animName)
	{
		MFGuiManager.Instance.FadeOut(0.1f, 1f);
		yield return new WaitForSeconds(0.2f);
		ParentAnimation[animName].blendMode = AnimationBlendMode.Blend;
		ParentAnimation.CrossFade(animName, 0.5f);
		DisabledTime = Time.timeSinceLevelLoad + ParentAnimation[animName].length;
		StartCoroutine(FadeInOutAndCameraPlayEnd(ParentAnimation[animName].length - 0.5f));
		yield return new WaitForSeconds(0.1f);
		MFGuiManager.Instance.FadeIn();
	}

	private IEnumerator FadeInOutAndCameraPlayEnd(float delay)
	{
		yield return new WaitForSeconds(delay);
		MFGuiManager.Instance.FadeOut(0.3f, 1f);
		yield return new WaitForSeconds(0.5f);
		MFGuiManager.Instance.FadeIn();
	}

	private void RunBlendBackGroundAnim()
	{
		string text = "cameraShakeLoopNull";
		Animation[text].blendMode = AnimationBlendMode.Blend;
		Animation[text].layer = 0;
		Animation[text].wrapMode = WrapMode.Loop;
		Animation.Play(text);
	}
}
