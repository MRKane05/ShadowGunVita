public class AgentActionPlayAnim : AgentAction
{
	public string AnimName;

	// Keep playing through flinches and movement/idle orders (the player's kick); death and other
	// actions still interrupt it. Cleared when the pooled action is reused.
	public bool IgnoreInterrupts;

	// Keep the character controller moving (gravity only) while the animation plays, as the idle and
	// move states do, so the player rides lifts and moving floors instead of being left in mid-air
	// (the player's kick). Cleared when the pooled action is reused.
	public bool KeepGrounded;

	public override void Reset()
	{
		base.Reset();
		IgnoreInterrupts = false;
		KeepGrounded = false;
	}

	public AgentActionPlayAnim()
		: base(AgentActionFactory.E_Type.PlayAnim)
	{
	}
}
