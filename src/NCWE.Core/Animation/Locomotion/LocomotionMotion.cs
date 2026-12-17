// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Animation.Locomotion;

public sealed record LocomotionMotion
{
	public string Type { get; init; } = "native";

	public string Clip { get; init; } = "";

	public string Parameter { get; init; } = "speed";

	public string ParameterY { get; init; } = "directionY";

	public MotionPoint[] Points { get; init; } = Array.Empty<MotionPoint>();
}
