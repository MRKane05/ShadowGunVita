public class AgentActionPlayAnim : AgentAction
{
	public string AnimName;

	// Keep playing through flinches and movement/idle orders (the player's kick); death and other
	// actions still interrupt it. Cleared when the pooled action is reused.
	public bool IgnoreInterrupts;

	public override void Reset()
	{
		base.Reset();
		IgnoreInterrupts = false;
	}

	public AgentActionPlayAnim()
		: base(AgentActionFactory.E_Type.PlayAnim)
	{
	}
}
