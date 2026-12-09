using UnityEngine;

public class GuiOptions
{
	public enum E_ControlScheme
	{
		Scheme1 = 0,
		Scheme2 = 1
	}

	public enum E_XperiPad
	{
		Joypad = 0,
		Slide = 1
	}

	public enum E_Language
	{
		English = 0,
		German = 1,
		French = 2,
		Italian = 3,
		Japanese = 4,
		Chinese = 5,
		Korean = 6
	}

	public class ControlPos
	{
		public Vector2 OrigPos;

		public Vector2 Offset;

		public Vector2 Positon
		{
			get
			{
				return OrigPos + Offset;
			}
		}
	}

	public static float sensitivity = 1f;

	public static float musicVolume = 1f;

	public static bool subtitles = true;

	public static bool invertYAxis = false;

	public static bool leftHandAiming = false;

	// Gamepad (Vita) left-handed controls: swaps the sticks so the right stick moves and the left stick
	// looks. Kept separate from leftHandAiming, which mirrors the touch HUD.
	public static bool leftHandSticks = false;

	// Vita rear touchpad: tap the left half for the previous weapon, the right half for the next
	// ("REAR TOUCH WEAPONS" on the controls page, off by default)
	public static bool rearTouchWeapons = false;

	// Index into PlayerSkins.Skins (0 = the player's own model)
	public static int playerSkin = 0;

	// Frame rate cap, chosen on the Sounds page of the options (FrameRate_Enum):
	// 0 = 30 fps (the original game's setting), 1 = 60 fps, 2 = uncapped
	public const int FrameRate30 = 0;

	public const int FrameRate60 = 1;

	public const int FrameRateUncapped = 2;

	public static int frameRateCap = FrameRate30;

	// Camera mode (FirstPersonView), on the Sounds page of the options:
	//   third person - the original camera
	//   hybrid       - first person on foot, third person in cover
	//   first person - first person on foot and in low cover (peeking over it); high cover stays third person
	public const int CameraThirdPerson = 0;

	public const int CameraHybrid = 1;

	public const int CameraFirstPerson = 2;

	public static int cameraMode = CameraThirdPerson;

	// Bloom: 0 Off, 1 Low, 2 Medium, 3 High, 4 Ultra (see FasterMobileBloom.ApplyLevel)
	public static int bloomLevel = 0;

	public static bool firstPerson
	{
		get
		{
			return cameraMode != CameraThirdPerson;
		}
	}

	// Applies frameRateCap with Unity's vsync: every second refresh (30 fps on the Vita's 60 Hz
	// screen), every refresh (60 fps), or no vsync and no target (as fast as it can render; may
	// show tearing). targetFrameRate is set to match for platforms that don't honour vsync.
	public static void ApplyFrameRate()
	{
		switch (frameRateCap)
		{
		case FrameRate60:
			QualitySettings.vSyncCount = 1;
			Application.targetFrameRate = 60;
			break;
		case FrameRateUncapped:
			QualitySettings.vSyncCount = 0;
			Application.targetFrameRate = -1;
			break;
		default:
			QualitySettings.vSyncCount = 2;
			Application.targetFrameRate = 30;
			break;
		}
	}

	public static E_ControlScheme m_ControlScheme = E_ControlScheme.Scheme1;

	public static float ListenerVolume = 1f;

	public static E_XperiPad m_XperiaPad = E_XperiPad.Slide;

	public static E_Language m_Language = E_Language.English;

	private static float DefaultMusicVolume = 1f;

	private static bool DefaultSubtitles = true;

	private static bool DefaultInvertYAxis = false;

	private static bool DefaultLeftHandAiming = false;

	private static bool DefaultLeftHandSticks = false;

	private static E_ControlScheme DefaultScheme = E_ControlScheme.Scheme1;

	private static E_XperiPad DefaultXperiPad = E_XperiPad.Slide;

	private static E_Language DefaultLanguage = E_Language.English;

	public static bool leftHandControlsNeedUpdate = false;

	public static ControlPos FireUseButton = new ControlPos();

	public static ControlPos PauseButton = new ControlPos();

	public static ControlPos WeaponButton = new ControlPos();

	public static ControlPos MoveStick = new ControlPos();

	public static ControlPos ReloadButton = new ControlPos();

	public static ControlPos RollButton = new ControlPos();

