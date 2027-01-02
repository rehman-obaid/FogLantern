using System;
using UnityEngine;
using UnityEngine.AI;

namespace FogLantern.SteeringAgent {
[System.Serializable]
public class SteeringSimulator
{
	public static float TimeStep = 1f / 60f;
	
	private static readonly SteeringSimulator _instance = new SteeringSimulator();
	public static SteeringSimulator Instance { get { return _instance; } }
	
	static SteeringSimulator() {}
	
	// -------------------------------
	// agents data
	// -------------------------------
	private Agent[] _agents;
	private int[] _neighbors;
	private SteeringSettings[] _steeringSettings;
    private NavMeshPath[] _navMeshPath;
	
	// -------------------------------
	// spatial grid for nearest neighbors search
	// -------------------------------
	private SpatialGrid _spatialGrid; 

	// -------------------------------
	// other
	// -------------------------------
	private bool _initialized;
	
	private int _maxAgentCount;
	private int _maxAgentTypeCount;
	
	private int _currAgentCount;
	private int _currNeighborsCount;
	private int _maxNeighborsCount = 100;
	
	private float _dtAccumulator;  // delta time accumulator
	
	private PathFindingType _pathFindingType = PathFindingType.None; 
	
	// ++++++++++++++++++++++++++++++++++++++
	// Simulator
	// ++++++++++++++++++++++++++++++++++++++
	private SteeringSimulator() {}
	
	public void Initialize(
		int worldSize,
		int cellSize,
		int maxAgentCount,
		int maxAgentTypeCount
	) {		
		// initialize spatial grid
		_spatialGrid = new();
		_spatialGrid.CreateSpatialGrid(new Vector2(worldSize, worldSize), cellSize, maxAgentCount);

		// initialize agent type data
		_steeringSettings = new SteeringSettings[maxAgentTypeCount];

		// initialize per agent data
		_neighbors = new int[maxAgentCount];
		_agents = new Agent[maxAgentCount];

		_navMeshPath = new NavMeshPath[maxAgentCount];
		
		// other
		_maxAgentCount = maxAgentCount;
		_maxAgentTypeCount = maxAgentTypeCount;
		
		_currAgentCount = 0;
		_dtAccumulator = 0;
		
		_initialized = true;
	}

	public void Steer()
	{
		if (!_initialized)
			return;
		
		_dtAccumulator += Time.deltaTime;

		while (_dtAccumulator >= TimeStep)
		{
			DoStep();
			_dtAccumulator -= TimeStep;
		}
	}
	
	public void DoStep()
	{
		// update spatial grid
		_spatialGrid.UpdateCellsData(_currAgentCount, _agents);
		
		// update agent velocities		
		for (int i = 0; i < _currAgentCount; i++)
		{
			 if (_agents[i].atTarget) {
				continue;
			 }
			
			_currNeighborsCount = _spatialGrid.GetNeighboringAgents(
				_agents[i].position, _neighbors, _maxNeighborsCount
			);
			
			Steering.ComputeAgentVelocity(_pathFindingType == PathFindingType.NavMesh, i, _currNeighborsCount,
				ref _agents, ref _neighbors, ref _navMeshPath, ref _steeringSettings
			);
		}

		// update agent positions and rotations
		for (int i = 0; i < _currAgentCount; i++)
		{
			ref Agent agent = ref _agents[i];
			ref SteeringSettings steeringSettings = ref _steeringSettings[agent.typeID];
			
			_currNeighborsCount = _spatialGrid.GetNeighboringAgents(
				agent.position, _neighbors, _maxNeighborsCount
			);
			
			Steering.UpdateAgentPosition(ref agent, ref steeringSettings);
			Steering.ResolveOverlaps(i, _currAgentCount, ref _agents, ref _neighbors, ref _steeringSettings);
		}
	}

	public void AddAgent(int IDx, Agent agent, SteeringSettings steeringData)
	{
		if (IDx >= _maxAgentCount)
			return;
			
		if (agent.typeID > _maxAgentTypeCount)
			return;
			
		_agents[IDx] = agent;
		_steeringSettings[agent.typeID] = steeringData;
		_currAgentCount++;
	}

