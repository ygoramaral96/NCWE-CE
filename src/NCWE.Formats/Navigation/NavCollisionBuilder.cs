// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;
using NCWE.Core;
using NCWE.Core.Navigation;

namespace NCWE.Formats.Navigation;

public sealed class NavCollisionBuilder(Vector3 minimum, Vector3 maximum, NavAgent agent, Func<ulong, ulong, CollisionMeshData?> cooked)
{
	private readonly List<Vector3> _vertices = new List<Vector3>();

	private readonly List<int> _indices = new List<int>();

	private readonly List<NavArea> _areas = new List<NavArea>();

	private readonly List<(int First, int Count)> _solids = new List<(int, int)>();

	private static readonly int[] BoxTriangles = new int[36]
	{
		0, 1, 3, 0, 3, 2, 4, 6, 7, 4,
		7, 5, 0, 4, 5, 0, 5, 1, 2, 3,
		7, 2, 7, 6, 0, 2, 6, 0, 6, 4,
		1, 5, 7, 1, 7, 3
	};

	public int TriangleCount => _areas.Count;

	public int MissingMeshes { get; private set; }

	public bool Counts(string preset)
	{
		if (preset == null || preset.Length != 0)
		{
			switch (preset)
			{
			case "World Static":
			case "Simple Environment Collision":
			case "Complex Environment Collision":
				break;
			case "Vehicle Blocker":
			case "Block Player and Vehicles":
				return agent == NavAgent.Vehicle;
			default:
				return false;
			}
		}
		return true;
	}

	public bool Near(Vector3 low, Vector3 high)
	{
		if (low.X <= maximum.X && high.X >= minimum.X && low.Y <= maximum.Y && high.Y >= minimum.Y && low.Z <= maximum.Z)
		{
			return high.Z >= minimum.Z;
		}
		return false;
	}

