using System;
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

[AddComponentMenu("Enemies/Mongo/Weapons")]
public class MongoWeapons : MonoBehaviour
{
	[Serializable]
	public class ShootSettings
	{
		public int m_BurstCount = 3;

		public int m_BulletsInBurst = 40;

		public float m_FireRate = 0.1f;

		public float m_AfterBurstPause = 2f;
	}

	[Serializable]
	public class GrenadesSettings : ShootSettings
	{
		public float m_MinDispersion = 3f;

		public float m_MaxDispersion = 6f;

		public Vector3 groundVectorDispersion
		{
			get
			{
				float num = Random.Range(m_MinDispersion, m_MaxDispersion);
				float f = Random.Range(0f, (float)Math.PI * 2f);
				return new Vector3(num * Mathf.Sin(f), 0f, num * Mathf.Cos(f));
			}
		}
	}

	private MongoMain m_MongoMain;

	public MongoWeaponBase m_GrenadeLeftOut;

	public MongoWeaponBase m_GrenadeLeftIn;

	public MongoWeaponBase m_GrenadeRightIn;

	public MongoWeaponBase m_GrenadeRightOut;

	public MongoWeaponBase m_Gun;

	public MongoWeaponBase m_RocketL;

	public MongoWeaponBase m_RocketR;

	private AgentHuman m_Target;

	public Transform m_HeadTransform;

	public GrenadesSettings m_GrenadesSettings;

	public ShootSettings m_GunSettings;

	public ShootSettings m_RocketSettings;

	public float m_FireGrenadesWaitTime = 2f;

	public float m_FireGunWaitTime = 2f;

	public float m_FireRocketsWaitTime = 2f;

	// ---- Breakers (added) ------------------------------------------------------------------------
	// Glowing targets on the boss (BossBreaker). Each attack lights a random set; shooting them all
	// out during the start-up (before he fires) staggers him and opens his heart for a short window,
	// and once he's firing it cancels the attack. The set is switched off when the attack ends.
	public bool m_UseBreakers = true;

	// How many breakers light per attack, by boss phase (1, 2, 3)
	public int[] m_BreakersPerPhase = new int[] { 2, 3, 4 };

	// Extra start-up time added to an attack while breakers are lit, to give the player a fair shot
	public float m_BreakerWarmupExtra = 1f;

	// The heart window earned by clearing the breakers before he fires, as a share of the usual one
	// (the full damage animation)
	[Range(0.1f, 1f)]
	public float m_BreakerHeartWindowScale = 0.5f;

	private class BreakerAttack
	{
		public BossBreaker.E_Weapon Weapon;

		public System.Collections.Generic.List<BossBreaker> Lit = new System.Collections.Generic.List<BossBreaker>();

		public bool Firing;

		public bool Cancelled;

		public bool AllBroken
		{
			get
			{
				if (Lit.Count == 0)
				{
					return false;
				}
				foreach (BossBreaker breaker in Lit)
				{
					if (!breaker.IsBroken)
					{
						return false;
					}
				}
				return true;
			}
		}
	}

	private BossBreaker[] m_Breakers = new BossBreaker[0];

	private readonly System.Collections.Generic.List<BreakerAttack> m_Attacks = new System.Collections.Generic.List<BreakerAttack>();

	private bool isFireing { get; set; }

	private void Reset()
	{
		m_GrenadesSettings.m_BurstCount = 2;
		m_GrenadesSettings.m_BulletsInBurst = 4;
		m_GrenadesSettings.m_FireRate = 0.5f;
		m_GrenadesSettings.m_AfterBurstPause = 5f;
		m_GunSettings.m_BurstCount = 3;
		m_GunSettings.m_BulletsInBurst = 40;
		m_GunSettings.m_FireRate = 0.1f;
		m_GunSettings.m_AfterBurstPause = 2f;
		m_RocketSettings.m_BurstCount = 2;
		m_RocketSettings.m_BulletsInBurst = 5;
		m_RocketSettings.m_FireRate = 2f;
		m_RocketSettings.m_AfterBurstPause = 5f;
	}

	private void WeaponReset()
	{
		StopFireing();
		if ((bool)m_GrenadeLeftOut)
		{
			m_GrenadeLeftOut.WeaponReset();
		}
		if ((bool)m_GrenadeLeftIn)
		{
			m_GrenadeLeftIn.WeaponReset();
		}
		if ((bool)m_GrenadeRightIn)
		{
			m_GrenadeRightIn.WeaponReset();
		}
		if ((bool)m_GrenadeRightOut)
		{
			m_GrenadeRightOut.WeaponReset();
		}
		if ((bool)m_Gun)
		{
			m_Gun.WeaponReset();
		}
		if ((bool)m_RocketL)
		{
			m_RocketL.WeaponReset();
		}
		if ((bool)m_RocketR)
		{
			m_RocketR.WeaponReset();
		}
	}

