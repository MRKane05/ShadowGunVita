using UnityEngine;
using UnityEngine.AI;

// Enemy reactions to the player's grenade-launcher toys (added): spider mines and sticky grenades.
// Feeds GOAPGoalAvoidDanger through the enemy's blackboard, plus barks, the leap aside and the
// Shielder stagger.
public static class EnemyDanger
{
	// Allies this close to an enemy with a sticky grenade on them scatter
	public static float StickyScatterRadius = 6f;

	// Still walking in from its spawn point. The reactions leave these alone: the spawn walk uses a
	// navmesh area only open during the spawn action, and its goal (relevancy 0.1) gives up for good
	// if anything interrupts it, which stranded the enemy on that area with nowhere it could walk
	// (turning to face the player, never moving or engaging).
	// (It's the spawn goal actually running that matters. The DoSpawnAction flag isn't a guide: it is
	// only cleared when that goal ends, and an enemy that went straight into the fight never ran it,
	// so it stayed set for life and those enemies never reacted to anything.)
	// Only the risky part of a spawn counts: walking the spawn-only navmesh (interrupted there, it
	// would be stranded on it) or playing a scripted spawn animation (e.g. a jump down). Enemies
	// whose spawn goal is just standing, patrolling or waiting in ambush on the normal floor (as at
	// the start of a level) react like anyone else.
	public static bool IsSpawning(AgentHuman enemy)
	{
		if (enemy == null || enemy.CurrentGoalType != E_GOAPGoals.SpawnAction)
		{
			return false;
		}
		SpawnPointEnemy spawn = enemy.BlackBoard.SpawnPointEnemy;
		if (spawn != null && spawn.InitState == SpawnPointEnemy.E_InitState.PlayAnim)
		{
			return true;
		}
		int spawnOnly = NavMesh.GetAreaFromName("WalkOnlyWhenSpawn");
		if (spawnOnly < 0)
		{
			return false;
		}
		NavMeshHit hit;
		return NavMesh.SamplePosition(enemy.Position, out hit, 1f, NavMesh.AllAreas) && (hit.mask & (1 << spawnOnly)) != 0;
	}

	// Tells an enemy to get away from (or, runTo, to run towards) a point for a while
	public static void Warn(AgentHuman enemy, Vector3 from, float seconds, bool runTo, bool bark)
	{
		if (enemy == null || enemy.IsPlayer || !enemy.IsAlive || IsSpawning(enemy))
		{
			return;
		}
		BlackBoard bb = enemy.BlackBoard;
		bool fresh = bb.DangerUntil <= Time.timeSinceLevelLoad;
		bb.DangerPosition = from;
		bb.DangerUntil = Mathf.Max(bb.DangerUntil, Time.timeSinceLevelLoad + seconds);
		bb.DangerRunTo = runTo;
		if (bark && fresh)
		{
			Bark(enemy);
		}
	}

	// Moves an existing warning to a new point (a chasing spider) and keeps it going
	public static void Follow(AgentHuman enemy, Vector3 from, float seconds)
	{
		if (enemy == null || !enemy.IsAlive)
		{
			return;
		}
		enemy.BlackBoard.DangerPosition = from;
		enemy.BlackBoard.DangerUntil = Mathf.Max(enemy.BlackBoard.DangerUntil, Time.timeSinceLevelLoad + seconds);
	}

	// Barks: at most one every BarkGap seconds across all enemies, so a group doesn't talk over
	// itself (they're all reactions to the same thing)
	public static float BarkGap = 0.45f;

	private static float s_NextBark;

	public static void Bark(AgentHuman enemy)
	{
		Bark(enemy, false);
	}

	// callout: the alert line ("watch out!") rather than a frightened one
	public static bool Bark(AgentHuman enemy, bool callout)
	{
		if (enemy == null || !enemy.IsAlive || Time.timeSinceLevelLoad < s_NextBark)
		{
			return false;
		}
		ComponentEnemy voice = enemy.GetComponent<ComponentEnemy>();
		if (voice == null || !voice.PlayDangerVoice(callout))
		{
			return false;
		}
		s_NextBark = Time.timeSinceLevelLoad + BarkGap;
		return true;
	}

	// ---- Group awareness --------------------------------------------------------------------------
	// When an enemy realises a spider is on it, allies this close to it scatter briefly, and one of
	// them calls it out
	public static float CalloutRadius = 8f;

