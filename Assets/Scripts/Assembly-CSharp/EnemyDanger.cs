using UnityEngine;
using UnityEngine.AI;

// Enemy reactions to the player's grenade-launcher toys (added): spider mines and sticky grenades.
// Feeds GOAPGoalAvoidDanger through the enemy's blackboard, plus barks, the leap aside and the
// Shielder stagger.
public static class EnemyDanger
{
	// Allies this close to an enemy with a sticky grenade on them scatter
	public static float StickyScatterRadius = 6f;

	// Tells an enemy to get away from (or, runTo, to run towards) a point for a while
	public static void Warn(AgentHuman enemy, Vector3 from, float seconds, bool runTo, bool bark)
	{
		if (enemy == null || enemy.IsPlayer || !enemy.IsAlive)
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

	public static void Bark(AgentHuman enemy)
	{
		ComponentEnemy voice = enemy.GetComponent<ComponentEnemy>();
		if (voice != null)
		{
			voice.PlayKickedVoice();
		}
	}

	// A quick dive to the side, away from the danger (the dodge-strafe animation). Only out of cover,
	// on the navmesh, with room that side, and for enemies that have the animation.
	public static bool Leap(AgentHuman enemy, Vector3 from)
	{
		if (enemy == null || enemy.IsPlayer || !enemy.IsAlive || enemy.IsInCover || enemy.BlackBoard.BusyAction)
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

	// A player's sticky grenade stuck to this enemy (or its shield)
	public static void StickyOn(AgentHuman victim, float fuse)
	{
		if (victim == null || victim.IsPlayer || !victim.IsAlive)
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
