// transition builder data
namespace FogLantern.StateMachine {
// data classes
public struct FromStateInfo
{
	public int count;
	public int stateID;
	public int startIDx;
}

public struct Transition
{
	public int toStateID;
	public System.Func<bool> evt;
	public System.Func<bool> when;
}

// fluent builder
public struct FromStateStage
{
	private readonly TransitionBuilder _b;
	
	public FromStateStage(TransitionBuilder b) { _b = b; }
	
	public OnEventStage from_state(int fromStateID)
	{
		_b.AddFromState(fromStateID);
		return new OnEventStage(_b);
	}
}

public struct OnEventStage
{
	private readonly TransitionBuilder _b;
	
	public OnEventStage(TransitionBuilder b) { _b = b; }
	
	public ToStateStage on(System.Func<bool> evt)
	{
		_b.BeginTransition(evt);
		return new ToStateStage(_b);
	}
}

public struct ToStateStage
{
	private readonly TransitionBuilder _b;
	
	public ToStateStage(TransitionBuilder b) { _b = b;}
	
	public WhenGuardStage to(int stateID)
	{
		_b.SetTo(stateID);
		return new WhenGuardStage(_b);
	}
}

public struct WhenGuardStage
{
	private readonly TransitionBuilder _b;
	
	public WhenGuardStage(TransitionBuilder b) { _b = b; }
	
	public TransitionEndStage when(System.Func<bool> when)
	{
		_b.SetGuard(when);
		return new TransitionEndStage(_b);
	}
}

public struct TransitionEndStage
{
	private readonly TransitionBuilder _b;
	
	public TransitionEndStage(TransitionBuilder b) { _b = b; }

	public ToStateStage on(System.Func<bool> evt)
	{
		_b.Commit(); // commit pending transition
		_b.BeginTransition(evt);
		return new ToStateStage(_b);
	}
	
	public OnEventStage from_state(int fromStateID)
	{
		_b.Commit();
		_b.AddFromState(fromStateID);
		return new OnEventStage(_b);
	}
	
	public void build()
	{
		_b.Commit();
		_b.Build();
	}
}}
