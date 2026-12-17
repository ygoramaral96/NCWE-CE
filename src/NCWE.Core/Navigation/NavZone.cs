// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core.Navigation;

public sealed record NavZone(string Id, string Name, NavZoneKind Kind, Vector3 Position, Vector3 Size, float Yaw)
{
	public NavArea Area { get; init; } = NavArea.Regular;

	public NavAgents Agents { get; init; } = NavAgents.Both;

	[JsonIgnore]
	public float Bottom => Position.Z - Size.Z / 2f;

	[JsonIgnore]
	public float Top => Position.Z + Size.Z / 2f;

	public const float MinimumSize = 0.2f;

	public const float MaximumSize = 600f;

	public static readonly IReadOnlyList<NavArea> WalkableAreas = new _003C_003Ez__ReadOnlyArray<NavArea>(new NavArea[7]
	{
		NavArea.Regular,
		NavArea.Road,
		NavArea.Pavement,
		NavArea.Terrain,
		NavArea.Stairs,
		NavArea.Crouchable,
		NavArea.Drones
	});

	public static string NewId()
	{
		return "n:" + Guid.NewGuid().ToString("N");
	}

	public static bool IsZoneId(string? id)
	{
		return id?.StartsWith("n:", StringComparison.Ordinal) ?? false;
	}

	public bool For(NavAgent agent)
	{
		return ((uint)Agents & (uint)((agent != NavAgent.Vehicle) ? 1 : 2)) != 0;
	}

	public NavZone Validated()
	{
		if (!IsZoneId(Id))
		{
			throw new InvalidDataException("A navigation zone has an invalid identity.");
		}
		if (!Enum.IsDefined(Kind))
		{
			throw new InvalidDataException("A navigation zone has an unknown kind.");
		}
		if (!float.IsFinite(Position.X + Position.Y + Position.Z + Size.X + Size.Y + Size.Z + Yaw))
		{
			throw new InvalidDataException("A navigation zone must be finite.");
		}
		if ((Agents & NavAgents.Both) == 0)
		{
			throw new InvalidDataException("A navigation zone must apply to people, vehicles or both.");
		}
		if (!WalkableAreas.Contains(Area))
		{
			throw new InvalidDataException("A navigation zone has an unknown kind of ground.");
		}
		Vector3 size = Vector3.Clamp(Vector3.Abs(Size), new Vector3(0.2f), new Vector3(600f));
		float num = Yaw % 360f;
		return this with
		{
			Name = (string.IsNullOrWhiteSpace(Name) ? "Navigation zone" : Name.Trim()),
			Size = size,
			Yaw = ((num < 0f) ? (num + 360f) : num),
			Agents = (Agents & NavAgents.Both)
		};
	}

	public Vector3 ToLocal(Vector3 point)
	{
		(float Sin, float Cos) tuple = MathF.SinCos((0f - Yaw) * (float)Math.PI / 180f);
		float item = tuple.Sin;
		float item2 = tuple.Cos;
		Vector3 vector = point - Position;
		return new Vector3(vector.X * item2 - vector.Y * item, vector.X * item + vector.Y * item2, vector.Z);
	}

	public Vector3 ToWorld(Vector3 local)
	{
		var (num, num2) = MathF.SinCos(Yaw * (float)Math.PI / 180f);
		return Position + new Vector3(local.X * num2 - local.Y * num, local.X * num + local.Y * num2, local.Z);
	}

	public bool ContainsFlat(float x, float y)
	{
		Vector3 vector = ToLocal(new Vector3(x, y, Position.Z));
		if (MathF.Abs(vector.X) <= Size.X / 2f)
		{
			return MathF.Abs(vector.Y) <= Size.Y / 2f;
		}
		return false;
	}

	public bool Contains(Vector3 point)
	{
		if (point.Z >= Bottom && point.Z <= Top)
		{
			return ContainsFlat(point.X, point.Y);
		}
		return false;
	}

	public Vector2[] Footprint()
	{
		float num = Size.X / 2f;
		float num2 = Size.Y / 2f;
		return new Vector2[4]
		{
			Flat(ToWorld(new Vector3(0f - num, 0f - num2, 0f))),
			Flat(ToWorld(new Vector3(num, 0f - num2, 0f))),
			Flat(ToWorld(new Vector3(num, num2, 0f))),
			Flat(ToWorld(new Vector3(0f - num, num2, 0f)))
		};
		static Vector2 Flat(Vector3 v)
		{
			return new Vector2(v.X, v.Y);
		}
	}

	public (Vector2 Minimum, Vector2 Maximum) FlatBounds()
	{
		Vector2[] array = Footprint();
		Vector2 vector = array[0];
		Vector2 vector2 = array[0];
		Vector2[] array2 = array;
		foreach (Vector2 value in array2)
		{
			vector = Vector2.Min(vector, value);
			vector2 = Vector2.Max(vector2, value);
		}
		return (Minimum: vector, Maximum: vector2);
	}

	public IEnumerable<(int X, int Y)> Tiles()
	{
		(Vector2 Minimum, Vector2 Maximum) tuple = FlatBounds();
		Vector2 item = tuple.Minimum;
		Vector2 item2 = tuple.Maximum;
		(int, int) tuple2 = NavTile.At(item.X, item.Y);
		int x0 = tuple2.Item1;
		int item3 = tuple2.Item2;
		tuple2 = NavTile.At(item2.X, item2.Y);
		int x1 = tuple2.Item1;
		int y1 = tuple2.Item2;
		for (int i = item3; i <= y1; i++)
		{
			for (int j = x0; j <= x1; j++)
			{
				yield return (X: j, Y: i);
			}
		}
	}
}
