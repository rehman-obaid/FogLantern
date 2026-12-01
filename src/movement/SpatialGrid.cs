using System;
using UnityEngine;

namespace FogLantern.SteeringAgent {
public class SpatialGrid {
	private struct Cell
	{
		public int startIDx;
		public int agentCount;
		
		// current num agents in this cell
		public int __currAgentCount;
	}
	
	public int cellSize = 8;
	public Vector2 worldSize = new(256, 256);
	
	private Cell[] _cells;
	private int _cellsX, _cellsZ;
	private int[] _sortedAgents;
	
	public void CreateSpatialGrid(
		Vector2 worldSize,
		int cellSize,
		int agentsCount
	) {
		this.worldSize = worldSize;
		this.cellSize = cellSize;
		
		_cellsX = Mathf.CeilToInt(worldSize.x / cellSize);
		_cellsZ = Mathf.CeilToInt(worldSize.y / cellSize);

		_cells = new Cell[_cellsX * _cellsZ];
		
		_sortedAgents = new int[agentsCount];
	}

	public void UpdateCellsData(
		int agentsLength,
		in Agent[] agents
	) {
		// reset _cells data
		for (int i = 0; i < _cells.Length; i++)
		{
			_cells[i].startIDx = -1;
			_cells[i].agentCount = 0;
			_cells[i].__currAgentCount = 0;
		}
		
		// calculate num agents per cell
		for (int i = 0; i < agentsLength; i++)
		{
			int cell = GetCellIndex(agents[i].position);
			_cells[cell].agentCount++;
		}
		
		// calculate start index of each cell
		// cell start index is equal to num agents in preceding cell 
		int start = 0;
		for (int i = 0; i < _cells.Length; i++)
		{
			_cells[i].startIDx = start;
			start += _cells[i].agentCount;
		}
		
		// bucket agents indices according to the cell it belongs,
		// so agents belonging to the same cell are stored contiguously
		// 	1. get agent cell from it's position
		// 	2. calculate agent position in sorted agents array
		//			calculated as cell start index + num agents in that cell
		for (int i = 0; i < agentsLength; i++)
		{
			int cell = GetCellIndex(agents[i].position);
			
			int dst = _cells[cell].startIDx + _cells[cell].__currAgentCount;
			
			_sortedAgents[dst] = i;
			_cells[cell].__currAgentCount++;
		}
	}

	public int GetNeighboringAgents(
		Vector3 position, 
		int[] outputAgentIndices,
		int maxResults
	) {
		GetCellCoords(position, out int cx, out int cy);
		
		int agentCount = 0;
		
		// Pre-calculate bounds to avoid Mathf calls in inner loop
		int minY = cy > 0 ? cy - 1 : 0;
		int maxY = cy < _cellsZ - 1 ? cy + 1 : _cellsZ - 1;
		int minX = cx > 0 ? cx - 1 : 0;
		int maxX = cx < _cellsX - 1 ? cx + 1 : _cellsX - 1;
		
		for (int y = minY; y <= maxY; y++)
		{
			int row = y * _cellsX;
			
			for (int x = minX; x <= maxX; x++)
			{
				int cellIndex = row + x;
				ref readonly Cell cell = ref _cells[cellIndex];
				
				int end = cell.startIDx + cell.agentCount;
				
				for (int i = cell.startIDx; i < end && agentCount < maxResults; i++)
				{
					outputAgentIndices[agentCount++] = _sortedAgents[i];
				}
			}
		}
		
		return agentCount;
	}
	
	private void GetCellCoords(
		Vector3 position,
		out int x, out int y
	) {
		x = Mathf.Clamp((int)((position.x + worldSize.x * 0.5f) / cellSize), 0, _cellsX - 1);
		y = Mathf.Clamp((int)((position.z + worldSize.y * 0.5f) / cellSize), 0, _cellsZ - 1);
	}
	
	private int GetCellIndex(Vector3 position)
	{
		int x = Mathf.Clamp((int)((position.x + worldSize.x * 0.5f) / cellSize), 0, _cellsX - 1);
		int y = Mathf.Clamp((int)((position.z + worldSize.y * 0.5f) / cellSize), 0, _cellsZ - 1);
		return y * _cellsX + x;
	}
	
	public void Debug()
	{
		float cellRadius = cellSize * 0.5f;
		
		for (int x = 0; x < _cellsX; x++)
		{
			for (int y = 0; y < _cellsZ; y++)
			{
				Gizmos.DrawWireCube
				(
					new Vector3(
						-worldSize.x * 0.5f + cellRadius + x * cellSize,
						0f,
						-worldSize.y * 0.5f + cellRadius + y * cellSize
					),
					new Vector3(cellSize, 0f, cellSize)
				);
			}
		}
	}
}}
