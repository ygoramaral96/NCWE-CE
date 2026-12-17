// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Animation.Locomotion;

public sealed record LocomotionTransition
{
	public string Id { get; init; } = "";

	public string From { get; init; } = "";

	public string To { get; init; } = "";

	public double Duration { get; init; } = 0.15;

	public double? ExitTime { get; init; }

	public bool SyncPhase { get; init; }

	public bool Interrupt { get; init; }

	public int Priority { get; init; }

	public LocomotionCondition[] Conditions { get; init; } = Array.Empty<LocomotionCondition>();
}
