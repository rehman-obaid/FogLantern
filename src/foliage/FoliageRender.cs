using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Mathematics;
using UnityEngine.Rendering;

namespace FogLantern.Foliage {  
public class FoliageRender : MonoBehaviour
{
	[Header("References")]
	public Camera renderCam;
	public Terrain terrain;
	
	[Header("Mesh Data")]
	public FoliageType[] foliageTypes;
	public Material foliageMaterial;
	
	[Header("Grass Spawn Settings")]
	public int gridSize = 32;
	public int gridOffset = 0;
	public int cellSize = 1;
	public int maxInstancesPerCell = 1;
	public int maxPlacementAttempts = 10;
		
	// chunks data
	private Chunk[] chunks;
	[System.NonSerialized] private int chunkSize = 2;
	private int[] _chunkSortedIndices; // CSR: chunk c owns [chunks[c].startIDx, +count)
		
	// foliage instances data
	private FoliageInstance[] _grassInstances;
	private int[] _instanceType;
	private TypeRanges[] _typeRanges;
			
	// buffers data
	private ComputeBuffer _instancesBuffer;
	private ComputeBuffer[] _drawArgsBuffers;
	private uint[][] _drawArgsData;
	private MaterialPropertyBlock[] _propertyBlocks;
		
	// data for building visible indices
	[System.NonSerialized] private Plane[] _frustumPlanes = new Plane[6];
	private List<int> _visibleChunks = new();
	private int[] _visibleCounts;  // how many indices are valid in each type's array
	private int[] _visibleOffsets;  // start of type t's slice in _visibleIndicesAll
	private uint[] _visibleIndices;  // one array per foliage type (CPU side)
	private ComputeBuffer _visibleIndexBuffer;  // GPU side, one per type
		
	// draw bounds
	private Bounds _bounds;
		
	// cache
	private int[] _writeHeads = null;