	public void RemoveAgent(int IDx)
	{
		if (IDx >= _maxAgentCount)
			return;
		
		// tuple deconstruction
		int lastIndex = _currAgentCount - 1;
		
		(_agents[IDx], _agents[lastIndex]) = (
			_agents[lastIndex], _agents[IDx]
		);
		
		(_navMeshPath[IDx], _navMeshPath[lastIndex]) = (
			_navMeshPath[lastIndex], _navMeshPath[IDx]
		);
		
		_currAgentCount--;
	}

	public Agent GetAgent(int IDx) => _agents[IDx];
	public int GetAgentCount() => _maxAgentCount;
	public void SetActive(int IDx, bool status) => _agents[IDx].active = status;
	
	public void SetPathFindingType(PathFindingType pathFindingType) 
	{ 
		this._pathFindingType = pathFindingType;
	}
	
	public void Visualize(
		bool debugEnabled,
		bool drawCells,
		bool drawAgents,
		bool drawAgentVelocities
	) {
		if (!debugEnabled || !Application.isPlaying)
			return;

		if (drawCells)
			_spatialGrid.Debug();

		if (drawAgents)
		{
			for (int i = 0; i < _currAgentCount; i++)
			{
				Agent movementData = _agents[i];
				SteeringSettings steeringSettings = _steeringSettings[movementData.typeID];
				
				Vector3 p = movementData.position;

				Gizmos.color = Color.cyan;
				Gizmos.DrawSphere(p, _steeringSettings[movementData.typeID].radius);

				// draw velocities
				if (drawAgentVelocities)
				{					
					Vector3 v = movementData.velocity;

					Gizmos.color = Color.yellow;
					Gizmos.DrawLine(p, p + v);
				}
			}
		}
	}
}

public static class Steering
{
	public static void ComputeAgentVelocity(
		bool useNavMesh,
		int agentIndex,
		int neighborsCount,
		ref Agent[] agents,
		ref int[] neighbors,
		ref NavMeshPath[] _path,
		ref SteeringSettings[] steeringSettings
	) {
		ref Agent movementData = ref agents[agentIndex];
		if (!movementData.active)
			return;

		ref SteeringSettings settings = ref steeringSettings[agents[agentIndex].typeID];

		// --- Arrival / stop test---
		Vector3 toTarget = movementData.target - movementData.position;
		toTarget.y = 0f;
		
		float distance = toTarget.magnitude;
		float stopRadius = settings.radius * settings.stoppingDistance;

		if (distance < stopRadius)
		{
			movementData.velocity = Vector3.zero;
			movementData.active = false;
			movementData.atTarget = true;
			return;
		}
		movementData.atTarget = false;

		// --- Sum desired velocities (all behaviors return m/s, magnitude <= maxSpeed) ---
		Vector3 desiredVelocity = Vector3.zero;
		
		if (useNavMesh)
		{
			desiredVelocity += NavMeshUtils.NavMeshPathFollow(
				agentIndex, ref movementData, ref settings, ref _path
			);
		}
		else
		{
			desiredVelocity += SteeringBehaviors.Seek(
				ref movementData, ref settings
			);
		}

		desiredVelocity += SteeringBehaviors.Separation(
			agentIndex, neighborsCount, ref agents, ref neighbors, ref steeringSettings
		) * settings.separationStrength;

		desiredVelocity += SteeringBehaviors.CollisionAvoidance(
			false, agentIndex, neighborsCount, ref agents, ref neighbors, ref steeringSettings
		) * settings.avoidanceStrength;

		desiredVelocity.y = 0f;
		
		if (desiredVelocity.sqrMagnitude < 1e-4f)
			desiredVelocity = Vector3.zero;

		// --- Steering = bounded delta-v toward desired velocity ---
		Vector3 deltaV = desiredVelocity - movementData.velocity;
		deltaV.y = 0f;
		
		deltaV = Vector3.ClampMagnitude(deltaV, settings.maxAcceleration);

		// --- Semi-implicit Euler ---
		movementData.velocity += deltaV * SteeringSimulator.TimeStep;
		movementData.velocity = Vector3.ClampMagnitude(movementData.velocity, settings.maxSpeed);
	}
	
