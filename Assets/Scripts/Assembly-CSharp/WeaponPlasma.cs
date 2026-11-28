using UnityEngine;

[AddComponentMenu("Weapons/WeaponPlasma")]
public class WeaponPlasma : WeaponBase
{
	public override bool IsFull
	{
		get
		{
			return base.WeaponAmmo == MaxAmmoInClip;
		}
	}

	private void Awake()
	{
		Initialize(E_WeaponType.PlasmaRifle, E_ProjectileType.Plasma);
		base.IsPlayerWeapon = true;
		// PLASMA: the original bolts (25 damage every 0.25 s = 100/s, 4 cells/s).
		// LIGHTNING: a continuous hitscan beam that ticks every 0.1 s for 9 damage (90/s, a little
		// under the bolts as it hits instantly), using a cell every 2 ticks (5 cells/s), 22 m range.
		SetFireModes(new FireMode("PLASMA"), new FireMode("LIGHTNING")
		{
			Beam = true,
			FireTimeMul = 0.4f,
			DamageMul = 0.36f,
			ShotsPerAmmo = 2,
			BeamRange = 22f
		});
	}

	// ---- LIGHTNING beam ------------------------------------------------------------------------
	// Damage goes through a hidden Projectile (ProjectileBeamHit) and the normal hit dispatcher, so
	// enemies, armour, breakables and damage triggers react exactly as they do to plasma bolts.

	public Material LightningMaterial;

	public float LightningWidth = 0.14f;

	public int LightningSegments = 10;

	public float LightningJitter = 0.18f; // sideways wobble at the middle of the beam, in metres

	private const float BeamHoldTime = 0.14f; // how long the beam stays drawn after a tick

	private const float HitEffectInterval = 0.15f;

	private LineRenderer m_Beam;

	private ProjectileBeamHit m_BeamHit;

	private Vector3 m_BeamEnd;

	private float m_BeamVisibleUntil;

	private float m_NextHitEffect;

	private static int s_BeamMask;

	private static readonly RaycastHit[] s_BeamHits = new RaycastHit[16];


	protected override void SpawnProjectile(Vector3 direction)
	{
		FireMode mode = base.CurrentFireMode;
		if (mode == null || !mode.Beam)
		{
			base.SpawnProjectile(direction);
			return;
		}
		FireBeam(direction.normalized, mode.BeamRange);
	}

	protected override void PlaySoundFire()
	{
		FireMode mode = base.CurrentFireMode;
		// The beam ticks fast: let the fire sound play through instead of restarting every tick
		if (mode != null && mode.Beam && Audio != null && Audio.isPlaying)
		{
			return;
		}
		base.PlaySoundFire();
	}

	private void FireBeam(Vector3 dir, float range)
	{
		if (s_BeamMask == 0)
		{
			s_BeamMask = ~LayerMask.GetMask("Projectile", "TransparentFX", "Ignore Raycast");
		}
		if (m_BeamHit == null)
		{
			GameObject go = new GameObject("LightningHit");
			m_BeamHit = go.AddComponent<ProjectileBeamHit>();
			go.transform.parent = Transform;
		}

		Vector3 origin = TransformShot.position;
		Projectile.InitSettings settings = base.CurrentProjSettings;
		settings.Agent = Owner;
		m_BeamHit.Setup(settings, origin, dir);

		m_BeamEnd = origin + dir * range;
		int count = Physics.RaycastNonAlloc(origin, dir, s_BeamHits, range, s_BeamMask, QueryTriggerInteraction.Collide);
		System.Array.Sort(s_BeamHits, 0, count, Comparer.Instance);
		Transform ownerTransform = Owner ? Owner.Transform : null;
		for (int i = 0; i < count; i++)
		{
			RaycastHit hit = s_BeamHits[i];
			if (ownerTransform != null && hit.transform.IsChildOf(ownerTransform))
			{
				continue;
			}
			m_BeamHit.Transform.position = hit.point;
			ProjectileHitDispatcher.Send(hit.transform, m_BeamHit);
			if (m_BeamHit.ignoreThisHit) // friendly: pass through
			{
				m_BeamHit.ignoreThisHit = false;
				continue;
			}
			if (hit.collider.isTrigger)
			{
				continue;
			}
			m_BeamHit.ricochetThisHit = false;
			m_BeamEnd = hit.point;
			if (Time.time >= m_NextHitEffect && CombatEffectsManager.Instance != null)
			{
				m_NextHitEffect = Time.time + HitEffectInterval;
				CombatEffectsManager.Instance.PlayHitEffect(hit.transform.gameObject, hit.transform.gameObject.layer, hit.point, hit.normal, E_ProjectileType.Plasma);
			}
			break;
		}
		m_BeamVisibleUntil = Time.time + BeamHoldTime;
	}

