// SPDX-License-Identifier: GPL-3.0-only
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Core;

public interface IMaterialSource
{
	Task<MeshSurface?> ReadSurfaceAsync(ulong mesh, CancellationToken cancellation);

	Task<TextureData?> ReadTextureAsync(ulong texture, int maximumSize, CancellationToken cancellation);

	Task<MaskData?> ReadMaskAsync(ulong mask, int maximumSize, CancellationToken cancellation);

	Task<DecalMaterial?> ReadDecalAsync(ulong material, CancellationToken cancellation);
}