	[Header("Debug Settings")]
	public bool debugEnabled = true;
	public bool drawChunks = false;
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
			CullChunks(renderCam);
			BuildVisibleIndices();
			DrawFoliage();	
		}
	}
		
	private void CullChunks(Camera cam)
	{
		GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);

		_visibleChunks.Clear();
		for (int i = 0; i < chunks.Length; i++)
		{
			if (chunks[i].count == 0)
				continue; // skip empty chunks

			if (GeometryUtility.TestPlanesAABB(_frustumPlanes, chunks[i].bounds))
			{
				_visibleChunks.Add(i);
			}
		}
	}
	
	private void BuildVisibleIndices()
	{
		int writeHead = 0;
		for (int t = 0; t < foliageTypes.Length; t++)
			_visibleCounts[t] = 0;

		// Pass 1: count per type (so we can lay out slices contiguously)
		for (int v = 0; v < _visibleChunks.Count; v++)
		{
			int c = _visibleChunks[v];
			int start = chunks[c].startIDx;
			int end = start + chunks[c].count;
			for (int k = start; k < end; k++)
			{
				int grassIdx = _chunkSortedIndices[k];
				_visibleCounts[_instanceType[grassIdx]]++;
			}
		}

		// Pass 2: prefix sum -> per-type offsets
		for (int t = 0; t < foliageTypes.Length; t++)
		{
			_visibleOffsets[t] = writeHead;
			writeHead += _visibleCounts[t];
		}

		// Pass 3: scatter using a write cursor per type
		// (reuse _writeHeads, reset to offsets)
		for (int t = 0; t < foliageTypes.Length; t++)
			_writeHeads[t] = _visibleOffsets[t];

		for (int v = 0; v < _visibleChunks.Count; v++)
		{
			int c = _visibleChunks[v];
			int start = chunks[c].startIDx;
			int end = start + chunks[c].count;
			for (int k = start; k < end; k++)
			{
				int grassIdx = _chunkSortedIndices[k];
				int t = _instanceType[grassIdx];
				_visibleIndices[_writeHeads[t]++] = (uint)grassIdx;
			}
		}

		// Single upload of the contiguous prefix
		if (writeHead > 0)
			_visibleIndexBuffer.SetData(_visibleIndices, 0, 0, writeHead);
	}
	
	private void OnDestroy()
	{
		ReleaseBuffers();
	}

    private void OnDrawGizmos()
    {
		if (!debugEnabled)
			return;
		
		if (drawChunks)
		{
			int numChunks = gridSize / chunkSize;
				
			// visualize chunks
			Vector3 chunkPos;
			for (int i = 0; i < numChunks*numChunks; i++)
			{
				if (!_visibleChunks.Contains(i)) continue;
				chunkPos = CellToWorld(i, numChunks, chunkSize, gridOffset);
				Gizmos.DrawWireCube(chunkPos, new Vector3(chunkSize, 0, chunkSize));
			}
		}
		
		if (drawGrassCells)
		{
			// visualize grid
			Vector3 cellPos;
			for (int i = 0; i < gridSize*gridSize; i++)
			{
				cellPos = CellToWorld(i, gridSize, cellSize, gridOffset);
				Gizmos.DrawWireCube(cellPos, new Vector3(cellSize, 0, cellSize));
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
		
		GenerateFoliageInstances();
		InitShadersData();
	}

	private void GenerateFoliageInstances()
	{
		float minDistance = cellSize * 0.3f;
		float halfCell = cellSize * 0.4f;

		int numChunks = gridSize / chunkSize;
		chunks = new Chunk[numChunks * numChunks];

		Vector3 halfChunkSize = Vector3.one * (chunkSize * 0.5f);
		halfChunkSize.y = 10f;  // ToDo: Fix this hardcoded value

		for (int i = 0; i < chunks.Length; i++)
		{
			Vector3 chunkPos = CellToWorld(i, numChunks, chunkSize, gridOffset);
			chunks[i] = new Chunk
			{
				bounds = new Bounds(chunkPos, halfChunkSize * 2f),
				count = 0,
				startIDx = 0
			};
		}

		// ------------------------------------------------------------
		// Pass 1: generate foliage (unchanged logic, but chunk counts
		// are derived in Pass 1b from the final spawn list to avoid
		// any divergence between count and placement).
		// ------------------------------------------------------------
		int maxInstances = (gridSize * gridSize) * maxInstancesPerCell;

		Vector3[] instancePoss = new Vector3[maxInstances];
		int[] tempTypes = new int[maxInstances];
		int[] tempTypeCounts = new int[foliageTypes.Length];
		
		int spawnCount = 0;
		Vector3[] cellPositions = new Vector3[maxInstancesPerCell];

		for (int i = 0; i < gridSize * gridSize; i++)
		{
			int placed = 0;
			Vector3 cellPos = CellToWorld(i, gridSize, cellSize, gridOffset);

			for (int j = 0; j < maxInstancesPerCell; j++)
			{
				bool found = false;
				Vector3 spawnPos = Vector3.zero;

				for (int attempt = 0; attempt < maxPlacementAttempts; attempt++)
				{
					float jitterX = UnityEngine.Random.Range(-halfCell, halfCell);
					float jitterZ = UnityEngine.Random.Range(-halfCell, halfCell);

					spawnPos = new Vector3(cellPos.x + jitterX, 0f, cellPos.z + jitterZ);
					// spawnPos.y = terrain.SampleHeight(spawnPos);
					spawnPos.y = 0;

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

					if (valid) { found = true; break; }
				}

				if (!found) continue;

				cellPositions[placed++] = spawnPos;

				int type = UnityEngine.Random.Range(0, foliageTypes.Length);
				tempTypes[spawnCount] = type;
				tempTypeCounts[type]++;
				
				instancePoss[spawnCount] = spawnPos;
				spawnCount++;
			}
		}

		Debug.Log($"Spawned Count {spawnCount}");

		if (spawnCount == 0)
		{
			_typeRanges = new TypeRanges[foliageTypes.Length];
			_writeHeads = new int[foliageTypes.Length];
			_grassInstances = System.Array.Empty<FoliageInstance>();
			_chunkSortedIndices = System.Array.Empty<int>();
			_bounds = default;
			return;
		}

		// ------------------------------------------------------------
		// Pass 2: type ranges + write heads (as before)
		// ------------------------------------------------------------
		_typeRanges = new TypeRanges[foliageTypes.Length];
		_writeHeads = new int[foliageTypes.Length];

		int start = 0;
		for (int t = 0; t < foliageTypes.Length; t++)
		{
			_typeRanges[t].startIDx = start;
			_typeRanges[t].count = tempTypeCounts[t];
			_writeHeads[t] = start;
			start += tempTypeCounts[t];
		}

		// ------------------------------------------------------------
		// Pass 3: compact into type-sorted _grassInstances.
		// We also need to remember, for each original spawn index,
		// which final index it landed at. That mapping is what feeds
		// the chunk-sorted index list in Pass 4.
		// ------------------------------------------------------------
		_grassInstances = new FoliageInstance[spawnCount];
		_instanceType = new int[spawnCount];

		int[] spawnToFinal = new int[spawnCount];
		
		for (int i = 0; i < spawnCount; i++)
		{
			int t = tempTypes[i];
			int dst = _writeHeads[t]++;

			Vector3 p = instancePoss[i];
			_grassInstances[dst].pos = new float3(p.x, p.y, p.z);
			_instanceType[dst] = t;
			
			spawnToFinal[i] = dst;
		}

		// ------------------------------------------------------------
		// Pass 4: chunk counts (CSR) + chunk-sorted index list.
		// Values in _chunkSortedIndices are indices into _grassInstances.
		// chunks[c].startIDx .. startIDx+count is a valid contiguous
		// range over _chunkSortedIndices.
		// ------------------------------------------------------------
		// 4a. count per chunk
		for (int i = 0; i < spawnCount; i++)
		{
			int c = WorldToCell(instancePoss[i], numChunks, chunkSize, gridOffset);
			chunks[c].count++;
		}

		// 4b. prefix sum -> chunk start indices
		start = 0;
		int[] chunkHeads = new int[chunks.Length];
		for (int c = 0; c < chunks.Length; c++)
		{
			chunks[c].startIDx = start;
			chunkHeads[c] = start;
			start += chunks[c].count;
		}

		// 4c. fill chunk-sorted index list using the spawn->final map
		_chunkSortedIndices = new int[spawnCount];
		for (int i = 0; i < spawnCount; i++)
		{
			int c = WorldToCell(instancePoss[i], numChunks, chunkSize, gridOffset);
			_chunkSortedIndices[chunkHeads[c]++] = spawnToFinal[i];
		}

		// ------------------------------------------------------------
		// Pass 5: global bounds (guard against empty)
		// ------------------------------------------------------------
		Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
		Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

		for (int i = 0; i < spawnCount; i++)
		{
			Vector3 p = instancePoss[i];
			min = Vector3.Min(min, p);
			max = Vector3.Max(max, p);
		}

		_bounds = new Bounds((min + max) * 0.5f, max - min);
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
		}
	
		int typeCount = foliageTypes.Length;
		_visibleCounts = new int[typeCount];
		_visibleOffsets = new int[typeCount];
		_visibleIndices = new uint[_grassInstances.Length];
		_visibleIndexBuffer = new ComputeBuffer(_grassInstances.Length, sizeof(uint), ComputeBufferType.Structured);
		
		foliageMaterial.SetBuffer("_all_instances", _instancesBuffer);
		foliageMaterial.SetBuffer("_visible_indices", _visibleIndexBuffer);
	}
	
	private void DrawFoliage()
	{
		for (int t = 0; t < foliageTypes.Length; t++)
		{
			int n = _visibleCounts[t];
			if (n == 0) continue;

			_drawArgsData[t][1] = (uint)n; // indirect instanceCount = visible count
			_drawArgsBuffers[t].SetData(_drawArgsData[t]); // upload args (5 uints, cheap)

			_propertyBlocks[t].SetInt("_visible_offset", _visibleOffsets[t]);

			Graphics.DrawMeshInstancedIndirect(
				foliageTypes[t].mesh, 0, foliageMaterial, _bounds,
				_drawArgsBuffers[t], 0, _propertyBlocks[t],
				ShadowCastingMode.Off, false);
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
		
		_visibleIndexBuffer?.Release();
		_visibleIndexBuffer = null;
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
	private Vector3 CellToWorld(
		int cellIndex,
		int gridSize,
		int cellSize,
		int gridOffset
	) {
		int x = cellIndex % gridSize;
		int z = cellIndex / gridSize;
		return new Vector3(
			x * cellSize - gridOffset + cellSize * 0.5f,
			0f,
			z * cellSize - gridOffset + cellSize * 0.5f
		);
	}
	
	private int WorldToCell(
		Vector3 worldPos,
		int gridSize,
		int cellSize,
		int gridOffset
	) {
		// Undo the +cellSize*0.5 and -gridOffset, then divide by cellSize
		int x = Mathf.FloorToInt((worldPos.x + gridOffset) / cellSize);
		int z = Mathf.FloorToInt((worldPos.z + gridOffset) / cellSize);

		// Optional bounds check
		if (x < 0 || x >= gridSize || z < 0 || z >= gridSize)
			return -1;

		return z * gridSize + x;
	}
	
    private Vector4[] GetViewFrustumPlaneNormals(Camera cam, ref Vector4[] planeNormals)
    {
        planeNormals = new Vector4[6];
        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);

        for (int i = 0; i < 6; i++)
        {
            planeNormals[i] = new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);
        }
        
        return planeNormals;
    }

}}
