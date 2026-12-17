// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.Terrain;

public sealed record TerrainExportSummary(int Cells, int Collisions, int CellsWithoutCollision, int SculptedCells, int PaintedCells, int CutCells, string[] Notes)
{
	public int Proxies { get; init; }

	public int PlantNodes { get; init; }

	public int PlantsMoved { get; init; }

	public int PlantsRemoved { get; init; }
}
