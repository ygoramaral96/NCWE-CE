// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using NCWE.Core;

namespace NCWE.Formats.CustomMeshes;

public sealed record ModelAnalysis(string ModelPath, CustomImportSettings Detected, ImmutableArray<CustomMaterial> Materials, ImmutableArray<string> Warnings, int Vertices, int Triangles, int Meshes, bool Skinned, Bounds3 SourceBounds)
{
	public ImmutableDictionary<string, string?> Textures { get; init; } = ImmutableDictionary<string, string>.Empty;
}