	// A chasing spider makes any other enemy it passes this close get out of its way
	public static float SpiderBrushRadius = 3f;

	// ---- Panic fire at spider mines (an effect: the spider isn't hit) ------------------------------
	// Allies near a spider's target may fire a short burst at it instead of scattering. Their shots
	// land on the floor around it (the spider is on Ignore Raycast, so they pass through it).
	public static int MaxPanicFirers = 2;

	public static float PanicFireChance = 1f; // TESTING at 1: every eligible ally (up to MaxPanicFirers)

	public static float PanicBurstMin = 0.8f;

	public static float PanicBurstMax = 1.4f;

	public static float PanicFireCooldown = 4f;

	// Chance each panic shot "hits" the spider and sets it off early, where it is (the normal
	// explosion, so firing at one that's already close can still catch them)
	public static float ShotDownChancePerShot = 0.08f;

	// From ComponentWeapons: a panic shot went out at the spider this enemy is firing at
	public static void PanicShotFired(AgentHuman shooter)
	{
		if (shooter == null || shooter.BlackBoard.PanicFireTarget == null || Random.value >= ShotDownChancePerShot)
		{
			return;
		}
		PlayerSpiderMine mine = shooter.BlackBoard.PanicFireTarget.GetComponent<PlayerSpiderMine>();
		if (mine != null && mine.ShootDown())
		{
			RollLog("[Panic] " + Describe(shooter) + " shot the spider down");
		}
	}

	// Can this enemy stop and shoot at a spider? Not grenadiers (they'd hit their own side; they
	// try to escape instead), and not in cover, busy, spawning, or without ammo.
	private static bool CanPanicFire(AgentHuman enemy, out string why)
	{
		why = null;
		if (enemy == null || !enemy.IsAlive)
		{
			why = "dead";
		}
		else if (enemy.IsEnteringToCover || (enemy.IsInCover && !IsAimingFromCover(enemy)))
		{
			why = "in cover, not aiming"; // crouched behind it: no firing pose to shoot with
		}
		else if (enemy.BlackBoard.BusyAction)
		{
			why = "busy";
		}
		else if (IsSpawning(enemy))
		{
			why = "spawning";
		}
		else if (enemy.GetComponent<ComponentEnemyKamikaze>() != null)
		{
			why = "kamikaze";
		}
		else
		{
			ComponentWeapons weapons = enemy.WeaponComponent;
			WeaponBase weapon = (weapons != null) ? weapons.GetCurrentWeapon() : null;
			if (weapon == null)
			{
				why = "no weapon";
			}
			else if (weapons.CurrentWeapon == E_WeaponType.GrenadeLauncherMutant)
			{
				why = "grenadier";
			}
			else if (weapon.ClipAmmo <= 0)
			{
				why = "empty clip";
			}
			else if (enemy.BlackBoard.PanicFireUntil + PanicFireCooldown >= Time.timeSinceLevelLoad)
			{
				why = "cooling down";
			}
		}
		return why == null;
	}

	// In cover and popped up aiming over it (the cover-fire pose): its shots look right
	public static bool IsAimingFromCover(AgentHuman enemy)
	{
		if (enemy == null || !enemy.IsInCover || enemy.WorldState == null)
		{
			return false;
		}
		WorldStateProp prop = enemy.WorldState.GetWSProperty(E_PropKey.CoverState);
		return prop != null && prop.GetCoverState() == E_CoverState.Aim;
	}

	// A burst at the spider, following it as it runs
	private static System.Collections.IEnumerator PanicFire(AgentHuman enemy, Transform spider)
	{
		float end = Time.timeSinceLevelLoad + Random.Range(PanicBurstMin, PanicBurstMax);
		enemy.BlackBoard.PanicFireUntil = end;
		enemy.BlackBoard.PanicFireTarget = spider;
		RollLog(Describe(enemy) + ": panic fire at the spider");
		while (Time.timeSinceLevelLoad < end && enemy != null && enemy.IsAlive && spider != null && spider.gameObject.activeInHierarchy)
		{
			Vector2 spread = Random.insideUnitCircle * 0.6f;
			enemy.BlackBoard.PanicFireAt = spider.position + new Vector3(spread.x, 0.05f, spread.y);
			yield return null;
		}
		if (enemy != null)
		{
			enemy.BlackBoard.PanicFireUntil = Mathf.Min(enemy.BlackBoard.PanicFireUntil, Time.timeSinceLevelLoad);
			enemy.BlackBoard.PanicFireTarget = null;
		}
	}