	private void Awake()
	{
		m_MongoMain = GetComponent<MongoMain>();
		m_Breakers = GetComponentsInChildren<BossBreaker>(true);
		foreach (BossBreaker breaker in m_Breakers)
		{
			breaker.m_Owner = this;
			breaker.SwitchOff();
		}
	}

	private BreakerAttack BeginAttack(BossBreaker.E_Weapon weapon)
	{
		BreakerAttack attack = new BreakerAttack();
		attack.Weapon = weapon;
		m_Attacks.Add(attack);
		if (!m_UseBreakers || m_Breakers.Length == 0 || m_BreakersPerPhase == null || m_BreakersPerPhase.Length == 0)
		{
			return attack;
		}
		int phase = Mathf.Clamp(m_MongoMain.BossPhase, 1, m_BreakersPerPhase.Length);
		int count = m_BreakersPerPhase[phase - 1];
		// The pool: this attack's breakers plus the general ones, not already lit by another attack
		System.Collections.Generic.List<BossBreaker> pool = new System.Collections.Generic.List<BossBreaker>();
		foreach (BossBreaker breaker in m_Breakers)
		{
			if (breaker != null && !breaker.IsLit && (breaker.m_Weapon == BossBreaker.E_Weapon.Any || breaker.m_Weapon == weapon))
			{
				pool.Add(breaker);
			}
		}
		for (int i = 0; i < count && pool.Count > 0; i++)
		{
			int pick = Random.Range(0, pool.Count);
			BossBreaker chosen = pool[pick];
			pool.RemoveAt(pick);
			chosen.LightUp();
			attack.Lit.Add(chosen);
		}
		return attack;
	}

	private void EndAttack(BreakerAttack attack)
	{
		foreach (BossBreaker breaker in attack.Lit)
		{
			if (breaker != null)
			{
				breaker.SwitchOff();
			}
		}
		attack.Lit.Clear();
		m_Attacks.Remove(attack);
	}

	private void EndAllAttacks()
	{
		foreach (BossBreaker breaker in m_Breakers)
		{
			if (breaker != null)
			{
				breaker.SwitchOff();
			}
		}
		m_Attacks.Clear();
	}

	// From BossBreaker: one of the lit breakers was shot out
	public void OnBreakerBroken(BossBreaker breaker)
	{
		BreakerAttack attack = null;
		foreach (BreakerAttack a in m_Attacks)
		{
			if (a.Lit.Contains(breaker))
			{
				attack = a;
				break;
			}
		}
		if (attack == null || attack.Cancelled || !attack.AllBroken)
		{
			return;
		}
		if (!attack.Firing)
		{
			// Cleared before he fired: every attack stops and he staggers, heart open
			foreach (BreakerAttack a in m_Attacks)
			{
				a.Cancelled = true;
			}
			m_MongoMain.BreakerStagger(m_BreakerHeartWindowScale);
		}
		else
		{
			attack.Cancelled = true;
			m_MongoMain.BreakerCancelled();
		}
	}

	// A live breaker for the player's auto-aim: the one nearest the centre of the view
	public bool TryGetAimBreaker(out Vector3 position)
	{
		position = Vector3.zero;
		Camera view = Camera.main;
		float best = float.MaxValue;
		bool found = false;
		foreach (BossBreaker breaker in m_Breakers)
		{
			if (breaker == null || !breaker.IsLive)
			{
				continue;
			}
			Vector3 at = breaker.transform.position;
			float score = (view != null) ? Vector3.Angle(view.transform.forward, at - view.transform.position) : 0f;
			if (score < best)
			{
				best = score;
				position = at;
				found = true;
			}
		}
		return found;
	}

	// The start-up before an attack fires (longer while breakers are lit); ends early if cancelled
	private IEnumerator Warmup(BreakerAttack attack, float time)
	{
		float end = Time.time + time + ((attack.Lit.Count > 0) ? m_BreakerWarmupExtra : 0f);
		while (Time.time < end && !attack.Cancelled)
		{
			yield return null;
		}
		attack.Firing = true;
	}

	// A new attack waits out a stagger first
	private IEnumerator WaitForStagger()
	{
		while (m_MongoMain.IsStaggered)
		{
			yield return null;
		}
	}

