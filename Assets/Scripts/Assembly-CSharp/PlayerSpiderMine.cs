using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A spider mine fired by the player's grenade launcher (SPIDER mode). Where the grenade lands it
// becomes one of the game's spiders (a copy of Resources/Enemies/EnemySpider, with the enemy Spider
// script swapped for this one), which runs at the nearest enemy it can reach on the navmesh and
// blows up next to it. If nothing is reachable it waits as a sentry, checking again every second,
// and the player can walk over it to pick it back up (the ammo is refunded).
//
// It isn't an enemy: it's never added to a game zone, enemies don't target it, and it sits on the
// Ignore Raycast layer so shots and explosions pass through it.
public class PlayerSpiderMine : MonoBehaviour
{
	// Ammo a SPIDER shot costs (WeaponGrenadeLauncher) and that picking one back up refunds. The
	// launcher's clip holds one grenade and firing stops taking ammo once the clip is empty, so a
	// higher cost here would only ever take one while refunding more.
	public const int AmmoCost = 1;

	// Most mines out at once; firing another sets off the oldest
	public static int MaxActive = 3;

	// Longest path (in metres) it will run to reach an enemy
	public static float SeekRange = 35f;

	// Starts a short fuse at this distance from its target, and goes off at once when touching it
	public static float ArmDistance = 1.6f;

	public static float ArmFuse = 0.5f;

	public static float ContactDistance = 0.7f;

	public static float CollectDistance = 1.2f;

	// The target only notices the spider (shouts and runs) once it's this close
	public static float NoticeDistance = 7f;

	// A mine further than this from the player is removed (e.g. it fell out of the level)
	public static float DespawnDistance = 60f;

	// Optional material for the player's spiders (Resources/PlayerSpiderMine.mat); the enemy look if missing
	public const string MaterialResource = "PlayerSpiderMine";

	private static readonly List<PlayerSpiderMine> s_Active = new List<PlayerSpiderMine>();

	private static readonly List<PlayerSpiderMine> s_Free = new List<PlayerSpiderMine>();

	private static GameObject s_Prefab;

	private Explosion m_Explosion;

	private Vector3 m_ExplosionOffset;

	private AnimationClip m_MoveAnim;

	private AudioClip m_MoveSound;

	private AudioClip m_ArmSound;

	private NavMeshAgent m_Agent;

	private Animation m_Animation;

	private AudioSource m_Audio;

	private int m_AreaMask = NavMesh.AllAreas;

	private AgentHuman m_Owner;

	private float m_Damage;

	private Agent m_Target;

	private bool m_OnNavMesh;

	private bool m_Armed;

	private float m_ArmTime;

	private float m_NextSeek;

	private float m_NextRepath;

	private float m_LandedTime;

	private Vector3 m_LastTargetPos;

	private bool m_Noticed;

	private float m_NextBrush;

	private Quaternion m_Facing = Quaternion.identity;

	// Fires a mine at the given point (where the grenade landed). Done on the next frame: it's called
	// from the grenade's collision callback, and building a new mine (swapping out the enemy script)
	// isn't allowed inside physics callbacks.
	public static void Deploy(Vector3 where, AgentHuman owner, float damage)
	{
		if (Mission.Instance != null)
		{
			Mission.Instance.StartCoroutine(DeployNextFrame(where, owner, damage));
		}
	}

	private static System.Collections.IEnumerator DeployNextFrame(Vector3 where, AgentHuman owner, float damage)
	{
		yield return null;
		DeployNow(where, owner, damage);
	}

	private static void DeployNow(Vector3 where, AgentHuman owner, float damage)
	{
		PlayerSpiderMine mine = GetFree();
		if (mine == null)
		{
			return;
		}
		s_Active.Add(mine);
		mine.Launch(where, owner, damage);
		while (s_Active.Count > Mathf.Max(1, MaxActive))
		{
			s_Active[0].Detonate();
		}
	}

