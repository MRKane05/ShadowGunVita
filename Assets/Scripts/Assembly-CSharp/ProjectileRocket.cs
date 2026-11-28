using System;
using System.Collections.Generic;
using UnityEngine;

[AddComponentMenu("Weapons/ProjectileRocket")]
public class ProjectileRocket : Projectile
{
	public Explosion m_Explosion;

	public Vector3 m_ExplosionOffset = Vector3.zero;

	private Agent m_Target;

	public float m_AngularSpeed = 90f;

	public ParticleSystem m_Trail;

	// Cluster fire mode (player rocket launcher, mode 1). On impact the main blast deals
	// m_ClusterMainShare of the rocket's damage and m_ClusterBomblets impact grenades share the
	// rest equally, so the total is always exactly the standard rocket damage.
	public const int ModeCluster = 1;

	public int m_ClusterBomblets = 5;

	[Range(0f, 1f)]
	public float m_ClusterMainShare = 0.25f;

	public float m_ClusterBombletSpeed = 7f;

	// How far the bomblets spread sideways compared with upwards (0 = straight back up the flight path).
	public float m_ClusterSpread = 0.8f;

	private bool m_Cluster;

	public override void ProjectileInit(Vector3 pos, Vector3 dir, InitSettings inSettings)
	{
		base.Transform.position = pos;
		base.Transform.forward = dir;
		Settings = inSettings;
		Timer = 0f;
		Hit = false;
		base.GetComponent<Rigidbody>().detectCollisions = true;
		m_Cluster = inSettings.Weapon == E_WeaponType.RocketLauncher && inSettings.Mode == ModeCluster && m_ClusterBomblets > 0;
		if (!(inSettings.Agent is AgentHuman))
		{
			m_Target = Player.Instance.Owner;
		}
	}

	public override void ProjectileUpdate()
	{
		if (Hit)
		{
			return;
		}
		if (m_Target != null)
		{
			NavigateToTarget(m_Target.ChestPosition);
		}
		Vector3 position = base.Transform.position + base.Transform.forward * Settings.Speed * Time.deltaTime;
		RaycastHit[] array = base.GetComponent<Rigidbody>().SweepTestAll(base.Transform.forward, Settings.Speed * Time.deltaTime);
		if (array.Length > 1)
		{
			Array.Sort(array, CollisionUtils.CompareHits);
		}
		RaycastHit[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			RaycastHit raycastHit = array2[i];
			if (!(raycastHit.transform == Settings.IgnoreTransform))
			{
				base.Transform.position = raycastHit.point;
				if (!raycastHit.collider.isTrigger)
				{
					position = raycastHit.point;
					HitReaction();
					break;
				}
				raycastHit.transform.SendMessage("OnProjectileHit", this, SendMessageOptions.DontRequireReceiver);
			}
		}
		base.Transform.position = position;
	}

	public override void ProjectileDeinit()
	{
		base.GetComponent<Rigidbody>().detectCollisions = true;
	}

	public override bool IsFinished()
	{
		return Hit && !IsTrailVisible();
	}

	public void OnCollisionEnter(Collision collision)
	{
		Hit = true;
		ContactPoint contactPoint = collision.contacts[0];
		base.Transform.position = contactPoint.point;
		HitReaction();
	}

	internal bool IsTrailVisible()
	{
		return (bool)m_Trail && (m_Trail.isPlaying || m_Trail.particleCount > 0);
	}

	internal void HitReaction()
	{
		Hit = true;
		if (IsTrailVisible())
		{
			m_Trail.Stop();
			DeactivateAllWithoutTrail();
		}
		SpawnExplosion();
	}

	internal void DeactivateAllWithoutTrail()
	{
		DeactivateGameObjects(base.gameObject, m_Trail.gameObject);
	}

	internal void DeactivateGameObjects(GameObject inGameObject, GameObject inIgnore)
	{
		if (inGameObject == inIgnore)
		{
			return;
		}
		inGameObject.active = false;
		foreach (Transform item in inGameObject.transform)
		{
			DeactivateGameObjects(item.gameObject, inIgnore);
		}
	}

