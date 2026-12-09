#define DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

[AddComponentMenu("Enemies/Mongo/Main")]
[RequireComponent(typeof(MongoWeapons))]
public class MongoMain : Agent, IGameZoneControledObject, IBossHealth, IHitZoneOwner
{
	[Serializable]
	public class SpawningWave
	{
		internal enum E_State
		{
			Inactive = 0,
			Active = 1,
			InProgress = 2,
			Done = 3
		}

		internal E_State m_State;

		private string m_Event;

		private GameEvents.E_State m_EventState;

		public SpawnZoneOnEvent m_SpawnZone;

		private string m_DoneEvent;

		private GameEvents.E_State m_DoneEventState;

		public bool isReadyForUse
		{
			get
			{
				return m_State == E_State.Active;
			}
		}

		public bool isInProgress
		{
			get
			{
				return m_State == E_State.InProgress;
			}
		}

		public bool isDone
		{
			get
			{
				return m_State == E_State.Done;
			}
		}

		public void Prepare()
		{
			DebugUtils.Assert(m_SpawnZone.GameEvents.Count == 1);
			m_Event = m_SpawnZone.GameEvents[0].Name;
			m_EventState = m_SpawnZone.GameEvents[0].State;
			DebugUtils.Assert(m_SpawnZone.GameEventsToSend.Count == 1);
			DebugUtils.Assert(m_SpawnZone.GameEventsToSend[0].Delay == 0f);
			m_DoneEvent = m_SpawnZone.GameEventsToSend[0].Name;
			m_DoneEventState = m_SpawnZone.GameEventsToSend[0].State;
		}

		public void Init()
		{
			GameBlackboard.Instance.GameEvents.AddEventChangeHandler(m_DoneEvent, AllEnemiesAreDeath_EventHandler);
			m_State = E_State.Active;
		}

		public void Reset()
		{
			m_SpawnZone.Reset();
			m_State = E_State.Active;
		}

		public void DeInit()
		{
			if (m_State != E_State.Inactive)
			{
				GameBlackboard.Instance.GameEvents.RemoveEventChangeHandler(m_DoneEvent, AllEnemiesAreDeath_EventHandler);
				m_State = E_State.Inactive;
			}
		}

		public void Activate_SpawnZone()
		{
			GameBlackboard.Instance.GameEvents.Update(m_Event, m_EventState);
			m_State = E_State.InProgress;
		}

		public void AllEnemiesAreDeath_EventHandler(string name, GameEvents.E_State state)
		{
			if (m_DoneEventState == state || m_State == E_State.InProgress)
			{
				m_State = E_State.Done;
			}
		}
	}

	// Boss waves (added): between boss phases the boss stops attacking, can't be hurt and taunts
	// while the player clears a set of enemies. A wave is a list of steps run in order; each step
	// starts one spawn zone (a SpawnZoneOnEvent with no events of its own, so only the boss starts it).
	[Serializable]
	public class BossWaveStep
	{
		public SpawnZoneBase m_SpawnZone;

		// Seconds after the previous step before this one spawns
		public float m_Delay;

		// On: the next step waits until this step's enemies are all dead (e.g. spiders and drones
		// once the Shielders are down). Off: the next step follows straight away, so the two groups
		// fight together (e.g. mutants alongside the Shielders).
		public bool m_WaitUntilCleared = true;
	}

	[Serializable]
	public class BossWave
	{
		public List<BossWaveStep> m_Steps = new List<BossWaveStep>();

		public bool isUsed
		{
			get
			{
				foreach (BossWaveStep step in m_Steps)
				{
					if (step != null && step.m_SpawnZone != null)
					{
						return true;
					}
				}
				return false;
			}
		}
	}

	[Serializable]
	public class AnimInfo
	{
		public AnimationClip Spawn;

		public AnimationClip Idle;

		public AnimationClip Howling;

		public AnimationClip Damage;

		public AnimationClip GunFire;

		public AnimationClip GrenadeLaunch;

		public AnimationClip RocketLaunch;

		public AnimationClip Destroy;
	}

	[Serializable]
	public class AudioInfo
	{
		public AudioClip SpawnSpeech;

		public AudioClip[] IdleSpeeches;

		public AudioClip HowlingSpeech;

		public AudioClip DamageSpeech;

		public AudioClip GunFireSpeech;

		public AudioClip GrenadeLaunchSpeech;

		public AudioClip RocketLaunchSpeech;

		public AudioClip DeathSpeech;

		// Shuffled order (added): every line plays once before any repeats, and a new round never
		// starts with the line that ended the last one, so he doesn't say the same thing twice running.
		[NonSerialized]
		private List<int> m_IdleOrder = new List<int>();

		[NonSerialized]
		private int m_LastIdle = -1;

		public AudioClip IdleSpeechRandom
		{
			get
			{
				if (IdleSpeeches == null || IdleSpeeches.Length == 0)
				{
					return null;
				}
				if (m_IdleOrder == null)
				{
					m_IdleOrder = new List<int>();
				}
				if (m_IdleOrder.Count == 0)
				{
					for (int i = 0; i < IdleSpeeches.Length; i++)
					{
						m_IdleOrder.Add(i);
					}
					for (int i = m_IdleOrder.Count - 1; i > 0; i--)
					{
						int j = Random.Range(0, i + 1);
						int swap = m_IdleOrder[i];
						m_IdleOrder[i] = m_IdleOrder[j];
						m_IdleOrder[j] = swap;
					}
					if (m_IdleOrder.Count > 1 && m_IdleOrder[0] == m_LastIdle)
					{
						int swap = m_IdleOrder[0];
						m_IdleOrder[0] = m_IdleOrder[m_IdleOrder.Count - 1];
						m_IdleOrder[m_IdleOrder.Count - 1] = swap;
					}
				}
				m_LastIdle = m_IdleOrder[0];
				m_IdleOrder.RemoveAt(0);
				return IdleSpeeches[m_LastIdle];
			}
		}
	}