	// The spider's target has spotted it: it shouts; nearby allies either fire a burst at it or
	// scatter, and one calls it out
	public static void SpiderSpotted(AgentHuman target, Transform spiderTransform)
	{
		Vector3 spider = spiderTransform.position;
		Bark(target, false);
		if (Mission.Instance == null || Mission.Instance.CurrentGameZone == null || target == null)
		{
			return;
		}
		float r2 = CalloutRadius * CalloutRadius;
		AgentHuman caller = null;
		int firers = 0;
		RollLog("[Panic] " + Describe(target) + " spotted the spider; allies within " + CalloutRadius + " m:");
		foreach (Agent agent in Mission.Instance.CurrentGameZone.Enemies)
		{
			AgentHuman ally = agent as AgentHuman;
			if (ally == null || ally == target || !ally.IsAlive)
			{
				continue;
			}
			float distance = Vector3.Distance(ally.Position, target.Position);
			if (distance * distance > r2)
			{
				RollLog("[Panic]   " + Describe(ally) + " " + distance.ToString("F1") + " m: too far");
				continue;
			}
			string why;
			float dice = Random.value;
			if (firers >= MaxPanicFirers)
			{
				why = "enough firers";
			}
			else if (dice >= PanicFireChance)
			{
				why = "chance (" + dice.ToString("F2") + ")";
			}
			else
			{
				CanPanicFire(ally, out why);
			}
			if (why == null)
			{
				firers++;
				RollLog("[Panic]   " + Describe(ally) + " " + distance.ToString("F1") + " m: FIRES");
				Mission.Instance.StartCoroutine(PanicFire(ally, spiderTransform)); // stands and shoots at it
			}
			else
			{
				RollLog("[Panic]   " + Describe(ally) + " " + distance.ToString("F1") + " m: scatters (" + why + ")");
				Warn(ally, spider, 1.2f, false, false);
			}
			if (caller == null)
			{
				caller = ally;
			}
		}
		if (caller != null && Mission.Instance != null)
		{
			Mission.Instance.StartCoroutine(BarkLater(caller, true, BarkGap + 0.05f)); // after the target's own shout
		}
	}

	// A chasing spider passing close to enemies other than its target
	public static void SpiderBrush(AgentHuman target, Vector3 spider)
	{
		if (Mission.Instance == null || Mission.Instance.CurrentGameZone == null)
		{
			return;
		}
		float r2 = SpiderBrushRadius * SpiderBrushRadius;
		foreach (Agent agent in Mission.Instance.CurrentGameZone.Enemies)
		{
			AgentHuman other = agent as AgentHuman;
			if (other == null || other == target || !other.IsAlive || (other.Position - spider).sqrMagnitude > r2)
			{
				continue;
			}
			bool fresh = other.BlackBoard.DangerUntil <= Time.timeSinceLevelLoad;
			Warn(other, spider, 1f, false, false);
			if (fresh && Random.value < 0.35f)
			{
				Bark(other, false);
			}
		}
	}

	private static System.Collections.IEnumerator BarkLater(AgentHuman enemy, bool callout, float delay)
	{
		yield return new WaitForSeconds(delay);
		Bark(enemy, callout);
	}

