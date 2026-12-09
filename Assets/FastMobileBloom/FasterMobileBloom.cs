using UnityEngine;
[ExecuteInEditMode]
[RequireComponent(typeof(Camera))]
[AddComponentMenu("Image Effects/FastMobileBloom")]

//An optimised (as much as I could) version of the Fast Mobile Bloom that shaves off a couple FPS
public class FasterMobileBloom : MonoBehaviour
{
	[Range(0.0f, 1.5f)] public float threshold = 0.25f;
	[Range(0.00f, 4.0f)] public float intensity = 1.0f;
	[Range(0.25f, 5.5f)] public float blurSize = 1.0f;
	[Range(1, 4)] public int blurIterations = 2;
	public Material fastBloomMaterial = null;

	private static int _SpreadID = -1;
	private static int _ThresholdParamsID = -1;
	private static int _BloomIntensityID = -1;
	private static int _BloomTexID = -1;

	[Header("Performance Settings")]
	public int bloomWidth = 256;
	public int bloomHeight = 128;

	// ---- Quality levels (added; replaces MobileBloomSettingsHandler's list) -----------------------
	// The Bloom option: 0 Off, 1 Low, 2 Medium, 3 High, 4 Ultra
	public const int LevelOff = 0;

	public const int LevelCount = 5;

	private static readonly float[] s_Threshold = { 0.8f, 0.8f, 0.73f, 0.5f };

	private static readonly float[] s_Intensity = { 0.5f, 0.8f, 1.0f, 1.2f };

	private static readonly float[] s_BlurSize = { 0.8f, 1.0f, 1.75f, 2.0f };

	private static readonly int[] s_BlurIterations = { 2, 2, 3, 3 };

	// Path of the bloom material under a Resources folder (for bloom added from code)
	public const string MaterialResource = "FasterMobileBloom";

	// Off switches the component off (no cost); the others set the bloom values for that level
	public void ApplyLevel(int level)
	{
		level = Mathf.Clamp(level, LevelOff, LevelCount - 1);
		enabled = level != LevelOff && fastBloomMaterial != null;
		if (level == LevelOff)
		{
			return;
		}
		threshold = s_Threshold[level - 1];
		intensity = s_Intensity[level - 1];
		blurSize = s_BlurSize[level - 1];
		blurIterations = s_BlurIterations[level - 1];
		bloomWidth = s_Width[level - 1];
		bloomHeight = s_Height[level - 1];
		fastBlur = s_FastBlur[level - 1];
	}

	// Puts the bloom on a camera (or finds the one already there), with the shared material
	public static FasterMobileBloom AttachTo(Camera camera)
	{
		if (camera == null)
		{
			return null;
		}
		FasterMobileBloom bloom = camera.GetComponent<FasterMobileBloom>();
		if (bloom == null)
		{
			bloom = camera.gameObject.AddComponent<FasterMobileBloom>();
			bloom.enabled = false; // until a level is applied
		}
		if (bloom.fastBloomMaterial == null)
		{
			bloom.fastBloomMaterial = Resources.Load(MaterialResource, typeof(Material)) as Material;
			if (bloom.fastBloomMaterial == null)
			{
				Debug.LogWarning("FasterMobileBloom: material '" + MaterialResource + "' not found in a Resources folder; bloom is off");
				bloom.enabled = false;
			}
		}
		return bloom;
	}

	// ---- Performance (added) -----------------------------------------------------------------------
	// An image effect makes the camera render into an off-screen texture every frame. With MSAA on
	// (Quality "Fastest" has 4x), that texture is multisampled and has to be resolved before the bloom
	// can read it: the main cost on the Vita. Without bloom the Vita does its MSAA on screen, cheaply.
	// On: MSAA is off for this camera while bloom is on (the bloom softens edges anyway).
	public bool disableMsaaWhileOn = true;

	// Bloom textures as 16-bit RGB565 instead of the frame's format (half the memory traffic)
	public bool lowPrecisionTextures = true;

	// Cheaper up-blur (5 taps instead of 8); ApplyLevel turns it off for Ultra
	public bool fastBlur = true;

	private static readonly int[] s_Width = { 128, 128, 256, 256 };

	private static readonly int[] s_Height = { 64, 64, 128, 128 };

	private static readonly bool[] s_FastBlur = { true, true, true, false };

