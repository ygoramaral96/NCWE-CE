// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class NeighborhoodPolicy
{
	public const float RetainFactor = 1.3f;

	public const float StandInHideFallback = 200f;

	public static bool Supports(StreamingDescriptor d)
	{
		bool flag = d.Sector.Resolved && d.HasValidBounds && !d.IsQuestDependent && d.BlockIndex.Group == "Base" && d.Level <= 1;
		if (flag)
		{
			string category = d.Category;
			bool flag2 = ((category == "Exterior" || category == "Interior") ? true : false);
			flag = flag2;
		}
		return flag;
	}

	public static ImmutableArray<StreamingDescriptor> Choose(SectorSpatialIndex spatial, Vector3 position, float radius, int maximum, IReadOnlySet<ulong>? keep = null)
	{
		double squaredRadius = (double)radius * (double)radius;
		StreamingDescriptor[] array = spatial.Query(position, (keep == null) ? radius : (radius * 1.3f), 2048, Supports).Candidates.Where((StreamingDescriptor streamingDescriptor) => (keep != null && keep.Contains(streamingDescriptor.Sector.Hash)) || SectorSpatialIndex.DistanceSquared(position, streamingDescriptor.GameBounds) <= squaredRadius).ToImmutableArray().OrderBy(Score)
			.ThenBy((StreamingDescriptor streamingDescriptor) => streamingDescriptor.Sector.Hash)
			.ToArray();
		List<StreamingDescriptor> list = array.Where((StreamingDescriptor streamingDescriptor) => streamingDescriptor.Level == 0).Take((maximum + 1) / 2).Concat(array.Where((StreamingDescriptor streamingDescriptor) => streamingDescriptor.Level == 1).Take(maximum / 2))
			.DistinctBy((StreamingDescriptor streamingDescriptor) => streamingDescriptor.Sector.Hash)
			.ToList();
		StreamingDescriptor[] array2 = array;
		foreach (StreamingDescriptor d in array2)
		{
			if (list.Count == maximum)
			{
				break;
			}
			if (list.All((StreamingDescriptor c) => c.Sector.Hash != d.Sector.Hash))
			{
				list.Add(d);
			}
		}
		return list.OrderBy(Score).ThenBy((StreamingDescriptor streamingDescriptor) => streamingDescriptor.Sector.Hash).Take(maximum)
			.ToImmutableArray();
		double Score(StreamingDescriptor streamingDescriptor)
		{
			return SectorSpatialIndex.DistanceSquared(position, streamingDescriptor.GameBounds) + (double)Vector3.DistanceSquared(position, streamingDescriptor.GameBounds.Center) * 0.001;
		}
	}

	public static bool SupportsDistant(StreamingDescriptor d)
	{
		if (d.Sector.Resolved && d.HasValidBounds && !d.IsQuestDependent && d.BlockIndex.Group == "Base" && d.Level >= 2)
		{
			return d.Category == "Exterior";
		}
		return false;
	}

	public static ImmutableArray<StreamingDescriptor> ChooseDistant(SectorSpatialIndex spatial, Vector3 position, int maximum)
	{
		return (from d in spatial.Query(position, 0f, Math.Max(1, maximum * 2), SupportsDistant).Candidates
			orderby d.Level, Vector3.DistanceSquared(position, d.GameBounds.Center), d.Sector.Hash
			select d).DistinctBy((StreamingDescriptor d) => d.Sector.Hash).Take(maximum).ToImmutableArray();
	}

	public static bool SupportsRuntime(StreamingDescriptor d)
	{
		bool flag = d.Sector.Resolved && d.HasValidBounds && !d.IsQuestDependent;
		if (flag)
		{
			string text = d.BlockIndex.Group;
			bool flag2 = ((text == "Base" || text == "EP1") ? true : false);
			flag = flag2;
		}
		bool flag3 = flag;
		if (flag3)
		{
			string text = d.Category;
			bool flag2 = ((text == "Exterior" || text == "Interior") ? true : false);
			flag3 = flag2;
		}
		return flag3;
	}

	public static ImmutableArray<StreamingDescriptor> ChooseRuntime(SectorSpatialIndex spatial, Vector3 position, float prefetch, int maximum, IReadOnlySet<ulong>? keep = null)
	{
		float radius = Math.Max(0f, prefetch) * ((keep == null) ? 1f : 1.3f);
		double num = (double)prefetch * (double)prefetch;
		List<(StreamingDescriptor, double)> list = new List<(StreamingDescriptor, double)>();
		foreach (StreamingDescriptor candidate in spatial.Query(position, radius, 100000, SupportsRuntime).Candidates)
		{
			double num2 = SectorSpatialIndex.DistanceSquared(position, candidate.GameBounds);
			bool flag = num2 == 0.0;
			bool flag2 = candidate.Level <= 1 && (num2 <= num || (keep?.Contains(candidate.Sector.Hash) ?? false));
			if (flag | flag2)
			{
				list.Add((candidate, num2));
			}
		}
		return list.OrderBy(((StreamingDescriptor D, double Distance) c) => c.Distance > 0.0).ThenBy(((StreamingDescriptor D, double Distance) c) => c.D.Level).ThenBy(((StreamingDescriptor D, double Distance) c) => c.Distance)
			.ThenBy(((StreamingDescriptor D, double Distance) c) => c.D.Sector.Hash)
			.Select(((StreamingDescriptor D, double Distance) c) => c.D)
			.DistinctBy((StreamingDescriptor d) => d.Sector.Hash)
			.Take(maximum)
			.ToImmutableArray();
	}

	public static ImmutableArray<StreamingDescriptor> ChooseArea(SectorSpatialIndex spatial, Vector3 centre, float radius, int maximum)
	{
		radius = Math.Max(0f, radius);
		double num = (double)radius * (double)radius;
		List<(StreamingDescriptor, double)> list = new List<(StreamingDescriptor, double)>();
		foreach (StreamingDescriptor candidate in spatial.Query(centre, radius, 100000, SupportsRuntime).Candidates)
		{
			double num2 = SectorSpatialIndex.DistanceSquared(centre, candidate.GameBounds);
			if (num2 <= num)
			{
				list.Add((candidate, num2));
			}
		}
		return list.OrderBy(((StreamingDescriptor D, double Distance) c) => c.Distance).ThenBy(((StreamingDescriptor D, double Distance) c) => c.D.Level).ThenBy(((StreamingDescriptor D, double Distance) c) => c.D.Sector.Hash)
			.Select(((StreamingDescriptor D, double Distance) c) => c.D)
			.DistinctBy((StreamingDescriptor d) => d.Sector.Hash)
			.Take(Math.Max(0, maximum))
			.ToImmutableArray();
	}

	public static SectorSnapshot DefaultVariant(SectorSnapshot sector, StreamingDescriptor descriptor)
	{
		return Variant(sector, descriptor, VariantSelection.Default);
	}

	private static HashSet<int> EnabledRanges(SectorSnapshot sector, StreamingDescriptor descriptor, VariantSelection selection)
	{
		HashSet<int> hashSet = new HashSet<int>();
		if (!descriptor.Variants.Any((StreamingVariant streamingVariant2) => streamingVariant2.RangeIndex == 0))
		{
			hashSet.Add(0);
		}
		if (sector.PersistentRangeIndex >= 0)
		{
			hashSet.Add(sector.PersistentRangeIndex);
		}
		uint num = (uint)Math.Max(1, sector.RangeStarts.Length);
		foreach (StreamingVariant v in descriptor.Variants)
		{
			if (v.RangeIndex >= num)
			{
				continue;
			}
			if (selection.Shows(v.Name))
			{
				hashSet.Add((int)v.RangeIndex);
			}
			else
			{
				if (!v.EnabledByDefault)
				{
					continue;
				}
				HashSet<uint> hashSet2 = new HashSet<uint> { v.Id };
				uint parent = v.ParentId;
				bool flag = true;
				while (parent != 0)
				{
					if (!hashSet2.Add(parent))
					{
						flag = false;
						break;
					}
					StreamingVariant streamingVariant = descriptor.Variants.FirstOrDefault((StreamingVariant a) => a.NodeRef == v.NodeRef && a.Id == parent);
					if ((object)streamingVariant == null || !streamingVariant.EnabledByDefault)
					{
						flag = false;
						break;
					}
					parent = streamingVariant.ParentId;
				}
				if (flag)
				{
					hashSet.Add((int)v.RangeIndex);
				}
			}
		}
		return hashSet;
	}

	public static SectorSnapshot Variant(SectorSnapshot sector, StreamingDescriptor descriptor, VariantSelection selection)
	{
		HashSet<int> enabled = EnabledRanges(sector, descriptor, selection);
		HashSet<int> added = (selection.SameAs(VariantSelection.Default) ? null : enabled.Except(EnabledRanges(sector, descriptor, VariantSelection.Default)).ToHashSet());
		float standInHide = ((added != null && added.Count > 0) ? StandInHideDistance(sector) : 0f);
		ImmutableArray<int> starts = sector.RangeStarts;
		return sector with
		{
			Placements = sector.Placements.Where((SourcePlacement p) => enabled.Contains(p.RangeIndex)).Select(Shown).ToImmutableArray(),
			CollisionActors = (sector.CollisionActors.IsDefaultOrEmpty ? sector.CollisionActors : sector.CollisionActors.Where((CollisionActorRecord a) => enabled.Contains(Range(a.PlacementIndex))).ToImmutableArray())
		};
		int Range(int placement)
		{
			int result = 0;
			for (int i = 0; i < starts.Length && starts[i] <= placement; i++)
			{
				result = i;
			}
			return result;
		}
		SourcePlacement Shown(SourcePlacement p)
		{
			if (!(standInHide > 0f) || !(p.NearHideDistance <= 0f) || !added.Contains(p.RangeIndex) || !IsDistantProxy(p))
			{
				return p;
			}
			return p with
			{
				NearHideDistance = standInHide
			};
		}
	}

	private static bool IsDistantProxy(SourcePlacement p)
	{
		bool flag = p.Source.NodeType.EndsWith("ProxyMeshNode", StringComparison.Ordinal);
		if (flag)
		{
			string nodeType = p.Source.NodeType;
			bool flag2 = ((nodeType == "worldEntityProxyMeshNode" || nodeType == "worldRoadProxyMeshNode") ? true : false);
			flag = !flag2;
		}
		return flag;
	}

	private static float StandInHideDistance(SectorSnapshot sector)
	{
		float num = 0f;
		foreach (SourcePlacement placement in sector.Placements)
		{
			if (IsDistantProxy(placement))
			{
				num = Math.Max(num, placement.NearHideDistance);
			}
		}
		if (!(num > 0f))
		{
			return 200f;
		}
		return num;
	}

	public static ImmutableArray<VariantContent> OffByDefault(SectorSnapshot sector, StreamingDescriptor descriptor)
	{
		if (descriptor.Variants.IsDefaultOrEmpty)
		{
			return ImmutableArray<VariantContent>.Empty;
		}
		HashSet<int> hashSet = EnabledRanges(sector, descriptor, VariantSelection.Default);
		Dictionary<int, (Vector3 Min, Vector3 Max, int Count)> boxes = new Dictionary<int, (Vector3, Vector3, int)>();
		foreach (SourcePlacement placement in sector.Placements)
		{
			if (!hashSet.Contains(placement.RangeIndex))
			{
				Vector3 position = placement.Transform.Position;
				boxes[placement.RangeIndex] = (boxes.TryGetValue(placement.RangeIndex, out (Vector3, Vector3, int) value) ? (Vector3.Min(value.Item1, position), Vector3.Max(value.Item2, position), value.Item3 + 1) : (position, position, 1));
			}
		}
		if (boxes.Count == 0)
		{
			return ImmutableArray<VariantContent>.Empty;
		}
		return ImmutableCollectionsMarshal.AsImmutableArray(descriptor.Variants.Where((StreamingVariant v) => boxes.ContainsKey((int)v.RangeIndex)).DistinctBy((StreamingVariant v) => (v.Name.ToUpperInvariant(), RangeIndex: v.RangeIndex)).Select((StreamingVariant v) =>
		{
			(Vector3, Vector3, int) tuple = boxes[(int)v.RangeIndex];
			return new VariantContent(v.Name, (int)v.RangeIndex, new Bounds3(tuple.Item1, tuple.Item2), tuple.Item3);
		})
			.ToArray());
	}

	public static IReadOnlyList<NearbyVariant> Nearby(IEnumerable<VariantContent> contents, Vector3 position, float radius)
	{
		double limit = (double)radius * (double)radius;
		return (from g in (from c in contents
				select (Content: c, Distance: SectorSpatialIndex.DistanceSquared(position, c.Box)) into c
				where c.Distance <= limit
				select c).GroupBy(((VariantContent Content, double Distance) c) => c.Content.Name, StringComparer.OrdinalIgnoreCase)
			select new NearbyVariant(g.First().Content.Name, g.Sum(((VariantContent Content, double Distance) c) => c.Content.Objects), (float)Math.Sqrt(g.Min(((VariantContent Content, double Distance) c) => c.Distance))) into v
			orderby v.Distance
			select v).ThenBy((NearbyVariant v) => v.Name, StringComparer.OrdinalIgnoreCase).ToArray();
	}
}