	// A quick dive to the side, away from the danger (the dodge-strafe animation). Only out of cover,
	// on the navmesh, with room that side, and for enemies that have the animation.
	public static bool Leap(AgentHuman enemy, Vector3 from)
	{
		if (enemy == null || enemy.IsPlayer || !enemy.IsAlive || enemy.IsInCover || enemy.BlackBoard.BusyAction || IsSpawning(enemy))
		{
			return false;
		}
		if (enemy.GetComponent<ComponentEnemyKamikaze>() != null)
		{
			return false; // its animation states have no dodge
		}
		NavMeshAgent agent = enemy.NavMeshAgent;
		if (agent == null || !agent.enabled)
		{
			return false;
		}
		Vector3 toDanger = from - enemy.Position;
		E_StrafeDirection first = (Vector3.Dot(enemy.Right, toDanger) > 0f) ? E_StrafeDirection.Left : E_StrafeDirection.Right;
		E_StrafeDirection[] order = { first, (first == E_StrafeDirection.Left) ? E_StrafeDirection.Right : E_StrafeDirection.Left };
		Animation anims = enemy.GetComponent<Animation>();
		foreach (E_StrafeDirection dir in order)
		{
			string anim = enemy.AnimSet.GetDodgeAnim(dir);
			if (string.IsNullOrEmpty(anim) || anims == null || anims[anim] == null)
			{
				return false; // this enemy has no dodge animation
			}
			Vector3 side = (dir == E_StrafeDirection.Left) ? -enemy.Right : enemy.Right;
			NavMeshHit hit;
			if (agent.Raycast(enemy.Position + side * 2f, out hit))
			{
				continue; // no room this side
			}
			AgentActionDodgeStrafe action = AgentActionFactory.Create(AgentActionFactory.E_Type.DodgeStrafe) as AgentActionDodgeStrafe;
			action.Motion = E_MotionType.Run;
			action.StrafeDirection = dir;
			action.AnimationDriven = true;
			enemy.BlackBoard.Desires.WeaponTriggerOn = false;
			enemy.BlackBoard.ActionAdd(action);
			return true;
		}
		return false;
	}

	// ---- Dive-rolls (the player's roll animation) ------------------------------------------------
	// Everyone tries to roll clear of explosives except the gatling carriers (Elites) and Shielders,
	// too heavy, and Kamikazes (no dodge state). Chance by type (1 = always tries):
	public static float MutantRollChance = 1f;

	public static float GrenadierRollChance = 1f; // EnemyHeavy: the grenade-launcher mutant

	public static float RatsRollChance = 1f; // the RATS soldiers (EnemyScientist, plasma rifle)

	// Reaction time: each enemy reacts after a random delay, from ReactDelayMin up to the fuse
	// time left x ReactLateness, so some dive early, some just in time, and some too late
	public static float ReactDelayMin = 0.15f;

	public static float ReactLateness = 1.25f;

	// Enemies in cover may roll out of it (leaving the cover as they dive)
	public static bool RollFromCover = true;

	// Grenades: enemies this close to where a player grenade settles may roll away from it
	public static float GrenadeReactRadius = 5f;

	// [Roll] diagnostic (editor only): what the enemy's AI does for a few seconds after a roll
	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	public static void WatchAfterRoll(AgentHuman enemy)
	{
		if (Application.isEditor && Mission.Instance != null && enemy != null)
		{
			Mission.Instance.StartCoroutine(Watch(enemy));
		}
	}

	private static System.Collections.IEnumerator Watch(AgentHuman enemy)
	{
		for (int i = 0; i < 12 && enemy != null && enemy.IsAlive; i++)
		{
			RollLog(enemy.name + " +" + (i * 0.5f).ToString("F1") + "s: " + enemy.DebugAIState());
			yield return new WaitForSeconds(0.5f);
		}
	}

	// [Roll] diagnostic (editor only)
	// Editor only: in Vita builds the calls (and the messages they build) are left out altogether
	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	public static void RollLog(string message)
	{
		if (Application.isEditor)
		{
			Debug.Log("[Roll] " + message);
		}
	}

	// For the log: the enemy's type (its enemy component) and prefab name
	public static string Describe(AgentHuman enemy)
	{
		if (enemy == null)
		{
			return "?";
		}
		ComponentEnemy component = enemy.GetComponent<ComponentEnemy>();
		return enemy.name + " [" + ((component != null) ? component.GetType().Name.Replace("ComponentEnemy", string.Empty) : "no enemy component") + "]";
	}

