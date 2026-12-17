// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

public sealed record DecalMaterial(string Key)
{
	public ulong Diffuse { get; init; }

	public ulong Mask { get; init; }

	public ulong Gradient { get; init; }

	public Vector3 Color { get; init; } = Vector3.One;

	public float Alpha { get; init; } = 1f;

	public bool DiffuseAsMask { get; init; }

	public Vector4 UvRect { get; init; } = new Vector4(1f, 1f, 0f, 0f);

	public float Tiling { get; init; }

	public ulong Microblend { get; init; }

	public float MicroblendTiling { get; init; } = 1f;

	public float MicroblendContrast { get; init; } = 1f;

	public Vector2 MaskLevels { get; init; } = new Vector2(0f, 1f);

	public float Emissive { get; init; }

	public const float GroundCell = 128f;
}
