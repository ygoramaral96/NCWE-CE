// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using NCWE.Core;
using NCWE.Formats.CustomMeshes;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Traffic;

public static class TrafficExporter
{
	public static (IReadOnlyList<CookedFile> Files, TrafficExportSummary Summary) Build(GameArchiveIndex index, IReadOnlyDictionary<string, TrafficLaneEdit> edits)
	{
		CR2WFile cR2WFile = Read(index, "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.traffic_persistent");
		CR2WFile cR2WFile2 = Read(index, "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_polygons");
		CR2WFile cR2WFile3 = Read(index, "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_connections");
		CR2WFile cR2WFile4 = Read(index, "base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.spatial_representation");
		TrafficExportSummary trafficExportSummary = Apply((worldTrafficPersistentResource)cR2WFile.RootChunk, (worldTrafficPersistentLanePolygonResource)cR2WFile2.RootChunk, (worldTrafficPersistentLaneConnectionsResource)cR2WFile3.RootChunk, (worldTrafficPersistentSpatialResource)cR2WFile4.RootChunk, edits);
		List<CookedFile> list = new List<CookedFile>
		{
			new CookedFile("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.traffic_persistent", Write(cR2WFile)),
			new CookedFile("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_polygons", Write(cR2WFile2)),
			new CookedFile("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.lane_connections", Write(cR2WFile3)),
			new CookedFile("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.spatial_representation", Write(cR2WFile4))
		};
		foreach (CookedFile item in list)
		{
			using CR2WFile cR2WFile5 = CustomCr2w.Read(item.Bytes);
			RedBaseClass rootChunk = cR2WFile5.RootChunk;
			int num;
			if (rootChunk is worldTrafficPersistentResource worldTrafficPersistentResource2)
			{
				num = worldTrafficPersistentResource2.Data.Lanes.Count;
			}
			else if (rootChunk is worldTrafficPersistentLanePolygonResource worldTrafficPersistentLanePolygonResource2)
			{
				num = worldTrafficPersistentLanePolygonResource2.Data.Count;
			}
			else if (rootChunk is worldTrafficPersistentLaneConnectionsResource worldTrafficPersistentLaneConnectionsResource2)
			{
				num = worldTrafficPersistentLaneConnectionsResource2.Data.Count;
			}
			else
			{
				num = ((!(rootChunk is worldTrafficPersistentSpatialResource worldTrafficPersistentSpatialResource2)) ? (-1) : BitConverter.ToInt32(worldTrafficPersistentSpatialResource2.Buffer, 0));
			}
			int num2 = num;
			if (num2 != trafficExportSummary.Total)
			{
				throw new InvalidDataException($"{Path.GetFileName(item.Path)} holds {num2} lanes after writing, {trafficExportSummary.Total} expected.");
			}
		}
		return (Files: list, Summary: trafficExportSummary);
	}

	private static CR2WFile Read(GameArchiveIndex index, string path)
	{
		return index.ReadFile(path) ?? throw new FileNotFoundException("The game's traffic data is missing: " + path);
	}

