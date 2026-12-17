// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record MaterialAsset(string Id, string Name, CustomMaterial Material)
{
	public string Category { get; init; } = "";

	public ImmutableArray<string> Tags { get; init; } = ImmutableArray<string>.Empty;

	public string Source { get; init; } = "";

	public DateTimeOffset Created { get; init; }

	public DateTimeOffset Modified { get; init; }

	public int Version { get; init; } = 1;

	public static string NewId(string name)
	{
		return CustomMeshPaths.NewId(name, "material");
	}

	public static bool IsValidId(string id)
	{
		return CustomMeshPaths.IsValidId(id);
	}
}