	private sealed class Comparer : System.Collections.Generic.IComparer<RaycastHit>
	{
		public static readonly Comparer Instance = new Comparer();

		public int Compare(RaycastHit a, RaycastHit b)
		{
			return a.distance.CompareTo(b.distance);
		}
	}

	private void LateUpdate()
	{
		bool show = Owner != null && Time.time < m_BeamVisibleUntil && TransformShot != null && LightningMaterial != null;
		if (!show)
		{
			if (m_Beam != null && m_Beam.enabled)
			{
				m_Beam.enabled = false;
			}
			return;
		}
		if (m_Beam == null)
		{
			CreateBeam();
		}
		m_Beam.enabled = true;

		// A fresh jagged path every frame: points along the beam pushed sideways at random, most in
		// the middle and none at the ends, so it crackles between the muzzle and the hit point.
		Vector3 start = TransformShot.position;
		Vector3 along = m_BeamEnd - start;
		float length = along.magnitude;
		Vector3 fwd = (length > 0.001f) ? along / length : Transform.forward;
		Vector3 side = Vector3.Cross(fwd, Vector3.up);
		if (side.sqrMagnitude < 0.001f)
		{
			side = Vector3.right;
		}
		side.Normalize();
		Vector3 up = Vector3.Cross(side, fwd);
		int n = m_Beam.positionCount;
		float jitter = LightningJitter * Mathf.Clamp(length / 6f, 0.3f, 1.5f);
		for (int i = 0; i < n; i++)
		{
			float t = (float)i / (n - 1);
			Vector3 p = start + along * t;
			if (i > 0 && i < n - 1)
			{
				float envelope = Mathf.Sin(t * Mathf.PI);
				Vector2 r = Random.insideUnitCircle * jitter * envelope;
				p += side * r.x + up * r.y;
			}
			m_Beam.SetPosition(i, p);
		}
		m_Beam.widthMultiplier = LightningWidth * Random.Range(0.75f, 1.25f);
	}

	private void CreateBeam()
	{
		GameObject go = new GameObject("LightningBeam");
		go.transform.parent = Transform;
		m_Beam = go.AddComponent<LineRenderer>();
		m_Beam.useWorldSpace = true;
		m_Beam.positionCount = Mathf.Max(3, LightningSegments);
		m_Beam.sharedMaterial = LightningMaterial;
		m_Beam.textureMode = LineTextureMode.Stretch;
		m_Beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		m_Beam.receiveShadows = false;
		m_Beam.numCapVertices = 0;
		m_Beam.startColor = Color.white;
		m_Beam.endColor = new Color(1f, 1f, 1f, 0.7f);
		m_Beam.enabled = false;
	}

	public override void UnlinkFromOwner()
	{
		m_BeamVisibleUntil = 0f;
		if (m_Beam != null)
		{
			m_Beam.enabled = false;
		}
		base.UnlinkFromOwner();
	}

	public override void DecreaseAmmo()
	{
		if (Owner.IsPlayer)
		{
			_AmmoInClip--;
		}
	}

	public override void AddAmmo(int ammo)
	{
		if (ammo == -1)
		{
			_AmmoInClip = MaxAmmoInClip;
			_AmmoInWeapon = MaxAmmoInWeapon;
		}
		else
		{
			_AmmoInClip = Mathf.Min(_AmmoInClip + ammo, MaxAmmoInClip);
		}
	}
}
