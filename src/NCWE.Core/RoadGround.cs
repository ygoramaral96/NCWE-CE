// SPDX-License-Identifier: GPL-3.0-only
using System;
using NCWE.Core.Terrain;

namespace NCWE.Core;

public sealed record RoadGround(float Slope = 33f, float Margin = 1.5f, bool ClearPlants = true)
{
	public RoadGround Validated()
	{
		return this with
		{
			Slope = (float.IsFinite(Slope) ? Math.Clamp(Slope, 10f, 80f) : 33f),
			Margin = (float.IsFinite(Margin) ? Math.Clamp(Margin, 0f, 30f) : 1.5f)
		};
	}

	public static TerrainShape? Of(RoadDefinition road, float halfWidth)
	{
		RoadGround ground = road.Ground;
		if ((object)ground == null || road.IsCable || !(halfWidth > 0f) || road.Points.IsDefault || road.Points.Length < 2)
		{
			return null;
		}
		return new TerrainShape(road.Id, RoadSpline.Sample(road.Points, 1f), halfWidth, ground.Slope, ground.Margin, ground.ClearPlants);
	}
}
