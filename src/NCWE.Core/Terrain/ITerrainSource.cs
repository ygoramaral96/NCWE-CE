// SPDX-License-Identifier: GPL-3.0-only
using System.Threading;

namespace NCWE.Core.Terrain;

public interface ITerrainSource
{
	TerrainBase? Read(TerrainCell cell, CancellationToken cancellation = default(CancellationToken));
}
