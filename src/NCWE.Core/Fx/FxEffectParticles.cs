// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Fx;

public sealed class FxEffectParticles
{
	public string System { get; init; } = "";

	public float Begin { get; init; }

	public float Duration { get; init; }

	public FxValue EmissionScale { get; init; } = FxValue.One;

	public FxValue Alpha { get; init; } = FxValue.One;

	public FxValue Size { get; init; } = FxValue.One;

	public FxValue Velocity { get; init; } = FxValue.One;
}
