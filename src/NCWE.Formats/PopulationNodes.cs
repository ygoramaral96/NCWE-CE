// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class PopulationNodes
{
	public static ImmutableArray<PreparedNode> Build(ProjectData project, IReadOnlyDictionary<string, worldNode>? templates = null, IReadOnlyDictionary<string, worldCommunityRegistryItem>? communityTemplates = null)
	{
		AuthoredElement[] array = project.Changes.Elements.Values.Where((AuthoredElement e) => PopulationRules.IsPopulation(e.Properties.Kind)).OrderBy((AuthoredElement e) => e.Id, StringComparer.Ordinal).ToArray();
		if (array.Length == 0)
		{
			return ImmutableArray<PreparedNode>.Empty;
		}
		NodeReferences.ValidateProject(project);
		PopulationRules.ValidateMasters(project);
		ImmutableArray<PreparedNode>.Builder builder = ImmutableArray.CreateBuilder<PreparedNode>();
		worldCommunityRegistryNode worldCommunityRegistryNode2 = new worldCommunityRegistryNode
		{
			DebugName = "NCWE population registry",
			RepresentsCrowd = false
		};
		AuthoredElement[] array2 = array;
		for (int num = 0; num < array2.Length; num++)
		{
			AuthoredElement authoredElement = array2[num].Validated();
			worldNode worldNode2 = templates?.GetValueOrDefault(authoredElement.Id);
			string text = NodeReferences.Of(project, authoredElement.Id);
			bool alwaysLoaded = false;
			float value = 200f;
			Bounds3 bounds = new Bounds3(authoredElement.Transform.Position - new System.Numerics.Vector3(1f), authoredElement.Transform.Position + new System.Numerics.Vector3(1f, 1f, 2f));
			worldNode worldNode3;
			switch (authoredElement.Properties.Kind)
			{
			case ElementKind.NpcSpawner:
				worldNode3 = Spawner(authoredElement, worldNode2 as worldPopulationSpawnerNode);
				break;
			case ElementKind.Workspot:
			{
				worldNode3 = Workspot(project, authoredElement, worldNode2 as worldAISpotNode);
				alwaysLoaded = true;
				System.Numerics.Vector3 position = authoredElement.Transform.Position;
				System.Numerics.Vector3 vector = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, authoredElement.Transform.Rotation);
				worldCommunityRegistryNode2.WorkspotsPersistentData.Add(new AISpotPersistentData
				{
					GlobalNodeId = new worldGlobalNodeID
					{
						Hash = (ulong)Ref(text)
					},
					IsEnabled = authoredElement.Properties.Workspot.Enabled,
					WorldPosition = new WorldPosition
					{
						X = Fixed(position.X),
						Y = Fixed(position.Y),
						Z = Fixed(position.Z)
					},
					Yaw = MathF.Atan2(0f - vector.X, vector.Y) * 180f / (float)Math.PI
				});
				break;
			}
			case ElementKind.Community:
			{
				CommunitySettings community = authoredElement.Properties.Community;
				if (community.Entries.Length == 0)
				{
					throw new InvalidDataException("Community '" + authoredElement.Name + "' has no NPC entries.");
				}
				(worldCompiledCommunityAreaNode Area, worldCommunityRegistryItem Registry) tuple = Community(project, authoredElement, communityTemplates?.GetValueOrDefault(authoredElement.Id), worldNode2 as worldCompiledCommunityAreaNode);
				worldCompiledCommunityAreaNode item = tuple.Area;
				worldCommunityRegistryItem item2 = tuple.Registry;
				worldNode3 = item;
				worldCommunityRegistryNode2.CommunitiesData.Add(item2);
				if (community.SpawnSetReference.Length > 0)
				{
					worldCommunityRegistryNode2.SpawnSetNameToCommunityID.Entries.Add(new gameCommunitySpawnSetNameToIDEntry
					{
						CommunityId = item2.CommunityId,
						NameReference = Name(community.SpawnSetReference)
					});
				}
				alwaysLoaded = true;
				value = community.StreamingDistance;
				bounds = Bounds3.From((from id in community.Entries.SelectMany((CommunityEntry a) => a.Phases).SelectMany((CommunityPhase a) => a.Periods).SelectMany((CommunityPeriod p) => p.SpotIds)
						.Distinct()
					select project.Changes.Elements[id].Transform.Position).Append(authoredElement.Transform.Position));
				break;
			}
			case ElementKind.CrowdExclusion:
			{
				CrowdExclusionSettings crowdExclusion = authoredElement.Properties.CrowdExclusion;
				worldCrowdNullAreaNode obj = (worldNode2 as worldCrowdNullAreaNode) ?? new worldCrowdNullAreaNode();
				obj.PermanentlyEnabledByDefault = crowdExclusion.Enabled;
				obj.IsForBlockade = crowdExclusion.ForBlockade;
				obj.Outline = new CHandle<AreaShapeOutline>(InteriorNodes.Outline(crowdExclusion.Outline, crowdExclusion.Height));
				worldNode3 = obj;
				bounds = Bounds3.From(crowdExclusion.Shape().Corners(authoredElement.Transform));
				break;
			}
			default:
				throw new InvalidDataException("Unknown population element.");
			}
			worldNode3.DebugName = authoredElement.Name;
			builder.Add(new PreparedNode(authoredElement.Id, worldNode3, authoredElement.Transform, text, bounds)
			{
				AlwaysLoaded = alwaysLoaded,
				StreamingDistance = value
			});
		}
		if (worldCommunityRegistryNode2.WorkspotsPersistentData.Count > 0 || worldCommunityRegistryNode2.CommunitiesData.Count > 0)
		{
			builder.Add(new PreparedNode("population:registry", worldCommunityRegistryNode2, PlacementTransform.Identity, null, new Bounds3(new System.Numerics.Vector3(-1f), new System.Numerics.Vector3(1f)))
			{
				AlwaysLoaded = true,
				PopulationRegistry = true,
				StreamingDistance = 17.320507f
			});
		}
		return builder.ToImmutable();
	}

	private static FixedPoint Fixed(float value)
	{
		return new FixedPoint
		{
			Bits = checked((int)Math.Floor((double)value * 131072.0))
		};
	}

	public static worldPopulationSpawnerNode Spawner(AuthoredElement element, worldPopulationSpawnerNode? template = null)
	{
		NpcSpawnSettings npcSpawnSettings = element.Properties.Npc.Validated();
		worldPopulationSpawnerNode? obj = template ?? new worldPopulationSpawnerNode();
		obj.ObjectRecordId = Record(npcSpawnSettings.CharacterRecord);
		obj.AppearanceName = Name((element.Properties.Appearance.Length == 0) ? "default" : element.Properties.Appearance);
		obj.SpawnOnStart = npcSpawnSettings.SpawnOnStart;
		obj.AlwaysSpawned = Always(npcSpawnSettings.AlwaysSpawned);
		obj.SpawnInView = InView(npcSpawnSettings.SpawnInView);
		obj.PrefetchAppearance = npcSpawnSettings.PrefetchAppearance;
		obj.IsVehicle = false;
		return obj;
	}

	private static worldAISpotNode Workspot(ProjectData project, AuthoredElement element, worldAISpotNode? template)
	{
		WorkspotSettings workspot = element.Properties.Workspot;
		if (workspot.MasterSpotId == element.Id)
		{
			throw new InvalidDataException("A workspot cannot be its own master: " + element.Name);
		}
		worldAISpotNode? obj = template ?? new worldAISpotNode();
		if (template != null && !(template.Spot?.Chunk is AIActionSpot))
		{
			throw new InvalidDataException("This AI spot is not an animation workspot: " + element.Name);
		}
		AIActionSpot aIActionSpot = (obj.Spot?.Chunk as AIActionSpot) ?? new AIActionSpot();
		aIActionSpot.Resource = new CResourceAsyncReference<workWorkspotResource>(element.Properties.Resource);
		aIActionSpot.ActorBodytypeE3 = Enum.Parse<Enums.AISocketsForRig>(workspot.Body.ToString());
		aIActionSpot.MasterNodeRef = Ref((workspot.MasterSpotId.Length > 0) ? PopulationRules.SpotReference(project, workspot.MasterSpotId) : workspot.MasterNodeRef);
		aIActionSpot.EnabledWhenMasterOccupied = workspot.EnabledWhenMasterOccupied;
		aIActionSpot.SnapToGround = workspot.SnapToGround;
		aIActionSpot.UseClippingSpace = workspot.UseClippingSpace;
		aIActionSpot.ClippingSpaceOrientation = workspot.ClippingSpaceOrientation;
		aIActionSpot.ClippingSpaceRange = workspot.ClippingSpaceRange;
		obj.Spot = new CHandle<AISpot>(aIActionSpot);
		obj.IsWorkspotInfinite = workspot.Infinite;
		obj.IsWorkspotStatic = workspot.Static;
		obj.DisableBumps = workspot.DisableBumps;
		obj.Markings = Names(workspot.Markings);
		obj.LookAtTarget = Ref(workspot.LookAtNodeRef);
		obj.UseCrowdWhitelist = workspot.UseCrowdWhitelist;
		obj.UseCrowdBlacklist = workspot.UseCrowdBlacklist;
		obj.CrowdWhitelist = new redTagList
		{
			Tags = Names(workspot.CrowdWhitelist)
		};
		obj.CrowdBlacklist = new redTagList
		{
			Tags = Names(workspot.CrowdBlacklist)
		};
		return obj;
	}

	private static (worldCompiledCommunityAreaNode Area, worldCommunityRegistryItem Registry) Community(ProjectData project, AuthoredElement element, worldCommunityRegistryItem? template, worldCompiledCommunityAreaNode? areaTemplate)
	{
		CommunitySettings community = element.Properties.Community;
		ulong num = Ref(NodeReferences.Of(project, element.Id));
		communityArea communityArea2 = areaTemplate?.Area?.Chunk;
		communityArea communityArea3 = ((communityArea2 != null) ? ((communityArea)communityArea2.DeepCopy()) : new communityArea());
		communityArea3.EntriesData = new CArray<communityCommunityEntrySpotsData>();
		worldCommunityRegistryItem worldCommunityRegistryItem2 = template ?? new worldCommunityRegistryItem();
		worldCommunityRegistryItem2.CommunityId = new gameCommunityID
		{
			EntityId = new entEntityID
			{
				Hash = num
			}
		};
		if (template == null)
		{
			worldCommunityRegistryItem2.CommunityAreaType = Enums.worldCommunityRegistryItemAreaNodeType.Regular;
		}
		worldCommunityRegistryItem2.EntriesInitialState = new CArray<worldCommunityEntryInitialState>();
		communityCommunityTemplateData communityCommunityTemplateData2 = worldCommunityRegistryItem2.Template?.Chunk ?? new communityCommunityTemplateData();
		Dictionary<string, communitySpawnEntry> dictionary = communityCommunityTemplateData2.Entries.Select((CHandle<communitySpawnEntry> h) => h.Chunk).OfType<communitySpawnEntry>().ToDictionary((communitySpawnEntry e) => Text(e.EntryName), StringComparer.Ordinal);
		communityCommunityTemplateData2.Entries = new CArray<CHandle<communitySpawnEntry>>();
		communityCommunityTemplateData2.SpawnSetReference = Name(community.SpawnSetReference);
		foreach (CommunityEntry entry in community.Entries)
		{
			worldCommunityRegistryItem2.EntriesInitialState.Add(new worldCommunityEntryInitialState
			{
				EntryName = Name(entry.Name),
				InitialPhaseName = Name(entry.InitialPhase),
				EntryActiveOnStart = entry.ActiveOnStart
			});
			communitySpawnEntry communitySpawnEntry2 = dictionary.GetValueOrDefault(entry.Name) ?? new communitySpawnEntry();
			communitySpawnEntry2.EntryName = Name(entry.Name);
			communitySpawnEntry2.CharacterRecordId = Record(entry.CharacterRecord);
			communitySpawnEntry2.SpawnInView = InView(entry.SpawnInView);
			Dictionary<string, communitySpawnPhase> dictionary2 = communitySpawnEntry2.Phases.Select((CHandle<communitySpawnPhase> h) => h.Chunk).OfType<communitySpawnPhase>().ToDictionary((communitySpawnPhase p) => Text(p.PhaseName), StringComparer.Ordinal);
			communitySpawnEntry2.Phases = new CArray<CHandle<communitySpawnPhase>>();
			communityCommunityEntrySpotsData communityCommunityEntrySpotsData2 = new communityCommunityEntrySpotsData
			{
				EntryName = Name(entry.Name)
			};
			foreach (CommunityPhase phase in entry.Phases)
			{
				communitySpawnPhase communitySpawnPhase2 = dictionary2.GetValueOrDefault(phase.Name) ?? new communitySpawnPhase();
				communitySpawnPhase2.PhaseName = Name(phase.Name);
				communitySpawnPhase2.Appearances = Names(phase.Appearances);
				communitySpawnPhase2.AlwaysSpawned = Always(phase.AlwaysSpawned);
				communitySpawnPhase2.PrefetchAppearance = phase.PrefetchAppearance;
				Dictionary<string, communityPhaseTimePeriod> dictionary3 = communitySpawnPhase2.TimePeriods.ToDictionary((communityPhaseTimePeriod p) => p.Hour.ToString(), StringComparer.Ordinal);
				communitySpawnPhase2.TimePeriods = new CArray<communityPhaseTimePeriod>();
				communityCommunityEntryPhaseSpotsData communityCommunityEntryPhaseSpotsData2 = new communityCommunityEntryPhaseSpotsData
				{
					EntryPhaseName = Name(phase.Name)
				};
				foreach (CommunityPeriod period in phase.Periods)
				{
					ImmutableArray<string> immutableArray;
					try
					{
						immutableArray = PopulationRules.Resolve(project, period, template != null || element.NativePopulationId != 0);
					}
					catch (InvalidDataException ex)
					{
						throw new InvalidDataException($"Community '{element.Name}', {entry.Name}/{phase.Name}/{period.Hour}: {ex.Message}", ex);
					}
					communityPhaseTimePeriod communityPhaseTimePeriod2 = dictionary3.GetValueOrDefault(period.Hour) ?? new communityPhaseTimePeriod();
					communityPhaseTimePeriod2.Hour = Enum.Parse<Enums.communityECommunitySpawnTime>(period.Hour);
					communityPhaseTimePeriod2.Quantity = checked((ushort)period.Quantity);
					communityPhaseTimePeriod2.IsSequence = period.Sequence;
					communityPhaseTimePeriod2.Markings = Names(period.Markings);
					communityPhaseTimePeriod2.SpotNodeRefs = new CArray<NodeRef>(immutableArray.Select(Ref).ToList());
					communitySpawnPhase2.TimePeriods.Add(communityPhaseTimePeriod2);
					communityCommunityEntryPhaseTimePeriodData communityCommunityEntryPhaseTimePeriodData2 = new communityCommunityEntryPhaseTimePeriodData
					{
						PeriodName = Name(period.Hour),
						IsSequence = period.Sequence
					};
					foreach (string item in immutableArray)
					{
						communityCommunityEntryPhaseTimePeriodData2.SpotNodeIds.Add(new worldGlobalNodeID
						{
							Hash = (ulong)Ref(item)
						});
					}
					communityCommunityEntryPhaseSpotsData2.TimePeriodsData.Add(communityCommunityEntryPhaseTimePeriodData2);
				}
				communitySpawnEntry2.Phases.Add(new CHandle<communitySpawnPhase>(communitySpawnPhase2));
				communityCommunityEntrySpotsData2.PhasesData.Add(communityCommunityEntryPhaseSpotsData2);
			}
			communityCommunityTemplateData2.Entries.Add(new CHandle<communitySpawnEntry>(communitySpawnEntry2));
			communityArea3.EntriesData.Add(communityCommunityEntrySpotsData2);
		}
		worldCommunityRegistryItem2.Template = new CHandle<communityCommunityTemplateData>(communityCommunityTemplateData2);
		worldCompiledCommunityAreaNode obj = ((areaTemplate == null) ? new worldCompiledCommunityAreaNode_Streamable() : ((worldCompiledCommunityAreaNode)areaTemplate.DeepCopy()));
		obj.SourceObjectId = new entEntityID
		{
			Hash = num
		};
		obj.Area = new CHandle<communityArea>(communityArea3);
		if (obj is worldCompiledCommunityAreaNode_Streamable worldCompiledCommunityAreaNode_Streamable2)
		{
			worldCompiledCommunityAreaNode_Streamable2.StreamingDistance = community.StreamingDistance;
		}
		return (Area: obj, Registry: worldCommunityRegistryItem2);
	}

	public static ElementProperties? Read(worldNode node)
	{
		if (node is worldPopulationSpawnerNode worldPopulationSpawnerNode2 && !worldPopulationSpawnerNode2.IsVehicle)
		{
			return new ElementProperties(ElementKind.NpcSpawner)
			{
				Appearance = Text(worldPopulationSpawnerNode2.AppearanceName),
				Npc = new NpcSpawnSettings
				{
					CharacterRecord = RecordText(worldPopulationSpawnerNode2.ObjectRecordId),
					SpawnOnStart = worldPopulationSpawnerNode2.SpawnOnStart,
					AlwaysSpawned = Policy(worldPopulationSpawnerNode2.AlwaysSpawned.ToString()),
					SpawnInView = Policy(worldPopulationSpawnerNode2.SpawnInView.ToString()),
					PrefetchAppearance = worldPopulationSpawnerNode2.PrefetchAppearance
				}
			};
		}
		if (node is worldAISpotNode { Spot: var spot } worldAISpotNode2 && spot?.Chunk is AIActionSpot { Resource: { DepotPath: var depotPath } } aIActionSpot)
		{
			string resolvedText = depotPath.GetResolvedText();
			WorkspotBody result;
			if (resolvedText != null && resolvedText.Length > 0)
			{
				return new ElementProperties(ElementKind.Workspot)
				{
					Resource = resolvedText,
					Workspot = new WorkspotSettings
					{
						Body = (Enum.TryParse<WorkspotBody>(aIActionSpot.ActorBodytypeE3.ToString(), out result) ? result : WorkspotBody.Undefined),
						Infinite = worldAISpotNode2.IsWorkspotInfinite,
						Static = worldAISpotNode2.IsWorkspotStatic,
						SnapToGround = aIActionSpot.SnapToGround,
						MasterNodeRef = RawRef(aIActionSpot.MasterNodeRef),
						EnabledWhenMasterOccupied = aIActionSpot.EnabledWhenMasterOccupied,
						DisableBumps = worldAISpotNode2.DisableBumps,
						LookAtNodeRef = RefText(worldAISpotNode2.LookAtTarget),
						Markings = ImmutableCollectionsMarshal.AsImmutableArray(worldAISpotNode2.Markings.Select(Text).ToArray()),
						UseClippingSpace = aIActionSpot.UseClippingSpace,
						ClippingSpaceOrientation = aIActionSpot.ClippingSpaceOrientation,
						ClippingSpaceRange = aIActionSpot.ClippingSpaceRange,
						UseCrowdWhitelist = worldAISpotNode2.UseCrowdWhitelist,
						UseCrowdBlacklist = worldAISpotNode2.UseCrowdBlacklist,
						CrowdWhitelist = ImmutableCollectionsMarshal.AsImmutableArray(worldAISpotNode2.CrowdWhitelist.Tags.Select(Text).ToArray()),
						CrowdBlacklist = ImmutableCollectionsMarshal.AsImmutableArray(worldAISpotNode2.CrowdBlacklist.Tags.Select(Text).ToArray())
					}
				};
			}
		}
		if (node is worldCrowdNullAreaNode { Outline: var outline } worldCrowdNullAreaNode2)
		{
			(ImmutableArray<System.Numerics.Vector3>, float)? tuple = ZoneNodes.ReadOutline(outline?.Chunk);
			if (tuple.HasValue)
			{
				(ImmutableArray<System.Numerics.Vector3>, float) valueOrDefault = tuple.GetValueOrDefault();
				return new ElementProperties(ElementKind.CrowdExclusion)
				{
					CrowdExclusion = new CrowdExclusionSettings
					{
						Outline = valueOrDefault.Item1,
						Height = valueOrDefault.Item2,
						Enabled = worldCrowdNullAreaNode2.PermanentlyEnabledByDefault,
						ForBlockade = worldCrowdNullAreaNode2.IsForBlockade
					}
				};
			}
		}
		return null;
	}

	public static CommunitySettings ReadCommunity(worldCommunityRegistryItem item, float streamingDistance = 200f)
	{
		communityCommunityTemplateData communityCommunityTemplateData2 = item.Template?.Chunk ?? throw new InvalidDataException("The community registry entry has no template.");
		return new CommunitySettings
		{
			StreamingDistance = streamingDistance,
			SpawnSetReference = Text(communityCommunityTemplateData2.SpawnSetReference),
			Entries = ImmutableCollectionsMarshal.AsImmutableArray(communityCommunityTemplateData2.Entries.Select((CHandle<communitySpawnEntry> h) => h.Chunk).OfType<communitySpawnEntry>().Select((communitySpawnEntry entry) =>
			{
				worldCommunityEntryInitialState worldCommunityEntryInitialState2 = item.EntriesInitialState.FirstOrDefault((worldCommunityEntryInitialState s) => s.EntryName == entry.EntryName);
				return new CommunityEntry
				{
					Name = Text(entry.EntryName),
					CharacterRecord = RecordText(entry.CharacterRecordId),
					ActiveOnStart = (worldCommunityEntryInitialState2?.EntryActiveOnStart ?? ((CBool)true)),
					InitialPhase = ((worldCommunityEntryInitialState2 == null) ? "default" : Text(worldCommunityEntryInitialState2.InitialPhaseName)),
					SpawnInView = Policy(entry.SpawnInView.ToString()),
					Phases = ImmutableCollectionsMarshal.AsImmutableArray((from phase in entry.Phases.Select((CHandle<communitySpawnPhase> h) => h.Chunk).OfType<communitySpawnPhase>()
						select new CommunityPhase
						{
							Name = Text(phase.PhaseName),
							Appearances = ImmutableCollectionsMarshal.AsImmutableArray(phase.Appearances.Select(Text).ToArray()),
							AlwaysSpawned = Policy(phase.AlwaysSpawned.ToString()),
							PrefetchAppearance = phase.PrefetchAppearance,
							Periods = ImmutableCollectionsMarshal.AsImmutableArray(phase.TimePeriods.Select((communityPhaseTimePeriod period) => new CommunityPeriod
							{
								Hour = period.Hour.ToString(),
								Quantity = (ushort)period.Quantity,
								Sequence = period.IsSequence,
								Markings = ImmutableCollectionsMarshal.AsImmutableArray(period.Markings.Select(Text).ToArray()),
								ExternalSpotRefs = ImmutableCollectionsMarshal.AsImmutableArray(period.SpotNodeRefs.Select(RawRef).ToArray())
							}).ToArray())
						}).ToArray())
				};
			})
				.ToArray())
		};
	}

	public static NodeRef Ref(string value)
	{
		if (value.Length != 0)
		{
			if (!value.StartsWith("NodeRef.x", StringComparison.Ordinal))
			{
				return value;
			}
			return Convert.ToUInt64(value.Substring(9), 16);
		}
		return default;
	}

	public static string RawRef(NodeRef value)
	{
		if ((ulong)value != 0L)
		{
			return $"NodeRef.x{value:X}";
		}
		return "";
	}

	public static string RefText(NodeRef value)
	{
		if ((ulong)value != 0L)
		{
			string resolvedText = value.GetResolvedText();
			if (resolvedText == null || resolvedText.Length <= 0)
			{
				return $"NodeRef.x{value:X}";
			}
			return resolvedText;
		}
		return "";
	}

	public static TweakDBID Record(string value)
	{
		if (value.Length != 0)
		{
			if (!value.StartsWith("TweakDBID.x", StringComparison.Ordinal))
			{
				return value;
			}
			return Convert.ToUInt64(value.Substring(11), 16);
		}
		return default;
	}

	public static string RecordText(TweakDBID value)
	{
		if ((ulong)value != 0L)
		{
			string resolvedText = value.GetResolvedText();
			if (resolvedText == null || resolvedText.Length <= 0)
			{
				return $"TweakDBID.x{value:X}";
			}
			return resolvedText;
		}
		return "";
	}

	public static string Text(CName value)
	{
		if ((ulong)value != 0L)
		{
			string resolvedText = value.GetResolvedText();
			if (resolvedText == null || resolvedText.Length <= 0)
			{
				return $"CName.x{value:X}";
			}
			return resolvedText;
		}
		return "";
	}

	public static CName Name(string value)
	{
		if (value.Length != 0)
		{
			if (!value.StartsWith("CName.x", StringComparison.Ordinal))
			{
				return value;
			}
			return Convert.ToUInt64(value.Substring(7), 16);
		}
		return default;
	}

	private static CArray<CName> Names(IEnumerable<string> values)
	{
		return new CArray<CName>(values.Select(Name).ToList());
	}

	private static Enums.gameAlwaysSpawnedState Always(PopulationOverride value)
	{
		return value switch
		{
			PopulationOverride.Yes => Enums.gameAlwaysSpawnedState.true_, 
			PopulationOverride.No => Enums.gameAlwaysSpawnedState.false_, 
			_ => Enums.gameAlwaysSpawnedState.default__false_, 
		};
	}

	private static Enums.gameSpawnInViewState InView(PopulationOverride value)
	{
		return value switch
		{
			PopulationOverride.Yes => Enums.gameSpawnInViewState.true_, 
			PopulationOverride.No => Enums.gameSpawnInViewState.false_, 
			_ => Enums.gameSpawnInViewState.default__true_, 
		};
	}

	private static PopulationOverride Policy(string value)
	{
		if (!(value == "true_"))
		{
			if (value == "false_")
			{
				return PopulationOverride.No;
			}
			return PopulationOverride.Default;
		}
		return PopulationOverride.Yes;
	}
}
