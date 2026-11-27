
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

	public SteeringSettings(
		float personalSpace = 1f,
		float separationStrength = 100f,
		// collision avoidance
		float avoidanceTime = 1.5f,
		float avoidanceStrength = 100f,
		// wall avoidance
		float wallCheckDistance = 2.5f,
		float wallAvoidanceStrength = 1000f,
		// character
		float radius = 0.5f,
		float height = 2f,
		// steering
		float maxSpeed = 5f,
		float maxAcceleration = 20f,
		float rotationSpeed = 8f,
		float arriveRadius = 5f,
		float stoppingDistance = 1.5f,
		float neighborsRadius = 5f,
		// other
		bool initialized = true
	) {
		// separation
		this.personalSpace = personalSpace;
		this.separationStrength = separationStrength;
		
		// collision avoidance
		this.avoidanceTime = avoidanceTime;
		this.avoidanceStrength = avoidanceStrength;
		
		// wall avoidance
		this.wallCheckDistance = wallCheckDistance;
		this.wallAvoidanceStrength = wallAvoidanceStrength;
		
		// character
		this.radius = radius;
		this.height = height;
		
		// steering
		this.maxSpeed = maxSpeed;
		this.maxAcceleration = maxAcceleration;
		this.rotationSpeed = rotationSpeed;
		this.arriveRadius = arriveRadius;
		this.stoppingDistance = stoppingDistance;
		this.neighborsRadius = neighborsRadius;
		
		// other
		this.initialized = initialized;
	}
}}
