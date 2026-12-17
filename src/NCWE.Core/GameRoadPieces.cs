// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class GameRoadPieces
{
	public static ImmutableArray<Vector3> Line(SourcePlacement piece)
	{
		Matrix4x4 m = piece.Transform.GameMatrix;
		return ImmutableCollectionsMarshal.AsImmutableArray(piece.Deformation.Select((Matrix4x4 f) => Vector3.Transform(f.Translation, m)).ToArray());
	}

	public static ImmutableArray<Vector3> Ups(SourcePlacement piece)
	{
		Matrix4x4 m = piece.Transform.GameMatrix;
		return ImmutableCollectionsMarshal.AsImmutableArray(piece.Deformation.Select((Matrix4x4 f) =>
		{
			Vector3 value = Vector3.TransformNormal(new Vector3(f.M31, f.M32, f.M33), m);
			return (!(value.LengthSquared() < 1E-08f) && !(value.Z <= 0f)) ? Vector3.Normalize(value) : Vector3.UnitZ;
		}).ToArray());
	}

	public static List<JunctionRoad> Near(IEnumerable<SourcePlacement> placements, IReadOnlyCollection<RoadDefinition> roads, IReadOnlySet<string> excluded, Func<MeshReference, RoadProfile?> profileOf, float reach = 40f)
	{
		if (roads.Count == 0)
		{
			return new List<JunctionRoad>();
		}
		Vector2[] near = (from p in roads.SelectMany((RoadDefinition r) => RoadSpline.Sample(r.Points, 4f))
			select new Vector2(p.X, p.Y)).ToArray();
		Vector2 min = new Vector2(float.MaxValue);
		Vector2 max = new Vector2(float.MinValue);
		Vector2[] array = near;
		foreach (Vector2 value in array)
		{
			min = Vector2.Min(min, value);
			max = Vector2.Max(max, value);
		}
		min -= new Vector2(reach);
		max += new Vector2(reach);
		List<(string, Vector3[], Vector3[], RoadProfile)> list = new List<(string, Vector3[], Vector3[], RoadProfile)>();
		foreach (SourcePlacement placement in placements)
		{
			if (placement.Deformation.IsDefaultOrEmpty || placement.Deformation.Length < 2)
			{
				continue;
			}
			MeshReference mesh = placement.Mesh;
			if ((object)mesh == null || !RoadBending.IsRoadPiece(mesh.Path) || excluded.Contains(placement.Id))
			{
				continue;
			}
			ImmutableArray<Vector3> immutableArray = Line(placement);
			if (immutableArray.Any((Vector3 p) => p.X >= min.X && p.X <= max.X && p.Y >= min.Y && p.Y <= max.Y) && immutableArray.Any((Vector3 p) => near.Any((Vector2 q) => Vector2.DistanceSquared(q, new Vector2(p.X, p.Y)) < reach * reach)))
			{
				RoadProfile? roadProfile = profileOf(mesh);
				if (roadProfile.HasValue)
				{
					RoadProfile valueOrDefault = roadProfile.GetValueOrDefault();
					list.Add((placement.Id, immutableArray.AsSpan().ToArray(), Ups(placement).AsSpan().ToArray(), valueOrDefault));
				}
			}
		}
		return Chain(list);
	}

	public static List<JunctionRoad> Chain(IReadOnlyList<(string Id, Vector3[] Points, Vector3[] Ups, RoadProfile Profile)> pieces)
	{
		int n = pieces.Count;
		bool[] used = new bool[n];
		List<JunctionRoad> list = new List<JunctionRoad>();
		for (int i = 0; i < n; i++)
		{
			if (used[i])
			{
				continue;
			}
			used[i] = true;
			List<Vector3> list2 = new List<Vector3>(pieces[i].Points);
			List<Vector3> list3 = new List<Vector3>(pieces[i].Ups);
			while (true)
			{
				(Vector3[], Vector3[])? tuple = Following(list2[list2.Count - 1], Direction(list2[list2.Count - 2], list2[list2.Count - 1]));
				if (!tuple.HasValue)
				{
					break;
				}
				(Vector3[], Vector3[]) valueOrDefault = tuple.GetValueOrDefault();
				list2.AddRange(valueOrDefault.Item1.Skip(1));
				list3.AddRange(valueOrDefault.Item2.Skip(1));
			}
			while (true)
			{
				(Vector3[], Vector3[])? tuple = Following(list2[0], Direction(list2[1], list2[0]));
				if (!tuple.HasValue)
				{
					break;
				}
				(Vector3[], Vector3[]) valueOrDefault2 = tuple.GetValueOrDefault();
				list2.InsertRange(0, valueOrDefault2.Item1.Skip(1).Reverse());
				list3.InsertRange(0, valueOrDefault2.Item2.Skip(1).Reverse());
			}
			list.Add(new JunctionRoad("game:" + pieces[i].Id, ImmutableCollectionsMarshal.AsImmutableArray(list2.ToArray()), pieces[i].Profile, Trimmed: false)
			{
				Ups = ((list3.Count == list2.Count) ? ImmutableCollectionsMarshal.AsImmutableArray(list3.ToArray()) : ImmutableArray<Vector3>.Empty)
			});
		}
		return list;
		static Vector2 Direction(Vector3 from, Vector3 to)
		{
			Vector2 value = Flat(to) - Flat(from);
			if (!(value.LengthSquared() < 1E-08f))
			{
				return Vector2.Normalize(value);
			}
			return Vector2.Zero;
		}
		static Vector2 Flat(Vector3 v)
		{
			return new Vector2(v.X, v.Y);
		}
		(Vector3[] Points, Vector3[] Ups)? Following(Vector3 tip, Vector2 outward)
		{
			for (int j = 0; j < n; j++)
			{
				if (!used[j])
				{
					(string Id, Vector3[] Points, Vector3[] Ups, RoadProfile Profile) tuple2 = pieces[j];
					Vector3[] item = tuple2.Points;
					Vector3[] item2 = tuple2.Ups;
					bool flag = Vector3.Distance(tip, item[0]) <= 0.6f;
					bool flag2 = !flag && Vector3.Distance(tip, item[^1]) <= 0.6f;
					if (flag || flag2)
					{
						Vector3[] array = (flag ? item : item.Reverse().ToArray());
						Vector3[] item3 = (flag ? item2 : item2.Reverse().ToArray());
						if (!(Vector2.Dot(outward, Direction(array[0], array[1])) < 0.7f))
						{
							used[j] = true;
							return (array, item3);
						}
					}
				}
			}
			return null;
		}
	}
}
