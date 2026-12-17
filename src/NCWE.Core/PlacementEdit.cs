// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record PlacementEdit(SourceAnchor Source, PlacementTransform? Transform = null, bool Deleted = false)
{
	public ImmutableArray<int> DisabledShapes { get; init; } = ImmutableArray<int>.Empty;
}
