using System;
using System.Collections.Generic;

namespace FogLantern.StateMachine {
public class TransitionBuilder
{
	private int _numStates;
	private Transition[] _transitions;
	private FromStateInfo[] _fromStates;
	
    private Transition _pending;
	private int _fromStatesCount;
	private int _nextTransitionIDx;
	
	private bool _built = false;

	public TransitionBuilder(int numStates)
	{
		_built = false;
		_numStates = numStates;
		_fromStates = new FromStateInfo[numStates];
		_transitions = new Transition[numStates * 4];
	}

	public void Build()
	{
		_built = true;
	}

	public int Update(int fromState)
	{
		if (!_built)
		{
			throw new ArgumentException("TransitionBuilder not built! Call Build method of TransitionBuilder.");
		}
		
		FromStateInfo frm = _fromStates[fromState];
		for (int i = 0; i < frm.count; i++)
		{
			Transition t = _transitions[frm.startIDx + i];
			
			// Check if the event fired and the guard passes
			if (t.evt() && t.when())
			{
				return t.toStateID;
			}
		}
		
		// No active transition found - stay in current state
		return fromState;
	}
	
	public void PrintTransitions()
	{
		FromStateInfo frm;
		for (int i = 0; i < _fromStatesCount; i++)
		{
			frm = _fromStates[i];
			UnityEngine.Debug.LogFormat("FromState: {0} NumTransitions: {1} StartIndex: {2}", i, frm.count, frm.startIDx);
		}
	}
		
	internal void AddFromState(int stateID)
	{
		if (stateID != _fromStatesCount) {
			throw new ArgumentException("States must be added sequentially!");
		}
		
		_fromStates[_fromStatesCount] = new()
		{
			count = 0,
			stateID = stateID,
			startIDx = _nextTransitionIDx
		};
		
		_fromStatesCount++;
	}
	
    internal void BeginTransition(System.Func<bool> evt)
    {
        _pending = new Transition { evt = evt };
    }
    
    internal void SetTo(int to)
    {
		int frmStateID = _fromStates[_fromStatesCount-1].stateID;
		if (frmStateID == to) {
			throw new ArgumentException($"Tried to add transition to same state! FromState: {frmStateID} ToState: {to}");
		}
		
		_pending.toStateID = to;
	}
    
    internal void SetGuard(Func<bool> g)
    { 
		_pending.when = g;
	}
    
    internal void Commit()
    {
        _transitions[_nextTransitionIDx++] = _pending;
        _fromStates[_fromStatesCount-1].count++;
    }
    
	internal FromStateStage def_transitions()
	{
		return new FromStateStage(this);
	}
}}


/*
// example usage
TransitionBuilder builder = new();
builder.start()
from_state(state)
	.on(event).to(state, priority=p).When(guard)
	.on(event).to(state, priority=p).When(guard)
.from_state(state)
	.on(event).to(state, priority=p).When(guard)
	.on(event).to(state, priority=p).When(guard)
.build()
*/
