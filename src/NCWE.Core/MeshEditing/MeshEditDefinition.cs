// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core.MeshEditing;

public sealed record MeshEditDefinition(string Id, string Name, MeshReference Source)
{
	public string? SourceFingerprint { get; init; }

	public ImmutableArray<MeshEditOp> Ops { get; init; } = ImmutableArray<MeshEditOp>.Empty;

	public bool AllLods { get; init; }
}
