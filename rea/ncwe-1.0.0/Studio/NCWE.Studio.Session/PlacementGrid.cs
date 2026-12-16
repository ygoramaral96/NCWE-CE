using System;
using System.Collections.Generic;
using System.Numerics;
using NCWE.Core;

namespace NCWE.Studio.Session;

internal sealed class PlacementGrid
{
	private readonly record struct Entry(string Id, MeshAsset Mesh, Matrix4x4 Model, Bounds3 Bounds);

	private const float Cell = 32f;

	private readonly Dictionary<(int, int), List<int>> _cells = new Dictionary<(int, int), List<int>>();

	private readonly List<Entry> _entries = new List<Entry>();

	public int Count => _entries.Count;

	public void Add(string id, MeshAsset mesh, Matrix4x4 model)
	{
		Bounds3 bounds = TransformBounds(mesh.Bounds, model);
		if (!SpatialBounds.IsValid(bounds) || bounds.Size.X > 4000f || bounds.Size.Z > 4000f)
		{
			return;
		}
		int count = _entries.Count;
		_entries.Add(new Entry(id, mesh, model, bounds));
		for (int i = Key(bounds.Min.X); i <= Key(bounds.Max.X); i++)
		{
			for (int j = Key(bounds.Min.Z); j <= Key(bounds.Max.Z); j++)
			{
				if (!_cells.TryGetValue((i, j), out List<int> value))
				{
					value = (_cells[(i, j)] = new List<int>());
				}
				value.Add(count);
			}
		}
	}

	private static int Key(float v)
	{
		return (int)MathF.Floor(v / 32f);
	}

	public float? Raycast(Ray3 ray, float maximum, string? ignore = null, string? ignorePrefix = null, bool frontOnly = false)
	{
		return RaycastHit(ray, maximum, ignore, ignorePrefix, null, frontOnly)?.Distance;
	}

	public (float Distance, string Id)? RaycastHit(Ray3 ray, float maximum, string? ignore = null, string? ignorePrefix = null, IReadOnlySet<string>? ignoreIds = null, bool frontOnly = false)
	{
		float num = maximum;
		bool flag = false;
		string item = "";
		HashSet<int> hashSet = new HashSet<int>();
		foreach (var item2 in Cells(ray, maximum))
		{
			if (!_cells.TryGetValue(item2, out List<int> value))
			{
				continue;
			}
			foreach (int item3 in value)
			{
				if (!hashSet.Add(item3))
				{
					continue;
				}
				Entry entry = _entries[item3];
				if (entry.Id == ignore || (ignorePrefix != null && entry.Id.StartsWith(ignorePrefix, StringComparison.Ordinal)) || (ignoreIds != null && ignoreIds.Contains(entry.Id)) || !RayBox(ray, entry.Bounds, num))
				{
					continue;
				}
				float? num2 = ScenePicking.Intersect(ray, entry.Mesh, entry.Model, entry.Mesh.LodMasks[0], frontOnly);
				if (num2.HasValue)
				{
					float valueOrDefault = num2.GetValueOrDefault();
					if (valueOrDefault < num)
					{
						num = valueOrDefault;
						flag = true;
						item = entry.Id;
					}
				}
			}
		}
		if (!flag)
		{
			return null;
		}
		return (num, item);
	}

	public float? Ground(Vector3 point, float above = 2f, float depth = 600f, string? ignorePrefix = null)
	{
		Vector3 origin = point + new Vector3(0f, above, 0f);
		float? num = Raycast(new Ray3(origin, -Vector3.UnitY), depth + above, null, ignorePrefix);
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			return origin.Y - valueOrDefault;
		}
		return null;
	}

	private static IEnumerable<(int, int)> Cells(Ray3 ray, float maximum)
	{
		int x = Key(ray.Origin.X);
		int z = Key(ray.Origin.Z);
		Vector2 d = new Vector2(ray.Direction.X, ray.Direction.Z);
		float length = d.Length();
		yield return (x, z);
		if (length < 1E-06f)
		{
			yield break;
		}
		int stepX = ((d.X > 0f) ? 1 : (-1));
		int stepZ = ((d.Y > 0f) ? 1 : (-1));
		float nextX = ((float)(x + ((stepX > 0) ? 1 : 0)) * 32f - ray.Origin.X) / ((d.X == 0f) ? 1E-09f : d.X);
		float nextZ = ((float)(z + ((stepZ > 0) ? 1 : 0)) * 32f - ray.Origin.Z) / ((d.Y == 0f) ? 1E-09f : d.Y);
		float deltaX = MathF.Abs(32f / ((d.X == 0f) ? 1E-09f : d.X));
		float deltaZ = MathF.Abs(32f / ((d.Y == 0f) ? 1E-09f : d.Y));
		for (int i = 0; i < 4096; i++)
		{
			if (Math.Min(nextX, nextZ) > maximum)
			{
				break;
			}
			if (nextX < nextZ)
			{
				x += stepX;
				nextX += deltaX;
			}
			else
			{
				z += stepZ;
				nextZ += deltaZ;
			}
			yield return (x, z);
		}
	}

	private static bool RayBox(Ray3 ray, Bounds3 box, float maximum)
	{
		float num = 0f;
		float num2 = maximum;
		for (int i = 0; i < 3; i++)
		{
			float num3 = ray.Origin[i];
			float num4 = ray.Direction[i];
			if (MathF.Abs(num4) < 1E-09f)
			{
				if (num3 < box.Min[i] || num3 > box.Max[i])
				{
					return false;
				}
				continue;
			}
			float num5 = (box.Min[i] - num3) / num4;
			float num6 = (box.Max[i] - num3) / num4;
			if (num5 > num6)
			{
				float num7 = num6;
				num6 = num5;
				num5 = num7;
			}
			num = Math.Max(num, num5);
			num2 = Math.Min(num2, num6);
			if (num > num2)
			{
				return false;
			}
		}
		return true;
	}

	private static Bounds3 TransformBounds(Bounds3 local, Matrix4x4 model)
	{
		InstanceBounds instanceBounds = InstanceBounds.From(local, model);
		return new Bounds3(instanceBounds.Center - instanceBounds.Extents, instanceBounds.Center + instanceBounds.Extents);
	}
}
