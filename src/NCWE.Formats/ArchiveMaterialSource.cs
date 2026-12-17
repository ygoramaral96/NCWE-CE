// SPDX-License-Identifier: GPL-3.0-only
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Formats;

public sealed class ArchiveMaterialSource(GameArchiveIndex index) : IMaterialSource
{
	public Task<MeshSurface?> ReadSurfaceAsync(ulong mesh, CancellationToken cancellation)
	{
		return index.ReadSurfaceAsync(mesh, cancellation);
	}

	public Task<TextureData?> ReadTextureAsync(ulong texture, int maximumSize, CancellationToken cancellation)
	{
		return index.ReadTextureAsync(texture, maximumSize, cancellation);
	}

	public Task<MaskData?> ReadMaskAsync(ulong mask, int maximumSize, CancellationToken cancellation)
	{
		return index.ReadMaskAsync(mask, maximumSize, cancellation);
	}

	public Task<DecalMaterial?> ReadDecalAsync(ulong material, CancellationToken cancellation)
	{
		return index.ReadDecalAsync(material, cancellation);
	}
}
