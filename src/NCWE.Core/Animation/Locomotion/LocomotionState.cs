// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Animation.Locomotion;

public sealed record LocomotionState
{
	public string Id { get; init; } = "";

	public string Name { get; init; } = "";

	public double X { get; init; }

	public double Y { get; init; }

	public bool Loop { get; init; } = true;

	public double Speed { get; init; } = 1.0;

	public LocomotionMotion Motion { get; init; } = new LocomotionMotion();
}