	private int m_CurrentBossFightPhase = -1;

	private float m_DefaultHitPoints;

	public float m_HitPoints = 1000f;

	public float m_2ndPhaseHitPoints = 500f;

	public float m_MinWaitTimeInPhase1 = 5f;

	public float m_MinWaitTimeInPhase2 = 5f;

	public float m_MaxWaitTimeInPhase1 = 10f;

	public float m_MaxWaitTimeInPhase2 = 10f;

	// Phase 3 (added): below this health it fires two weapons at once with short pauses. Its
	// reinforcements come from the phase 2 waves.
	public float m_3rdPhaseHitPoints = 250f;

	public float m_MinWaitTimeInPhase3 = 2f;

	public float m_MaxWaitTimeInPhase3 = 5f;

	// Death explosions (added): m_DestroyParticles was never filled in, so the boss died with no
	// explosions. These go off around its body during the death animation (no damage).
	public Explosion m_DeathExplosion;

	public int m_DeathExplosionCount = 7;

	// Arena mines (added): mines placed in the arena under this game zone, kept off until the boss
	// reaches that phase, then switched on when it roars into it, to close off parts of the floor.
	public Mine[] m_Phase2Mines = new Mine[0];

	public Mine[] m_Phase3Mines = new Mine[0];

	// Boss waves (added). Wave A runs between phases 1 and 2, wave B between phases 2 and 3. When
	// either is set up, the old reinforcement waves (m_Phase1_Waves/m_Phase2_Waves) are no longer
	// sent during the boss phases.
	public BossWave m_WaveA = new BossWave();

	public BossWave m_WaveB = new BossWave();

	// Phase 3 pressure: these zones (e.g. mutants on the balconies) are sent one after another
	// during phase 3, the next only once the last is dead.
	public SpawnZoneBase[] m_Phase3Reinforcements = new SpawnZoneBase[0];

	public float m_Phase3ReinforcementDelay = 6f;

	// Taunts while a wave is on (from m_Speeches.IdleSpeeches)
	public float m_WaveTauntMinInterval = 7f;

	public float m_WaveTauntMaxInterval = 12f;

	// Played (at most every 0.35 s) when the player shoots the boss while it can't be hurt
	public AudioClip m_InvulnerableHitSound;

	// Ammo from enemies sent by the boss: chance each one drops a clip for whichever of the player's
	// weapons is lowest, so the player needn't leave the fight to find a box.
	[Range(0f, 1f)]
	public float m_WaveAmmoDropChance = 1f;

	// Checkpoints within the fight (added): saved as wave A starts, as wave B starts, and once wave B
	// is cleared. Restarting from one puts the player back at the zone's spawn point and the boss
	// resumes from that stage (he still plays his spawn animation first).
	public bool m_StageCheckpoints = true;

	private const int StageStart = 0;

	private const int StageWaveA = 1;

	private const int StageWaveB = 2;

	private const int StagePhase3 = 3;

	private int m_ResumeStage;

	// Breakers (MongoWeapons): staggered with the heart open after the breakers were cleared early
	private bool m_Staggered;

	public bool IsStaggered
	{
		get
		{
			return m_Staggered;
		}
	}

	public int BossPhase
	{
		get
		{
			return m_CurrentBossFightPhase;
		}
	}

	private bool m_Invulnerable;

	private float m_LastInvulnerableHitSound;

	private float m_PendingWaveHitPoints = -1f;

	private readonly List<Agent> m_TrackedWaveEnemies = new List<Agent>();

	private readonly List<SpawnZoneBase> m_TrackedZones = new List<SpawnZoneBase>();

	private bool usesBossWaves
	{
		get
		{
			return m_WaveA.isUsed || m_WaveB.isUsed;
		}
	}

	public bool m_TestAnims;

	public AnimInfo m_AnimInfo;

	private Animation m_Animations;

	private Transform m_AnimMixinRoot;

	public AudioInfo m_Speeches;

	private AudioSource m_Audio;

	private int m_CurrentWave;

	private int m_CurrentWavePhase;

	public List<SpawningWave> m_Phase1_Waves = new List<SpawningWave>();

	public List<SpawningWave> m_Phase2_Waves = new List<SpawningWave>();

	public GameEvent m_DeathEvent;

	public ParticleSystem[] m_DestroyParticles;

	private float m_DamageAnimStartTime;

	private MongoWeapons m_WeaponComp;

	private Transform m_DZHearth;

	private Transform m_DZHowling;

	private bool isPlayingHowlingAnim
	{
		get
		{
			return m_Animations.IsPlaying(m_AnimInfo.Howling.name);
		}
	}

	private bool isPlayingDamageAnim
	{
		get
		{
			return m_Animations.IsPlaying(m_AnimInfo.Damage.name);
		}
	}

	public override bool IsPlayer
	{
		get
		{
			return false;
		}
	}

	public override bool IsAlive
	{
		get
		{
			return m_HitPoints > 0f;
		}
	}

	public override bool IsVisible
	{
		get
		{
			return true;
		}
	}

	public override bool IsInvulnerable
	{
		get
		{
			return m_Invulnerable;
		}
	}

	public override bool IsInCover
	{
		get
		{
			return false;
		}
	}

	public override Vector3 ChestPosition
	{
		get
		{
			return GetTargetPosForAutoAim();
		}
	}

	public override bool IsEnteringToCover
	{
		get
		{
			return false;
		}
	}

	public override float HealthPercent
	{
		get
		{
			return m_HitPoints / m_DefaultHitPoints;
		}
	}

