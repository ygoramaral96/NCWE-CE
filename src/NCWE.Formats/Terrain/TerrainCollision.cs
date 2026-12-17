// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;
using NCWE.Core.Terrain;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Terrain;

public sealed record TerrainCollision(ulong SectorHash, string SectorPath, int Placement, int NodeIndex, System.Numerics.Vector3 NodePosition, System.Numerics.Vector3 ActorPosition, System.Numerics.Quaternion ActorOrientation, float RowScale, float ColumnScale, float HeightScale, string[] Materials, byte[] MaterialIndices, PhysxHeightField Field)
{
	public int ExpectedNodes { get; init; }

	public worldTerrainCollisionNode? Node { get; init; }

	public bool Standard
	{
		get
		{
			if (MathF.Abs(ActorOrientation.X - 0.5f) < 0.001f && MathF.Abs(ActorOrientation.Y - 0.5f) < 0.001f && MathF.Abs(ActorOrientation.Z - 0.5f) < 0.001f)
			{
				return MathF.Abs(ActorOrientation.W - 0.5f) < 0.001f;
			}
			return false;
		}
	}

	public float? HeightAt(float x, float y)
	{
		float num = (x - ActorPosition.X) / ColumnScale;
		float num2 = (y - ActorPosition.Y) / RowScale;
		if (num < 0f || num2 < 0f || num > (float)(Field.Columns - 1) || num2 > (float)(Field.Rows - 1))
		{
			return null;
		}
		int num3 = Math.Min((int)num, Field.Columns - 2);
		int num4 = Math.Min((int)num2, Field.Rows - 2);
		float num5 = num - (float)num3;
		float num6 = num2 - (float)num4;
		float num7 = Field.Heights[Field.Index(num4, num3)];
		float num8 = Field.Heights[Field.Index(num4, num3 + 1)];
		float num9 = Field.Heights[Field.Index(num4 + 1, num3)];
		float num10 = Field.Heights[Field.Index(num4 + 1, num3 + 1)];
		float num11 = (num7 * (1f - num5) + num8 * num5) * (1f - num6) + (num9 * (1f - num5) + num10 * num5) * num6;
		return ActorPosition.Z + num11 * HeightScale;
	}

	public System.Numerics.Vector2 SamplePosition(int row, int column)
	{
		return new System.Numerics.Vector2(ActorPosition.X + (float)column * ColumnScale, ActorPosition.Y + (float)row * RowScale);
	}
}
