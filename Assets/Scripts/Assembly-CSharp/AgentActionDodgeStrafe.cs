using UnityEngine;

public class AgentActionDodgeStrafe : AgentAction
{
	public E_StrafeDirection StrafeDirection;

	public E_MotionType Motion;

	public bool AnimationDriven;

	public Vector3 FinalPos;

	// A dive-roll instead of the sidestep (added; EnemyDanger.Roll): the player's roll clip (RollF/B/L/R,
	// copied onto the enemy, same skeleton), slid along RollDirection by code like the player's roll
	public bool IsRoll;

	public string RollAnim;

	public Vector3 RollDirection;

	public AgentActionDodgeStrafe()
		: base(AgentActionFactory.E_Type.DodgeStrafe)
	{
	}

	public override void Reset()
	{
		AnimationDriven = false;
		IsRoll = false;
		RollAnim = null;
	}
}
