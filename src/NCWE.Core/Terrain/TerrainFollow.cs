// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core.Terrain;

public static class TerrainFollow
{
	public readonly record struct Follow(float Delta, bool Gone);

	public const float FoliageBelow = 2.5f;

	public const float FoliageAbove = 1f;

	public const float ObjectBelow = 1.5f;

	public const float ObjectAbove = 0.75f;

	public static Follow? OnEditedGround(this TerrainSculptor sculptor, Vector3 position, float below, float above)
	{
		Vector2 position2 = new Vector2(position.X, position.Y);
		TerrainCellEdit terrainCellEdit = sculptor.Effective(TerrainCell.At(position2));
		if (terrainCellEdit == null)
		{
			return null;
		}
		if (terrainCellEdit.NoPlants != null && sculptor.PlantsCleared(position2))
		{
			return new Follow(0f, Gone: true);
		}
		float? num = sculptor.HeightAt(position2);
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			float num2 = sculptor.DeltaAt(position2);
			float num3 = valueOrDefault - num2;
			if (position.Z < num3 - below || position.Z > num3 + above)
			{
				return null;
			}
			bool flag = terrainCellEdit.Holes != null && sculptor.IsHole(position2);
			if (!((num2 != 0f) | flag))
			{
				return null;
			}
			return new Follow(num2, flag);
		}
		return null;
	}

	public static float? GroundMoved(TerrainSculptor sculptor, Func<Vector2, float> deltaBefore, Vector3 position, float below, float above)
	{
		Vector2 vector = new Vector2(position.X, position.Y);
		float? num = sculptor.HeightAt(vector);
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			float num2 = sculptor.DeltaAt(vector);
			float num3 = deltaBefore(vector);
			if (MathF.Abs(num2 - num3) < 0.005f)
			{
				return null;
			}
			float num4 = valueOrDefault - num2 + num3;
			if (position.Z < num4 - below || position.Z > num4 + above)
			{
				return null;
			}
			return num2 - num3;
		}
		return null;
	}
}