	public static float RollChance(AgentHuman enemy)
	{
		if (enemy == null || enemy.IsPlayer)
		{
			return 0f;
		}
		if (enemy.GetComponent<ComponentEnemyShield>() != null || enemy.GetComponent<ComponentEnemyKamikaze>() != null)
		{
			return 0f;
		}
		if (IsSpawning(enemy))
		{
			return 0f; // still walking in from its spawn point (see IsSpawning)
		}
		ComponentWeapons weapons = enemy.WeaponComponent;
		if (weapons != null && (weapons.CurrentWeapon == E_WeaponType.GatlingMutant || weapons.CurrentWeapon == E_WeaponType.Gatling))
		{
			return 0f; // gatling carriers: too heavy
		}
		if (enemy.GetComponent<ComponentEnemyElite>() != null)
		{
			return 0f; // the Elites carry the gatling
		}
		if (enemy.GetComponent<ComponentEnemyHeavy>() != null)
		{
			return GrenadierRollChance;
		}
		if (enemy.GetComponent<ComponentEnemyMutant>() != null)
		{
			return enemy.name.StartsWith("EnemyScientist") ? RatsRollChance : MutantRollChance;
		}
		return 0f;
	}

	// Rolls after a random reaction delay (see ReactDelayMin/ReactLateness): fuseLeft is how long
	// until the danger goes off. The chance is decided now; the roll checks again when it comes.
	// Reacts to an explosive after a random reaction delay: a dive-roll if this enemy rolls (chance
	// by type), otherwise, or if the roll can't happen when the moment comes, the sidestep dive
	// (Leap) and then a run from it. fuseLeft: time until it goes off.
	public static void ReactAfterDelay(AgentHuman enemy, Vector3 from, float fuseLeft)
	{
		if (enemy == null || enemy.IsPlayer || !enemy.IsAlive)
		{
			return;
		}
		if (IsSpawning(enemy))
		{
			RollLog(Describe(enemy) + ": ignores it (mid-spawn: on the spawn-only navmesh or a spawn animation)");
			return;
		}
		float chance = RollChance(enemy);
		float dice = Random.value;
		bool roll = chance > 0f && dice < chance;
		float delay = Random.Range(ReactDelayMin, Mathf.Max(ReactDelayMin, fuseLeft * ReactLateness));
		RollLog(Describe(enemy) + ": reacting in " + delay.ToString("F2") + "s (fuse " + fuseLeft.ToString("F2") + "s" + ((delay > fuseLeft) ? ", too late" : string.Empty) + ") with " + (roll ? "a roll" : "a sidestep (roll chance " + chance.ToString("F2") + ", rolled " + dice.ToString("F2") + ")"));
		if (Mission.Instance != null)
		{
			Mission.Instance.StartCoroutine(ReactLater(enemy, from, delay, roll, Mathf.Max(0.3f, fuseLeft - delay + 0.3f)));
		}
	}

	private static System.Collections.IEnumerator ReactLater(AgentHuman enemy, Vector3 from, float delay, bool roll, float dangerLeft)
	{
		yield return new WaitForSeconds(delay);
		if (enemy == null || !enemy.IsAlive)
		{
			yield break;
		}
		if (roll && Roll(enemy, from))
		{
			if (Random.value < 0.6f)
			{
				Bark(enemy, false); // a shout as it dives
			}
			yield break;
		}
		// No roll (can't, or couldn't now): the sidestep dive if there's room and it isn't in cover,
		// then run from it (the run takes over once the dive ends)
		bool leapt = Leap(enemy, from);
		RollLog(Describe(enemy) + ": " + (leapt ? "sidestep dive" : "no sidestep (cover, busy or no room)") + ", then running");
		if (Random.value < 0.6f)
		{
			Bark(enemy, false);
		}
		Warn(enemy, from, dangerLeft, false, false);
	}

	// Rolls away from a point if this enemy's chance comes up. False: it didn't (no roll).
	public static bool TryRoll(AgentHuman enemy, Vector3 from)
	{
		float chance = RollChance(enemy);
		float dice = Random.value;
		if (chance <= 0f || dice >= chance)
		{
			RollLog(Describe(enemy) + ": no roll (chance " + chance.ToString("F2") + ", rolled " + dice.ToString("F2") + ")");
			return false;
		}
		return Roll(enemy, from);
	}

