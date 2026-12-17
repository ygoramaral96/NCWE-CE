// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using NCWE.Core;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Traffic;

public sealed class TrafficNetwork
{
	public const string Folder = "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\";

	public const string PersistentPath = "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.traffic_persistent";

	public const string PolygonsPath = "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_polygons";

	public const string ConnectionsPath = "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_connections";

	public const string SpatialPath = "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.spatial_representation";

	public const float CellSize = 64f;

	private readonly Dictionary<(int X, int Y), List<int>> _grid = new Dictionary<(int, int), List<int>>();

	private readonly Dictionary<TrafficLaneId, int> _byId = new Dictionary<TrafficLaneId, int>();

	public ImmutableArray<TrafficLaneState> Lanes { get; }

	public ImmutableArray<TrafficLaneId> Ids { get; }

	public (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max)[] Bounds { get; }

	public int Count => Lanes.Length;

	public TrafficNetwork(IReadOnlyList<TrafficLaneState> lanes, IReadOnlyList<TrafficLaneId> ids)
	{
		if (lanes.Count != ids.Count)
		{
			throw new ArgumentException("One identity per lane.");
		}
		Lanes = ImmutableCollectionsMarshal.AsImmutableArray(lanes.ToArray());
		Ids = ImmutableCollectionsMarshal.AsImmutableArray(ids.ToArray());
		Bounds = new (System.Numerics.Vector2, System.Numerics.Vector2)[Lanes.Length];
		for (int i = 0; i < Lanes.Length; i++)
		{
			Bounds[i] = Flat(Lanes[i].Outline, Lanes[i].Width);
			foreach (var item in Cells(Bounds[i].Min, Bounds[i].Max))
			{
				if (!_grid.TryGetValue(item, out List<int> value))
				{
					value = (_grid[item] = new List<int>());
				}
				value.Add(i);
			}
			_byId.TryAdd(Ids[i], i);
		}
	}

	public int IndexOf(TrafficLaneId id)
	{
		return _byId.GetValueOrDefault(id, -1);
	}

	public int TwinOf(int index)
	{
		if (index < 0 || index >= Ids.Length)
		{
			return -1;
		}
		return IndexOf(Ids[index].Twin());
	}

	public IEnumerable<int> Near(System.Numerics.Vector3 center, float radius)
	{
		System.Numerics.Vector2 c = new System.Numerics.Vector2(center.X, center.Y);
		System.Numerics.Vector2 min = c - new System.Numerics.Vector2(radius);
		System.Numerics.Vector2 max = c + new System.Numerics.Vector2(radius);
		HashSet<int> seen = new HashSet<int>();
		foreach (var item in Cells(min, max))
		{
			if (!_grid.TryGetValue(item, out List<int> value))
			{
				continue;
			}
			foreach (int item2 in value)
			{
				if (seen.Add(item2) && Distance(Bounds[item2], c) <= radius)
				{
					yield return item2;
				}
			}
		}
	}

	public static float Distance((System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) box, System.Numerics.Vector2 point)
	{
		return System.Numerics.Vector2.Max(System.Numerics.Vector2.Max(box.Min - point, point - box.Max), System.Numerics.Vector2.Zero).Length();
	}

	public static (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) Flat(IReadOnlyList<System.Numerics.Vector3> points, float width)
	{
		System.Numerics.Vector2 vector = new System.Numerics.Vector2(float.MaxValue);
		System.Numerics.Vector2 vector2 = new System.Numerics.Vector2(float.MinValue);
		foreach (System.Numerics.Vector3 point in points)
		{
			vector = System.Numerics.Vector2.Min(vector, new System.Numerics.Vector2(point.X, point.Y));
			vector2 = System.Numerics.Vector2.Max(vector2, new System.Numerics.Vector2(point.X, point.Y));
		}
		return (Min: vector - new System.Numerics.Vector2(width / 2f), Max: vector2 + new System.Numerics.Vector2(width / 2f));
	}

	private static IEnumerable<(int, int)> Cells(System.Numerics.Vector2 min, System.Numerics.Vector2 max)
	{
		int num = (int)MathF.Floor(min.X / 64f);
		int y0 = (int)MathF.Floor(min.Y / 64f);
		int x1 = (int)MathF.Floor(max.X / 64f);
		int y1 = (int)MathF.Floor(max.Y / 64f);
		if ((long)(x1 - num + 1) * (long)(y1 - y0 + 1) > 40000)
		{
			x1 = num + 199;
			y1 = y0 + 199;
		}
		for (int i = num; i <= x1; i++)
		{
			for (int j = y0; j <= y1; j++)
			{
				yield return (i, j);
			}
		}
	}

