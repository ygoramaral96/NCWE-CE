// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record DebugMarker(string Kind, Vector4 Color, float Radius)
{
	public ImmutableArray<DebugBox> Boxes { get; init; } = ImmutableArray<DebugBox>.Empty;
}
