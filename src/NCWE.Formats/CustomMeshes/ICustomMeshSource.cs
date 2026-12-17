// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Threading;
using NCWE.Core;

namespace NCWE.Formats.CustomMeshes;

public interface ICustomMeshSource
{
	bool Has(ulong hash);

	ArchiveResource? Find(ulong hash);

	MeshAsset LoadMesh(ulong hash, int surfaces, CancellationToken cancellation, Func<CustomMaterial, bool>? oneSided = null);

	IReadOnlyList<CookedFile> Cook(ulong hash, GameArchiveIndex index, IProgress<string>? progress, CancellationToken cancellation);
}
