using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Mathematics;
using UnityEngine.Rendering;

namespace FogLantern.Foliage {  
public class FoliageRender : MonoBehaviour
{
	// Public fields
	[Header("References")]
	public Camera renderCam;
	public Terrain terrain;
	
	[Header("Mesh Data")]
	public FoliageType[] foliageTypes;
	public Material grassNoCullMat;
	
	[Header("Grass Spawn Settings")]
	public int gridSize = 32;
	public float gridOffset = 0.0f;
	public float cellSize = 1f;
	public int maxInstancesPerCell = 1;
	public int maxPlacementAttempts = 10;
		
	// other
	private Bounds _bounds;
		
	private FoliageInstance[] _grassInstances;
	private TypeRanges[] _typeRanges;
	private int[] _writeHeads = null;
	
	private ComputeBuffer _instancesBuffer;
	private ComputeBuffer[] _drawArgsBuffers;
	private uint[][] _drawArgsData;
	private MaterialPropertyBlock[] _propertyBlocks;

	[Header("Debug Settings")]
	public bool debugEnabled = true;
	public bool drawGrassCells = false;
	public bool drawBounds = false;
	
	
	private void Start() 
	{
		InitializeFoliage();
	}

	private void Update()
	{		
		if (IsOK())
		{
			CullFoliageCells();
			DrawFoliage();	
		}
	}
	
	private void OnDestroy()
	{
		ReleaseBuffers();
	}

    private void OnDrawGizmos()
    {
		if (!debugEnabled)
			return;
		
		if (drawGrassCells)
		{
			// visualize grid
			Vector3 cellPos;
			for (int idx = 0; idx < gridSize*gridSize; idx++)
			{
				cellPos = CellToWorld(idx);
				Gizmos.DrawWireCube(cellPos, new Vector3(cellSize, 0, cellSize));
			}
			
			if (false && _grassInstances != null)
			{
				Gizmos.color = Color.green;
				foreach (var gi in _grassInstances)
					Gizmos.DrawSphere(gi.pos, 0.1f);
			}
		}
		
		if (drawBounds)
		{
			Gizmos.color = Color.red;
			Gizmos.DrawWireCube(_bounds.center, _bounds.size);
		}
	}

	private bool IsOK()
	{
		if (renderCam == null || terrain == null)
		{
			UnityEngine.Debug.LogError("References not set");
			return false;
		}

		return true;
	}

	private void InitializeFoliage()
	{
		if (!IsOK())
			return;
		
		for (int i = 0; i < foliageTypes.Length; i++)
			foliageTypes[i].count = 0;
				
		GenerateFoliageInstances();
		InitShadersData();
	}

	private void GenerateFoliageInstances()
	{
		// --- Pass 1: generate foliage ---
		int maxInstances = (gridSize * gridSize) * maxInstancesPerCell;
				
		int[] tempTypes = new int[maxInstances];
		Vector3[] tempInstances = new Vector3[maxInstances];
		
		float minDistance = cellSize * 0.3f;
		float halfCell = cellSize * 0.4f;
		
		int spawnCount = 0;
		Vector3 cellPos;
		Vector3[] cellPositions = new Vector3[maxInstancesPerCell];

		for (int i = 0; i < gridSize * gridSize; i++)
		{
			cellPos = CellToWorld(i);

			int placed = 0;
			for (int j = 0; j < maxInstancesPerCell; j++)
			{
				Vector3 spawnPos = Vector3.zero;
				bool found = false;

				for (int attempt = 0; attempt < maxPlacementAttempts; attempt++)
				{
					float jitterX = UnityEngine.Random.Range(-halfCell, halfCell);
					float jitterZ = UnityEngine.Random.Range(-halfCell, halfCell);

					spawnPos = new Vector3(cellPos.x + jitterX, 0, cellPos.z + jitterZ);
					spawnPos.y = terrain.SampleHeight(spawnPos);

					// Check against already-placed positions in this cell
					bool valid = true;
					for (int k = 0; k < placed; k++)
					{
						float dx = spawnPos.x - cellPositions[k].x;
						float dz = spawnPos.z - cellPositions[k].z;
						if (dx * dx + dz * dz < minDistance * minDistance)
						{
							valid = false;
							break;
						}
					}

					if (valid)
					{
						found = true;
						break;
					}
				}

				if (!found)
					continue; // skip if we couldn't find a valid spot

				cellPositions[placed] = spawnPos;
				placed++;

				tempTypes[spawnCount] = UnityEngine.Random.Range(0, foliageTypes.Length);
				tempInstances[spawnCount] = spawnPos;
				foliageTypes[tempTypes[spawnCount]].count++;
				spawnCount++;
			}
		}
		
		System.Array.Resize(ref tempTypes, spawnCount);
		System.Array.Resize(ref tempInstances, spawnCount);
		Debug.Log($"Spawned Count {spawnCount}");
		
		// --- Pass 2: tally counts ---
		int[] counts = new int[foliageTypes.Length];
		for (int i = 0; i < spawnCount; i++)
			counts[tempTypes[i]]++;

		// --- Pass 3: compute ranges + write heads ---
		_typeRanges = new TypeRanges[foliageTypes.Length];
		_writeHeads = new int[foliageTypes.Length];
		int start = 0;
		for (int t = 0; t < foliageTypes.Length; t++)
		{
			_typeRanges[t].startIdx = start;
			_typeRanges[t].count = counts[t];
			_writeHeads[t] = start;
			start += counts[t];
		}

		// --- Pass 4: compact directly into the final buffer ---
		float3 tempPos;
		_grassInstances = new FoliageInstance[spawnCount]; // final, compact, type-sorted
				
		for (int i = 0; i < spawnCount; i++)
		{
			int t = tempTypes[i];
			
			tempPos.x = tempInstances[i].x;
			tempPos.y = tempInstances[i].y;
			tempPos.z = tempInstances[i].z;
			
			_grassInstances[_writeHeads[t]++].pos = tempPos;
		}
		
		// --- Pass 5: Finally, calculate foliage bounds ---
		Vector3 min = Vector3.one * float.MaxValue;
		Vector3 max = Vector3.one * float.MinValue;
		
		for (int i = 0; i < spawnCount; i++)
		{
			Vector3 instancePos = tempInstances[i];
			min = Vector3.Min(min, instancePos);
			max = Vector3.Max(max, instancePos);
		}
		
		_bounds = new Bounds((min + max) * 0.5f, max - min);
				
		/*
		Debug.Log(
			$"Type {i} | " +
			$"Start: {_typeRanges[i].startIdx} | " +
			$"Count: {_typeRanges[i].count}"
		);
		*/
	}
		
