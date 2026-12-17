// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core.Terrain;

public sealed class TerrainShape(string key, Vector3[] line, float halfWidth, float slope = 33f, float margin = 1.5f, bool clearPlants = true)
{
	public const float Below = 0.2f;

	public const float PlantMargin = 0.5f;

	public string Key { get; } = key;

	public Vector3[] Line { get; } = line;

	public float HalfWidth { get; } = halfWidth;

	public float Slope { get; } = slope;

	public float Margin { get; } = margin;

	public bool ClearPlants { get; } = clearPlants;

	public float Inner => HalfWidth + Margin;

	public float Tangent => MathF.Tan(Math.Clamp(Slope, 5f, 85f) * (float)Math.PI / 180f);
}