	private void Start()
	{
		m_GrenadeLeftOut.SetupParentInitObject(this);
		m_GrenadeLeftIn.SetupParentInitObject(this);
		m_GrenadeRightIn.SetupParentInitObject(this);
		m_GrenadeRightOut.SetupParentInitObject(this);
		m_Gun.SetupParentInitObject(this);
		m_RocketL.SetupParentInitObject(this);
		m_RocketR.SetupParentInitObject(this);
		if (m_HeadTransform == null)
		{
			Debug.LogError("MongoWeapons.Awake - m_HeadTransform was not set");
		}
		m_Target = ((!(m_Target == null)) ? m_Target : Player.Instance.Owner);
	}

	private void LateUpdate()
	{
		if (Time.deltaTime > 0f)
		{
			Vector3 chestPosition = m_Target.ChestPosition;
			LookAtTarget(chestPosition);
		}
	}

	private void OnEnable()
	{
		isFireing = false;
	}

	private void OnDisable()
	{
		WeaponReset();
	}

	public void Phase1_StartFire()
	{
		if (!isFireing)
		{
			StartCoroutine(Phase1_Corutine());
			isFireing = true;
		}
	}

	public void Phase2_StartFire()
	{
		if (!isFireing)
		{
			StartCoroutine(Phase2_Corutine());
			isFireing = true;
		}
	}

	// Phase 3 (low health): two weapons at once
	public void Phase3_StartFire()
	{
		if (!isFireing)
		{
			StartCoroutine(Phase3_Corutine());
			isFireing = true;
		}
	}

	public IEnumerator Phase1_StartFire_Corutine()
	{
		if (!isFireing)
		{
			isFireing = true;
			return Phase1_Corutine();
		}
		return null;
	}

	public IEnumerator Phase2_StartFire_Corutine()
	{
		if (!isFireing)
		{
			isFireing = true;
			return Phase2_Corutine();
		}
		return null;
	}

	public bool IsFireing()
	{
		return isFireing;
	}

	public void StopFireing()
	{
		isFireing = false;
		StopAllCoroutines();
		CancelInvoke();
		EndAllAttacks();
	}

	// The attacks, ready to run (each plays its own start animation)
	private IEnumerator Gun()
	{
		return FireFromGun(m_GunSettings.m_BurstCount, m_GunSettings.m_BulletsInBurst, m_GunSettings.m_FireRate, m_GunSettings.m_AfterBurstPause);
	}

	private IEnumerator Grenades()
	{
		return LaunchGrenades(m_GrenadesSettings.m_BurstCount, m_GrenadesSettings.m_FireRate, m_GrenadesSettings.m_AfterBurstPause, true);
	}

	private IEnumerator Rockets()
	{
		return FireRocket(m_RocketSettings.m_BurstCount, m_RocketSettings.m_BulletsInBurst, m_RocketSettings.m_FireRate, m_RocketSettings.m_AfterBurstPause);
	}

	// Two attacks at the same time; done when both are
	private IEnumerator Together(IEnumerator a, IEnumerator b)
	{
		Coroutine first = StartCoroutine(a);
		Coroutine second = StartCoroutine(b);
		yield return first;
		yield return second;
	}

	// Phase 1: grenades and the gun, in either order (it was always grenades first)
	private IEnumerator Phase1_Corutine()
	{
		if (Random.value < 0.5f)
		{
			yield return StartCoroutine(Grenades());
			yield return new WaitForSeconds(2.5f);
			yield return StartCoroutine(Gun());
		}
		else
		{
			yield return StartCoroutine(Gun());
			yield return new WaitForSeconds(2f);
			yield return StartCoroutine(Grenades());
		}
		isFireing = false;
	}

	// Phase 2: all three weapons, two per attack, in a random pairing (it was always gun then rockets)
	private IEnumerator Phase2_Corutine()
	{
		switch (Random.Range(0, 3))
		{
		case 0:
			yield return StartCoroutine(Gun());
			yield return StartCoroutine(Rockets());
			break;
		case 1:
			yield return StartCoroutine(Grenades());
			yield return new WaitForSeconds(1.5f);
			yield return StartCoroutine(Rockets());
			break;
		default:
			yield return StartCoroutine(Rockets());
			yield return new WaitForSeconds(1f);
			yield return StartCoroutine(Gun());
			break;
		}
		isFireing = false;
	}

	// Phase 3: combined attacks, two weapons firing together
	private IEnumerator Phase3_Corutine()
	{
		switch (Random.Range(0, 3))
		{
		case 0:
			yield return StartCoroutine(Together(Gun(), Rockets()));
			break;
		case 1:
			yield return StartCoroutine(Together(Grenades(), Gun()));
			break;
		default:
			yield return StartCoroutine(Together(Grenades(), Rockets()));
			yield return new WaitForSeconds(1f);
			yield return StartCoroutine(Gun());
			break;
		}
		isFireing = false;
	}