	private void InitShadersData()
	{
		ReleaseBuffers();
		
		_instancesBuffer = new ComputeBuffer(_grassInstances.Length, sizeof(float) * 3);
		_instancesBuffer.SetData(_grassInstances);

		_drawArgsBuffers = new ComputeBuffer[foliageTypes.Length];
		_drawArgsData = new uint[foliageTypes.Length][];
		
		_propertyBlocks = new MaterialPropertyBlock[foliageTypes.Length];
		
		for (int i = 0; i < foliageTypes.Length; i++)
		{
			_drawArgsBuffers[i] = new ComputeBuffer(
				5,
				sizeof(uint),
				ComputeBufferType.IndirectArguments
			);
			
			_drawArgsData[i] = new uint[5];
			_drawArgsData[i][0] = foliageTypes[i].mesh.GetIndexCount(0);
			_drawArgsData[i][1] = (uint)_typeRanges[i].count;
			_drawArgsData[i][2] = foliageTypes[i].mesh.GetIndexStart(0);
			_drawArgsData[i][3] = foliageTypes[i].mesh.GetBaseVertex(0);
			_drawArgsData[i][4] = 0;
			
			_drawArgsBuffers[i].SetData(_drawArgsData[i]);
			
			_propertyBlocks[i] = new MaterialPropertyBlock();
			_propertyBlocks[i].SetInt("_InstanceStartIndex", _typeRanges[i].startIdx);
		}

		grassNoCullMat.SetBuffer("all_instances", _instancesBuffer);
	}
	
	private void CullFoliageCells()
	{
	}
	
	private void DrawFoliage()
	{
		for (int i = 0; i < foliageTypes.Length; i++)
		{			
			FoliageType type = foliageTypes[i];
			
			if (type.mesh == null || grassNoCullMat == null)
				continue;

			int instanceCount = _typeRanges[i].count;
			if (instanceCount <= 0) continue;
						
			// Draw indirectly without culling
			Graphics.DrawMeshInstancedIndirect(
				type.mesh,
				0,
				grassNoCullMat,
				_bounds,
				_drawArgsBuffers[i],
				0,
				_propertyBlocks[i],
				ShadowCastingMode.Off,
				false
			);
		}
	}
	
	private void ReleaseBuffers()
	{
		if (_instancesBuffer != null)
		{ 
			_instancesBuffer.Release();
			_instancesBuffer = null; 
		}
		
		if (_drawArgsBuffers != null)
		{
			for (int i = 0; i < _drawArgsBuffers.Length; i++)
				_drawArgsBuffers[i]?.Release();
		}
		
		_drawArgsBuffers = null;
		_drawArgsData = null;
	}
	
	public void RegenerateFoliage()
	{		
		// ToDo-Set a flag here to stop rendering before reinitialization
		
		_grassInstances = null;
		ReleaseBuffers();
		InitializeFoliage();
	}
	
	// ==================================
	// Helper methods
	// ==================================
	private Vector3 CellToWorld(int cellIndex)
	{
		int x = cellIndex % gridSize;
		int z = cellIndex / gridSize;
		return new Vector3(
			x * cellSize - gridOffset + cellSize * 0.5f,
			0f,
			z * cellSize - gridOffset + cellSize * 0.5f
		);
	}
}}
