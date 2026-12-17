// SPDX-License-Identifier: GPL-3.0-only
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Core;

public interface IStreamingSource
{
	Task<SectorSnapshot> ReadSectorAsync(ulong hash, long maximumSourceBytes, CancellationToken cancellation);

	Task<MeshAsset> ReadMeshAsync(ulong hash, long maximumMeshBytes, long maximumSourceBytes, CancellationToken cancellation);
}
