using UnityEngine;

[AddComponentMenu("Weapons/ProjectileGrenade")]
public class ProjectileGrenade : Projectile
{
	public Explosion m_Explosion;

	public Vector3 m_ExplosionOffset = Vector3.zero;

	public float m_ExplodeAfter = 5f;

	public int m_PlayHitSoundCount = 3;

	private int m_PlayHitSound;

	private Collider m_WaterVolume;

	// Player grenade launcher fire modes (Projectile.InitSettings.Mode)
	public const int ModeTimed = 0;   // original: fuse, or explode on a direct hit on an enemy

	public const int ModeImpact = 1;  // explode on the first thing it hits

	public const int ModeSticky = 2;  // stick to the first thing it hits, explode shortly after

	public const int ModeSpider = 3;  // becomes a spider mine where it lands (PlayerSpiderMine)

	public float m_StickyFuse = 1.5f;

	private static readonly Color[] s_ModeColours = new Color[4]
	{
		new Color(1f, 0.12f, 0.05f, 1f),
		new Color(1f, 0.85f, 0.05f, 1f),
		new Color(0.15f, 1f, 0.15f, 1f),
		new Color(0.2f, 0.6f, 1f, 1f)
	};

	private int m_Mode;

	// The boss (MongoMain) that launched this grenade, if any. Its launchers sit inside its own hit
	// zones, and the boss isn't an AgentHuman so the usual "ignore whoever fired it" check missed it:
	// the grenades hit the boss's hit zones as they spawned and blew up inside it, unseen.
	private Transform m_LauncherBody;

	private bool m_Stuck;

	// Enemy reactions (EnemyDanger.GrenadeLanded): when the fuse runs out, and whether the enemies
	// near a settled player grenade have been told yet
	private float m_FuseEnd;

	private bool m_EnemiesWarned;

	private Renderer m_Blinker;

	private MaterialPropertyBlock m_BlinkerProps;

	// Tints the blinking light by fire mode (player grenades only; enemy grenades keep the material colour)
	private void SetBlinkerColour(bool playerGrenade)
	{
		if (m_Blinker == null)
		{
			Transform blinker = base.transform.Find("BlikacAlarmed");
			m_Blinker = (blinker != null) ? blinker.GetComponent<Renderer>() : null;
			m_BlinkerProps = new MaterialPropertyBlock();
		}
		if (m_Blinker == null)
		{
			return;
		}
		m_BlinkerProps.Clear();
		if (playerGrenade)
		{
			m_BlinkerProps.SetColor("_Color", s_ModeColours[Mathf.Clamp(m_Mode, 0, s_ModeColours.Length - 1)]);
		}
		m_Blinker.SetPropertyBlock(m_BlinkerProps);
	}

	private void Stick(Transform to)
	{
		m_Stuck = true;
		Rigidbody body = base.GetComponent<Rigidbody>();
		body.velocity = Vector3.zero;
		body.angularVelocity = Vector3.zero;
		body.isKinematic = true;
		base.transform.parent = to;
		CancelInvoke("Explode");
		float fuse = m_StickyFuse;
		// The player's sticky on an enemy (or its shield): a little longer, so their panic shows
		if (base.Agent != null && base.Agent.IsPlayer)
		{
			AgentHuman victim = to.GetComponentInParent<AgentHuman>();
			if (victim != null && !victim.IsPlayer && victim.IsAlive)
			{
				fuse += StickyOnEnemyExtraFuse;
				EnemyDanger.StickyOn(victim, fuse);
			}
		}
		Invoke("Explode", fuse);
		m_FuseEnd = Time.time + fuse;
	}

	// Extra fuse when the player's sticky grenade sticks to an enemy (time for them to react)
	public static float StickyOnEnemyExtraFuse = 1f;

	private void OnDestroy()
	{
		m_Explosion = null;
	}

	public override void ProjectileInit(Vector3 pos, Vector3 dir, InitSettings inSettings)
	{
		base.Transform.position = pos;
		base.Transform.forward = dir;
		Settings = inSettings;
		// Fuse modes come from the player's grenade launcher and from rocket cluster bomblets.
		bool playerFuse = inSettings.Weapon == E_WeaponType.GrenadeLauncher || inSettings.Weapon == E_WeaponType.RocketLauncher;
		m_Mode = playerFuse ? inSettings.Mode : ModeTimed;
		m_LauncherBody = null;
		MongoMain boss = (inSettings.IgnoreTransform != null) ? inSettings.IgnoreTransform.GetComponentInParent<MongoMain>() : null;
		if (boss != null)
		{
			m_LauncherBody = boss.transform;
			Collider own = base.GetComponent<Collider>();
			if (own != null)
			{
				foreach (Collider bodyCollider in boss.GetComponentsInChildren<Collider>(true))
				{
					Physics.IgnoreCollision(own, bodyCollider, true);
				}
			}
		}
		m_Stuck = false;
		SetBlinkerColour(playerFuse);
		m_PlayHitSound = m_PlayHitSoundCount;
		Invoke("Explode", m_ExplodeAfter);
		m_FuseEnd = Time.time + m_ExplodeAfter;
		m_EnemiesWarned = false;
		// Continuous collision: with the prefab's discrete setting a grenade could pass straight
		// through thin walls and floors between two physics steps and fall out of the level
		base.GetComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
		base.GetComponent<Rigidbody>().velocity = base.transform.forward * base.Speed;
		base.GetComponent<Rigidbody>().SetDensity(1.5f);
		base.GetComponent<Rigidbody>().WakeUp();
	}