	public static void UpdateAgentPosition(
		ref Agent agent,
		ref SteeringSettings settings
	) {
		// final safety net to make sure we're still on the NavMesh.
		NavMeshEdgeData edgeHitData = NavMeshUtils.FindConstraintPosVel(ref agent);
		
		// update position		
		agent.position += agent.velocity * SteeringSimulator.TimeStep;

		// update rotation to face movement
		if (agent.velocity.sqrMagnitude > 0.015f) // avoid zero-length vectors
		{
			// get the desired facing direction (XZ-plane only)
			Vector3 desiredForward = new Vector3(
				agent.velocity.x,
				0f,
				agent.velocity.z
			);
			
			desiredForward.Normalize();
			
			// compute the target rotation toward movement direction
			Quaternion targetRotation = Quaternion.LookRotation(desiredForward, Vector3.up);

			// smoothly rotate toward it
			agent.rotation = Quaternion.Slerp(
				agent.rotation,
				targetRotation,
				settings.rotationSpeed * SteeringSimulator.TimeStep
			);
		}
		
		if (edgeHitData.hit)
			agent.position = edgeHitData.hitPos;
	}
	
	public static void ResolveOverlaps(
		int agentIndex,
		int neighborsCount,
		ref Agent[] agents,
		ref int[] neighbors,
		ref SteeringSettings[] steeringSettings
	) {
		ref Agent agent = ref agents[agentIndex];
		ref SteeringSettings settings = ref steeringSettings[agents[agentIndex].typeID];
		
		for (int i = 0; i < neighborsCount; i++)
		{
			int otherIdx = neighbors[i];
			
			if (otherIdx == agentIndex)
				continue;

			ref Agent otherAgent = ref agents[otherIdx];
			ref SteeringSettings otherSettings = ref steeringSettings[otherAgent.typeID];

			Vector3 delta = agent.position - otherAgent.position;
			float distSq = delta.sqrMagnitude;
			float minDist = settings.radius + otherSettings.radius;
			
			if (distSq < minDist * minDist && distSq > 1e-8f)
			{
				float dist = Mathf.Sqrt(distSq);
				Vector3 push = delta / dist * (minDist - dist) * 0.5f;
				
				agent.position += push;
				otherAgent.position -= push;
			}
		}
	}
}

public static class SteeringBehaviors
{
	public static Vector3 Seek(
		ref Agent movementData,
		ref SteeringSettings settings
	) {
		Vector3 toTarget = movementData.target - movementData.position;
		toTarget.y = 0f;

		// Desired velocity: full speed toward the target.
		// If already at the target, the desired velocity is zero, which still
		// yields a valid braking force (0 - currentVelocity), so no early-out.
		if (toTarget.sqrMagnitude < 1e-6f)
			return Vector3.zero;

		return toTarget.normalized * settings.maxSpeed;
	}

	public static Vector3 Separation(
		int agentIndex,
		int currNeighborsCount,
		ref Agent[] agents,
		ref int[] neighbors,
		ref SteeringSettings[] steeringSettings
	) {
		ref Agent movementData = ref agents[agentIndex];
		ref SteeringSettings settings = ref steeringSettings[agents[agentIndex].typeID];
		Vector3 position = movementData.position;

		// Accumulate weighted "away" directions as a desired velocity (m/s).
		Vector3 sepVelocity = Vector3.zero;

		for (int i = 0; i < currNeighborsCount; i++)
		{
			int otherIdx = neighbors[i];
			
			if (otherIdx == agentIndex)
				continue;

			ref Agent otherAgent = ref agents[otherIdx];
			ref SteeringSettings other = ref steeringSettings[otherAgent.typeID];

			Vector3 diff = position - otherAgent.position;
			diff.y = 0f;

			float distSq = diff.sqrMagnitude;

			// Guard: avoid NaN from /0 and skip only *exact* coincidence here;
			// handle it below with a deterministic fallback direction.
			if (distSq < 1e-8f)
			{
				// Deterministic "away" when exactly coincident, so stacks resolve.
				Vector3 fallback = new Vector3(
					Mathf.Cos(agentIndex * 2.399963f),
					0f,
					Mathf.Sin(agentIndex * 2.399963f)
				);
				
				sepVelocity += fallback * settings.maxSpeed;
				continue;
			}

			float dist = Mathf.Sqrt(distSq);
			float radius = settings.radius + other.radius;
			float range = radius * settings.personalSpace;

			// Guard against range == 0 (zero radii or zero personalSpace).
			if (range < 1e-4f || dist >= range)
				continue;

			// Falloff t in (0,1]; t*t gives a sharper push as dist -> 0.
			float t = 1f - dist / range;
			float strength = t * t;
			
			// Unit direction away from neighbor.
			Vector3 awayDir = diff / dist;

			// Desired velocity for THIS neighbor: full maxSpeed away, scaled by strength.
			sepVelocity += awayDir * (strength * settings.maxSpeed);
		}

		return sepVelocity;
	}
	