	public static TrafficNetwork Load(GameArchiveIndex index, CancellationToken cancellation = default(CancellationToken))
	{
		using CR2WFile cR2WFile = index.ReadFile("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.traffic_persistent") ?? throw new FileNotFoundException("The game's traffic lanes are missing: base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.traffic_persistent");
		using CR2WFile cR2WFile2 = index.ReadFile("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_polygons") ?? throw new FileNotFoundException("Missing base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_polygons");
		using CR2WFile cR2WFile3 = index.ReadFile("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_connections") ?? throw new FileNotFoundException("Missing base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_connections");
		cancellation.ThrowIfCancellationRequested();
		worldTrafficPersistentResource persistent = (worldTrafficPersistentResource)cR2WFile.RootChunk;
		worldTrafficPersistentLanePolygonResource polygons = (worldTrafficPersistentLanePolygonResource)cR2WFile2.RootChunk;
		worldTrafficPersistentLaneConnectionsResource connections = (worldTrafficPersistentLaneConnectionsResource)cR2WFile3.RootChunk;
		return FromResources(persistent, polygons, connections);
	}

	public static TrafficNetwork FromResources(worldTrafficPersistentResource persistent, worldTrafficPersistentLanePolygonResource polygons, worldTrafficPersistentLaneConnectionsResource connections)
	{
		CArray<worldTrafficLanePersistent> lanes = persistent.Data.Lanes;
		int count = lanes.Count;
		IReadOnlyList<System.Numerics.Vector3>[] array = new IReadOnlyList<System.Numerics.Vector3>[count];
		foreach (worldTrafficPersistentLanePolygonResource_Data datum in polygons.Data)
		{
			int num = (ushort)datum.Index;
			if (num >= 0 && num < count)
			{
				array[num] = datum.Value.Outline.Select((WolvenKit.RED4.Types.Vector3 v) => new System.Numerics.Vector3(v.X, v.Y, v.Z)).ToArray();
			}
		}
		worldTrafficPersistentLaneConnections[] array2 = new worldTrafficPersistentLaneConnections[count];
		foreach (worldTrafficPersistentLaneConnectionsResource_Data datum2 in connections.Data)
		{
			int num2 = (ushort)datum2.Index;
			if (num2 >= 0 && num2 < count)
			{
				array2[num2] = datum2.Value;
			}
		}
		TrafficLaneState[] array3 = new TrafficLaneState[count];
		TrafficLaneId[] array4 = new TrafficLaneId[count];
		for (int num3 = 0; num3 < count; num3++)
		{
			worldTrafficLanePersistent worldTrafficLanePersistent2 = lanes[num3];
			array4[num3] = new TrafficLaneId(worldTrafficLanePersistent2.NodeRefHash, worldTrafficLanePersistent2.LaneNumber, worldTrafficLanePersistent2.SeqNumber, worldTrafficLanePersistent2.IsReversed);
			IReadOnlyList<System.Numerics.Vector3> readOnlyList = array[num3];
			IReadOnlyList<System.Numerics.Vector3> readOnlyList3;
			if (readOnlyList == null || readOnlyList.Count < 2)
			{
				IReadOnlyList<System.Numerics.Vector3> readOnlyList2 = Placeholder(worldTrafficLanePersistent2);
				readOnlyList3 = readOnlyList2;
			}
			else
			{
				readOnlyList3 = readOnlyList;
			}
			IReadOnlyList<System.Numerics.Vector3> source = readOnlyList3;
			worldTrafficPersistentLaneConnections worldTrafficPersistentLaneConnections2 = array2[num3];
			array3[num3] = new TrafficLaneState(ImmutableCollectionsMarshal.AsImmutableArray(source.ToArray()), worldTrafficLanePersistent2.Width, worldTrafficLanePersistent2.MaxSpeed, (TrafficLaneFlags)(ushort)worldTrafficLanePersistent2.Flags)
			{
				Crowd = CrowdLanes.Read(worldTrafficLanePersistent2),
				Out = ((worldTrafficPersistentLaneConnections2 == null) ? ImmutableArray<TrafficLink>.Empty : ImmutableCollectionsMarshal.AsImmutableArray(worldTrafficPersistentLaneConnections2.Outlanes.Select((worldTrafficConnectivityOutLane l) => new TrafficLink(TrafficKeys.Game((ushort)l.LaneIndex))
				{
					ExitPosition = l.ThisLaneExitPosition,
					EntryPosition = l.NextLaneEntryPosition,
					Probability = l.ExitProbabilityCompressed,
					Sharp = l.IsSharpAngle
				}).ToArray())),
				In = ((worldTrafficPersistentLaneConnections2 == null) ? ImmutableArray<string>.Empty : ImmutableCollectionsMarshal.AsImmutableArray(worldTrafficPersistentLaneConnections2.InLanes.Select((worldTrafficConnectivityInLane l) => TrafficKeys.Game((ushort)l.LaneIndex)).ToArray()))
			};
		}
		return new TrafficNetwork(array3, array4);
	}

	private static System.Numerics.Vector3[] Placeholder(worldTrafficLanePersistent lane)
	{
		return new System.Numerics.Vector3[2]
		{
			System.Numerics.Vector3.Zero,
			new System.Numerics.Vector3(Math.Max(0.1f, lane.Length), 0f, 0f)
		};
	}
}