	// A dive-roll away from a point: whichever of the player's four roll directions (relative to the
	// way the enemy faces) points most away from it, with room on the navmesh
	public static bool Roll(AgentHuman enemy, Vector3 from)
	{
		if (enemy == null || enemy.IsPlayer || !enemy.IsAlive || (enemy.IsInCover && !RollFromCover) || enemy.IsEnteringToCover || enemy.BlackBoard.BusyAction || IsSpawning(enemy))
		{
			if (enemy != null)
			{
				RollLog(Describe(enemy) + ": can't roll (alive " + enemy.IsAlive + ", in cover " + enemy.IsInCover + ", busy " + enemy.BlackBoard.BusyAction + ")");
			}
			return false;
		}
		NavMeshAgent agent = enemy.NavMeshAgent;
		if (agent == null || !agent.enabled)
		{
			RollLog(Describe(enemy) + ": can't roll (no navmesh agent)");
			return false;
		}
		Vector3 away = enemy.Position - from;
		away.y = 0f;
		if (away.sqrMagnitude < 0.01f)
		{
			away = -enemy.Forward;
		}
		away.Normalize();
		// The ways it may roll (world directions), best first
		System.Collections.Generic.List<Vector3> dirs = new System.Collections.Generic.List<Vector3>();
		Cover cover = enemy.BlackBoard.Cover;
		if (cover != null)
		{
			// In cover: back, away from the wall, or along it to either side; never forward into it.
			// The cover's own axes (its Forward points through the wall), not the body's facing,
			// which the cover animations turn.
			Vector3 back = -Flat(cover.Forward);
			Vector3 side = Flat(cover.Right);
			if (Vector3.Dot(back, away) > -0.2f)
			{
				dirs.Add(back);
			}
			dirs.Add(side);
			dirs.Add(-side);
		}
		else
		{
			Vector3 f = Flat(enemy.Forward);
			Vector3 r = Flat(enemy.Right);
			foreach (Vector3 d in new[] { f, -f, -r, r })
			{
				if (Vector3.Dot(d, away) >= 0.1f) // never towards the danger
				{
					dirs.Add(d);
				}
			}
		}
		dirs.Sort((a, b) => Vector3.Dot(b, away).CompareTo(Vector3.Dot(a, away)));
		foreach (Vector3 dir in dirs)
		{
			NavMeshHit hit;
			Vector3 end = enemy.Position + dir * enemy.BlackBoard.BaseSetup.RollDistance;
			if (agent.Raycast(end, out hit) && (hit.position - enemy.Position).sqrMagnitude < 1.5f * 1.5f)
			{
				continue; // not enough room that way
			}
			string clip = ClipFor(enemy, dir);
			AgentActionDodgeStrafe action = AgentActionFactory.Create(AgentActionFactory.E_Type.DodgeStrafe) as AgentActionDodgeStrafe;
			action.Motion = E_MotionType.Run;
			action.StrafeDirection = (Vector3.Dot(dir, Flat(enemy.Right)) >= 0f) ? E_StrafeDirection.Right : E_StrafeDirection.Left;
			action.AnimationDriven = true;
			action.IsRoll = true;
			action.RollAnim = clip;
			action.RollDirection = dir;
			enemy.BlackBoard.Desires.WeaponTriggerOn = false;
			bool fromCover = enemy.IsInCover;
			if (fromCover)
			{
				LeaveCover(enemy);
			}
			RollLog(Describe(enemy) + ": rolling " + clip + (fromCover ? " (out of cover, " + ((dirs.IndexOf(dir) == 0 && cover != null && Vector3.Dot(dir, -Flat(cover.Forward)) > 0.9f) ? "back" : "sideways") + ")" : string.Empty));
			enemy.BlackBoard.ActionAdd(action);
			if (!enemy.BlackBoard.BusyAction)
			{
				// The dodge state didn't take it (it marks the enemy busy as it starts). Out of cover
				// now with a plan built for it: start the planner afresh rather than leave it stuck.
				RollLog(Describe(enemy) + ": roll wasn't taken, re-planning");
				enemy.ReplanNow();
				return false;
			}
			return true;
		}
		RollLog(Describe(enemy) + ": can't roll (no room in any direction away)");
		return false;
	}

	private static Vector3 Flat(Vector3 v)
	{
		v.y = 0f;
		return (v.sqrMagnitude > 0.0001f) ? v.normalized : Vector3.forward;
	}

	// The player's roll clip for a world direction, given which way the enemy's body faces
	private static string ClipFor(AgentHuman enemy, Vector3 dir)
	{
		float f = Vector3.Dot(dir, Flat(enemy.Forward));
		float r = Vector3.Dot(dir, Flat(enemy.Right));
		if (Mathf.Abs(f) >= Mathf.Abs(r))
		{
			return (f >= 0f) ? "RollF" : "RollB";
		}
		return (r >= 0f) ? "RollR" : "RollL";
	}

