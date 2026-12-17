// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using NCWE.Core;

namespace NCWE.Formats.CustomMeshes;

public sealed record ImportedModel(ModelAnalysis Analysis, CustomGeometry Geometry, ImmutableArray<CustomMaterial> Materials, ImmutableArray<string> Warnings)
{
	public ImmutableDictionary<string, byte[]> Embedded { get; init; } = ImmutableDictionary<string, byte[]>.Empty;
}
