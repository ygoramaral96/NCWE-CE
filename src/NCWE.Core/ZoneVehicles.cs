// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record ZoneVehicles
{
	public float SpeedLimit { get; init; } = 30f;

	public bool Dismount { get; init; }

	public bool Summoning { get; init; }

	public bool NoTraffic { get; init; } = true;
}