	// Lets go of the cover at once (as AgentHuman.Teleport does): frees the cover slot, clears the
	// cover state for the planner, and tells listeners (the enemy component resets its collider to
	// standing height). Only called once a roll with room has been found.
	private static void LeaveCover(AgentHuman enemy)
	{
		BlackBoard bb = enemy.BlackBoard;
		if (bb.Cover == null)
		{
			return;
		}
		bb.Cover.LockPosition(bb.CoverPosition, null);
		enemy.WorldState.SetWSProperty(E_PropKey.CoverState, E_CoverState.None);
		bb.CoverPosition = E_CoverDirection.Unknown;
		bb.Cover = null;
		bb.ActionAdd(AgentActionFactory.Create(AgentActionFactory.E_Type.CoverTerminated));
	}

	// A player grenade has settled here with time left on its fuse: nearby enemies may roll clear
	public static void GrenadeLanded(Vector3 at, float fuseLeft)
	{
		RollLog("grenade settled at " + at.ToString("F1") + ", fuse left " + fuseLeft.ToString("F2") + "s");
		if (fuseLeft < 0.5f || Mission.Instance == null || Mission.Instance.CurrentGameZone == null)
		{
			return;
		}
		float r2 = GrenadeReactRadius * GrenadeReactRadius;
		int near = 0;
		foreach (Agent agent in Mission.Instance.CurrentGameZone.Enemies)
		{
			if (agent != null && agent.IsAlive && (agent.Position - at).sqrMagnitude < r2)
			{
				near++;
			}
		}
		RollLog("  enemies within " + GrenadeReactRadius + " m: " + near);
		foreach (Agent agent in Mission.Instance.CurrentGameZone.Enemies)
		{
			AgentHuman enemy = agent as AgentHuman;
			if (enemy != null && enemy.IsAlive && (enemy.Position - at).sqrMagnitude < r2)
			{
				ReactAfterDelay(enemy, at, fuseLeft);
			}
		}
	}

	// A player's sticky grenade stuck to this enemy (or its shield)
	public static void StickyOn(AgentHuman victim, float fuse)
	{
		if (victim == null || victim.IsPlayer || !victim.IsAlive || IsSpawning(victim))
		{
			return;
		}
		Bark(victim);
		if (victim.GetComponent<ComponentEnemyShield>() != null)
		{
			// Shielders reel, as when their shield is kicked through
			victim.WorldState.SetWSProperty(E_PropKey.CriticalInjury, true);
		}
		else
		{
			// Panic: run to the nearest friend (sharing the problem), or away from the player
			AgentHuman friend = NearestAlly(victim, 15f);
			if (friend != null)
			{
				Warn(victim, friend.Position, fuse, true, false);
			}
			else if (Player.Instance != null && Player.Instance.Owner != null)
			{
				Warn(victim, Player.Instance.Owner.Position, fuse, false, false);
			}
		}
		// Everyone near them scatters
		if (Mission.Instance == null || Mission.Instance.CurrentGameZone == null)
		{
			return;
		}
		float r2 = StickyScatterRadius * StickyScatterRadius;
		foreach (Agent agent in Mission.Instance.CurrentGameZone.Enemies)
		{
			AgentHuman ally = agent as AgentHuman;
			if (ally != null && ally != victim && ally.IsAlive && (ally.Position - victim.Position).sqrMagnitude < r2)
			{
				Warn(ally, victim.Position, fuse + 0.5f, false, Random.value < 0.5f);
			}
		}
	}

	private static AgentHuman NearestAlly(AgentHuman me, float range)
	{
		if (Mission.Instance == null || Mission.Instance.CurrentGameZone == null)
		{
			return null;
		}
		AgentHuman best = null;
		float bestD = range * range;
		foreach (Agent agent in Mission.Instance.CurrentGameZone.Enemies)
		{
			AgentHuman other = agent as AgentHuman;
			if (other == null || other == me || !other.IsAlive)
			{
				continue;
			}
			float d = (other.Position - me.Position).sqrMagnitude;
			if (d < bestD)
			{
				bestD = d;
				best = other;
			}
		}
		return best;
	}
}
