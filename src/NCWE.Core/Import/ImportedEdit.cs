// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core.Import;

public sealed record ImportedEdit(string SectorPath, int ExpectedNodes, int Index, string NodeType, bool Deleted)
{
	public string Name { get; init; } = "";

	public Vector3? Position { get; init; }

	public Quaternion? Rotation { get; init; }

	public Vector3? Scale { get; init; }

	public int ExpectedParts { get; init; } = -1;

	public ImmutableArray<ImportedPartEdit> Parts { get; init; } = ImmutableArray<ImportedPartEdit>.Empty;

	[JsonIgnore]
	public bool WholeNode => Parts.IsDefaultOrEmpty;
}
