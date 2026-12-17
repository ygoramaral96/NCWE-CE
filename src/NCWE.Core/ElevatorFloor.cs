// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record ElevatorFloor(float Height, string Name)
{
	public bool Door { get; init; } = true;
}
