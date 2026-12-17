// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record TrafficLink(string Lane)
{
	public float ExitPosition { get; init; }

	public float EntryPosition { get; init; }

	public byte Probability { get; init; } = byte.MaxValue;

	public bool Sharp { get; init; }
}