	public static Vector3 CollisionAvoidance(
		bool aggregated,
		int agentIndex,
		int neighborsCount,
		ref Agent[] agents,
		ref int[] neighbors,
		ref SteeringSettings[] steeringSettings
	) {
		ref SteeringSettings settings = ref steeringSettings[agents[agentIndex].typeID];
		float prediction = settings.avoidanceTime;
		if (prediction <= 0f)
			return Vector3.zero;

		ref Agent movementData = ref agents[agentIndex];
		Vector3 posA = movementData.position;
		Vector3 velA = movementData.velocity;
		velA.y = 0f;

		float radiusSq = settings.neighborsRadius * settings.neighborsRadius;

		Vector3 aggregatedVel = Vector3.zero;
		Vector3 bestVel = Vector3.zero;
		
		float bestTTC = float.PositiveInfinity;

		for (int i = 0; i < neighborsCount; i++)
		{
			int otherIdx = neighbors[i];
			if (otherIdx == agentIndex)
				continue;

			ref Agent otherAgent = ref agents[otherIdx];
			SteeringSettings other = steeringSettings[otherAgent.typeID]; // read-only

			Vector3 relPos = posA - otherAgent.position;
			relPos.y = 0f;
			
			if (relPos.sqrMagnitude > radiusSq)
				continue;

			Vector3 relVel = velA - otherAgent.velocity;
			relVel.y = 0f;

			// Approaching only
			if (Vector3.Dot(relVel, relPos) >= 0f)
				continue;

			float r = settings.radius + other.radius;
			float ttc = SteeringUtils.TimeToCollision(relPos, relVel, r);

			// Reject only genuinely invalid / non-imminent cases.
			// Keep ttc == 0 (already touching) so urgency saturates.
			if (float.IsNaN(ttc) || float.IsInfinity(ttc) || ttc < 0f || ttc >= prediction)
				continue;

			float urgency = 1f - ttc / prediction;   // (0, 1]

			// Avoidance direction: away from where B will be at contact.
			Vector3 futureA = posA + velA * ttc;
			Vector3 futureB = otherAgent.position + otherAgent.velocity * ttc;
			
			Vector3 delta = futureA - futureB;
			delta.y = 0f;

			Vector3 avoidanceDir;
			if (delta.sqrMagnitude > 1e-8f)
			{
				avoidanceDir = delta / Mathf.Sqrt(delta.sqrMagnitude);
			}
			else if (relPos.sqrMagnitude > 1e-8f)
			{
				avoidanceDir = relPos / Mathf.Sqrt(relPos.sqrMagnitude);
			}
			else
			{
				float ang = agentIndex * 2.399963f;    // deterministic fallback
				avoidanceDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
			}

			Vector3 desiredVel = avoidanceDir * (urgency * settings.maxSpeed);

			if (aggregated)
			{
				aggregatedVel += desiredVel;
			}
			else if (ttc < bestTTC)
			{
				bestTTC = ttc;
				bestVel = desiredVel;
			}
		}

		return aggregated ? aggregatedVel : bestVel;
	}
}

public static class NavMeshUtils
{
	public static Vector3 NavMeshPathFollow(
		int agentIDx,
		ref Agent movementData,
		ref SteeringSettings settings,
		ref NavMeshPath[] navMeshPath
	) {
		NavMeshPath path = navMeshPath[agentIDx];
		Vector3 position = movementData.position;
		Vector3 targetPos = movementData.target;

		int currentCornerIndex = movementData.currentCornerIndex;

		if (path == null) {
			path = new NavMeshPath();
			navMeshPath[agentIDx] = path;
		}

		// Recalculate path if needed
		if (path.corners.Length == 0 || Vector3.Distance(targetPos, path.corners[^1]) > 0.5f) {
			NavMesh.CalculatePath(position, targetPos, NavMesh.AllAreas, path);
			currentCornerIndex = 0;
			movementData.currentCornerIndex = currentCornerIndex;
		}

		if (path.corners.Length < 2)
			return Vector3.zero;

		// Advance segment if we passed it
		while (currentCornerIndex < path.corners.Length - 2)
		{
			Vector3 a = path.corners[currentCornerIndex];
			Vector3 b = path.corners[currentCornerIndex + 1];

			Vector3 ab = b - a;
			Vector3 ap = position - a;

			float t = Vector3.Dot(ap, ab) / ab.sqrMagnitude;
			
			if (t > 1f)
			{
				currentCornerIndex++;
				movementData.currentCornerIndex = currentCornerIndex;
			}
			else
			{
				break;
			}
		}

		Vector3 p0 = path.corners[currentCornerIndex];
		Vector3 p1 = path.corners[currentCornerIndex + 1];

		Vector3 steeringTarget;
		
		if (currentCornerIndex >= path.corners.Length - 2)
		{
			steeringTarget = p1;
		}
		else
		{
			Vector3 seg = p1 - p0;
			Vector3 toPos = position - p0;
			
			float proj = Mathf.Clamp01(Vector3.Dot(toPos, seg) / seg.sqrMagnitude);
			
			Vector3 closest = p0 + proj * seg;
			steeringTarget = closest + seg.normalized;
		}
		
		// seek behavior
		Vector3 toWaypoint = steeringTarget - position;
		toWaypoint.y = 0f;
		
		if (toWaypoint.sqrMagnitude < 1e-6f)
			return Vector3.zero;
			
		return toWaypoint.normalized * settings.maxSpeed;
	}
	
