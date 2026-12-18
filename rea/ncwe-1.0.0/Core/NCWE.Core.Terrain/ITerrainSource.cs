using System.Threading;

namespace NCWE.Core.Terrain;

public interface ITerrainSource
{
	TerrainBase? Read(TerrainCell cell, CancellationToken cancellation = default(CancellationToken));
}
