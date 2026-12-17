// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public static class ElevatorLayout
{
	public const float PanelHeight = 1.475f;

	public const float PanelSide = 0.3f;

	public const float WallGap = 0.06f;

	public const float WallThickness = 0.2f;

	public static Quaternion Rotation(ElevatorDefinition e, float extraYaw = 0f)
	{
		return Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (e.Yaw + extraYaw) * (float)Math.PI / 180f);
	}

	public static Vector3 World(ElevatorDefinition e, Vector3 canonical)
	{
		return e.Position + Vector3.Transform(canonical, Rotation(e));
	}

	public static PlacementTransform Cabin(ElevatorDefinition e, int floor)
	{
		return new PlacementTransform(World(e, new Vector3(0f, 0f, e.Floors[floor].Height)), Rotation(e, e.TypeInfo.CabinYaw), Vector3.One);
	}

	public static PlacementTransform Marker(ElevatorDefinition e, int floor)
	{
		return Cabin(e, floor);
	}

	public static PlacementTransform Panel(ElevatorDefinition e, int floor)
	{
		ElevatorType typeInfo = e.TypeInfo;
		float x = typeInfo.DoorCenter + (typeInfo.DoorWidth / 2f + 0.3f) * (float)((!e.PanelOnLeft) ? 1 : (-1));
		float wallY = typeInfo.WallY;
		return new PlacementTransform(World(e, new Vector3(x, wallY, e.Floors[floor].Height + 1.475f)), Rotation(e, -90f), Vector3.One);
	}

	public static PlacementTransform? LandingDoor(ElevatorDefinition e, int floor)
	{
		ElevatorType typeInfo = e.TypeInfo;
		if (!typeInfo.HasLandingDoor || !e.Floors[floor].Door)
		{
			return null;
		}
		return new PlacementTransform(World(e, typeInfo.LandingDoorPivot + new Vector3(0f, 0f, e.Floors[floor].Height)), Rotation(e, typeInfo.LandingDoorYaw), Vector3.One);
	}

	public static (float Bottom, float Top) Extent(ElevatorDefinition e)
	{
		float item = e.Floors[0].Height - e.TypeInfo.Below;
		ImmutableArray<ElevatorFloor> floors = e.Floors;
		return (Bottom: item, Top: floors[floors.Length - 1].Height + e.TypeInfo.Above);
	}

	public static Bounds3 Bounds(ElevatorDefinition e)
	{
		ElevatorType typeInfo = e.TypeInfo;
		(float Bottom, float Top) tuple = Extent(e);
		float item = tuple.Bottom;
		float item2 = tuple.Top;
		List<Vector3> list = new List<Vector3>();
		float[] array = new float[2]
		{
			typeInfo.Min.X - 1f,
			typeInfo.Max.X + 1f
		};
		foreach (float x in array)
		{
			float[] array2 = new float[2]
			{
				typeInfo.Min.Y - 1.2f,
				typeInfo.Max.Y + 0.3f
			};
			foreach (float y in array2)
			{
				float[] array3 = new float[2] { item, item2 };
				foreach (float z in array3)
				{
					list.Add(World(e, new Vector3(x, y, z)));
				}
			}
		}
		return Bounds3.From(list);
	}

	public static ImmutableArray<CollisionShape> ShaftShapes(ElevatorDefinition e)
	{
		ElevatorType typeInfo = e.TypeInfo;
		(float Bottom, float Top) tuple = Extent(e);
		float item = tuple.Bottom;
		float item2 = tuple.Top;
		float num = 0.06f;
		float num2 = 0.2f;
		float num3 = typeInfo.Min.X - num;
		float num4 = typeInfo.Max.X + num;
		float num5 = typeInfo.Min.Y - num;
		float num6 = typeInfo.Max.Y + num;
		ImmutableArray<CollisionShape>.Builder shapes = ImmutableArray.CreateBuilder<CollisionShape>();
		Box(num3 - num2, num4 + num2, num6, num6 + num2, item, item2);
		Box(num3 - num2, num3, num5 - num2, num6, item, item2);
		Box(num4, num4 + num2, num5 - num2, num6, item, item2);
		Box(num3 - num2, num4 + num2, num5 - num2, num6 + num2, item - num2, item);
		Box(num3 - num2, num4 + num2, num5 - num2, num6 + num2, item2, item2 + num2);
		float num7 = MathF.Min(typeInfo.DoorWidth / 2f, (num4 - num3) / 2f - 0.05f);
		float num8 = Math.Max(num3 + 0.05f, typeInfo.DoorCenter - num7);
		float num9 = Math.Min(num4 - 0.05f, typeInfo.DoorCenter + num7);
		Box(num3, num8, num5 - num2, num5, item, item2);
		Box(num9, num4, num5 - num2, num5, item, item2);
		float az = item;
		foreach (ElevatorFloor floor in e.Floors)
		{
			Box(num8, num9, num5 - num2, num5, az, floor.Height);
			az = floor.Height + typeInfo.DoorHeight;
		}
		Box(num8, num9, num5 - num2, num5, az, item2);
		return shapes.ToImmutable();
		void Box(float ax, float bx, float ay, float by, float num10, float bz, string material = "concrete.physmat")
		{
			if (!(bx - ax < 0.01f) && !(by - ay < 0.01f) && !(bz - num10 < 0.01f))
			{
				shapes.Add(new CollisionShape(CollisionShapeKind.Box, new Vector3((ax + bx) / 2f, (ay + by) / 2f, (num10 + bz) / 2f), Quaternion.Identity, new Vector3((bx - ax) / 2f, (by - ay) / 2f, (bz - num10) / 2f))
				{
					Preset = "World Static",
					Material = material
				});
			}
		}
	}
}