	private static float DefaultSensitivity
	{
		get
		{
			if (Game.IsHDResolution())
			{
				return 2.5f;
			}
			return 1.5f;
		}
	}

	public static void SetNewLeftHandAiming(bool newVal)
	{
		if (leftHandAiming != newVal)
		{
			leftHandAiming = newVal;
			if ((bool)GuiHUD.Instance && GuiHUD.Instance.Initialised)
			{
				SwitchLeftHandAimingControls();
			}
			else
			{
				leftHandControlsNeedUpdate = true;
			}
		}
	}

	public static void ResetToDefaults()
	{
		sensitivity = DefaultSensitivity;
		musicVolume = DefaultMusicVolume;
		subtitles = DefaultSubtitles;
		invertYAxis = DefaultInvertYAxis;
		leftHandSticks = DefaultLeftHandSticks;
		rearTouchWeapons = false;
		playerSkin = 0;
		frameRateCap = FrameRate30;
		ApplyFrameRate();
		cameraMode = CameraThirdPerson;
		bloomLevel = 0;
		m_ControlScheme = DefaultScheme;
		m_XperiaPad = DefaultXperiPad;
		SetLanguage(DefaultLanguage);
		SetNewLeftHandAiming(DefaultLeftHandAiming);
	}

	public static void SetLanguage(E_Language l)
	{
		m_Language = l;
		Debug.Log("Language set: " + m_Language);
	}

	public static void SwitchLeftHandAimingControls()
	{
		if ((leftHandAiming && MoveStick.Positon.x < (float)(Screen.width / 2)) || (!leftHandAiming && MoveStick.Positon.x > (float)(Screen.width / 2)))
		{
			float num = (float)Screen.width - MoveStick.Positon.x;
			float x = num - MoveStick.OrigPos.x;
			MoveStick.Offset.x = x;
		}
		if ((leftHandAiming && FireUseButton.Positon.x > (float)(Screen.width / 2)) || (!leftHandAiming && FireUseButton.Positon.x < (float)(Screen.width / 2)))
		{
			float num2 = (float)Screen.width - FireUseButton.Positon.x;
			float x2 = num2 - FireUseButton.OrigPos.x;
			FireUseButton.Offset.x = x2;
		}
		GuiHUD.Instance.UpdateControlsPosition();
		Player.Instance.Controls.TouchControls.OnControlSchemeChange();
		leftHandControlsNeedUpdate = false;
	}

	public static void Save()
	{
		PlayerPrefs.SetFloat("OptionsSensitivity", sensitivity);
		PlayerPrefs.SetFloat("OptionsMusicVolume", musicVolume);
		PlayerPrefs.SetInt("OptionsSubtitles", subtitles ? 1 : 0);
		PlayerPrefs.SetInt("OptionsInvertYAxis", invertYAxis ? 1 : 0);
		PlayerPrefs.SetInt("OptionsLeftHandAiming", leftHandAiming ? 1 : 0);
		PlayerPrefs.SetInt("OptionsLeftHandSticks", leftHandSticks ? 1 : 0);
		PlayerPrefs.SetInt("OptionsRearTouchWeapons", rearTouchWeapons ? 1 : 0);
		PlayerPrefs.SetInt("OptionsPlayerSkin", playerSkin);
		PlayerPrefs.SetInt("OptionsFrameRateCap", frameRateCap);
		PlayerPrefs.SetInt("OptionsCameraMode", cameraMode);
		PlayerPrefs.SetInt("OptionsBloom", bloomLevel);
		PlayerPrefs.SetInt("OptionsControlScheme", (int)m_ControlScheme);
		PlayerPrefs.SetInt("OptionsLanguage", (int)m_Language);
		PlayerPrefs.SetInt("OptionsXperiaViewPad", (int)m_XperiaPad);
		PlayerPrefs.SetFloat("OptionsFireButtonX", FireUseButton.Offset.x);
		PlayerPrefs.SetFloat("OptionsFireButtonY", FireUseButton.Offset.y);
		PlayerPrefs.SetFloat("OptionsPauseButtonX", PauseButton.Offset.x);
		PlayerPrefs.SetFloat("OptionsPauseButtonY", PauseButton.Offset.y);
		PlayerPrefs.SetFloat("OptionsWeaponButtonX", WeaponButton.Offset.x);
		PlayerPrefs.SetFloat("OptionsWeaponButtonY", WeaponButton.Offset.y);
		PlayerPrefs.SetFloat("OptionsMoveStickX", MoveStick.Offset.x);
		PlayerPrefs.SetFloat("OptionsMoveStickY", MoveStick.Offset.y);
		PlayerPrefs.SetFloat("OptionsReloadButtonX", ReloadButton.Offset.x);
		PlayerPrefs.SetFloat("OptionsReloadButtonY", ReloadButton.Offset.y);
		PlayerPrefs.SetFloat("OptionsRollButtonX", RollButton.Offset.x);
		PlayerPrefs.SetFloat("OptionsRollButtonY", RollButton.Offset.y);
		PlayerPrefs.Save();
	}

