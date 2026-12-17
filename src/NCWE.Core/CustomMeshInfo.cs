// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record CustomMeshInfo(string Id, string Name)
{
	public int Version { get; init; } = 1;

	public string SourceFile { get; init; } = "";

	public string SourceModel { get; init; } = "";

	public DateTimeOffset Created { get; init; }

	public DateTimeOffset Modified { get; init; }

	public CustomImportSettings Import { get; init; } = new CustomImportSettings();

	public ImmutableArray<CustomMaterial> Materials { get; init; } = ImmutableArray<CustomMaterial>.Empty;

	public Bounds3 Bounds { get; init; }

	public int Vertices { get; init; }

	public int Triangles { get; init; }

	public int Submeshes { get; init; }

	public ImmutableArray<string> Warnings { get; init; } = ImmutableArray<string>.Empty;

	public string Credits { get; init; } = "";

	public string MeshPath => CustomMeshPaths.Mesh(Id);

	public ulong Hash => Fnv1a64(MeshPath);

	public static ulong Fnv1a64(string path)
	{
		ulong num = 14695981039346656037uL;
		string text = path.ToLowerInvariant();
		foreach (char c in text)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num;
	}
}
