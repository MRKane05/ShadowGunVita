using UnityEngine;
using UnityEngine.AI;

public class AnimStateDodge : AnimState
{
	private AgentActionDodgeStrafe Action;

	private float EndOfStateTime;

	// Dive-roll (AgentActionDodgeStrafe.IsRoll): moved by code from start to end, as the player's roll
	private bool m_Rolling;

	private Vector3 m_RollStart;

	private Vector3 m_RollEnd;

	private float m_RollMoveTime;

	private float m_RollTime;

	public AnimStateDodge(Animation anims, AgentHuman owner)
		: base(anims, owner)
	{
	}

	public override void OnActivate(AgentAction action)
	{
		base.OnActivate(action);
		Owner.BlackBoard.BusyAction = true;
	}

	public override void OnDeactivate()
	{
		if (m_Rolling && EndOfStateTime > Time.timeSinceLevelLoad + 0.05f)
		{
			EnemyDanger.RollLog(Owner.name + ": roll cut short with " + (EndOfStateTime - Time.timeSinceLevelLoad).ToString("F2") + "s to go");
		}
		m_Rolling = false;
		Owner.BlackBoard.BusyAction = false;
		bool wasRoll = Action != null && Action.IsRoll;
		if (Owner.NavMeshAgent.enabled)
		{
			Owner.NavMeshAgent.Stop();
		}
		Action.SetSuccess();
		Action = null;
		base.OnDeactivate();
		if (wasRoll)
		{
			// A roll ordered from outside the planner: its old plan is stale now (see ReplanNow)
			EnemyDanger.RollLog(Owner.name + ": roll over, re-planning");
			Owner.ReplanNow();
			EnemyDanger.WatchAfterRoll(Owner);
		}
	}

	public override void Reset()
	{
		m_Rolling = false;
		Owner.BlackBoard.BusyAction = false;
		Action.SetSuccess();
		Action = null;
		base.Reset();
	}

	public override void Update()
	{
		if (m_Rolling)
		{
			if (m_RollTime < m_RollMoveTime)
			{
				m_RollTime = Mathf.Min(m_RollTime + Time.deltaTime, m_RollMoveTime);
				Vector3 at = Mathfx.Sinerp(m_RollStart, m_RollEnd, m_RollTime / m_RollMoveTime);
				Vector3 step = at - Transform.position;
				step.y = 0f;
				if (Owner.NavMeshAgent.enabled)
				{
					Owner.NavMeshAgent.Move(step); // stays on the navmesh
				}
			}
			if (EndOfStateTime <= Time.timeSinceLevelLoad)
			{
				Release();
			}
			return;
		}
		if (Action.AnimationDriven)
		{
			if (EndOfStateTime <= Time.timeSinceLevelLoad)
			{
				Release();
			}
		}
		else if (Owner.NavMeshAgent.remainingDistance < 0.2f)
		{
			Release();
		}
	}

	public override bool HandleNewAction(AgentAction action)
	{
		if (action is AgentActionDodgeStrafe)
		{
			if (Action != null)
			{
				Action.SetSuccess();
			}
			Initialize(action);
			return true;
		}
		if (action is AgentActionInjury)
		{
			PlayInjuryAnimation(action as AgentActionInjury);
			return true;
		}
		return false;
	}

	protected override void Initialize(AgentAction action)
	{
		base.Initialize(action);
		Action = action as AgentActionDodgeStrafe;
		m_Rolling = false;
		if (Action.IsRoll && InitializeRoll())
		{
			return;
		}
		Vector3 targetLocation = ((Action.StrafeDirection != E_StrafeDirection.Right) ? (Transform.position - Owner.Right * Owner.BlackBoard.BaseSetup.RollDistance) : (Transform.position + Owner.Right * Owner.BlackBoard.BaseSetup.RollDistance));
		if (!SetTargetLocation(targetLocation))
		{
			Release();
			return;
		}
		Owner.BlackBoard.MotionType = Action.Motion;
		if (Action.Motion == E_MotionType.Run)
		{
			Owner.NavMeshAgent.speed = Owner.BlackBoard.BaseSetup.MaxRunSpeed;
		}
		else
		{
			Owner.NavMeshAgent.speed = Owner.BlackBoard.BaseSetup.MaxWalkSpeed;
		}
		string dodgeAnim = Owner.AnimSet.GetDodgeAnim(Action.StrafeDirection);
		CrossFade(dodgeAnim, 0.1f, PlayMode.StopSameLayer);
		EndOfStateTime = Animation[dodgeAnim].length * 0.9f + Time.timeSinceLevelLoad;
	}

	// The roll: clip borrowed from the player (same skeleton), the slide clamped to the navmesh.
	// False: can't (no clip, no room); the normal sidestep runs instead.
	private bool InitializeRoll()
	{
		string anim = Action.RollAnim;
		if (string.IsNullOrEmpty(anim) || !Owner.NavMeshAgent.enabled)
		{
			EnemyDanger.RollLog(Owner.name + ": roll state refused (no clip name or agent off)");
			return false;
		}
		if (Animation[anim] == null)
		{
			Animation source = (Player.Instance != null) ? Player.Instance.GetComponent<Animation>() : null;
			if (source == null || source[anim] == null)
			{
				EnemyDanger.RollLog(Owner.name + ": roll state refused (the player has no clip '" + anim + "')");
				return false;
			}
			Animation.AddClip(source[anim].clip, anim);
		}
		Vector3 dir = Action.RollDirection;
		dir.y = 0f;
		if (dir.sqrMagnitude < 0.01f)
		{
			return false;
		}
		dir.Normalize();
		// In cover the game places the enemy directly and the agent doesn't drive the transform:
		// hand it back (as the move state does), or the roll's agent moves go nowhere
		ResumeAgentFollowing();
		m_RollStart = Transform.position;
		m_RollEnd = m_RollStart + dir * Owner.BlackBoard.BaseSetup.RollDistance;
		NavMeshHit hit;
		if (Owner.NavMeshAgent.Raycast(m_RollEnd, out hit))
		{
			m_RollEnd = hit.position; // the navmesh edge (a wall, a drop)
		}
		if ((m_RollEnd - m_RollStart).sqrMagnitude < 1f)
		{
			EnemyDanger.RollLog(Owner.name + ": roll state refused (under a metre of room)");
			return false; // less than a metre of room
		}
		Owner.NavMeshAgent.ResetPath();
		Owner.BlackBoard.MotionType = E_MotionType.Run;
		Animation[anim].layer = 0;
		Animation[anim].wrapMode = WrapMode.Once;
		CrossFade(anim, 0.1f, PlayMode.StopSameLayer);
		float length = Animation[anim].length;
		m_RollTime = 0f;
		m_RollMoveTime = length * 0.8f;
		EndOfStateTime = length * 0.85f + Time.timeSinceLevelLoad;
		m_Rolling = true;
		EnemyDanger.RollLog(Owner.name + ": roll started (" + anim + ", " + length.ToString("F2") + "s, " + Vector3.Distance(m_RollStart, m_RollEnd).ToString("F1") + " m)");
		return true;
	}
}