	private IEnumerator FireFromGun(int inBurstCount, int inProjectilesInBurst, float inPerProjectileWaitTime, float inPerBurstWaitTime)
	{
		yield return StartCoroutine(WaitForStagger());
		BreakerAttack attack = BeginAttack(BossBreaker.E_Weapon.Gun);
		m_MongoMain.GunFireStart();
		yield return StartCoroutine(Warmup(attack, m_FireGunWaitTime));
		for (int i = 0; i < inBurstCount && !attack.Cancelled; i++)
		{
			if (i != 0)
			{
				yield return new WaitForSeconds(inPerBurstWaitTime);
			}
			for (int projCnt = 0; projCnt < inProjectilesInBurst && !attack.Cancelled; projCnt++)
			{
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (!attack.Cancelled)
				{
					GunFire();
				}
			}
		}
		EndAttack(attack);
	}

	private IEnumerator FireRocket(int inBurstCount, int inProjectilesInBurst, float inPerProjectileWaitTime, float inPerBurstWaitTime)
	{
		yield return StartCoroutine(WaitForStagger());
		BreakerAttack attack = BeginAttack(BossBreaker.E_Weapon.Rockets);
		m_MongoMain.RocketLaunchStart();
		yield return StartCoroutine(Warmup(attack, m_FireRocketsWaitTime));
		for (int i = 0; i < inBurstCount && !attack.Cancelled; i++)
		{
			if (i != 0)
			{
				yield return new WaitForSeconds(inPerBurstWaitTime);
			}
			for (int projCnt = 0; projCnt < inProjectilesInBurst && !attack.Cancelled; projCnt++)
			{
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (attack.Cancelled)
				{
					break;
				}
				if (projCnt % 2 == 0)
				{
					m_RocketL.Fire();
				}
				else
				{
					m_RocketR.Fire();
				}
			}
		}
		EndAttack(attack);
	}

	private IEnumerator LaunchGrenades(int inBurstCount, float inPerProjectileWaitTime, float inPerBurstWaitTime, bool inPingPong)
	{
		yield return StartCoroutine(WaitForStagger());
		BreakerAttack attack = BeginAttack(BossBreaker.E_Weapon.Grenades);
		m_MongoMain.GrenadeLaunchStart();
		yield return StartCoroutine(Warmup(attack, m_FireGrenadesWaitTime));
		for (int i = 0; i < inBurstCount && !attack.Cancelled; i++)
		{
			if (i != 0)
			{
				yield return new WaitForSeconds(inPerBurstWaitTime);
			}
			if (inPingPong && i % 2 == 1)
			{
				if (!attack.Cancelled)
				{
					m_GrenadeRightOut.Fire();
				}
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (!attack.Cancelled)
				{
					m_GrenadeRightIn.Fire();
				}
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (!attack.Cancelled)
				{
					m_GrenadeLeftIn.Fire();
				}
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (!attack.Cancelled)
				{
					m_GrenadeLeftOut.Fire();
				}
			}
			else
			{
				if (!attack.Cancelled)
				{
					m_GrenadeLeftOut.Fire();
				}
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (!attack.Cancelled)
				{
					m_GrenadeLeftIn.Fire();
				}
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (!attack.Cancelled)
				{
					m_GrenadeRightIn.Fire();
				}
				yield return new WaitForSeconds(inPerProjectileWaitTime);
				if (!attack.Cancelled)
				{
					m_GrenadeRightOut.Fire();
				}
			}
		}
		EndAttack(attack);
	}

	internal void GunFire()
	{
		m_Gun.Fire();
	}

	public void PlaySound(AudioClip inLaunchSound, Vector3 inPosition)
	{
		if (base.GetComponent<AudioSource>() != null)
		{
			base.GetComponent<AudioSource>().PlayOneShot(inLaunchSound);
		}
	}

	private void LookAtTarget(Vector3 inTargetPos)
	{
		if (m_HeadTransform != null)
		{
			Vector3 lookRotation = inTargetPos - m_HeadTransform.position;
			Quaternion inTo = default(Quaternion);
			inTo.SetLookRotation(lookRotation);
			m_HeadTransform.rotation = RotateToward(m_HeadTransform.rotation, inTo, 60f, Time.deltaTime);
			Debug.DrawLine(m_HeadTransform.position, inTargetPos, Color.red);
		}
	}

	internal Quaternion RotateToward(Quaternion inFrom, Quaternion inTo, float inRotSpeed, float inTime)
	{
		float num = Quaternion.Angle(inFrom, inTo);
		float num2 = num / inRotSpeed;
		float t = ((num2 != 0f) ? Mathf.Clamp(inTime / num2, 0f, 1f) : 0f);
		return Quaternion.Slerp(inFrom, inTo, t);
	}

	internal IEnumerator WeaponTest()
	{
		yield return 0;
	}
}
