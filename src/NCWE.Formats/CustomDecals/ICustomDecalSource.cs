// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Threading;
using NCWE.Core;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Formats.CustomDecals;

public interface ICustomDecalSource
{
	ArchiveResource? Find(ulong hash);

	DecalMaterial? Material(ulong hash);

	TextureData? Texture(ulong hash, int maximumSize);

	IReadOnlyList<CookedFile> Cook(string materialPath, CancellationToken cancellation = default(CancellationToken));
}