	private static PlayerSpiderMine GetFree()
	{
		s_Free.RemoveAll(m => m == null); // left over from a previous level
		s_Active.RemoveAll(m => m == null);
		if (s_Free.Count > 0)
		{
			PlayerSpiderMine free = s_Free[s_Free.Count - 1];
			s_Free.RemoveAt(s_Free.Count - 1);
			return free;
		}
		if (s_Prefab == null)
		{
			s_Prefab = Resources.Load("Enemies/EnemySpider") as GameObject;
			if (s_Prefab == null)
			{
				Debug.LogWarning("PlayerSpiderMine: Resources/Enemies/EnemySpider not found");
				return null;
			}
		}
		// Built under an inactive holder, so the enemy script never wakes up before it's swapped out
		GameObject holder = new GameObject("PlayerSpiderMineHolder");
		holder.SetActive(false);
		GameObject go = Object.Instantiate(s_Prefab, holder.transform);
		go.name = "PlayerSpiderMine";
		PlayerSpiderMine mine = go.AddComponent<PlayerSpiderMine>();
		Spider spider = go.GetComponent<Spider>();
		if (spider != null)
		{
			mine.m_Explosion = spider.m_Explosion;
			mine.m_ExplosionOffset = spider.m_ExplosionOffset;
			mine.m_MoveAnim = (spider.m_AnimInfo != null) ? spider.m_AnimInfo.Move : null;
			mine.m_MoveSound = (spider.m_SoundInfo != null) ? spider.m_SoundInfo.Moving : null;
			mine.m_ArmSound = (spider.m_SoundInfo != null) ? spider.m_SoundInfo.Activate : null;
			Object.DestroyImmediate(spider);
		}
		Material look = Resources.Load(MaterialResource, typeof(Material)) as Material;
		if (look != null)
		{
			foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
			{
				if (!(renderer is ParticleSystemRenderer))
				{
					renderer.sharedMaterial = look;
				}
			}
		}
		foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
		{
			t.gameObject.layer = 2; // Ignore Raycast: shots and explosions pass through it
		}
		Collider collider = go.GetComponent<Collider>();
		if (collider != null)
		{
			collider.isTrigger = true; // the player can walk over it to collect it
		}
		go.SetActive(false);
		go.transform.SetParent(null, false);
		Object.Destroy(holder);
		return mine;
	}

	private void Awake()
	{
		m_Agent = GetComponent<NavMeshAgent>();
		m_Animation = GetComponent<Animation>();
		m_Audio = GetComponent<AudioSource>();
		Rigidbody body = GetComponent<Rigidbody>();
		if (body != null)
		{
			body.isKinematic = true;
		}
		int flyer = NavMesh.GetAreaFromName("Flyer");
		m_AreaMask = (flyer >= 0) ? (NavMesh.AllAreas & ~(1 << flyer)) : NavMesh.AllAreas;
		if (m_Agent != null)
		{
			m_Agent.areaMask = m_AreaMask;
			m_Agent.enabled = false;
		}
		if (m_Audio != null && m_MoveSound != null)
		{
			m_Audio.clip = m_MoveSound;
			m_Audio.loop = true;
		}
		if (m_Animation != null)
		{
			m_Animation.playAutomatically = false;
		}
	}

	private void Launch(Vector3 where, AgentHuman owner, float damage)
	{
		m_Owner = owner;
		m_Damage = damage;
		m_Target = null;
		m_Armed = false;
		m_Noticed = false;
		NavMeshHit hit;
		m_OnNavMesh = NavMesh.SamplePosition(where, out hit, 2f, m_AreaMask);
		if (m_OnNavMesh)
		{
			where = hit.position;
		}
		base.transform.position = where;
		// Faces where the player is looking (the camera), not the body, which can face elsewhere
		Vector3 facing = (GameCamera.Instance != null) ? GameCamera.Instance.CameraForward : ((owner != null) ? owner.transform.forward : base.transform.forward);
		facing.y = 0f;
		if (facing.sqrMagnitude > 0.001f)
		{
			m_Facing = Quaternion.LookRotation(facing.normalized);
			base.transform.rotation = m_Facing;
		}
		base.gameObject.SetActive(true);
		if (m_Agent != null)
		{
			m_Agent.enabled = m_OnNavMesh;
			if (m_OnNavMesh)
			{
				m_Agent.updateRotation = false; // keeps the landing facing until it has somewhere to go
				m_Agent.Warp(where);
			}
			base.transform.rotation = m_Facing;
		}
		m_LandedTime = Time.time;
		m_NextSeek = Time.time + 0.35f; // a moment to land before it looks for a target
		PlayIdle();
	}