	private void Awake()
	{
		Initialize();
		m_DefaultHitPoints = m_HitPoints;
		m_Animations = base.GetComponent<Animation>();
		CheckObjectValidity();
		SetupAnimations();
		m_Audio = base.GetComponent<AudioSource>();
		m_WeaponComp = GetComponent<MongoWeapons>();
		if (m_WeaponComp == null)
		{
			Debug.LogError("Neccessary script missing - MongoWeapons");
		}
		GameZone firstComponentUpward = base.gameObject.GetFirstComponentUpward<GameZone>();
		firstComponentUpward.RegisterControllableObject(this);
		foreach (SpawningWave phase1_Wave in m_Phase1_Waves)
		{
			phase1_Wave.Prepare();
		}
		foreach (SpawningWave phase2_Wave in m_Phase2_Waves)
		{
			phase2_Wave.Prepare();
		}
		m_DZHearth = base.transform.Find("mover/pelvis/Hearth");
		m_DZHowling = base.transform.Find("mover/pelvis/body/head/howling");
		base.gameObject.SetActiveRecursively(false);
	}

	private void Start()
	{
		if (m_DeathEvent.Name != string.Empty && !GameBlackboard.Instance.GameEvents.Exist(m_DeathEvent.Name))
		{
			Debug.LogError("MongoMain :: Death event is not registered in GlobalBlackboard");
			Debug.LogError("MongoMain :: Please add event " + m_DeathEvent.Name + " into Mission.GlobalBlackboard");
			m_DeathEvent = null;
		}
	}

	private void Update()
	{
	}

	public void Enable()
	{
		foreach (SpawningWave phase1_Wave in m_Phase1_Waves)
		{
			phase1_Wave.Init();
		}
		foreach (SpawningWave phase2_Wave in m_Phase2_Waves)
		{
			phase2_Wave.Init();
		}
		m_WeaponComp.enabled = false;
		m_DamageAnimStartTime = 0f;
		m_CurrentBossFightPhase = 0;
		m_CurrentWave = 0;
		m_CurrentWavePhase = 0;
		m_HitPoints = m_DefaultHitPoints;
		m_Invulnerable = false;
		m_Staggered = false;
		m_PendingWaveHitPoints = m_WaveA.isUsed ? m_2ndPhaseHitPoints : (m_WaveB.isUsed ? m_3rdPhaseHitPoints : -1f);
		ResetBossWaveZones();
		m_ResumeStage = SavedStage();
		if (m_ResumeStage == StageWaveA)
		{
			m_HitPoints = m_2ndPhaseHitPoints;
			m_PendingWaveHitPoints = -1f;
			m_Invulnerable = true; // the wave is about to start
		}
		else if (m_ResumeStage == StageWaveB)
		{
			m_HitPoints = m_3rdPhaseHitPoints;
			m_PendingWaveHitPoints = -1f;
			m_Invulnerable = true;
		}
		else if (m_ResumeStage == StagePhase3)
		{
			m_HitPoints = m_3rdPhaseHitPoints;
			m_PendingWaveHitPoints = -1f;
		}

		m_Animations.Stop();
		m_Animations.playAutomatically = false;
		m_AnimInfo.Spawn.SampleAnimation(base.gameObject, 0.01f);
		base.gameObject.SetActiveRecursively(true);
		GameZone firstComponentUpward = base.gameObject.GetFirstComponentUpward<GameZone>();
		firstComponentUpward.AddEnemy(this);
		StartCoroutine(UpdateState());
	}

	public void Disable()
	{
		foreach (SpawningWave phase1_Wave in m_Phase1_Waves)
		{
			phase1_Wave.DeInit();
		}
		foreach (SpawningWave phase2_Wave in m_Phase2_Waves)
		{
			phase2_Wave.DeInit();
		}
		m_Audio.Stop();
		m_Animations.Stop();
		m_Animations.playAutomatically = false;
		m_WeaponComp.enabled = false;
		m_HitPoints = 0f;
		m_Invulnerable = false;
		m_Staggered = false;
		m_TrackedWaveEnemies.Clear();
		m_TrackedZones.Clear();
		StopAllCoroutines();
		CancelInvoke();
		base.gameObject.SetActiveRecursively(false);
	}

	public void Reset()
	{
		Disable();
		Enable();
	}

	private void Activate(SpawnPoint spawn)
	{
	}

	private void Deactivate()
	{
	}

	public void OnProjectileHit(Projectile inProjectile, HitZone inHitZone)
	{
		if (IsAlive && base.enabled && base.gameObject.active)
		{
			float inDamage = inProjectile.Damage * inHitZone.DamageModifier;
			TakeDamage(inProjectile.Agent, inDamage, inHitZone);
		}
	}

	public void OnReceiveRangeDamage(float inDamage, HitZone inHitZone)
	{
		if (IsAlive && base.enabled && base.gameObject.active)
		{
			float inDamage2 = inDamage * inHitZone.DamageModifier;
			TakeDamage(null, inDamage2, inHitZone);
		}
	}

	internal void TakeDamage(Agent inAttacker, float inDamage, HitZone inHitZone)
	{
		DebugUtils.Assert(IsAlive && base.enabled && base.gameObject.active);
		if (m_Invulnerable)
		{
			PlayInvulnerableHit();
			return;
		}
		m_HitPoints -= inDamage;
		if (m_PendingWaveHitPoints > 0f && m_HitPoints <= m_PendingWaveHitPoints)
		{
			// A wave is due here: stop at the threshold so a burst can't skip it (or kill him early)
			m_HitPoints = m_PendingWaveHitPoints;
			m_Invulnerable = true;
			return;
		}
		if (m_HitPoints < 0f)
		{
			StopAllCoroutines();
			CancelInvoke();
			StartCoroutine(Death());
		}
		else if (isPlayingHowlingAnim && inHitZone.name == "howling" && Time.timeSinceLevelLoad - m_DamageAnimStartTime > 1f && !m_Animations[m_AnimInfo.Damage.name].enabled)
		{
			m_DamageAnimStartTime = Time.timeSinceLevelLoad;
			StartCoroutine(PlayDamage());
		}
	}

