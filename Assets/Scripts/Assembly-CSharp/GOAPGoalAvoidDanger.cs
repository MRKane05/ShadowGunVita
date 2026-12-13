using UnityEngine;
using UnityEngine.AI;

// Get away from a danger point (added): a spider mine chasing this enemy, or a sticky grenade stuck
// to someone nearby (see EnemyDanger, which sets BlackBoard.DangerPosition/DangerUntil). Runs to a
// spot away from the danger with the normal go-to action, re-planning as a chasing danger moves.
// With BlackBoard.DangerRunTo it runs *towards* the point instead (the panicking sticky victim
// heading for a friend). Relevancy sits above fighting and cover, below injuries and scripted anims.
internal class GOAPGoalAvoidDanger : GOAPGoal
{
	public const float Relevancy = 0.92f;

	private Vector3 m_FleePos;

	private Vector3 m_DangerUsed;

	public GOAPGoalAvoidDanger(AgentHuman owner)
		: base(E_GOAPGoals.AvoidDanger, owner)
	{
	}

	public override void InitGoal()
	{
	}

	public override float GetMaxRelevancy()
	{
		return Relevancy;
	}

	private bool DangerActive
	{
		get
		{
			return base.Owner.IsAlive && base.Owner.BlackBoard.DangerUntil > Time.timeSinceLevelLoad;
		}
	}

	public override void CalculateGoalRelevancy()
	{
		base.GoalRelevancy = 0f;
		if (!DangerActive || base.Owner.NavMeshAgent == null || EnemyDanger.IsSpawning(base.Owner))
		{
			return; // never interrupts the spawn walk (see EnemyDanger.IsSpawning)
		}
		if (!FindFleePosition(out m_FleePos))
		{
			return;
		}
		m_DangerUsed = base.Owner.BlackBoard.DangerPosition;
		base.GoalRelevancy = Relevancy;
	}

	private bool FindFleePosition(out Vector3 pos)
	{
		Vector3 me = base.Owner.Position;
		Vector3 danger = base.Owner.BlackBoard.DangerPosition;
		pos = me;
		if (base.Owner.BlackBoard.DangerRunTo)
		{
			NavMeshHit near;
			if (!NavMesh.SamplePosition(danger, out near, 2f, base.Owner.NavMeshAgent.areaMask))
			{
				return false;
			}
			pos = near.position;
			return (pos - me).sqrMagnitude > 1f;
		}
		Vector3 away = me - danger;
		away.y = 0f;
		if (away.sqrMagnitude < 0.01f)
		{
			away = -base.Owner.Forward; // on top of it: back off
		}
		away.Normalize();
		AiRecon recon = base.Owner.BlackBoard.AiRecon;
		if (recon != null)
		{
			AiRecon.NearPositionData best = recon.GetBestPositionInDirection(away, 2f, 0f, false);
			if (best != null)
			{
				pos = best.Position;
				return true;
			}
		}
		// No recon point that way: run as far as the navmesh allows, up to 6 m
		Vector3 wanted = me + away * 6f;
		NavMeshHit hit;
		if (NavMesh.Raycast(me, wanted, out hit, base.Owner.NavMeshAgent.areaMask))
		{
			wanted = hit.position;
		}
		if ((wanted - me).sqrMagnitude < 1f)
		{
			return false; // cornered
		}
		pos = wanted;
		return true;
	}

	public override void SetDisableTime()
	{
		base.NextEvaluationTime = Time.timeSinceLevelLoad + 0.3f;
	}

	public override bool ReplanRequired()
	{
		// The planner asks this before IsSatisfied, every update. Answering "yes" once the danger was
		// over re-planned the goal every frame forever (each re-plan restarted the go-to, so no path
		// was ever made): the enemy stood still facing the player. Now a finished danger is left to
		// IsSatisfied, which ends the goal. A chasing danger that has moved re-plans once, to a new
		// spot worked out here (the re-plan doesn't recalculate it).
		if (!DangerActive)
		{
			return false;
		}
		Vector3 danger = base.Owner.BlackBoard.DangerPosition;
		if ((danger - m_DangerUsed).sqrMagnitude <= 6f)
		{
			return false;
		}
		m_DangerUsed = danger;
		Vector3 pos;
		if (!FindFleePosition(out pos))
		{
			return false; // nowhere better: keep going where it was heading
		}
		m_FleePos = pos;
		return true;
	}

	public override void ChangeCurrentWSForPlanning(WorldState worldState)
	{
		worldState.SetWSProperty(E_PropKey.AtTargetPos, false);
		worldState.SetWSProperty(E_PropKey.TargetNode, m_FleePos);
	}

	public override void SetWSSatisfactionForPlanning(WorldState worldState)
	{
		worldState.SetWSProperty(E_PropKey.AtTargetPos, true);
		worldState.SetWSProperty(E_PropKey.TargetNode, m_FleePos);
	}

	public override bool IsWSSatisfiedForPlanning(WorldState worldState)
	{
		WorldStateProp wSProperty = worldState.GetWSProperty(E_PropKey.AtTargetPos);
		return wSProperty != null && wSProperty.GetBool();
	}

	public override bool IsSatisfied()
	{
		if (!DangerActive)
		{
			return true;
		}
		WorldStateProp wSProperty = base.Owner.WorldState.GetWSProperty(E_PropKey.AtTargetPos);
		return wSProperty != null && wSProperty.GetBool();
	}

	public override bool Activate(GOAPPlan plan)
	{
		base.Owner.BlackBoard.Desires.WeaponTriggerOn = false;
		base.Owner.WorldState.SetWSProperty(E_PropKey.AtTargetPos, false);
		base.Owner.WorldState.SetWSProperty(E_PropKey.TargetNode, m_FleePos);
		return base.Activate(plan);
	}
}
