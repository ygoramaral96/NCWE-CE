// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Fx;

public sealed class FxModule
{
	public FxModuleKind Kind { get; init; }

	public FxValue A { get; init; } = FxValue.Zero;

	public FxValue B { get; init; } = FxValue.Zero;

	public FxValue C { get; init; } = FxValue.Zero;

	public float Scale { get; init; } = 1f;

	public bool WorldSpace { get; init; }

	public bool Modulate { get; init; } = true;

	public bool Absolute { get; init; }

	public bool SurfaceOnly { get; init; }

	public int Sides { get; init; } = 63;

	public bool Outward { get; init; }

	public bool BySpeed { get; init; }

	public Vector4 Distances { get; init; }

	public Vector2 Multipliers { get; init; } = Vector2.One;

	public float Interval { get; init; }

	public float Duration { get; init; }

	public bool ToPosition { get; init; }

	public Matrix4x4 Frame { get; init; } = Matrix4x4.Identity;

	public uint Seed { get; init; }
}
