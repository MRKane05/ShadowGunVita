using UnityEngine;

// A breaker on the final boss: a glowing target that lights up when the boss starts an attack.
// Shoot out every lit breaker to stop the attack: during the attack's start-up (before he fires)
// that also staggers him and opens a short window on his heart; once he's firing it just cancels
// the attack. MongoWeapons picks which breakers light for each attack (see m_BreakersPerPhase).
//
// Set-up: an object parented under one of the boss's bones, with a collider, a HitZone and this
// component on it. The HitZone passes hits to this component (it's the first hit zone owner it
// finds, on its own object), so breaker hits never reach the boss's health. Put the glowing
// graphic in m_LitObject: it's shown, and the collider switched on, only while the breaker is live.
[AddComponentMenu("Enemies/Mongo/Breaker")]
[RequireComponent(typeof(HitZone))]
public class BossBreaker : MonoBehaviour, IHitZoneOwner
{
	public enum E_Weapon
	{
		Any = 0, // the general pool: can light for any attack
		Gun = 1,
		Grenades = 2,
		Rockets = 3
	}

	// The attack this breaker sits on (e.g. the rocket pods); Any widens the pool for every attack
	public E_Weapon m_Weapon = E_Weapon.Any;

	public float m_Health = 12f;

	// Explosions do this share of their damage (keeps grenade/rocket splash from clearing several)
	[Range(0f, 1f)]
	public float m_SplashDamageScale = 0.25f;

	// The glow, shown while the breaker is live
	public GameObject m_LitObject;

	// Optional: played (without damage) and heard when the breaker is shot out
	public Explosion m_BreakEffect;

	public AudioClip m_BreakSound;

	// Optional: heard on a hit that doesn't break it
	public AudioClip m_HitSound;

	internal MongoWeapons m_Owner;

	private float m_CurrentHealth;

	private Collider m_Collider;

	private float m_LastHitSound;

	public bool IsLit { get; private set; }

	public bool IsBroken { get; private set; }

	public bool IsLive
	{
		get
		{
			return IsLit && !IsBroken;
		}
	}

	private void Awake()
	{
		if (!IsLit)
		{
			Show(false);
		}
	}

	public void LightUp()
	{
		IsLit = true;
		IsBroken = false;
		m_CurrentHealth = m_Health;
		Show(true);
	}

	public void SwitchOff()
	{
		IsLit = false;
		IsBroken = false;
		Show(false);
	}

	private void Show(bool on)
	{
		if (m_Collider == null)
		{
			m_Collider = GetComponent<Collider>();
		}
		if (m_LitObject != null)
		{
			m_LitObject.SetActive(on);
		}
		if (m_Collider != null)
		{
			m_Collider.enabled = on;
		}
	}

	public void OnProjectileHit(Projectile inProjectile, HitZone inHitZone)
	{
		// The player's shots only (the boss's own bullets don't count)
		if (inProjectile == null || inProjectile.Agent == null || !inProjectile.Agent.IsPlayer)
		{
			return;
		}
		TakeDamage(inProjectile.Damage * ((inHitZone != null) ? inHitZone.DamageModifier : 1f));
	}

	public void OnReceiveRangeDamage(float inDamage, HitZone inHitZone)
	{
		TakeDamage(inDamage * m_SplashDamageScale);
	}

	private void TakeDamage(float damage)
	{
		if (!IsLive || damage <= 0f)
		{
			return;
		}
		m_CurrentHealth -= damage;
		if (m_CurrentHealth > 0f)
		{
			if (m_HitSound != null && Time.time - m_LastHitSound > 0.1f)
			{
				m_LastHitSound = Time.time;
				AudioSource.PlayClipAtPoint(m_HitSound, base.transform.position, 0.7f);
			}
			return;
		}
		IsBroken = true;
		Show(false);
		if (m_BreakEffect != null && Mission.Instance != null)
		{
			Explosion explosion = Mission.Instance.ExplosionCache.Get(m_BreakEffect, base.transform.position, base.transform.rotation);
			if (explosion != null)
			{
				explosion.damage = 0f; // show only
				explosion.damageRadius = 0f;
			}
		}
		if (m_BreakSound != null)
		{
			AudioSource.PlayClipAtPoint(m_BreakSound, base.transform.position);
		}
		if (m_Owner != null)
		{
			m_Owner.OnBreakerBroken(this);
		}
	}
}