	public static void Load()
	{
		sensitivity = PlayerPrefs.GetFloat("OptionsSensitivity", DefaultSensitivity);
		musicVolume = PlayerPrefs.GetFloat("OptionsMusicVolume", DefaultMusicVolume);
		subtitles = PlayerPrefs.GetInt("OptionsSubtitles", DefaultSubtitles ? 1 : 0) != 0;
		invertYAxis = PlayerPrefs.GetInt("OptionsInvertYAxis", DefaultInvertYAxis ? 1 : 0) != 0;
		leftHandAiming = PlayerPrefs.GetInt("OptionsLeftHandAiming", DefaultLeftHandAiming ? 1 : 0) != 0;
		leftHandSticks = PlayerPrefs.GetInt("OptionsLeftHandSticks", DefaultLeftHandSticks ? 1 : 0) != 0;
		rearTouchWeapons = PlayerPrefs.GetInt("OptionsRearTouchWeapons", 0) != 0;
		playerSkin = PlayerSkins.ClampIndex(PlayerPrefs.GetInt("OptionsPlayerSkin", 0));
		frameRateCap = Mathf.Clamp(PlayerPrefs.GetInt("OptionsFrameRateCap", FrameRate30), FrameRate30, FrameRateUncapped);
		ApplyFrameRate();
		// (an older save only has the first-person on/off switch: on becomes hybrid)
		int oldFirstPerson = (PlayerPrefs.GetInt("OptionsFirstPerson", 0) != 0) ? CameraHybrid : CameraThirdPerson;
		cameraMode = Mathf.Clamp(PlayerPrefs.GetInt("OptionsCameraMode", oldFirstPerson), CameraThirdPerson, CameraFirstPerson);
		bloomLevel = Mathf.Clamp(PlayerPrefs.GetInt("OptionsBloom", 0), 0, 4);
		m_ControlScheme = (E_ControlScheme)PlayerPrefs.GetInt("OptionsControlScheme", (int)DefaultScheme);
		SetLanguage((E_Language)PlayerPrefs.GetInt("OptionsLanguage", (int)DefaultLanguage));
		m_XperiaPad = (E_XperiPad)PlayerPrefs.GetInt("OptionsXperiaViewPad", (int)DefaultXperiPad);
		FireUseButton.Offset.x = PlayerPrefs.GetFloat("OptionsFireButtonX", 0f);
		FireUseButton.Offset.y = PlayerPrefs.GetFloat("OptionsFireButtonY", 0f);
		PauseButton.Offset.x = PlayerPrefs.GetFloat("OptionsPauseButtonX", 0f);
		PauseButton.Offset.y = PlayerPrefs.GetFloat("OptionsPauseButtonY", 0f);
		WeaponButton.Offset.x = PlayerPrefs.GetFloat("OptionsWeaponButtonX", 0f);
		WeaponButton.Offset.y = PlayerPrefs.GetFloat("OptionsWeaponButtonY", 0f);
		MoveStick.Offset.x = PlayerPrefs.GetFloat("OptionsMoveStickX", 0f);
		MoveStick.Offset.y = PlayerPrefs.GetFloat("OptionsMoveStickY", 0f);
		ReloadButton.Offset.x = PlayerPrefs.GetFloat("OptionsReloadButtonX", 0f);
		ReloadButton.Offset.y = PlayerPrefs.GetFloat("OptionsReloadButtonY", 0f);
		RollButton.Offset.x = PlayerPrefs.GetFloat("OptionsRollButtonX", 0f);
		RollButton.Offset.y = PlayerPrefs.GetFloat("OptionsRollButtonY", 0f);
	}
}
