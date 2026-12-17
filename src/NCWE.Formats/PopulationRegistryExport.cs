// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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

namespace NCWE.Formats;

public static class PopulationRegistryExport
{
	public static PopulationExport Build(GameArchiveIndex index, ProjectData project, IReadOnlyDictionary<ulong, SectorSnapshot> sources, IReadOnlyDictionary<string, worldNode> templates)
	{
		if (project.Changes.CrowdProfiles.Count <= 0 && !project.Changes.Elements.Values.Any((AuthoredElement e) => e.NativePopulationId != 0) && !project.Changes.Modified.Values.Any((PlacementEdit e) =>
		{
			switch (e.Source.NodeType)
			{
			case "worldAISpotNode":
			case "worldCompiledCommunityAreaNode":
			case "worldCompiledCommunityAreaNode_Streamable":
				return true;
			default:
				return false;
			}
		}))
		{
			return new PopulationExport(PopulationNodes.Build(project, templates), ImmutableArray<CookedFile>.Empty, new Dictionary<string, uint>());
		}
		using CR2WFile cR2WFile = CrowdProfiles.ReadSector(index.ReadBytes("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector") ?? throw new FileNotFoundException("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector"));
		worldStreamingSector worldStreamingSector2 = (worldStreamingSector)cR2WFile.RootChunk;
		ImmutableArray<PreparedNode> nodes = Apply(worldStreamingSector2, project, sources, templates);
		IReadOnlyDictionary<string, uint> readOnlyDictionary = CrowdProfiles.Apply(worldStreamingSector2, project.Changes.CrowdProfiles.Values);
		using MemoryStream memoryStream = new MemoryStream();
		using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			cR2WWriter.WriteFile(cR2WFile);
		}
		byte[] bytes = memoryStream.ToArray();
		using CR2WFile cR2WFile2 = CrowdProfiles.ReadSector(bytes);
		worldStreamingSector worldStreamingSector3 = (worldStreamingSector)cR2WFile2.RootChunk;
		worldCommunityRegistryNode worldCommunityRegistryNode2 = Registry(worldStreamingSector2);
		worldCommunityRegistryNode worldCommunityRegistryNode3 = Registry(worldStreamingSector3);
		if (worldStreamingSector3.Nodes.Count != worldStreamingSector2.Nodes.Count || worldCommunityRegistryNode2.CommunitiesData.Count != worldCommunityRegistryNode3.CommunitiesData.Count || worldCommunityRegistryNode2.WorkspotsPersistentData.Count != worldCommunityRegistryNode3.WorkspotsPersistentData.Count || CrowdProfiles.Registry(worldStreamingSector3).CreationData.Count != CrowdProfiles.Registry(worldStreamingSector2).CreationData.Count)
		{
			throw new InvalidDataException("The population registry changed during native export.");
		}
		foreach (uint value in readOnlyDictionary.Values)
		{
			if (CrowdProfiles.Fingerprint(CrowdProfiles.Registry(worldStreamingSector3).CreationData[(int)value]) != CrowdProfiles.Fingerprint(CrowdProfiles.Registry(worldStreamingSector2).CreationData[(int)value]))
			{
				throw new InvalidDataException("A crowd profile changed during native export.");
			}
		}
		return new PopulationExport(nodes, ImmutableCollectionsMarshal.AsImmutableArray(new CookedFile[1]
		{
			new CookedFile("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector", bytes)
		}), readOnlyDictionary);
	}

	public static worldCommunityRegistryNode Registry(worldStreamingSector sector)
	{
		return sector.Nodes.Select((CHandle<worldNode> n) => n.Chunk).OfType<worldCommunityRegistryNode>().Single((worldCommunityRegistryNode n) => n.CommunitiesData.Count > 0 || n.WorkspotsPersistentData.Count > 0);
	}

	public static ImmutableArray<PreparedNode> Apply(worldStreamingSector sector, ProjectData project, IReadOnlyDictionary<ulong, SectorSnapshot> sources, IReadOnlyDictionary<string, worldNode> templates)
	{
		worldCommunityRegistryNode worldCommunityRegistryNode2 = Registry(sector);
		Dictionary<ulong, worldCommunityRegistryItem[]> dictionary = ((IEnumerable<worldCommunityRegistryItem>)worldCommunityRegistryNode2.CommunitiesData).GroupBy((Func<worldCommunityRegistryItem, ulong>)((worldCommunityRegistryItem c) => c.CommunityId.EntityId.Hash)).ToDictionary((IGrouping<ulong, worldCommunityRegistryItem> g) => g.Key, (IGrouping<ulong, worldCommunityRegistryItem> g) => g.ToArray());
		Dictionary<ulong, AISpotPersistentData[]> dictionary2 = ((IEnumerable<AISpotPersistentData>)worldCommunityRegistryNode2.WorkspotsPersistentData).GroupBy((Func<AISpotPersistentData, ulong>)((AISpotPersistentData s) => s.GlobalNodeId.Hash)).ToDictionary((IGrouping<ulong, AISpotPersistentData> g) => g.Key, (IGrouping<ulong, AISpotPersistentData> g) => g.ToArray());
		Dictionary<string, worldCommunityRegistryItem> dictionary3 = new Dictionary<string, worldCommunityRegistryItem>(StringComparer.Ordinal);
		HashSet<ulong> hashSet = new HashSet<ulong>();
		foreach (AuthoredElement item4 in project.Changes.Elements.Values.Where((AuthoredElement e) => e.NativePopulationId != 0))
		{
			if (Source(item4.Template, sources).PopulationId != item4.NativePopulationId)
			{
				throw new InvalidDataException("The population identity no longer matches its source: " + item4.Name);
			}
			if (item4.ReplacesNativePopulation && !hashSet.Add(item4.NativePopulationId))
			{
				throw new InvalidDataException("Two population elements replace the same native identity.");
			}
			if ((object)item4.Properties.Community != null)
			{
				if (!dictionary.TryGetValue(item4.NativePopulationId, out var value))
				{
					throw new InvalidDataException("The native community is missing: " + item4.Name);
				}
				dictionary3.Add(item4.Id, (worldCommunityRegistryItem)value[0].DeepCopy());
			}
		}
		ImmutableArray<PreparedNode> immutableArray = PopulationNodes.Build(project, templates, dictionary3);
		worldCommunityRegistryNode worldCommunityRegistryNode3 = immutableArray.Select((PreparedNode p) => p.Node).OfType<worldCommunityRegistryNode>().SingleOrDefault();
		foreach (PlacementEdit value6 in project.Changes.Modified.Values)
		{
			bool flag;
			switch (value6.Source.NodeType)
			{
			case "worldAISpotNode":
			case "worldCompiledCommunityAreaNode":
			case "worldCompiledCommunityAreaNode_Streamable":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				continue;
			}
			ulong populationId = Source(value6.Source, sources).PopulationId;
			if (populationId == 0L)
			{
				throw new InvalidDataException("The native population node has no registered identity: " + value6.Source.ObjectId);
			}
			if (hashSet.Contains(populationId))
			{
				continue;
			}
			worldCommunityRegistryItem[] value3;
			if (value6.Source.NodeType == "worldAISpotNode")
			{
				if (!dictionary2.TryGetValue(populationId, out var value2))
				{
					throw new InvalidDataException("The native workspot is missing from its registry.");
				}
				AISpotPersistentData[] array = value2;
				foreach (AISpotPersistentData aISpotPersistentData in array)
				{
					if (value6.Deleted)
					{
						aISpotPersistentData.IsEnabled = false;
						continue;
					}
					PlacementTransform? transform = value6.Transform;
					if (transform.HasValue)
					{
						PlacementTransform valueOrDefault = transform.GetValueOrDefault();
						SetPosition(aISpotPersistentData, valueOrDefault);
					}
				}
			}
			else if (value6.Deleted && dictionary.TryGetValue(populationId, out value3))
			{
				worldCommunityRegistryItem[] array2 = value3;
				foreach (worldCommunityRegistryItem item in array2)
				{
					worldCommunityRegistryNode2.CommunitiesData.Remove(item);
				}
				RemoveSpawnSet(worldCommunityRegistryNode2, populationId);
			}
		}
		if (worldCommunityRegistryNode3 != null)
		{
			AISpotPersistentData[] array = worldCommunityRegistryNode3.WorkspotsPersistentData.ToArray();
			foreach (AISpotPersistentData aISpotPersistentData2 in array)
			{
				ulong num2 = aISpotPersistentData2.GlobalNodeId.Hash;
				if (hashSet.Contains(num2))
				{
					if (!dictionary2.TryGetValue(num2, out var value4))
					{
						throw new InvalidDataException("The replaced native workspot is missing from its registry.");
					}
					AISpotPersistentData[] array3 = value4;
					foreach (AISpotPersistentData obj in array3)
					{
						obj.WorldPosition = aISpotPersistentData2.WorldPosition;
						obj.Yaw = aISpotPersistentData2.Yaw;
						obj.IsEnabled = aISpotPersistentData2.IsEnabled;
					}
					worldCommunityRegistryNode3.WorkspotsPersistentData.Remove(aISpotPersistentData2);
				}
			}
			worldCommunityRegistryItem[] array2 = worldCommunityRegistryNode3.CommunitiesData.ToArray();
			foreach (worldCommunityRegistryItem worldCommunityRegistryItem2 in array2)
			{
				ulong id = worldCommunityRegistryItem2.CommunityId.EntityId.Hash;
				if (hashSet.Contains(id))
				{
					if (!dictionary.TryGetValue(id, out var value5))
					{
						throw new InvalidDataException("The replaced native community is missing from its registry.");
					}
					worldCommunityRegistryItem[] array4 = value5;
					foreach (worldCommunityRegistryItem item2 in array4)
					{
						worldCommunityRegistryNode2.CommunitiesData[worldCommunityRegistryNode2.CommunitiesData.IndexOf(item2)] = (worldCommunityRegistryItem)worldCommunityRegistryItem2.DeepCopy();
					}
					worldCommunityRegistryNode3.CommunitiesData.Remove(worldCommunityRegistryItem2);
					RemoveSpawnSet(worldCommunityRegistryNode2, id);
					gameCommunitySpawnSetNameToIDEntry[] array5 = worldCommunityRegistryNode3.SpawnSetNameToCommunityID.Entries.Where((gameCommunitySpawnSetNameToIDEntry m) => (ulong)m.CommunityId.EntityId.Hash == id).ToArray();
					foreach (gameCommunitySpawnSetNameToIDEntry item3 in array5)
					{
						worldCommunityRegistryNode2.SpawnSetNameToCommunityID.Entries.Add(item3);
						worldCommunityRegistryNode3.SpawnSetNameToCommunityID.Entries.Remove(item3);
					}
				}
			}
		}
		return ImmutableCollectionsMarshal.AsImmutableArray(immutableArray.Where((PreparedNode p) => !(p.Node is worldCommunityRegistryNode worldCommunityRegistryNode4) || worldCommunityRegistryNode4.CommunitiesData.Count + worldCommunityRegistryNode4.WorkspotsPersistentData.Count > 0).ToArray());
	}

	private static SourcePlacement Source(SourceAnchor anchor, IReadOnlyDictionary<ulong, SectorSnapshot> sources)
	{
		if (sources.TryGetValue(anchor.Sector.Hash, out SectorSnapshot value))
		{
			SourcePlacement sourcePlacement = value.Placements.FirstOrDefault((SourcePlacement p) => p.Id == anchor.ObjectId);
			if ((object)sourcePlacement != null)
			{
				return sourcePlacement;
			}
		}
		throw new InvalidDataException("The population source is missing: " + anchor.ObjectId);
	}

	private static void RemoveSpawnSet(worldCommunityRegistryNode registry, ulong id)
	{
		gameCommunitySpawnSetNameToIDEntry[] array = registry.SpawnSetNameToCommunityID.Entries.Where((gameCommunitySpawnSetNameToIDEntry m) => (ulong)m.CommunityId.EntityId.Hash == id).ToArray();
		foreach (gameCommunitySpawnSetNameToIDEntry item in array)
		{
			registry.SpawnSetNameToCommunityID.Entries.Remove(item);
		}
	}

	private static void SetPosition(AISpotPersistentData spot, PlacementTransform transform)
	{
		System.Numerics.Vector3 position = transform.Position;
		System.Numerics.Vector3 vector = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, transform.Rotation);
		spot.WorldPosition = new WorldPosition
		{
			X = Fixed(position.X),
			Y = Fixed(position.Y),
			Z = Fixed(position.Z)
		};
		spot.Yaw = MathF.Atan2(0f - vector.X, vector.Y) * 180f / (float)Math.PI;
		static FixedPoint Fixed(float value)
		{
			return new FixedPoint
			{
				Bits = checked((int)Math.Floor((double)value * 131072.0))
			};
		}
	}
}