	private Camera m_Camera;

	private bool m_SavedMsaa;

	private bool m_MsaaChanged;

	private int m_TexWidth;

	private int m_TexHeight;

	void OnEnable()
	{
		if (m_Camera == null)
		{
			m_Camera = GetComponent<Camera>();
		}
		if (disableMsaaWhileOn && m_Camera != null && Application.isPlaying)
		{
			m_SavedMsaa = m_Camera.allowMSAA;
			m_Camera.allowMSAA = false;
			m_MsaaChanged = true;
		}
	}

	void RestoreMsaa()
	{
		if (m_MsaaChanged && m_Camera != null)
		{
			m_Camera.allowMSAA = m_SavedMsaa;
		}
		m_MsaaChanged = false;
	}

	// Ping-pong pair
	private RenderTexture tempRT1;
	private RenderTexture tempRT2;
	private bool texturesCreated = false;

	void Awake()
	{
		InitializeShaderProperties();
	}

	void InitializeShaderProperties()
	{
		if (_SpreadID == -1)
		{
			_SpreadID = Shader.PropertyToID("_Spread");
			_ThresholdParamsID = Shader.PropertyToID("_ThresholdParams");
			_BloomIntensityID = Shader.PropertyToID("_BloomIntensity");
			_BloomTexID = Shader.PropertyToID("_BloomTex");
		}
	}

	void OnDisable()
	{
		RestoreMsaa();
		ReleaseTextures();
	}

	void OnDestroy()
	{
		ReleaseTextures();
	}

	void ReleaseTextures()
	{
		if (tempRT1 != null)
		{
			tempRT1.Release();
			DestroyImmediate(tempRT1);
			tempRT1 = null;
		}
		if (tempRT2 != null)
		{
			tempRT2.Release();
			DestroyImmediate(tempRT2);
			tempRT2 = null;
		}
		texturesCreated = false;
	}

	void CreateTextures(RenderTextureFormat format)
	{
		if (texturesCreated && (m_TexWidth != bloomWidth || m_TexHeight != bloomHeight))
		{
			ReleaseTextures(); // the size changed with the bloom level
		}
		if (texturesCreated) return;
		if (lowPrecisionTextures && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB565))
		{
			format = RenderTextureFormat.RGB565;
		}
		m_TexWidth = bloomWidth;
		m_TexHeight = bloomHeight;

		tempRT1 = new RenderTexture(bloomWidth, bloomHeight, 0, format);
		tempRT1.name = "BloomTemp1";
		tempRT1.Create();

		tempRT2 = new RenderTexture(bloomWidth, bloomHeight, 0, format);
		tempRT2.name = "BloomTemp2";
		tempRT2.Create();

		texturesCreated = true;
	}

	void OnRenderImage(RenderTexture source, RenderTexture destination)
	{
		if (fastBloomMaterial == null)
		{
			Graphics.Blit(source, destination);
			return;
		}

		// Ensure shader properties are initialized (for ExecuteInEditMode)
		InitializeShaderProperties();

		// Ensure textures exist
		CreateTextures(source.format);

		// Set properties once
		fastBloomMaterial.SetFloat(_SpreadID, blurSize);
		fastBloomMaterial.SetVector(_ThresholdParamsID, new Vector2(1.0f, -threshold));

		// Initial downsample with threshold into tempRT1
		tempRT1.DiscardContents();
		Graphics.Blit(source, tempRT1, fastBloomMaterial, 0);

		// Ping-pong blur iterations
		RenderTexture rtRead = tempRT1;
		RenderTexture rtWrite = tempRT2;

		for (int i = 0; i < blurIterations; i++)
		{
			rtWrite.DiscardContents();
			// Alternate between downscale and upscale passes
			int pass = (i % 2 == 0) ? 1 : (fastBlur ? 4 : 2);
			Graphics.Blit(rtRead, rtWrite, fastBloomMaterial, pass);

			// Swap
			RenderTexture temp = rtRead;
			rtRead = rtWrite;
			rtWrite = temp;
		}

		// Final composite (rtRead now contains the final blurred result)
		fastBloomMaterial.SetFloat(_BloomIntensityID, intensity);
		fastBloomMaterial.SetTexture(_BloomTexID, rtRead);
		Graphics.Blit(source, destination, fastBloomMaterial, 3);
	}
}