namespace FogLantern.StateMachine {
// StateMachine data
public struct SM_Data
{
	public bool initialized;
	
	public int currentStateIDx;
	public int nextStateIDx;
	public int lastStateIDx;
	
	public bool hasTransition;
	public bool exitedCurrentState;

	public int currentStateFuncID;
}

// State object
public struct State
{
	public System.Action<int> updateCallback;
	public System.Func<int, bool> enterCallback;
	public System.Func<int, bool> exitCallback;
}}