	public void Add(Vector3 a, Vector3 b, Vector3 c, NavArea area, bool always = false)
	{
		if (always || Near(Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c))))
		{
			int count = _vertices.Count;
			_vertices.Add(a);
			_vertices.Add(b);
			_vertices.Add(c);
			_indices.Add(count);
			_indices.Add(count + 1);
			_indices.Add(count + 2);
			_areas.Add(area);
		}
	}

	public void Add(PlacementTransform actor, ImmutableArray<CollisionShape> shapes, ulong cookedSector, NavArea area, ImmutableArray<int> disabled = default(ImmutableArray<int>))
	{
		Matrix4x4 gameMatrix = actor.GameMatrix;
		for (int i = 0; i < shapes.Length; i++)
		{
			CollisionShape collisionShape = shapes[i];
			if (!Counts(collisionShape.Preset) || (!disabled.IsDefaultOrEmpty && disabled.Contains(i)))
			{
				continue;
			}
			Matrix4x4 model = Matrix4x4.CreateFromQuaternion(collisionShape.Rotation) * Matrix4x4.CreateTranslation(collisionShape.Position) * gameMatrix;
			switch (collisionShape.Kind)
			{
			case CollisionShapeKind.Box:
				Add(BoxVertices(collisionShape.Size), BoxTriangles, model, area, solid: true);
				continue;
			case CollisionShapeKind.Sphere:
			case CollisionShapeKind.Capsule:
				var (vertices, triangles) = Round(collisionShape.Size.X, (collisionShape.Kind == CollisionShapeKind.Capsule) ? collisionShape.Size.Y : 0f);
				Add(vertices, triangles, model, area, solid: true);
				continue;
			}
			CollisionMeshData collisionMeshData = cooked(cookedSector, collisionShape.MeshHash);
			if ((object)collisionMeshData != null)
			{
				Add(collisionMeshData.Vertices, collisionMeshData.Indices, model, area, collisionMeshData.Convex);
			}
			else
			{
				MissingMeshes++;
			}
		}
	}

	private void Add(Vector3[] vertices, int[] triangles, Matrix4x4 model, NavArea area, bool solid)
	{
		Vector3[] array = new Vector3[vertices.Length];
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = Vector3.Transform(vertices[i], model);
			vector = Vector3.Min(vector, array[i]);
			vector2 = Vector3.Max(vector2, array[i]);
		}
		if (Near(vector, vector2))
		{
			int count = _areas.Count;
			for (int j = 0; j + 2 < triangles.Length; j += 3)
			{
				Add(array[triangles[j]], array[triangles[j + 1]], array[triangles[j + 2]], area, solid);
			}
			if (solid && _areas.Count > count)
			{
				_solids.Add((count, _areas.Count - count));
			}
		}
	}

	public void AddGround(Func<Vector2, float?> height, float step = 0.5f)
	{
		int num = (int)MathF.Floor(minimum.X / step);
		int num2 = (int)MathF.Ceiling(maximum.X / step);
		int num3 = (int)MathF.Floor(minimum.Y / step);
		int num4 = (int)MathF.Ceiling(maximum.Y / step);
		int num5 = num2 - num + 1;
		int num6 = num4 - num3 + 1;
		if (num5 < 2 || num6 < 2 || (long)num5 * (long)num6 > 4000000)
		{
			return;
		}
		float?[] array = new float?[num5 * num6];
		for (int i = 0; i < num6; i++)
		{
			for (int j = 0; j < num5; j++)
			{
				array[i * num5 + j] = height(new Vector2((float)(num + j) * step, (float)(num3 + i) * step));
			}
		}
		for (int k = 0; k + 1 < num6; k++)
		{
			for (int l = 0; l + 1 < num5; l++)
			{
				float? num7 = array[k * num5 + l];
				if (!num7.HasValue)
				{
					continue;
				}
				float valueOrDefault = num7.GetValueOrDefault();
				num7 = array[k * num5 + l + 1];
				if (!num7.HasValue)
				{
					continue;
				}
				float valueOrDefault2 = num7.GetValueOrDefault();
				num7 = array[(k + 1) * num5 + l];
				if (num7.HasValue)
				{
					float valueOrDefault3 = num7.GetValueOrDefault();
					num7 = array[(k + 1) * num5 + l + 1];
					if (num7.HasValue)
					{
						float valueOrDefault4 = num7.GetValueOrDefault();
						float num8 = (float)(num + l) * step;
						float num9 = (float)(num3 + k) * step;
						Vector3 a = new Vector3(num8, num9, valueOrDefault);
						Vector3 b = new Vector3(num8 + step, num9, valueOrDefault2);
						Vector3 c = new Vector3(num8, num9 + step, valueOrDefault3);
						Vector3 vector = new Vector3(num8 + step, num9 + step, valueOrDefault4);
						Add(a, b, vector, NavArea.Terrain);
						Add(a, vector, c, NavArea.Terrain);
					}
				}
			}
		}
	}

	public NavGeometry Build()
	{
		return new NavGeometry(_vertices.ToArray(), _indices.ToArray(), _areas.ToArray())
		{
			Solids = _solids.ToArray()
		};
	}

	private static Vector3[] BoxVertices(Vector3 half)
	{
		Vector3[] array = new Vector3[8];
		for (int i = 0; i < 8; i++)
		{
			array[i] = new Vector3(((i & 1) == 0) ? (0f - half.X) : half.X, ((i & 2) == 0) ? (0f - half.Y) : half.Y, ((i & 4) == 0) ? (0f - half.Z) : half.Z);
		}
		return array;
	}

	private static (Vector3[] Vertices, int[] Triangles) Round(float radius, float half)
	{
		List<(float, float)> list = new List<(float, float)>();
		for (int i = 0; i <= 3; i++)
		{
			float x = -(float)Math.PI / 2f + (float)i * (float)Math.PI / 2f / 3f;
			list.Add((0f - half + radius * MathF.Sin(x), radius * MathF.Cos(x)));
		}
		for (int j = 0; j <= 3; j++)
		{
			float x2 = (float)j * (float)Math.PI / 2f / 3f;
			list.Add((half + radius * MathF.Sin(x2), radius * MathF.Cos(x2)));
		}
		List<Vector3> list2 = new List<Vector3>();
		List<int> list3 = new List<int>();
		foreach (var item3 in list)
		{
			float item = item3.Item1;
			float item2 = item3.Item2;
			for (int k = 0; k < 10; k++)
			{
				float x3 = (float)k * ((float)Math.PI * 2f) / 10f;
				list2.Add(new Vector3(item, item2 * MathF.Cos(x3), item2 * MathF.Sin(x3)));
			}
		}
		for (int l = 0; l + 1 < list.Count; l++)
		{
			for (int m = 0; m < 10; m++)
			{
				int num = l * 10 + m;
				int num2 = l * 10 + (m + 1) % 10;
				int num3 = (l + 1) * 10 + m;
				int num4 = (l + 1) * 10 + (m + 1) % 10;
				list3.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6] { num, num2, num4, num, num4, num3 }));
			}
		}
		return (Vertices: list2.ToArray(), Triangles: list3.ToArray());
	}
}
