// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed record PreparedNode(string Id, worldNode Node, PlacementTransform Transform, string? GlobalReference, Bounds3 Bounds)
{
	public bool AlwaysLoaded { get; init; }

	public bool PopulationRegistry { get; init; }

	public float? StreamingDistance { get; init; }
}