	// A grenade this far from the player is dropped without exploding (one that got through the
	// level anyway shouldn't go off somewhere unseen, or drop a spider mine out of reach)
	public static float MaxDistanceFromPlayer = 120f;

	public override void ProjectileUpdate()
	{
		if (Player.Instance != null && Player.Instance.Owner != null && (base.Transform.position - Player.Instance.Owner.Position).sqrMagnitude > MaxDistanceFromPlayer * MaxDistanceFromPlayer)
		{
			CancelInvoke("Explode"); // finished: the projectile manager returns it
			return;
		}
		// The player's grenade has settled (rolled to a near stop, or stuck) with time left: enemies
		// nearby get a chance to dive-roll clear. Impact grenades go off at once; spider mines have
		// their own reactions; rocket cluster bomblets aren't the launcher's.
		if (!m_EnemiesWarned && base.Agent != null && base.Agent.IsPlayer && Settings.Weapon == E_WeaponType.GrenadeLauncher && (m_Mode == ModeTimed || m_Mode == ModeSticky))
		{
			Rigidbody body = base.GetComponent<Rigidbody>();
			if (m_Stuck || (body != null && body.velocity.sqrMagnitude < 4f))
			{
				m_EnemiesWarned = true;
				EnemyDanger.GrenadeLanded(base.Transform.position, m_FuseEnd - Time.time);
			}
		}
	}

	public override void ProjectileDeinit()
	{
		m_WaterVolume = null;
		CancelInvoke();
		if (m_Stuck)
		{
			m_Stuck = false;
			base.transform.parent = null;
			base.GetComponent<Rigidbody>().isKinematic = false;
		}
		base.GetComponent<Rigidbody>().Sleep();
	}

	public override bool IsFinished()
	{
		return !IsInvoking("Explode");
	}

	internal void Explode()
	{
		CancelInvoke("Explode");
		if (m_Mode == ModeSpider)
		{
			// Still flying when the fuse ran out (or never settled): the mine drops here
			PlayerSpiderMine.Deploy(base.Transform.position, base.Agent, base.Damage);
			return;
		}
		if (m_Explosion != null)
		{
			Explosion explosion = Mission.Instance.ExplosionCache.Get(m_Explosion, base.Transform.position + m_ExplosionOffset, base.Transform.rotation, new Transform[2] { base.transform, Settings.IgnoreTransform });
			explosion.causer = base.Agent;
			explosion.damage = base.Damage;
		}
	}

	internal void OnCollisionEnter(Collision collision)
	{
		if (!IsInvoking("Explode") || ((bool)base.Agent && collision.transform.IsChildOf(base.Agent.Transform)))
		{
			return;
		}
		if (m_LauncherBody != null && collision.transform.IsChildOf(m_LauncherBody))
		{
			return;
		}
		if (m_Mode == ModeImpact)
		{
			// Bomblets from the same cluster touch each other as they leave; don't let them set each other off.
			if (collision.gameObject.GetComponentInParent<ProjectileGrenade>() != null)
			{
				return;
			}
			Explode();
			return;
		}
		if (m_Mode == ModeSticky)
		{
			if (!m_Stuck)
			{
				Stick(collision.transform);
			}
			return;
		}
		if (m_Mode == ModeSpider)
		{
			// Lands on a floor (or hits an enemy): the spider comes out there. Walls just bounce it.
			bool floor = false;
			foreach (ContactPoint contact in collision.contacts)
			{
				if (contact.normal.y > 0.6f)
				{
					floor = true;
					break;
				}
			}
			if (floor || collision.gameObject.GetComponentInParent<Agent>() != null)
			{
				CancelInvoke("Explode");
				PlayerSpiderMine.Deploy(base.Transform.position, base.Agent, base.Damage);
			}
			else if (m_PlayHitSound > 0)
			{
				m_PlayHitSound--;
				PlayHitSound(base.GetComponent<Collider>().gameObject.layer);
			}
			return;
		}
		Agent component = collision.gameObject.GetComponent<Agent>();
		HitZone component2 = collision.gameObject.GetComponent<HitZone>();
		AgentHuman agentHuman = component as AgentHuman;
		if ((bool)agentHuman && !agentHuman.BlackBoard.GrenadesExplodeOnHit)
		{
			if (m_PlayHitSound > 0)
			{
				m_PlayHitSound--;
				PlayHitSound(base.GetComponent<Collider>().gameObject.layer);
			}
		}
		else if ((bool)component)
		{
			Explode();
		}
		else if ((bool)component2)
		{
			Explode();
		}
		else if (m_WaterVolume == null && m_PlayHitSound > 0)
		{
			m_PlayHitSound--;
			PlayHitSound(base.GetComponent<Collider>().gameObject.layer);
		}
	}
}
