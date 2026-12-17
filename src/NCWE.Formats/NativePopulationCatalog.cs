// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using NCWE.Core;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed class NativePopulationCatalog
{
	public FrozenDictionary<ulong, CommunitySettings> Communities { get; }

	public FrozenDictionary<ulong, NativeWorkspotState> Workspots { get; }

	public NativePopulationCatalog(worldCommunityRegistryNode registry)
	{
		Communities = registry.CommunitiesData.Where((worldCommunityRegistryItem c) => c.Template?.Chunk != null).GroupBy((Func<worldCommunityRegistryItem, ulong>)((worldCommunityRegistryItem c) => c.CommunityId.EntityId.Hash)).ToFrozenDictionary((IGrouping<ulong, worldCommunityRegistryItem> g) => g.Key, (IGrouping<ulong, worldCommunityRegistryItem> g) => PopulationNodes.ReadCommunity(g.First()));
		Workspots = ((IEnumerable<AISpotPersistentData>)registry.WorkspotsPersistentData).GroupBy((Func<AISpotPersistentData, ulong>)((AISpotPersistentData s) => s.GlobalNodeId.Hash)).ToFrozenDictionary((IGrouping<ulong, AISpotPersistentData> g) => g.Key, (IGrouping<ulong, AISpotPersistentData> g) =>
		{
			AISpotPersistentData aISpotPersistentData = g.First();
			return new NativeWorkspotState(g.Key, new System.Numerics.Vector3((float)(int)aISpotPersistentData.WorldPosition.X.Bits / 131072f, (float)(int)aISpotPersistentData.WorldPosition.Y.Bits / 131072f, (float)(int)aISpotPersistentData.WorldPosition.Z.Bits / 131072f), aISpotPersistentData.Yaw, aISpotPersistentData.IsEnabled);
		});
	}

	public static NativePopulationCatalog Load(GameArchiveIndex index)
	{
		using CR2WFile cR2WFile = CrowdProfiles.ReadSector(index.ReadBytes("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector") ?? throw new FileNotFoundException("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector"));
		return new NativePopulationCatalog(((worldStreamingSector)cR2WFile.RootChunk).Nodes.Select((CHandle<worldNode> n) => n.Chunk).OfType<worldCommunityRegistryNode>().Single((worldCommunityRegistryNode n) => n.CommunitiesData.Count > 0));
	}

	public CommunitySettings? Community(worldCompiledCommunityAreaNode node)
	{
		if (Communities.TryGetValue(node.SourceObjectId.Hash, out CommunitySettings value))
		{
			communityArea area = node.Area?.Chunk;
			if (area != null)
			{
				return value with
				{
					StreamingDistance = ((node is worldCompiledCommunityAreaNode_Streamable worldCompiledCommunityAreaNode_Streamable2) ? Math.Clamp(worldCompiledCommunityAreaNode_Streamable2.StreamingDistance, 1f, 10000f) : 200f),
					Entries = ImmutableCollectionsMarshal.AsImmutableArray(value.Entries.Select((CommunityEntry entry) =>
					{
						communityCommunityEntrySpotsData nativeEntry = area.EntriesData.FirstOrDefault((communityCommunityEntrySpotsData e) => PopulationNodes.Text(e.EntryName) == entry.Name);
						return entry with
						{
							Phases = ImmutableCollectionsMarshal.AsImmutableArray(entry.Phases.Select((CommunityPhase phase) =>
							{
								communityCommunityEntryPhaseSpotsData nativePhase = nativeEntry?.PhasesData.FirstOrDefault((communityCommunityEntryPhaseSpotsData p) => PopulationNodes.Text(p.EntryPhaseName) == phase.Name);
								return phase with
								{
									Periods = ImmutableCollectionsMarshal.AsImmutableArray(phase.Periods.Select((CommunityPeriod period) =>
									{
										communityCommunityEntryPhaseTimePeriodData communityCommunityEntryPhaseTimePeriodData2 = nativePhase?.TimePeriodsData.FirstOrDefault((communityCommunityEntryPhaseTimePeriodData p) => PopulationNodes.Text(p.PeriodName) == period.Hour);
										return period with
										{
											ExternalSpotRefs = ImmutableCollectionsMarshal.AsImmutableArray(period.ExternalSpotRefs.Concat(communityCommunityEntryPhaseTimePeriodData2?.SpotNodeIds.Select((worldGlobalNodeID id) => PopulationNodes.RawRef((ulong)id.Hash)).Where((string r) => r.Length > 0) ?? Array.Empty<string>()).Distinct().ToArray())
										};
									}).ToArray())
								};
							}).ToArray())
						};
					}).ToArray())
				};
			}
		}
		return null;
	}
}