	private void Update()
	{
		if (Player.Instance == null || Player.Instance.Owner == null || !Player.Instance.Owner.IsAlive)
		{
			Despawn(); // the player died: the level is about to restart
			return;
		}
		if (m_Armed && Time.time >= m_ArmTime)
		{
			Detonate();
			return;
		}
		if ((Player.Instance.Owner.Position - base.transform.position).sqrMagnitude > DespawnDistance * DespawnDistance)
		{
			Despawn(); // too far away to matter (or fell out of the level)
			return;
		}
		if (m_Target != null && (!m_Target.IsAlive || !m_Target.gameObject.activeInHierarchy))
		{
			m_Target = null;
			StopMoving();
			if (m_Agent != null)
			{
				m_Agent.updateRotation = false; // stays facing the way it last ran
			}
		}
		if (m_Target == null && Time.time >= m_NextSeek)
		{
			m_NextSeek = Time.time + 1f;
			m_Target = FindTarget();
			if (m_Target != null)
			{
				m_LastTargetPos = m_Target.Position;
				m_Agent.updateRotation = true; // turns to run at it
				m_Agent.SetDestination(m_LastTargetPos);
				m_NextRepath = Time.time + 0.25f;
				m_Noticed = false; // not until it gets close (NoticeDistance)
			}
		}
		if (m_Target != null)
		{
			Chase();
		}
		else
		{
			SentryUpdate();
		}
	}

	private void Chase()
	{
		Vector3 targetPos = m_Target.Position;
		if (Time.time >= m_NextRepath && (targetPos - m_LastTargetPos).sqrMagnitude > 0.25f)
		{
			m_NextRepath = Time.time + 0.25f;
			m_LastTargetPos = targetPos;
			m_Agent.SetDestination(targetPos);
		}
		Vector3 flat = targetPos - base.transform.position;
		flat.y = 0f;
		float distance = flat.magnitude;
		if (m_Noticed)
		{
			EnemyDanger.Follow(m_Target as AgentHuman, base.transform.position, 1f); // keeps them running from it
		}
		else if (distance <= NoticeDistance)
		{
			m_Noticed = true; // spotted: a shout, then they run; nearby allies scatter and call it out
			EnemyDanger.Warn(m_Target as AgentHuman, base.transform.position, 2f, false, false);
			EnemyDanger.SpiderSpotted(m_Target as AgentHuman, base.transform);
		}
		if (Time.time >= m_NextBrush)
		{
			m_NextBrush = Time.time + 0.4f;
			EnemyDanger.SpiderBrush(m_Target as AgentHuman, base.transform.position); // others it runs past
		}
		if (distance <= ContactDistance)
		{
			Detonate();
			return;
		}
		if (!m_Armed && distance <= ArmDistance)
		{
			m_Armed = true;
			m_ArmTime = Time.time + ArmFuse;
			// A last-second escape: a dive-roll (after a random reaction, maybe too late) for those that
			// can, otherwise the sidestep dive
			EnemyDanger.ReactAfterDelay(m_Target as AgentHuman, base.transform.position, ArmFuse);
			if (m_ArmSound != null && m_Audio != null)
			{
				m_Audio.PlayOneShot(m_ArmSound);
			}
		}
		Vector3 velocity = m_Agent.velocity;
		velocity.y = 0f;
		if (velocity.sqrMagnitude > 0.01f)
		{
			PlayMove();
		}
		else
		{
			PlayIdle();
		}
	}

	// Nothing to chase: wait, and let the player pick it back up
	private void SentryUpdate()
	{
		if (Time.time - m_LandedTime < 1f)
		{
			return;
		}
		AgentHuman player = Player.Instance.Owner;
		Vector3 flat = player.Position - base.transform.position;
		if (Mathf.Abs(flat.y) < 1.5f)
		{
			flat.y = 0f;
			if (flat.magnitude < CollectDistance)
			{
				TryCollect(player);
			}
		}
	}

