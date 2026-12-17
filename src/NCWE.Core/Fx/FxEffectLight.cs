// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Fx;

public sealed class FxEffectLight
{
	public float Begin { get; init; }

	public float Duration { get; init; }

	public Vector3 Offset { get; init; }

	public Vector3 Color { get; init; } = Vector3.One;

	public FxValue Radius { get; init; } = FxValue.One;

	public FxValue Intensity { get; init; } = FxValue.One;

	public float Ev { get; init; }
}
