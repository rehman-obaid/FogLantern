using System;
using System.Collections.Generic;

namespace FogLantern.StateMachine {
	
// data-oriented statemachine
public class SM_Data<T>
{
	public static readonly int INVALID_STATE_ID = -1;
	public static readonly short ENTER_FUNC = 0;
	public static readonly short UPDATE_FUNC = 1;
	public static readonly short EXIT_FUNC = 2;

	public T Owner { get; set; }
	
	private SM_Data[] _smsData;  // statesmachines data
	private State[] _statesData;
	private int[] _agentsTypeCount;
	
	public int _currNumStates;  // current number of states
	public int _numEntities;
	
	// constructors
	public SM_Data(T owner, int maxAgentCount, int maxAgentTypes = 8, int maxStates = 32)
	{
		Owner = owner;
		_numEntities = maxAgentCount;
		_smsData = new SM_Data[maxAgentCount];
		_agentsTypeCount = new int[maxAgentTypes];
		_statesData = new State[maxStates];
		_currNumStates = 0;
	}

	public void RegisterAgent(
		int agentIDx,
		int agentCount
	) {
		_agentsTypeCount[agentIDx] = agentCount;
	}

	public int RegisterState(
		Action<int> update,
		Func<int, bool> enter = null,
		Func<int, bool> exit = null
	) {
		if (_currNumStates >= _statesData.Length) {
			throw new InvalidOperationException(
				"Tried to add more states than max states count!"
			);
		}
		
		_statesData[_currNumStates] = new State {
			updateCallback = update, enterCallback = enter, exitCallback = exit
		};

		return _currNumStates++;
	}
	
	public void SetInitialState(int ownerIDx, int stateIDx)
	{
		SwitchState(ownerIDx, stateIDx);
	}
	
	public void SwitchState(int ownerIDx, int stateIDx)
	{
		ref SM_Data sm = ref _smsData[ownerIDx];
		
		if (stateIDx >= _currNumStates)
		{
			UnityEngine.Debug.LogWarning($"State index {stateIDx} does not exist.");
			return;
		}
	
		if (sm.hasTransition)
		{
			UnityEngine.Debug.LogWarning($"Cannot switch to state {stateIDx}, a tansition already exists.");
			return;
		}

		sm.nextStateIDx = stateIDx;
		sm.hasTransition = true;
	}
	
	public void Update()
	{
		int globalIdx = 0;
		for (int type = 0; type < _agentsTypeCount.Length; type++)
		{
			for (int k = 0; k < _agentsTypeCount[type]; k++)
			{
				ref SM_Data sm = ref _smsData[globalIdx];

				if (sm.hasTransition)
				{
					Transition(globalIdx);
				}
				else if (sm.currentStateIDx >= 0 && sm.currentStateIDx < _currNumStates)
				{
					if (sm.currentStateFuncID != UPDATE_FUNC) {
						OnSwitchMethod(UPDATE_FUNC, k);
					}
					
					_statesData[sm.currentStateIDx].updateCallback?.Invoke(globalIdx);
				}

				globalIdx++;
			}
		}
	}

	private void Transition(int ownerIDx)
	{
		ref SM_Data sm = ref _smsData[ownerIDx];

		if (sm.nextStateIDx >= _currNumStates)
		{			
			ResetTransitionFlags(ownerIDx, ref sm);
			sm.currentStateFuncID = -1;
			
			UnityEngine.Debug.LogWarning($"State index {sm.nextStateIDx} does not exist.");
			return;
		}

		// EXIT phase
		if (sm.currentStateIDx != INVALID_STATE_ID && 
			sm.nextStateIDx != sm.currentStateIDx && 
			!sm.exitedCurrentState
		) {	
			if (sm.currentStateIDx < _currNumStates)
			{	
				Func<int, bool> exitCallback = _statesData[sm.currentStateIDx].exitCallback;
				
				if (exitCallback != null && sm.currentStateFuncID != EXIT_FUNC)
					OnSwitchMethod(EXIT_FUNC, ownerIDx);

				if (exitCallback != null && !exitCallback(ownerIDx))
					return;
			}
		}

		sm.exitedCurrentState = true;

		// change state
		if (sm.nextStateIDx != sm.currentStateIDx)
		{
			sm.lastStateIDx = sm.currentStateIDx;
			sm.currentStateIDx = sm.nextStateIDx;
		}

		// ENTER phase
		Func<int, bool> enterCallback = _statesData[sm.currentStateIDx].enterCallback;
		
		if (enterCallback != null && sm.currentStateFuncID != ENTER_FUNC)
			OnSwitchMethod(ENTER_FUNC, ownerIDx);

		if (enterCallback != null && !enterCallback(ownerIDx))
			return;

		// finalize
		sm.exitedCurrentState = false;
		ResetTransitionFlags(ownerIDx, ref sm);
	}

	private void ResetTransitionFlags(int ownerIDx, ref SM_Data sm)
	{		
		sm.hasTransition = false;
		sm.exitedCurrentState = false;
	}

	private void OnSwitchMethod(int methodId, int ownerIDx) {
		_smsData[ownerIDx].currentStateFuncID = methodId;
	}
	
	public int CurrentStateIDx(int ownerIDx) => _smsData[ownerIDx].currentStateIDx;
	
	public int NextStateIDx(int ownerIDx) => _smsData[ownerIDx].nextStateIDx;
	
	public int CurrentFuncIDx(int ownerIDx) => _smsData[ownerIDx].currentStateFuncID;
	
	public bool IsInTransition(int ownerIDx) => _smsData[ownerIDx].hasTransition;
}}
