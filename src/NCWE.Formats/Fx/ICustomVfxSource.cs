// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Formats.Fx;

public interface ICustomVfxSource
{
	bool Has(string path);

	FxEffect? ReadEffect(string path);

	FxSystem? ReadParticleSystem(string path);

	TextureData? Texture(ulong hash, int maximumSize);

	IReadOnlyList<CookedFile> Cook(string path, List<string>? notes = null);
}
