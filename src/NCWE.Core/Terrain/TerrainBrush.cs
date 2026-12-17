// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Terrain;

public sealed record TerrainBrush(TerrainBrushKind Kind, float Radius = 8f, float Strength = 1f, float Hardness = 0.35f)
{
	public int Layer { get; init; } = 2;

	public float? TargetHeight { get; init; }

	public float NoiseScale { get; init; } = 32f;

	public int Seed { get; init; } = 1;

	public bool Erase { get; init; }

	public float PaintSlope { get; init; }

	public const float MinRadius = 0.5f;

	public const float MaxRadius = 256f;

	public float SlopeWeight(float slope)
	{
		if (PaintSlope == 0f)
		{
			return 1f;
		}
		float num = MathF.Abs(PaintSlope);
		float num2 = Math.Clamp((slope - (num - 4f)) / 8f, 0f, 1f);
		num2 = num2 * num2 * (3f - 2f * num2);
		if (!(PaintSlope > 0f))
		{
			return 1f - num2;
		}
		return num2;
	}

	public static float Terraced(float height, float step)
	{
		float num = height / step;
		float num2 = MathF.Floor(num);
		float num3 = Math.Clamp((num - num2 - 0.7f) / 0.3f, 0f, 1f);
		return (num2 + num3 * num3 * (3f - 2f * num3)) * step;
	}

	public float Falloff(float distance)
	{
		if (distance >= Radius)
		{
			return 0f;
		}
		float num = Math.Clamp(Hardness, 0f, 0.99f) * Radius;
		if (distance <= num)
		{
			return 1f;
		}
		float num2 = (distance - num) / (Radius - num);
		return 1f - num2 * num2 * (3f - 2f * num2);
	}

	public TerrainBrush Validated()
	{
		return this with
		{
			Radius = Math.Clamp(float.IsFinite(Radius) ? Radius : 8f, 0.5f, 256f),
			Strength = (float.IsFinite(Strength) ? Math.Clamp(Strength, -500f, 500f) : 1f),
			Hardness = (float.IsFinite(Hardness) ? Math.Clamp(Hardness, 0f, 1f) : 0.35f),
			NoiseScale = (float.IsFinite(NoiseScale) ? Math.Clamp(NoiseScale, 1f, 2000f) : 32f),
			Layer = Math.Clamp(Layer, 0, 31),
			PaintSlope = (float.IsFinite(PaintSlope) ? Math.Clamp(PaintSlope, -89f, 89f) : 0f)
		};
	}
}