	internal void NavigateToTarget(Vector3 inTargetPosition)
	{
		Vector3 lookRotation = inTargetPosition - base.Transform.position;
		Quaternion to = default(Quaternion);
		to.SetLookRotation(lookRotation);
		base.Transform.rotation = Quaternion.RotateTowards(base.Transform.rotation, to, m_AngularSpeed * Time.deltaTime);
	}

	internal Quaternion RotateToward(Quaternion inFrom, Quaternion inTo, float inRotSpeed, float inTime)
	{
		float num = Quaternion.Angle(inFrom, inTo);
		float num2 = num / inRotSpeed;
		float t = ((num2 != 0f) ? Mathf.Clamp(inTime / num2, 0f, 1f) : 0f);
		return Quaternion.Slerp(inFrom, inTo, t);
	}

	internal void SpawnExplosion()
	{
		float mainDamage = m_Cluster ? base.Damage * m_ClusterMainShare : base.Damage;
		if (m_Explosion != null)
		{
			Explosion explosion = Mission.Instance.ExplosionCache.Get(m_Explosion, base.transform.position + m_ExplosionOffset, base.transform.rotation);
			explosion.causer = base.Agent;
			explosion.damage = mainDamage;
		}
		if (m_Cluster)
		{
			m_Cluster = false;
			SpawnClusterBomblets(base.Damage - mainDamage);
		}
	}

	private void SpawnClusterBomblets(float totalDamage)
	{
		if (ProjectileManager.Instance == null)
		{
			return;
		}
		// Stop the spent rocket body from catching its own bomblets (ProjectileDeinit turns this back on).
		base.GetComponent<Rigidbody>().detectCollisions = false;

		Vector3 back = -base.Transform.forward;
		// Start slightly back along the flight path and above the impact, so the bomblets are not
		// spawned inside the wall or floor the rocket hit.
		Vector3 origin = base.Transform.position + back * 0.6f + Vector3.up * 0.4f;
		Vector3 side = Vector3.Cross(Vector3.up, back);
		if (side.sqrMagnitude < 0.001f)
		{
			side = base.Transform.right;
		}
		side.Normalize();
		Vector3 up = Vector3.Cross(back, side).normalized;
		if (up.y < 0f)
		{
			up = -up;
		}

		int count = m_ClusterBomblets;
		float startAngle = UnityEngine.Random.Range(0f, 360f);
		for (int i = 0; i < count; i++)
		{
			// Fan the bomblets evenly in a ring around the flight path, bias them upwards so they
			// arc out before landing, and jitter each one a little.
			float angle = (startAngle + 360f * i / count + UnityEngine.Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
			Vector3 ring = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);
			Vector3 dir = (back + Vector3.up * 0.9f + ring * m_ClusterSpread).normalized;

			InitSettings bomblet = new InitSettings();
			bomblet.Damage = totalDamage / count;
			bomblet.Impuls = Settings.Impuls / count;
			bomblet.Speed = m_ClusterBombletSpeed * UnityEngine.Random.Range(0.8f, 1.2f);
			bomblet.Agent = Settings.Agent;
			bomblet.Weapon = E_WeaponType.RocketLauncher;
			bomblet.IgnoreTransform = null;
			bomblet.Mode = ProjectileGrenade.ModeImpact;
			ProjectileManager.Instance.SpawnProjectile(E_ProjectileType.Grenade, origin, dir, bomblet);
		}
	}

	internal Agent FindBestTarget(float inMaxAngle)
	{
		if (Mission.Instance.CurrentGameZone == null)
		{
			return null;
		}
		List<Agent> enemies = Mission.Instance.CurrentGameZone.Enemies;
		if (enemies == null || enemies.Count == 0)
		{
			return null;
		}
		Agent result = null;
		float num = float.MaxValue;
		Vector3 position = base.Transform.position;
		Vector3 normalized = base.Transform.forward.normalized;
		foreach (Agent item in enemies)
		{
			if (!item.IsAlive)
			{
				continue;
			}
			Vector3 to = item.ChestPosition - position;
			if (!(Vector3.Angle(normalized, to) > inMaxAngle))
			{
				float num2 = Vector3.Distance(position, item.Position);
				if (num2 < num)
				{
					num = num2;
					result = item;
				}
			}
		}
		return result;
	}
}