	private Vector3 GetTargetPosForAutoAim()
	{
		if (isPlayingDamageAnim)
		{
			return m_DZHearth.position;
		}
		Vector3 breaker;
		if (m_WeaponComp != null && m_WeaponComp.TryGetAimBreaker(out breaker))
		{
			return breaker; // a live breaker, the one nearest the centre of the view
		}
		return m_DZHowling.position;
	}

	// The breakers were cleared after he'd started firing: the attack just stops
	public void BreakerCancelled()
	{
		if (!IsAlive || m_Staggered || isPlayingDamageAnim)
		{
			return;
		}
		m_Animations.CrossFadeQueued(m_AnimInfo.Idle.name, 0.3f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
	}

	// The breakers were cleared before he fired: he staggers with the heart open, for a share of the
	// usual window (the damage animation is cut short, then he recovers)
	public void BreakerStagger(float windowScale)
	{
		if (!IsAlive || m_Staggered)
		{
			return;
		}
		StartCoroutine(BreakerHeartWindow(windowScale));
	}

	private IEnumerator BreakerHeartWindow(float windowScale)
	{
		m_Staggered = true;
		m_DamageAnimStartTime = Time.timeSinceLevelLoad;
		if (m_Speeches.DamageSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.DamageSpeech);
		}
		string damage = m_AnimInfo.Damage.name;
		m_Animations.CrossFadeQueued(damage, 0.3f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
		yield return new WaitForSeconds(Mathf.Max(0.5f, m_Animations[damage].length * Mathf.Clamp01(windowScale)));
		if (IsAlive)
		{
			m_Animations.CrossFadeQueued(m_AnimInfo.Idle.name, 0.3f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
		}
		m_Staggered = false;
	}

	public void GunFireStart()
	{
		StartCoroutine(PlayGunFire());
	}

	public void GrenadeLaunchStart()
	{
		StartCoroutine(PlayGrenadeLaunch());
	}

	public void RocketLaunchStart()
	{
		StartCoroutine(PlayRocketLaunch());
	}

	private IEnumerator UpdateState()
	{
		if (m_TestAnims)
		{
			yield return StartCoroutine(TestAnims());
			yield break;
		}
		// The game zone switches every mine in it on as it starts; the arena's wait for their phase
		yield return null;
		SetMines(m_Phase2Mines, false);
		SetMines(m_Phase3Mines, false);
		if (m_ResumeStage != StageStart)
		{
			// The zone saved over the checkpoint (without the stage) as it started; put it back. Done
			// here, not in Enable: a restart resets the boss (Enable, then Disable at once) while the
			// dead player is parked under the level, and a save then would record that.
			SaveCheckpoint(m_ResumeStage, false);
		}
		yield return StartCoroutine(Spawn());
		int stage = m_ResumeStage;
		if (stage == StageStart)
		{
			yield return StartCoroutine(Phase_1());
		}
		if (stage <= StageWaveA)
		{
			yield return StartCoroutine(RunBossWave(m_WaveA, m_WaveB.isUsed ? m_3rdPhaseHitPoints : -1f, StageWaveA, StageStart));
			yield return StartCoroutine(Phase_2());
		}
		else
		{
			m_CurrentBossFightPhase = 2; // resuming after phase 2: its mines are already down
			SetMines(m_Phase2Mines, true);
		}
		bool roared = false;
		if (stage <= StageWaveB)
		{
			roared = m_WaveB.isUsed;
			yield return StartCoroutine(RunBossWave(m_WaveB, -1f, StageWaveB, StagePhase3));
		}
		yield return StartCoroutine(Phase_3(!roared));
		yield return StartCoroutine(Death());
	}

	private IEnumerator Spawn()
	{
		m_WeaponComp.enabled = true;
		yield return StartCoroutine(PlaySpawn());
		m_Animations.CrossFadeQueued(m_AnimInfo.Idle.name, 0.3f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
		yield return StartCoroutine(SpawnReinforcementPhase(false));
	}

	private IEnumerator Phase_1()
	{
		m_CurrentBossFightPhase = 1;
		if (m_WeaponComp.IsFireing())
		{
			Debug.LogError("It is imposible weapon can't run in this moment");
		}
		m_CurrentWave = 0;
		while (m_HitPoints > m_2ndPhaseHitPoints)
		{
			yield return StartCoroutine(Fight_Phase_1());
			yield return StartCoroutine(NoFight(m_2ndPhaseHitPoints, m_MinWaitTimeInPhase1, m_MaxWaitTimeInPhase1));
		}
	}

	private IEnumerator Phase_2()
	{
		m_CurrentBossFightPhase = 2;
		SetMines(m_Phase2Mines, true);
		if (m_WeaponComp.IsFireing())
		{
			Debug.LogError("It is imposible weapon can't run in this moment");
		}
		m_CurrentWave = 0;
		while (m_HitPoints > m_3rdPhaseHitPoints)
		{
			yield return StartCoroutine(Fight_Phase_2());
			yield return StartCoroutine(NoFight(m_3rdPhaseHitPoints, m_MinWaitTimeInPhase2, m_MaxWaitTimeInPhase2));
		}
	}

	private IEnumerator Phase_3(bool roar)
	{
		m_CurrentBossFightPhase = 3;
		SetMines(m_Phase3Mines, true);
		if (roar)
		{
			yield return StartCoroutine(PlayHowling()); // a roar to mark the change
		}
		if (m_Phase3Reinforcements != null && m_Phase3Reinforcements.Length > 0)
		{
			StartCoroutine(Phase3Reinforcements());
		}
		while (m_HitPoints > 0f)
		{
			m_WeaponComp.Phase3_StartFire();
			while (m_HitPoints > 0f && m_WeaponComp.IsFireing())
			{
				yield return new WaitForSeconds(0.5f);
			}
			yield return StartCoroutine(NoFight(0f, m_MinWaitTimeInPhase3, m_MaxWaitTimeInPhase3));
		}
	}

	private IEnumerator Fight_Phase_1()
	{
		if (m_WeaponComp.IsFireing())
		{
			Debug.LogError("It is imposible weapon can't run in this moment");
		}
		m_WeaponComp.Phase1_StartFire();
		while (m_HitPoints > m_2ndPhaseHitPoints && m_WeaponComp.IsFireing())
		{
			yield return new WaitForSeconds(0.5f);
		}
	}

	private IEnumerator Fight_Phase_2()
	{
		if (m_WeaponComp.IsFireing())
		{
			Debug.LogError("It is imposible weapon can't run in this moment");
		}
		m_WeaponComp.Phase2_StartFire();
		while (m_HitPoints > m_3rdPhaseHitPoints && m_WeaponComp.IsFireing())
		{
			yield return new WaitForSeconds(0.5f);
		}
	}

	private IEnumerator NoFight(float inHealthCheck, float inMinTime, float inMaxTime)
	{
		float endTimeMax = Time.timeSinceLevelLoad + inMaxTime;
		float endTimeMin = Time.timeSinceLevelLoad + inMinTime;
		if (Random.Range(0, 100) < 30 && !IsInvoking("PlayIdleSound"))
		{
			Invoke("PlayIdleSound", Random.Range(3.5f, 56.5f));
		}
		if (usesBossWaves)
		{
			yield return StartCoroutine(SpawnReinforcementPhase(false)); // the roar (heart window) only
		}
		else if (CanSpawnReinforcement())
		{
			yield return StartCoroutine(SpawnReinforcementPhase(true));
			SpawningWave wave = GetCurrentSpawningWave();
			while (m_HitPoints > inHealthCheck && !wave.isDone && endTimeMax > Time.timeSinceLevelLoad)
			{
				yield return new WaitForSeconds(0.5f);
			}
		}
		else
		{
			yield return StartCoroutine(SpawnReinforcementPhase(false));
		}
		while (m_HitPoints > inHealthCheck && endTimeMin > Time.timeSinceLevelLoad)
		{
			yield return new WaitForSeconds(0.5f);
		}
		CancelInvoke("PlayIdleSound");
	}

	private IEnumerator SpawnReinforcementPhase(bool inReinforcement)
	{
		while (m_Staggered)
		{
			yield return new WaitForSeconds(0.1f); // let a breaker stagger (heart window) play out first
		}
		yield return StartCoroutine(PlayHowling());
		if (inReinforcement && !usesBossWaves)
		{
			SpawnReinforcement();
		}
		while (isPlayingDamageAnim)
		{
			yield return new WaitForSeconds(0.5f);
		}
	}

	private IEnumerator Death()
	{
		m_WeaponComp.enabled = false;
		m_CurrentBossFightPhase = 4;
		m_Invulnerable = false;
		m_TrackedWaveEnemies.Clear();
		m_TrackedZones.Clear();
		StartCoroutine(DeathExplosions());
		SetMines(m_Phase2Mines, false);
		SetMines(m_Phase3Mines, false);
		if (m_DeathEvent != null)
		{
			Mission.Instance.SendGameEvent(m_DeathEvent);
		}
		if ((bool)Mission.Instance && (bool)Mission.Instance.CurrentGameZone)
		{
			Mission.Instance.CurrentGameZone.CleanAllEnamies();
		}
		yield return StartCoroutine(PlayDeath());
		base.gameObject.SetActiveRecursively(false);
	}

	// ---- Boss waves -------------------------------------------------------------------------

	private IEnumerator RunBossWave(BossWave wave, float nextWaveHitPoints, int startCheckpoint, int clearedCheckpoint)
	{
		if (wave == null || !wave.isUsed)
		{
			yield break;
		}
		m_Invulnerable = true;
		SaveCheckpoint(startCheckpoint, true);
		m_PendingWaveHitPoints = -1f;
		CancelInvoke("PlayIdleSound");
		// Let the current attack finish (he can't be hurt meanwhile), then stand down
		float stopBy = Time.timeSinceLevelLoad + 4f;
		while (m_WeaponComp.IsFireing() && Time.timeSinceLevelLoad < stopBy)
		{
			yield return new WaitForSeconds(0.25f);
		}
		m_WeaponComp.StopFireing();
		while (isPlayingDamageAnim)
		{
			yield return new WaitForSeconds(0.25f);
		}
		yield return StartCoroutine(PlayHowling()); // calls them in
		m_Animations.CrossFadeQueued(m_AnimInfo.Idle.name, 0.3f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
		Coroutine taunts = StartCoroutine(WaveTaunts());
		foreach (BossWaveStep step in wave.m_Steps)
		{
			if (step == null || step.m_SpawnZone == null)
			{
				continue;
			}
			if (step.m_Delay > 0f)
			{
				yield return new WaitForSeconds(step.m_Delay);
			}
			StartZone(step.m_SpawnZone);
			if (step.m_WaitUntilCleared)
			{
				while (!step.m_SpawnZone.IsCleared)
				{
					yield return new WaitForSeconds(0.25f);
				}
			}
		}
		// Every group must be dead before the boss carries on
		foreach (BossWaveStep step in wave.m_Steps)
		{
			while (step != null && step.m_SpawnZone != null && !step.m_SpawnZone.IsCleared)
			{
				yield return new WaitForSeconds(0.25f);
			}
		}
		StopCoroutine(taunts);
		if (clearedCheckpoint != StageStart)
		{
			SaveCheckpoint(clearedCheckpoint, true);
		}
		yield return new WaitForSeconds(1.5f);
		m_PendingWaveHitPoints = nextWaveHitPoints;
		yield return StartCoroutine(PlayHowling()); // back to the fight
		m_Animations.CrossFadeQueued(m_AnimInfo.Idle.name, 0.3f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
		m_Invulnerable = false;
	}

	private static string StageKey()
	{
		return string.Concat(Game.Instance.GameType, "BossStage");
	}

	// The stage to resume from: only from a save for this level and this zone that carries one
	private int SavedStage()
	{
		if (!m_StageCheckpoints || Game.Instance == null || Mission.Instance == null)
		{
			return StageStart;
		}
		DictionaryFile save = Game.Instance.Save_LoadedFile;
		if (save == null || !save.HasKey(StageKey()))
		{
			return StageStart;
		}
		if (save.GetString(string.Concat(Game.Instance.GameType, "Level"), string.Empty) != Application.loadedLevelName || save.GetInt(string.Concat(Game.Instance.GameType, "GameZone"), -1) != Mission.Instance.GameZoneIndex)
		{
			return StageStart;
		}
		int stage = save.GetInt(StageKey(), StageStart);
		// Only stages whose waves are set up (otherwise start over)
		if ((stage == StageWaveA && !m_WaveA.isUsed) || ((stage == StageWaveB || stage == StagePhase3) && !m_WaveB.isUsed))
		{
			return StageStart;
		}
		return Mathf.Clamp(stage, StageStart, StagePhase3);
	}

	// Writes the same save a game zone does on entry, plus the boss stage
	private void SaveCheckpoint(int stage, bool showMessage)
	{
		if (!m_StageCheckpoints || stage == StageStart || Game.Instance == null || Mission.Instance == null || !IsAlive)
		{
			return;
		}
		try
		{
			DictionaryFile df = new DictionaryFile();
			Game.Instance.Save_Save(ref df);
			Mission.Instance.Save_Save(ref df);
			df.SetInt(StageKey(), stage);
			df.Save(Game.Instance.GetSaveFileName());
		}
		catch (Exception e)
		{
			Debug.LogWarning("MongoMain: couldn't save the boss checkpoint: " + e.Message);
			return;
		}
		if (showMessage && GuiHUD.Instance != null)
		{
			GuiHUD.Instance.ShowMessageTimed(GuiHUD.E_HudMessageType.E_002_Checkpoint, GuiHUD.InfoMessageTime);
		}
	}

	private IEnumerator WaveTaunts()
	{
		yield return new WaitForSeconds(Random.Range(2f, 4f));
		while (m_Invulnerable && IsAlive)
		{
			if (!m_Audio.isPlaying)
			{
				PlayIdleSound();
			}
			yield return new WaitForSeconds(Random.Range(m_WaveTauntMinInterval, m_WaveTauntMaxInterval));
		}
	}

	private IEnumerator Phase3Reinforcements()
	{
		int next = 0;
		while (IsAlive && m_CurrentBossFightPhase == 3)
		{
			yield return new WaitForSeconds(m_Phase3ReinforcementDelay);
			SpawnZoneBase zone = m_Phase3Reinforcements[next % m_Phase3Reinforcements.Length];
			next++;
			if (zone == null)
			{
				continue;
			}
			zone.Reset();
			StartZone(zone);
			while (IsAlive && !zone.IsCleared)
			{
				yield return new WaitForSeconds(0.5f);
			}
		}
	}

	private void StartZone(SpawnZoneBase zone)
	{
		if (!zone.gameObject.activeInHierarchy)
		{
			zone.Enable();
		}
		if (!zone.StartSpawnNow())
		{
			Debug.LogWarning("MongoMain: spawn zone " + zone.name + " was already started");
		}
		if (!m_TrackedZones.Contains(zone))
		{
			m_TrackedZones.Add(zone);
		}
		if (m_TrackedZones.Count == 1)
		{
			StartCoroutine(TrackWaveEnemies());
		}
	}

	private void ResetBossWaveZones()
	{
		foreach (BossWave wave in new BossWave[] { m_WaveA, m_WaveB })
		{
			foreach (BossWaveStep step in wave.m_Steps)
			{
				if (step != null && step.m_SpawnZone != null)
				{
					step.m_SpawnZone.Reset();
				}
			}
		}
		if (m_Phase3Reinforcements != null)
		{
			foreach (SpawnZoneBase zone in m_Phase3Reinforcements)
			{
				if (zone != null)
				{
					zone.Reset();
				}
			}
		}
		m_TrackedWaveEnemies.Clear();
		m_TrackedZones.Clear();
	}

	// Watches the enemies the boss sent and drops ammo where each one dies
	private IEnumerator TrackWaveEnemies()
	{
		while (IsAlive && m_TrackedZones.Count > 0)
		{
			foreach (SpawnZoneBase zone in m_TrackedZones)
			{
				for (int i = 0; i < zone.GetEnemyCount(); i++)
				{
					Agent enemy = zone.GetEnemy(i);
					if (enemy != null && enemy.IsAlive && !m_TrackedWaveEnemies.Contains(enemy))
					{
						m_TrackedWaveEnemies.Add(enemy);
					}
				}
			}
			for (int j = m_TrackedWaveEnemies.Count - 1; j >= 0; j--)
			{
				Agent enemy = m_TrackedWaveEnemies[j];
				if (enemy == null)
				{
					m_TrackedWaveEnemies.RemoveAt(j);
				}
				else if (!enemy.IsAlive)
				{
					m_TrackedWaveEnemies.RemoveAt(j);
					if (Random.value < m_WaveAmmoDropChance)
					{
						DropAmmoFor(enemy.Position);
					}
				}
			}
			yield return new WaitForSeconds(0.2f);
		}
	}

	private void DropAmmoFor(Vector3 where)
	{
		if (Player.Instance == null || Player.Instance.Owner == null || Mission.Instance == null || Mission.Instance.CurrentGameZone == null || WeaponManager.Instance == null)
		{
			return;
		}
		ComponentWeapons weapons = Player.Instance.Owner.WeaponComponent;
		if (weapons == null || weapons.Weapons == null)
		{
			return;
		}
		// The weapon with the least ammo left (as a share of what it holds)
		E_WeaponType best = E_WeaponType.None;
		float lowest = 2f;
		foreach (KeyValuePair<E_WeaponType, WeaponBase> pair in weapons.Weapons)
		{
			WeaponBase weapon = pair.Value;
			if (weapon == null || weapon.IsFull || weapon.MaxAmmoInWeapon <= 0 || !WeaponManager.Instance.HasAmmo(pair.Key))
			{
				continue;
			}
			float share = (float)weapon.WeaponAmmo / weapon.MaxAmmoInWeapon;
			if (share < lowest)
			{
				lowest = share;
				best = pair.Key;
			}
		}
		if (best == E_WeaponType.None)
		{
			return; // everything full
		}
		// On the walkable floor below (drones die in the air), where the player can reach it
		UnityEngine.AI.NavMeshHit hit;
		int flyer = UnityEngine.AI.NavMesh.GetAreaFromName("Flyer");
		int mask = (flyer >= 0) ? ~(1 << flyer) : UnityEngine.AI.NavMesh.AllAreas;
		if (UnityEngine.AI.NavMesh.SamplePosition(where, out hit, 6f, mask))
		{
			where = hit.position;
		}
		Mission.Instance.CurrentGameZone.RegisterDroppedAmmoClip(best, where + Vector3.up * 0.7f);
	}

	private void PlayInvulnerableHit()
	{
		if (m_InvulnerableHitSound != null && Time.timeSinceLevelLoad - m_LastInvulnerableHitSound > 0.35f)
		{
			m_LastInvulnerableHitSound = Time.timeSinceLevelLoad;
			m_Audio.PlayOneShot(m_InvulnerableHitSound, 0.6f);
		}
	}

	private static void SetMines(Mine[] mines, bool on)
	{
		if (mines == null)
		{
			return;
		}
		foreach (Mine mine in mines)
		{
			if (mine == null)
			{
				continue;
			}
			if (on)
			{
				mine.Enable();
			}
			else
			{
				mine.Disable();
			}
		}
	}

	private IEnumerator DeathExplosions()
	{
		if (m_DeathExplosion == null || Mission.Instance == null)
		{
			yield break;
		}
		Transform[] around = { m_DZHearth, m_DZHowling, base.transform };
		for (int i = 0; i < m_DeathExplosionCount; i++)
		{
			SpawnDeathExplosion(around[i % around.Length], 1.5f);
			yield return new WaitForSeconds(Random.Range(0.2f, 0.5f));
		}
	}

	private void SpawnDeathExplosion(Transform at, float spread)
	{
		if (m_DeathExplosion == null || at == null || Mission.Instance == null)
		{
			return;
		}
		Vector3 position = at.position + Random.insideUnitSphere * spread;
		Explosion explosion = Mission.Instance.ExplosionCache.Get(m_DeathExplosion, position, Quaternion.identity);
		if (explosion != null)
		{
			explosion.damage = 0f; // show only
			explosion.damageRadius = 0f;
		}
	}

	public void AnimNotify_PlayDestroyParticle(int inParticleIndex)
	{
		if ((inParticleIndex >= m_DestroyParticles.Length || m_DestroyParticles[inParticleIndex] == null) && m_DeathExplosion != null)
		{
			SpawnDeathExplosion(m_DZHearth, 0.5f); // the death animation's own cues, now with an explosion
			return;
		}
		if (inParticleIndex < m_DestroyParticles.Length && m_DestroyParticles[inParticleIndex] != null)
		{
			ParticleSystem[] componentsInChildren = m_DestroyParticles[inParticleIndex].GetComponentsInChildren<ParticleSystem>();
			ParticleSystem[] array = componentsInChildren;
			foreach (ParticleSystem particleSystem in array)
			{
				particleSystem.Play();
			}
		}
		else
		{
			Debug.LogError("AnimNotify_PlayDestroyParticle : Destroy particle for index " + inParticleIndex + " is not defined !!");
		}
	}

	private bool CanSpawnReinforcement()
	{
		SpawningWave currentSpawningWave = GetCurrentSpawningWave();
		if (currentSpawningWave == null)
		{
			NextSpawningWave();
			currentSpawningWave = GetCurrentSpawningWave();
		}
		if (currentSpawningWave == null || currentSpawningWave.isInProgress)
		{
			return false;
		}
		if (currentSpawningWave.isDone)
		{
			currentSpawningWave.Reset();
			NextSpawningWave();
			currentSpawningWave = GetCurrentSpawningWave();
		}
		if (currentSpawningWave != null && currentSpawningWave.isReadyForUse)
		{
			return true;
		}
		return false;
	}

	private void SpawnReinforcement()
	{
		SpawningWave currentSpawningWave = GetCurrentSpawningWave();
		currentSpawningWave.Activate_SpawnZone();
	}

	// Phase 3 has no waves of its own: it reuses phase 2's
	private int WavePhase(int fightPhase)
	{
		return (fightPhase > 2) ? 2 : fightPhase;
	}

	private SpawningWave GetCurrentSpawningWave()
	{
		if (m_CurrentWavePhase == 1 && m_CurrentWave < m_Phase1_Waves.Count)
		{
			return m_Phase1_Waves[m_CurrentWave];
		}
		if (m_CurrentWavePhase == 2 && m_CurrentWave < m_Phase2_Waves.Count)
		{
			return m_Phase2_Waves[m_CurrentWave];
		}
		return null;
	}

	private void NextSpawningWave()
	{
		if (WavePhase(m_CurrentBossFightPhase) != m_CurrentWavePhase)
		{
			m_CurrentWavePhase = WavePhase(m_CurrentBossFightPhase);
			m_CurrentWave = 0;
		}
		else if (m_CurrentWavePhase == 1)
		{
			m_CurrentWave = ++m_CurrentWave % m_Phase1_Waves.Count;
		}
		else if (m_CurrentWavePhase == 2)
		{
			m_CurrentWave = ++m_CurrentWave % m_Phase2_Waves.Count;
		}
	}

	private void SetupAnimations()
	{
		m_AnimMixinRoot = base.transform.Find("mover");
		m_Animations[m_AnimInfo.Idle.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.Idle.name].layer = 0;
		m_Animations[m_AnimInfo.Idle.name].wrapMode = WrapMode.Loop;
		m_Animations[m_AnimInfo.Spawn.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.Spawn.name].layer = 1;
		m_Animations[m_AnimInfo.Howling.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.Howling.name].layer = 1;
		m_Animations[m_AnimInfo.Damage.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.Damage.name].layer = 1;
		m_Animations[m_AnimInfo.GunFire.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.GunFire.name].layer = 1;
		m_Animations[m_AnimInfo.GrenadeLaunch.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.GrenadeLaunch.name].layer = 1;
		m_Animations[m_AnimInfo.RocketLaunch.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.RocketLaunch.name].layer = 1;
		m_Animations[m_AnimInfo.Destroy.name].AddMixingTransform(m_AnimMixinRoot);
		m_Animations[m_AnimInfo.Destroy.name].layer = 1;
		m_Animations[m_AnimInfo.Destroy.name].wrapMode = WrapMode.ClampForever;
	}

	private IEnumerator CrossFadeAnim(string inAnimName)
	{
		m_Animations.CrossFadeQueued(inAnimName, 0.3f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
		yield return new WaitForSeconds(m_Animations[inAnimName].length - 0.3f);
	}

	private IEnumerator PlaySpawn()
	{
		if (m_Speeches.SpawnSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.SpawnSpeech);
		}
		m_Animations.Play(m_AnimInfo.Spawn.name);
		yield return new WaitForSeconds(m_Animations[m_AnimInfo.Spawn.name].length - 0.3f);
	}

	private void PlayIdleSound()
	{
		if (m_Speeches.IdleSpeeches.Length > 0)
		{
			m_Audio.PlayOneShot(m_Speeches.IdleSpeechRandom);
		}
	}

	private IEnumerator PlayIdle()
	{
		PlayIdleSound();
		return CrossFadeAnim(m_AnimInfo.Idle.name);
	}

	private IEnumerator PlayHowling()
	{
		if (m_Speeches.HowlingSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.HowlingSpeech);
		}
		return CrossFadeAnim(m_AnimInfo.Howling.name);
	}

	private IEnumerator PlayDamage()
	{
		if (m_Speeches.DamageSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.DamageSpeech);
		}
		return CrossFadeAnim(m_AnimInfo.Damage.name);
	}

	private IEnumerator PlayGunFire()
	{
		if (m_Speeches.GunFireSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.GunFireSpeech);
		}
		return CrossFadeAnim(m_AnimInfo.GunFire.name);
	}

	private IEnumerator PlayGrenadeLaunch()
	{
		if (m_Speeches.GrenadeLaunchSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.GrenadeLaunchSpeech);
		}
		return CrossFadeAnim(m_AnimInfo.GrenadeLaunch.name);
	}

	private IEnumerator PlayRocketLaunch()
	{
		if (m_Speeches.RocketLaunchSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.RocketLaunchSpeech);
		}
		return CrossFadeAnim(m_AnimInfo.RocketLaunch.name);
	}

