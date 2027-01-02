namespace FogLantern.SteeringAgent {
public struct NavMeshEdgeData
{
	public UnityEngine.Vector3 hitPos;
	public UnityEngine.Vector3 slideDir;
	public bool hit;
}

public enum PathFindingType
{
	NavMesh,
	None
}

[System.Serializable]
public struct Agent
{
	public int typeID;
	
	public bool active;
	public bool atTarget;
	
	public UnityEngine.Vector3 target;
	public UnityEngine.Vector3 position;
	public UnityEngine.Vector3 velocity;
	public UnityEngine.Quaternion rotation;
	
	// navmesh path corner index
	public int currentCornerIndex;
	
	// other
	public UnityEngine.Vector3 lastKnownGoodPosition;
}

[System.Serializable]
public struct SteeringSettings
{
	// separation
	public float personalSpace;
	public float separationStrength;
	
	// collision avoidance
	public float avoidanceTime;
	public float avoidanceStrength;
	
	// wall avoidance
	public float wallCheckDistance;
	public float wallAvoidanceStrength;
	
	// character
	public float radius;
	public float height;
	
	// steering
	public float maxSpeed;
	public float maxAcceleration;
	public float rotationSpeed;
	public float arriveRadius;
	public float stoppingDistance;
	public float neighborsRadius;
	
	// other
	[UnityEngine.HideInInspector] public bool initialized;
	
	public void SetDefaults()
	{
		// separation
		this.personalSpace = 1.0f;
		this.separationStrength = 100.0f;
		
		// collision avoidance
		this.avoidanceTime = 1.5f;
		this.avoidanceStrength = 100.0f;
		
		// wall avoidance
		this.wallCheckDistance = 2.5f;
		this.wallAvoidanceStrength = 1000.0f;
		
		// character
		this.radius = 0.5f;
		this.height = 2.0f;
		
		// steering
		this.maxSpeed = 5.0f;
		this.maxAcceleration = 20.0f;
		this.rotationSpeed = 8.0f;
		this.arriveRadius = 5.0f;
		this.stoppingDistance = 1.5f;
		this.neighborsRadius = 5.0f;
		
		// other
		this.initialized = true;
	}
}}
