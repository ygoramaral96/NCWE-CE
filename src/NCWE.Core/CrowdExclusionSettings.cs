// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record CrowdExclusionSettings
{
	public ImmutableArray<Vector3> Outline { get; init; } = ZoneSettings.Box;

	public float Height { get; init; } = 1f;

	public bool Enabled { get; init; } = true;

	public bool ForBlockade { get; init; }

	public CrowdExclusionSettings Validated()
	{
		ZoneSettings zoneSettings = Shape().Validated();
		return this with
		{
			Outline = zoneSettings.Outline,
			Height = zoneSettings.Height
		};
	}

	public ZoneSettings Shape()
	{
		return new ZoneSettings
		{
			Outline = Outline,
			Height = Height
		};
	}
}