	private IEnumerator PlayDeath()
	{
		if (m_Speeches.DeathSpeech != null)
		{
			m_Audio.PlayOneShot(m_Speeches.DeathSpeech);
		}
		m_Animations.CrossFadeQueued(m_AnimInfo.Destroy.name, 1f, QueueMode.PlayNow).AddMixingTransform(m_AnimMixinRoot);
		yield return new WaitForSeconds(m_Animations[m_AnimInfo.Destroy.name].length - 0.3f);
	}

	private IEnumerator TestAnims()
	{
		yield return new WaitForSeconds(2f);
		yield return StartCoroutine(PlaySpawn());
		yield return StartCoroutine(PlayIdle());
		yield return StartCoroutine(PlayHowling());
		yield return StartCoroutine(PlayDamage());
		yield return StartCoroutine(PlayGunFire());
		yield return StartCoroutine(PlayGrenadeLaunch());
		yield return StartCoroutine(PlayRocketLaunch());
		yield return StartCoroutine(PlayDeath());
	}

	private bool CheckObjectValidity()
	{
		if (m_Animations == null)
		{
			Debug.LogError("MongoMain : Missing animation component !!!");
			return false;
		}
		if (m_AnimInfo.Spawn == null || m_Animations[m_AnimInfo.Spawn.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'spawn' !!!");
			return false;
		}
		if (m_AnimInfo.Idle == null || m_Animations[m_AnimInfo.Idle.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'idle' !!!");
			return false;
		}
		if (m_AnimInfo.Howling == null || m_Animations[m_AnimInfo.Howling.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'Howling' !!!");
			return false;
		}
		if (m_AnimInfo.Damage == null || m_Animations[m_AnimInfo.Damage.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'Damage' !!!");
			return false;
		}
		if (m_AnimInfo.GunFire == null || m_Animations[m_AnimInfo.GunFire.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'GunFire' !!!");
			return false;
		}
		if (m_AnimInfo.GrenadeLaunch == null || m_Animations[m_AnimInfo.GrenadeLaunch.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'GrenadeLaunch' !!!");
			return false;
		}
		if (m_AnimInfo.RocketLaunch == null || m_Animations[m_AnimInfo.RocketLaunch.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'RocketLaunch' !!!");
			return false;
		}
		if (m_AnimInfo.Destroy == null || m_Animations[m_AnimInfo.Destroy.name] == null)
		{
			Debug.LogError("MongoMain : Missing AnimationClip 'Destroy' !!!");
			return false;
		}
		return true;
	}
}