	public static NavMeshEdgeData FindConstraintPosVel(
		ref Agent agentData,
		float sampleRadius = 0.5f
	) {
		NavMeshEdgeData edgeHitData = default;
		
		Vector3 current = agentData.position;
		current += agentData.velocity * SteeringSimulator.TimeStep;

		// 1. Is the current position on the NavMesh?
		if (NavMesh.SamplePosition(current, out var hit, sampleRadius, NavMesh.AllAreas))
		{
			// Accept the sampled position if it's essentially the same point.
			// A tiny threshold avoids jitter from floating-point differences.
			if (Vector3.SqrMagnitude(hit.position - current) < 0.0001f)
			{
				// Still on the mesh — remember this as a safe fallback.
				agentData.lastKnownGoodPosition = current;
				edgeHitData.hit = false;
				return edgeHitData;
			}
			
			// 1. Calculate a vector pointing from where the agent tried to go 
			// to where it was forced to stop. Normalize it to get a "wall normal".
			Vector3 wallNormal = (hit.position - current).normalized;
			
			// Flatten the normal to the XZ plane
			wallNormal.y = 0; 
			wallNormal.Normalize();

			// 2. Use Vector3.ProjectOnPlane to remove the velocity component 
			// pushing into the wall, leaving only the parallel sliding velocity.
			edgeHitData.slideDir = Vector3.ProjectOnPlane(agentData.velocity, wallNormal);
			
			// We're within the sample radius but not exactly on the mesh —
			// the agent has drifted slightly. Correct it to the nearest valid point.
			edgeHitData.hitPos = hit.position;
			agentData.lastKnownGoodPosition = hit.position;
			
			edgeHitData.hit = true;
			return edgeHitData;
		}
		
		// 2. Fully off the NavMesh. Revert to the last known good position.
		edgeHitData.hitPos = agentData.lastKnownGoodPosition;
		
		// Kill velocity so the agent doesn't immediately try to leave again.
		// Optionally preserve the component pointing back toward the mesh,
		// but zeroing is simplest and avoids fighting the revert.
		edgeHitData.slideDir = Vector3.zero;
		return edgeHitData;
	}
}}
