using UnityEngine;
using UnityEngine.AI;

namespace FogLantern.SteeringAgent {
public class SteeringManager : MonoBehaviour
{
	public static SteeringManager Instance { get; private set; }
	
	[Header("Pathfinding Setting")]
	public PathFindingType pathFindingType = PathFindingType.None;

	[Header("World Settings")]
	public int cellSize = 2;
	public int worldSize = 256;
	
	[Header("Agent Settings")]
	public int maxAgentCount = 100;
	public int maxAgentTypeCount = 10;
	
	[Header("Debug Settings")]
	public bool debugEnabled = true;
	public bool drawCells = false;
	public bool drawAgents = true;
	public bool drawAgentVelocities = false;
	
	// references
	private SteeringSimulator _steeringSimulator;
	[HideInInspector] public Transform[] _agentTransforms;
	
	// other
	private bool _isOK = false;
	private int _currAgentCount = 0;
		
	private void Awake()
	{
		// init singleton
		if (Instance != null && Instance != this)
		{
			Destroy(gameObject);
			return;
		}

		Instance = this;		
	}
		
	protected virtual void OnDestroy()
	{
		if (Instance == this)
			Instance = null;
	}
	
    private void Start()
    {
		_isOK = true;
		_steeringSimulator = SteeringSimulator.Instance;
		_steeringSimulator.SetPathFindingType(pathFindingType);
						
		// initialize steering system
		maxAgentCount = Mathf.Clamp(maxAgentCount, 1, 1000);
				
		_agentTransforms = new Transform[maxAgentCount];
				
		_steeringSimulator.Initialize(
			worldSize: worldSize,
			cellSize: cellSize,
			maxAgentCount: maxAgentCount,
			maxAgentTypeCount: maxAgentTypeCount
		);
		
		// get all agentspawners and steering settings
		AgentSpawner[] spawners = Object.FindObjectsByType<AgentSpawner>(
			FindObjectsInactive.Include, FindObjectsSortMode.None
		);
		
		for(int i = 0; i < spawners.Length; i++)
			spawners[i].SpawnAgents();
		
		// update at least once before first update to avoid jump
		_steeringSimulator.DoStep();
    }
    
    private void Update()
    {
		if (!_isOK)
			return;
		
		_steeringSimulator.Steer();
		
		for (int i = 0; i < _currAgentCount; i++)
		{
			_agentTransforms[i].position = _steeringSimulator.GetAgent(i).position;
			
			if (_steeringSimulator.GetAgent(i).atTarget)
			{
				Destroy(_agentTransforms[i].gameObject);
				
				_steeringSimulator.RemoveAgent(i);
					
				// Swap with the last ACTIVE agent, not the last array slot
				int lastIndex = _currAgentCount - 1;
				(_agentTransforms[i], _agentTransforms[lastIndex]) = (
					_agentTransforms[lastIndex], _agentTransforms[i]
				);
								
				_currAgentCount--;
				i--;
			}
		}
	}
		
	private void OnDrawGizmos()
	{
		if (Application.isPlaying)
		{
			_steeringSimulator.Visualize(
				debugEnabled,
				drawCells,
				drawAgents,
				drawAgentVelocities
			);
		}
	}

	public void AddAgent(
		ref Agent agent,
		Transform agentTransform,
		SteeringSettings steeringSettings
	) {
		if (_currAgentCount >= maxAgentCount || agent.typeID >= maxAgentTypeCount)
		{
			// throw error, return
		}
		
		_steeringSimulator.AddAgent(_currAgentCount, agent, steeringSettings);
		_agentTransforms[_currAgentCount] = agentTransform;
		_currAgentCount++;
	}
    
    private void LogNavMeshInfo()
    {
        NavMeshTriangulation triangulation = NavMesh.CalculateTriangulation();
        
        // each triangle is made of 3 indices
        int triangleCount = triangulation.indices.Length / 3;
        int vertexCount = triangulation.vertices.Length;

        Debug.Log($"NavMesh Vertex Count: {vertexCount}");
        Debug.Log($"NavMesh Polygon (Triangle) Count: {triangleCount}");
	}
}}