	private static byte[] Write(CR2WFile file)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			cR2WWriter.WriteFile(file);
		}
		return memoryStream.ToArray();
	}

	public static ulong NodeHash(string key)
	{
		ulong num = 14695981039346656037uL;
		string text = "ncwe:traffic:" + key;
		foreach (char c in text)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num;
	}

	public static TrafficExportSummary Apply(worldTrafficPersistentResource persistent, worldTrafficPersistentLanePolygonResource polygons, worldTrafficPersistentLaneConnectionsResource connections, worldTrafficPersistentSpatialResource? spatial, IReadOnlyDictionary<string, TrafficLaneEdit> edits)
	{
		CArray<worldTrafficLanePersistent> lanes = persistent.Data.Lanes;
		int baseCount = lanes.Count;
		if (polygons.Data.Count != baseCount || connections.Data.Count != baseCount)
		{
			throw new InvalidDataException("The game's traffic files do not hold the same lanes.");
		}
		for (int i = 0; i < baseCount; i++)
		{
			if ((ushort)polygons.Data[i].Index != i || (ushort)connections.Data[i].Index != i)
			{
				throw new InvalidDataException("Unexpected traffic lane order.");
			}
		}
		foreach (TrafficLaneEdit item in edits.Values.Where((TrafficLaneEdit e) => !e.IsCreated))
		{
			int num = TrafficKeys.GameIndex(item.Key);
			if (num >= 0 && num < baseCount)
			{
				TrafficLaneId? game = item.Game;
				if (game.HasValue)
				{
					TrafficLaneId valueOrDefault = game.GetValueOrDefault();
					if (!(Id(lanes[num]) != valueOrDefault))
					{
						continue;
					}
				}
			}
			throw new InvalidDataException("Traffic lane " + item.Key + " no longer matches the game's data (game update?). Revert it and edit it again.");
		}
		List<TrafficLaneEdit> list = edits.Values.Where((TrafficLaneEdit e) => e.IsCreated).OrderBy((TrafficLaneEdit e) => e.Key, StringComparer.Ordinal).ToList();
		if (baseCount + list.Count > 65535)
		{
			throw new InvalidDataException("Too many traffic lanes for the game's 16-bit indices.");
		}
		Dictionary<string, int> indexOf = new Dictionary<string, int>(StringComparer.Ordinal);
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			indexOf[list[num2].Key] = baseCount + num2;
		}
		HashSet<int> deleted = (from e in edits.Values
			where e.Deleted
			select Index(e.Key) into num5
			where num5 >= 0
			select num5).ToHashSet();
		foreach (TrafficLaneEdit item2 in list)
		{
			worldTrafficLanePersistent worldTrafficLanePersistent2 = (worldTrafficLanePersistent)TemplateFor(item2.State, lanes, baseCount).DeepCopy();
			TrafficLaneId trafficLaneId = new TrafficLaneId(NodeHash(item2.Key), 0, 0, Reversed: false);
			worldTrafficLanePersistent2.NodeRefHash = trafficLaneId.Node;
			worldTrafficLanePersistent2.LaneNumber = trafficLaneId.Lane;
			worldTrafficLanePersistent2.SeqNumber = trafficLaneId.Sequence;
			worldTrafficLanePersistent2.IsReversed = trafficLaneId.Reversed;
			worldTrafficLanePersistent2.DeadEndStart = (item2.State.Out.IsDefaultOrEmpty ? 0f : float.PositiveInfinity);
			lanes.Add(worldTrafficLanePersistent2);
			polygons.Data.Add(new worldTrafficPersistentLanePolygonResource_Data
			{
				Index = (ushort)(lanes.Count - 1),
				Value = new worldTrafficLanePolygonRepresentation()
			});
			connections.Data.Add(new worldTrafficPersistentLaneConnectionsResource_Data
			{
				Index = (ushort)(lanes.Count - 1),
				Value = new worldTrafficPersistentLaneConnections()
			});
		}
		foreach (TrafficLaneEdit value4 in edits.Values)
		{
			int index = Index(value4.Key);
			worldTrafficLanePersistent worldTrafficLanePersistent3 = lanes[index];
			TrafficLaneState state = value4.State;
			float oldLength = (value4.IsCreated ? 0f : ((float)worldTrafficLanePersistent3.Length));
			WriteLane(worldTrafficLanePersistent3, state, value4.Deleted, oldLength);
			worldTrafficLanePolygonRepresentation value = polygons.Data[index].Value;
			value.Outline = new CArray<WolvenKit.RED4.Types.Vector3>(state.Outline.Select((System.Numerics.Vector3 p) => new WolvenKit.RED4.Types.Vector3
			{
				X = p.X,
				Y = p.Y,
				Z = p.Z
			}).ToList());
			value.Polygon = new CArray<WolvenKit.RED4.Types.Vector2>((from p in TrafficGeometry.Polygon(state.Outline, state.Width)
				select new WolvenKit.RED4.Types.Vector2
				{
					X = p.X,
					Y = p.Y
				}).ToList());
			worldTrafficPersistentLaneConnections value2 = connections.Data[index].Value;
			float length = TrafficGeometry.Length(state.Outline);
			value2.Outlanes = new CArray<worldTrafficConnectivityOutLane>(value4.Deleted ? new List<worldTrafficConnectivityOutLane>() : (from l in state.Out
				select (Link: l, Next: Index(l.Lane)) into x
				where x.Next >= 0 && !deleted.Contains(x.Next)
				select new worldTrafficConnectivityOutLane
				{
					LaneIndex = (ushort)x.Next,
					ExitProbabilityCompressed = x.Link.Probability,
					IsSharpAngle = x.Link.Sharp,
					ThisLaneExitPosition = Math.Clamp(x.Link.ExitPosition, 0f, length),
					NextLaneEntryPosition = Math.Max(0f, x.Link.EntryPosition)
				}).ToList());
			value2.InLanes = new CArray<worldTrafficConnectivityInLane>(value4.Deleted ? new List<worldTrafficConnectivityInLane>() : (from p in state.In.Select(Index)
				where p >= 0 && !deleted.Contains(p)
				select new worldTrafficConnectivityInLane
				{
					LaneIndex = (ushort)p
				}).ToList());
		}
		if (deleted.Count > 0)
		{
			foreach (worldTrafficPersistentLaneConnectionsResource_Data datum in connections.Data)
			{
				worldTrafficPersistentLaneConnections value3 = datum.Value;
				if (value3.Outlanes.Any((worldTrafficConnectivityOutLane l) => deleted.Contains((ushort)l.LaneIndex)))
				{
					value3.Outlanes = new CArray<worldTrafficConnectivityOutLane>(value3.Outlanes.Where((worldTrafficConnectivityOutLane l) => !deleted.Contains((ushort)l.LaneIndex)).ToList());
				}
				if (value3.InLanes.Any((worldTrafficConnectivityInLane l) => deleted.Contains((ushort)l.LaneIndex)))
				{
					value3.InLanes = new CArray<worldTrafficConnectivityInLane>(value3.InLanes.Where((worldTrafficConnectivityInLane l) => !deleted.Contains((ushort)l.LaneIndex)).ToList());
				}
			}
		}
		if (spatial != null && list.Count > 0)
		{
			TrafficSpatialData trafficSpatialData = TrafficSpatialData.Parse(spatial.Buffer);
			if (trafficSpatialData.Identities.Count != baseCount)
			{
				throw new InvalidDataException("The traffic spatial data does not match the lanes.");
			}
			foreach (TrafficLaneEdit item3 in list)
			{
				int num3 = Index(item3.Key);
				worldTrafficLanePersistent worldTrafficLanePersistent4 = lanes[num3];
				trafficSpatialData.Identities.Add((Id(worldTrafficLanePersistent4), num3));
				List<int> neighbours = (from n in item3.State.Out.Select((TrafficLink l) => Index(l.Lane)).Concat(item3.State.In.Select(Index))
					where n >= 0 && n < baseCount
					select n).ToList();
				trafficSpatialData.JoinGroupsOf(num3, neighbours);
				worldTrafficLanePersistent4.NeighborGroupIndex = (ushort)spatial.NeighborGroups.Count;
				CArray<CArray<CUInt16>> neighborGroups = spatial.NeighborGroups;
				int num4 = 1;
				List<CUInt16> list2 = new List<CUInt16>(num4);
				CollectionsMarshal.SetCount(list2, num4);
				CollectionsMarshal.AsSpan(list2)[0] = (ushort)num3;
				neighborGroups.Add(new CArray<CUInt16>(list2));
			}
			spatial.Buffer = trafficSpatialData.Write();
		}
		return new TrafficExportSummary(edits.Values.Count((TrafficLaneEdit e) => !e.IsCreated && !e.Deleted), Enumerable.Count(deleted, (int num5) => num5 < baseCount), list.Count, lanes.Count);
		int Index(string key)
		{
			int num5 = TrafficKeys.GameIndex(key);
			if (num5 < 0)
			{
				return indexOf.GetValueOrDefault(key, -1);
			}
			return num5;
		}
	}

	public static TrafficLaneId Id(worldTrafficLanePersistent lane)
	{
		return new TrafficLaneId(lane.NodeRefHash, lane.LaneNumber, lane.SeqNumber, lane.IsReversed);
	}

	private static worldTrafficLanePersistent TemplateFor(TrafficLaneState state, CArray<worldTrafficLanePersistent> lanes, int baseCount)
	{
		TrafficLaneFlags trafficLaneFlags = state.Flags & (TrafficLaneFlags.Pavement | TrafficLaneFlags.Road);
		List<int> list = (from i in state.Out.Select((TrafficLink l) => TrafficKeys.GameIndex(l.Lane)).Concat(state.In.Select(TrafficKeys.GameIndex))
			where i >= 0 && i < baseCount
			select i).ToList();
		foreach (int item in list)
		{
			if (((uint)(ushort)lanes[item].Flags & (uint)trafficLaneFlags) == (uint)trafficLaneFlags)
			{
				return lanes[item];
			}
		}
		if (list.Count > 0)
		{
			return lanes[list[0]];
		}
		for (int num = 0; num < baseCount; num++)
		{
			if (((uint)(ushort)lanes[num].Flags & (uint)trafficLaneFlags) == (uint)trafficLaneFlags && trafficLaneFlags != TrafficLaneFlags.None)
			{
				return lanes[num];
			}
		}
		return lanes[0];
	}

	private static void WriteLane(worldTrafficLanePersistent lane, TrafficLaneState state, bool deleted, float oldLength)
	{
		TrafficLaneFlags trafficLaneFlags = (TrafficLaneFlags)((uint)state.Flags | (uint)(deleted ? 128 : 0));
		float num = TrafficGeometry.Length(state.Outline);
		float num2 = ((oldLength > 0.001f) ? (num / oldLength) : 0f);
		lane.Flags = (ushort)trafficLaneFlags;
		lane.MaxSpeed = state.MaxSpeed;
		lane.Width = state.Width;
		lane.Length = num;
		lane.Area = num * state.Width;
		lane.AccumulatedLengths = new CArray<CFloat>(((IEnumerable<float>)TrafficGeometry.Accumulated(state.Outline)).Select((Func<float, CFloat>)((float a) => a)).ToList());
		if (float.IsFinite(lane.DeadEndStart))
		{
			lane.DeadEndStart = Math.Clamp((num2 > 0f) ? (lane.DeadEndStart * num2) : ((CFloat)0f), 0f, num);
		}
		CArray<worldTrafficLaneCrowdFragment> cArray = lane.CrowdCreationInfo.ConnectedFragments;
		if (num2 <= 0f && cArray.Count > 1)
		{
			worldTrafficLaneCrowdCreationInfo crowdCreationInfo = lane.CrowdCreationInfo;
			int num3 = 1;
			List<worldTrafficLaneCrowdFragment> list = new List<worldTrafficLaneCrowdFragment>(num3);
			CollectionsMarshal.SetCount(list, num3);
			CollectionsMarshal.AsSpan(list)[0] = cArray[0];
			cArray = (crowdCreationInfo.ConnectedFragments = new CArray<worldTrafficLaneCrowdFragment>(list));
		}
		foreach (worldTrafficLaneCrowdFragment item in cArray)
		{
			item.LaneX1 = ((num2 > 0f) ? Math.Min(item.LaneX1 * num2, num) : 0f);
			item.LaneX2 = ((num2 > 0f) ? Math.Min(item.LaneX2 * num2, num) : num);
		}
		CrowdLaneSettings crowd = state.Crowd;
		if ((object)crowd != null)
		{
			CrowdLanes.Write(lane, crowd);
		}
		CArray<worldRoadMaterialInfo> cArray3 = lane.RoadMaterials;
		if (num2 <= 0f && cArray3.Count > 1)
		{
			int num3 = 1;
			List<worldRoadMaterialInfo> list2 = new List<worldRoadMaterialInfo>(num3);
			CollectionsMarshal.SetCount(list2, num3);
			CollectionsMarshal.AsSpan(list2)[0] = cArray3[0];
			cArray3 = (lane.RoadMaterials = new CArray<worldRoadMaterialInfo>(list2));
		}
		foreach (worldRoadMaterialInfo item2 in cArray3)
		{
			item2.StartOffset = ((num2 > 0f) ? Math.Min(item2.StartOffset * num2, num) : 0f);
		}
	}
}