	private void TryCollect(AgentHuman player)
	{
		ComponentWeapons weapons = player.WeaponComponent;
		if (weapons == null || weapons.Weapons == null || !weapons.Weapons.ContainsKey(E_WeaponType.GrenadeLauncher))
		{
			return;
		}
		WeaponBase launcher = weapons.Weapons[E_WeaponType.GrenadeLauncher];
		if (launcher.IsFull)
		{
			return; // stays where it is until there's room
		}
		launcher.AddAmmo(AmmoCost);
		if (Player.Instance.SoundTakeAmmo != null)
		{
			player.SoundPlay(Player.Instance.SoundTakeAmmo);
		}
		if (GuiHUD.Instance != null)
		{
			GuiHUD.Instance.ShowMessageTimedText(GuiHUD.WeaponAmmoMessage(E_WeaponType.GrenadeLauncher), (AmmoCost == 1) ? "PICKED UP A GRENADE" : "PICKED UP " + AmmoCost + " GRENADES", GuiHUD.InfoMessageTime);
		}
		Despawn();
	}

	// The nearest living enemy in the current zone with a complete navmesh path (by path length)
	private Agent FindTarget()
	{
		if (!m_OnNavMesh || m_Agent == null || Mission.Instance == null || Mission.Instance.CurrentGameZone == null)
		{
			return null;
		}
		Agent best = null;
		float bestLength = SeekRange;
		NavMeshPath path = new NavMeshPath();
		Vector3 from = base.transform.position;
		foreach (Agent enemy in Mission.Instance.CurrentGameZone.Enemies)
		{
			if (enemy == null || !enemy.IsAlive || !enemy.gameObject.activeInHierarchy)
			{
				continue;
			}
			Vector3 at = enemy.Position;
			if ((at - from).sqrMagnitude > SeekRange * SeekRange)
			{
				continue;
			}
			NavMeshHit hit;
			if (!NavMesh.SamplePosition(at, out hit, 1.5f, m_AreaMask))
			{
				continue; // flying, or off the walkable floor
			}
			if (!NavMesh.CalculatePath(from, hit.position, m_AreaMask, path) || path.status != NavMeshPathStatus.PathComplete)
			{
				continue;
			}
			float length = 0f;
			Vector3[] corners = path.corners;
			for (int i = 1; i < corners.Length; i++)
			{
				length += Vector3.Distance(corners[i - 1], corners[i]);
			}
			if (length < bestLength)
			{
				bestLength = length;
				best = enemy;
			}
		}
		return best;
	}

	// Set off early by enemy fire (EnemyDanger.PanicShotFired). False: not out (already gone).
	public bool ShootDown()
	{
		if (!base.gameObject.activeInHierarchy || !s_Active.Contains(this))
		{
			return false;
		}
		Detonate();
		return true;
	}

	private void Detonate()
	{
		if (m_Explosion != null && Mission.Instance != null)
		{
			Explosion explosion = Mission.Instance.ExplosionCache.Get(m_Explosion, base.transform.position + m_ExplosionOffset, base.transform.rotation);
			if (explosion != null)
			{
				explosion.causer = m_Owner;
				if (m_Damage > 0f)
				{
					explosion.damage = m_Damage;
				}
			}
		}
		Despawn();
	}

	private void Despawn()
	{
		StopMoving();
		if (m_Audio != null)
		{
			m_Audio.Stop();
		}
		if (m_Agent != null)
		{
			m_Agent.enabled = false;
		}
		m_Target = null;
		m_Armed = false;
		s_Active.Remove(this);
		if (!s_Free.Contains(this))
		{
			s_Free.Add(this);
		}
		base.gameObject.SetActive(false);
	}

	private void StopMoving()
	{
		if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh)
		{
			m_Agent.ResetPath();
		}
		PlayIdle();
	}

	private void PlayMove()
	{
		if (m_Animation != null && m_MoveAnim != null && !m_Animation.IsPlaying(m_MoveAnim.name))
		{
			m_Animation.CrossFade(m_MoveAnim.name);
		}
		if (m_Audio != null && m_MoveSound != null && !m_Audio.isPlaying)
		{
			m_Audio.Play();
		}
	}

	private void PlayIdle()
	{
		if (m_Animation != null && m_MoveAnim != null)
		{
			m_Animation.Stop(m_MoveAnim.name);
		}
		if (m_Audio != null && m_Audio.isPlaying && m_Audio.clip == m_MoveSound)
		{
			m_Audio.Stop();
		}
	}
}
