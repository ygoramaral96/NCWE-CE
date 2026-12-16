using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core;
using WolvenKit.Common.FNV1A;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class SectorReader
{
	public const int MaximumFoliagePerNode = 4096;

	public const int MaximumFoliagePerSector = 60000;

	private const int MaximumDestructibleInstances = 1024;

	internal static bool TolerateSectorParsingError(ParsingErrorEventArgs e)
	{
		if (e is InvalidDefaultValueEventArgs)
		{
			return true;
		}
		if (e is InvalidRTTIEventArgs e2 && Reference(e2.ExpectedType) && Reference(e2.ActualType))
		{
			e2.Value = null;
			return true;
		}
		return false;
		static bool Reference(string type)
		{
			if (!type.StartsWith("rRef:", StringComparison.Ordinal))
			{
				return type.StartsWith("raRef:", StringComparison.Ordinal);
			}
			return true;
		}
	}

	public static SectorSnapshot Convert(worldStreamingSector sector, ResourceIdentity source, Func<ulong, ArchiveResource?> resolve, CancellationToken cancellation = default(CancellationToken), int maximumPlacements = 100000, Func<ulong, FoliageStance[]?>? foliage = null, Func<string, ArchiveResource?>? template = null, Func<ulong, string, EntityVisual?>? entity = null, Func<worldNode, ulong, ElementProperties?>? population = null)
	{
		IParseableBuffer data = sector.NodeData.Buffer.Data;
		worldNodeDataBuffer setups = data as worldNodeDataBuffer;
		if (setups == null)
		{
			throw new NotSupportedException("WolvenKit did not decode this sector's node placement buffer.");
		}
		if (maximumPlacements <= 0 || setups.Count > maximumPlacements)
		{
			throw new NotSupportedException("Sector exceeds the placement expansion limit.");
		}
		ImmutableArray<SourcePlacement>.Builder placements = ImmutableArray.CreateBuilder<SourcePlacement>();
		ImmutableArray<CollisionActorRecord>.Builder builder = ImmutableArray.CreateBuilder<CollisionActorRecord>();
		ImmutableArray<string>.Builder builder2 = ImmutableArray.CreateBuilder<string>();
		int plants = 0;
		ImmutableArray<int> ranges = ((IEnumerable<CInt32>)sector.VariantIndices).Select((Func<CInt32, int>)((CInt32 v) => v)).ToImmutableArray();
		if (ranges.Any((int v) => v < 0 || v > setups.Count) || !ranges.SequenceEqual(ranges.Order()))
		{
			throw new InvalidDataException("Sector has invalid placement range boundaries.");
		}
		for (int num = 0; num < setups.Count; num++)
		{
			cancellation.ThrowIfCancellationRequested();
			worldCompiledNodeInstanceSetupInfo setup = setups[num];
			int num2 = setup.NodeIndex();
			if (num2 >= sector.Nodes.Count)
			{
				builder2.Add($"Placement {num} refers to missing node definition {num2}.");
				continue;
			}
			worldNode chunk = sector.Nodes[num2].Chunk;
			if (chunk == null)
			{
				builder2.Add($"Node {num2} has a null definition.");
				continue;
			}
			string name = chunk.GetType().Name;
			SourceAnchor sourceAnchor = new SourceAnchor(source, num2, num, -1, setup.PlacementId(), name, setups.Count, 0);
			string text = chunk.DebugName.ToString() ?? "";
			if (string.IsNullOrEmpty(text) || text == "None")
			{
				text = $"{name} #{num}";
			}
			string text2 = null;
			MeshReference meshReference = null;
			PlacementSupport placementSupport = PlacementSupport.Unsupported;
			PlacementTransform placementTransform = setup.Placement();
			int num11;
			if (chunk.GetType() == typeof(worldStaticMeshNode))
			{
				worldStaticMeshNode worldStaticMeshNode2 = (worldStaticMeshNode)chunk;
				meshReference = Mesh(worldStaticMeshNode2.Mesh, worldStaticMeshNode2.MeshAppearance.ToString() ?? "default", resolve);
				placementSupport = ((text2 == null) ? PlacementSupport.StaticMesh : PlacementSupport.Unsupported);
			}
			else if (chunk is worldCookedStaticMeshNode worldCookedStaticMeshNode2)
			{
				worldCookedMeshNode_Class1 worldCookedMeshNode_Class2 = CookedNodes.Entry((worldCookedStaticMeshNode2.Buffer.Data is worldCookedStaticMeshNode_Buffer worldCookedStaticMeshNode_Buffer2) ? worldCookedStaticMeshNode_Buffer2.Unknown1 : null, setup);
				if (worldCookedMeshNode_Class2 == null)
				{
					Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Cooked static mesh without its entry; not displayed.", 0f, null, default, default, null, null, default, 0uL);
					continue;
				}
				meshReference = Mesh(worldCookedMeshNode_Class2.Unknown1, CookedNodes.Appearance(worldCookedMeshNode_Class2.Unknown2), resolve);
				placementSupport = PlacementSupport.StaticMesh;
			}
			else
			{
				if (chunk is worldInstancedMeshNode node)
				{
					(worldInstancedMeshNode_Class1, IReadOnlyList<RenderProxyTransform>)? tuple = CookedNodes.Instances(node, setup);
					if (tuple.HasValue)
					{
						(worldInstancedMeshNode_Class1, IReadOnlyList<RenderProxyTransform>) valueOrDefault = tuple.GetValueOrDefault();
						worldInstancedMeshNode_Class1 item = valueOrDefault.Item1;
						IReadOnlyList<RenderProxyTransform> item2 = valueOrDefault.Item2;
						meshReference = Mesh(item.Unknown2, CookedNodes.Appearance(item.Unknown3), resolve);
						int count = item2.Count;
						for (int num3 = 0; num3 < count; num3++)
						{
							RenderProxyTransform renderProxyTransform = item2[num3];
							Add(transform: new PlacementTransform(new System.Numerics.Vector3(renderProxyTransform.Transform.Position.X, renderProxyTransform.Transform.Position.Y, renderProxyTransform.Transform.Position.Z), new System.Numerics.Quaternion(renderProxyTransform.Transform.Orientation.I, renderProxyTransform.Transform.Orientation.J, renderProxyTransform.Transform.Orientation.K, renderProxyTransform.Transform.Orientation.R), new System.Numerics.Vector3(renderProxyTransform.Scale.X, renderProxyTransform.Scale.Y, renderProxyTransform.Scale.Z)), anchor: sourceAnchor with
							{
								InstanceIndex = num3,
								ExpectedInstances = count
							}, name: $"{text} / instance {num3}", mesh: meshReference, support: PlacementSupport.InstancedMesh, diagnostic: null, nearHide: 0f, marker: null, deformation: default, offsets: default, element: null, entityInfo: null, parts: default, proxyOwner: 0uL);
						}
					}
					else
					{
						Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Instanced mesh has an unsupported or invalid transform range.", 0f, null, default, default, null, null, default, 0uL);
					}
					continue;
				}
				if (chunk is worldEntityProxyMeshNode { Mesh: var mesh, MeshAppearance: var meshAppearance } worldEntityProxyMeshNode2)
				{
					meshReference = Mesh(mesh, meshAppearance.ToString() ?? "default", resolve);
					ulong num4 = worldEntityProxyMeshNode2.OwnerGlobalId.Hash;
					string name2 = text;
					MeshReference mesh2 = meshReference;
					PlacementTransform transform = placementTransform;
					int support = ((num4 != 0L) ? 3 : 0);
					string diagnostic = ((num4 != 0L) ? null : "Entity proxy without an owner; display only.");
					float nearHide = Math.Max(1f, worldEntityProxyMeshNode2.EntityAttachDistance);
					ulong proxyOwner = num4;
					Add(sourceAnchor, name2, mesh2, transform, (PlacementSupport)support, diagnostic, nearHide, null, default, default, null, null, default, proxyOwner);
					continue;
				}
				if (chunk is worldPrefabProxyMeshNode { Mesh: var mesh3, MeshAppearance: var meshAppearance2 } worldPrefabProxyMeshNode2)
				{
					meshReference = Mesh(mesh3, meshAppearance2.ToString() ?? "default", resolve);
					Add(sourceAnchor, text, meshReference, placementTransform, (text2 == null) ? PlacementSupport.NodeTransform : PlacementSupport.Unsupported, text2, worldPrefabProxyMeshNode2.NearAutoHideDistance, null, default, default, null, null, default, 0uL);
					continue;
				}
				if (chunk is worldCookedGenericProxyMeshNode worldCookedGenericProxyMeshNode2)
				{
					worldCookedGenericProxyMeshNode_Class1 worldCookedGenericProxyMeshNode_Class2 = CookedNodes.Entry((worldCookedGenericProxyMeshNode2.Buffer.Data is worldCookedGenericProxyMeshNode_Buffer worldCookedGenericProxyMeshNode_Buffer2) ? worldCookedGenericProxyMeshNode_Buffer2.Unknown1 : null, setup);
					if (worldCookedGenericProxyMeshNode_Class2 == null)
					{
						Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Cooked proxy without its entry; not displayed.", 0f, null, default, default, null, null, default, 0uL);
						continue;
					}
					float num5 = worldCookedGenericProxyMeshNode_Class2.Unknown15;
					Add(sourceAnchor, text, Mesh(worldCookedGenericProxyMeshNode_Class2.Unknown1, CookedNodes.Appearance(worldCookedGenericProxyMeshNode_Class2.Unknown2), resolve), placementTransform, (text2 == null) ? PlacementSupport.NodeTransform : PlacementSupport.Unsupported, text2, (float.IsFinite(num5) && num5 > 0f) ? num5 : 0f, null, default, default, null, null, default, 0uL);
					continue;
				}
				if (chunk is worldCookedBendedMeshNode worldCookedBendedMeshNode2)
				{
					worldCookedBendedMeshNode_Buffer worldCookedBendedMeshNode_Buffer2 = worldCookedBendedMeshNode2.Buffer.Data as worldCookedBendedMeshNode_Buffer;
					int num6 = setup.Entry();
					if (worldCookedBendedMeshNode_Buffer2 == null || num6 >= worldCookedBendedMeshNode_Buffer2.Unknown1.Count || (long)(uint)worldCookedBendedMeshNode_Buffer2.Unknown1[num6].Unknown3 + (long)(uint)worldCookedBendedMeshNode_Buffer2.Unknown1[num6].Unknown4 > worldCookedBendedMeshNode_Buffer2.Unknown2.Count)
					{
						Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Cooked bended mesh without its entry; not displayed.", 0f, null, default, default, null, null, default, 0uL);
						continue;
					}
					worldCookedBendedMeshNode_Class1 worldCookedBendedMeshNode_Class2 = worldCookedBendedMeshNode_Buffer2.Unknown1[num6];
					ImmutableArray<Matrix4x4> frames = worldCookedBendedMeshNode_Buffer2.Unknown2.Skip((int)(uint)worldCookedBendedMeshNode_Class2.Unknown3).Take((int)(uint)worldCookedBendedMeshNode_Class2.Unknown4).Select(CookedNodes.Frame)
						.ToImmutableArray();
					BendedPlacement(sourceAnchor, text, worldCookedBendedMeshNode_Class2.Unknown1, CookedNodes.Appearance(worldCookedBendedMeshNode_Class2.Unknown2), frames, chunk is worldCookedCableMeshNode, placementTransform);
					continue;
				}
				if (chunk is worldBendedMeshNode worldBendedMeshNode2)
				{
					BendedPlacement(sourceAnchor, text, worldBendedMeshNode2.Mesh, worldBendedMeshNode2.MeshAppearance.ToString() ?? "default", worldBendedMeshNode2.DeformationData.Select(CookedNodes.Frame).ToImmutableArray(), chunk is worldCableMeshNode, placementTransform);
					continue;
				}
				if (chunk is worldFoliageNode { Mesh: var mesh4, MeshAppearance: var meshAppearance3 } worldFoliageNode2)
				{
					meshReference = Mesh(mesh4, meshAppearance3.ToString() ?? "default", resolve);
					FoliageStance[] array = foliage?.Invoke(worldFoliageNode2.FoliageResource.DepotPath.GetRedHash());
					int num7 = (int)(uint)worldFoliageNode2.PopulationSpanInfo.StancesBegin;
					int num8 = (int)(uint)worldFoliageNode2.PopulationSpanInfo.StancesCount;
					if (meshReference.Hash == 0L || array == null || num7 < 0 || num7 + num8 > array.Length)
					{
						Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Foliage resource unavailable; not displayed.", 0f, null, default, default, null, null, default, 0uL);
						continue;
					}
					num8 = Math.Min(num8, 4096);
					if (plants + num8 > 60000)
					{
						if (plants <= 60000)
						{
							builder2.Add($"More than {60000} plants: the rest is not displayed.");
						}
						plants = 60001;
						Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Plants over the sector's display limit; not displayed.", 0f, null, default, default, null, null, default, 0uL);
						continue;
					}
					plants += num8;
					float num9 = worldFoliageNode2.StreamingDistance;
					if (!float.IsFinite(num9) || num9 <= 0f)
					{
						num9 = 0f;
					}
					for (int num10 = 0; num10 < num8; num10++)
					{
						FoliageStance foliageStance = array[num7 + num10];
						System.Numerics.Vector3 scale = placementTransform.Scale * foliageStance.Scale;
						PlacementTransform transform2 = new PlacementTransform(placementTransform.Position + System.Numerics.Vector3.Transform(foliageStance.Position * placementTransform.Scale, placementTransform.Rotation), System.Numerics.Quaternion.Concatenate(foliageStance.Rotation, placementTransform.Rotation), scale);
						SourceAnchor anchor = sourceAnchor with
						{
							InstanceIndex = num10,
							ExpectedInstances = num8
						};
						string name3 = $"{text} / plant {num10}";
						MeshReference mesh5 = meshReference;
						float streaming = num9;
						Add(anchor, name3, mesh5, transform2, PlacementSupport.Unsupported, "Foliage instance; display only.", 0f, null, default, default, null, null, default, 0uL, occluderNode: false, streaming);
					}
					continue;
				}
				if ((chunk is worldAISpotNode || chunk is worldPopulationSpawnerNode || chunk is worldCompiledCommunityAreaNode || chunk is worldCrowdNullAreaNode) ? true : false)
				{
					ElementProperties elementProperties = population?.Invoke(chunk, setup.GlobalRef());
					string kind = elementProperties?.Kind switch
					{
						ElementKind.NpcSpawner => "Npc", 
						ElementKind.Workspot => "Interaction", 
						ElementKind.CrowdExclusion => "Zone", 
						_ => "Community", 
					};
					string name4 = text;
					PlacementTransform transform3 = placementTransform;
					int support2 = (((object)elementProperties != null) ? 3 : 0);
					string diagnostic2 = (((object)elementProperties == null) ? "This native population variant has no editable registry data." : null);
					DebugMarker marker = new DebugMarker(kind, ((object)elementProperties == null) ? new System.Numerics.Vector4(0.6f, 0.6f, 0.6f, 1f) : new System.Numerics.Vector4(elementProperties.DisplayColor, 1f), 0f);
					ElementProperties element = elementProperties;
					Add(sourceAnchor, name4, null, transform3, (PlacementSupport)support2, diagnostic2, 0f, marker, default, default, element, null, default, 0uL);
					continue;
				}
				ZoneSettings zoneSettings = ZoneNodes.Read(chunk);
				if ((object)zoneSettings != null)
				{
					string name5 = text;
					PlacementTransform transform4 = placementTransform;
					DebugMarker marker2 = new DebugMarker("Zone", zoneSettings.Color, 0f);
					ElementProperties element = new ElementProperties(ElementKind.Zone)
					{
						Zone = zoneSettings
					};
					Add(sourceAnchor, name5, null, transform4, PlacementSupport.NodeTransform, null, 0f, marker2, default, default, element, null, default, 0uL);
					continue;
				}
				if (chunk is worldEntityNode worldEntityNode2)
				{
					EntityVisual entityVisual = entity?.Invoke(worldEntityNode2.EntityTemplate.DepotPath.GetRedHash(), worldEntityNode2.AppearanceName.ToString() ?? "");
					if ((object)entityVisual != null)
					{
						DoorSettings door = entityVisual.Door;
						DoorSettings doorSettings = (((object)door != null) ? GameArchiveIndex.ApplyInstanceData(door, worldEntityNode2) : null);
						bool flag = text2 == null;
						string text3 = worldEntityNode2.EntityTemplate.DepotPath.GetResolvedText() ?? "";
						EntityInfo entityInfo = new EntityInfo(text3, entityVisual.Appearance)
						{
							EntityClass = entityVisual.EntityClass,
							Door = doorSettings
						};
						ElementProperties elementProperties2 = (((object)doorSettings == null || text3.Length == 0) ? null : new ElementProperties(ElementKind.Door)
						{
							Resource = text3,
							Appearance = entityVisual.Appearance,
							Door = doorSettings
						});
						string name6 = text;
						PlacementTransform transform5 = placementTransform;
						int support3 = (flag ? 3 : 0);
						string diagnostic3 = (flag ? null : text2);
						DebugMarker marker3 = (((object)doorSettings == null) ? null : new DebugMarker("Door", DoorColor(doorSettings), 0f));
						ElementProperties element = elementProperties2;
						EntityInfo entityInfo2 = entityInfo;
						ImmutableArray<EntityPart> parts = entityVisual.Parts;
						Add(sourceAnchor, name6, null, transform5, (PlacementSupport)support3, diagnostic3, 0f, marker3, default, default, element, entityInfo2, parts, 0uL);
						continue;
					}
				}
				if (chunk is worldStaticOccluderMeshNode worldStaticOccluderMeshNode2)
				{
					meshReference = Mesh(worldStaticOccluderMeshNode2.Mesh, "default", resolve);
					string text4 = worldStaticOccluderMeshNode2.Mesh.DepotPath.GetResolvedText() ?? "";
					ElementProperties elementProperties3 = new ElementProperties(ElementKind.Occluder)
					{
						Resource = text4,
						OccluderType = worldStaticOccluderMeshNode2.OccluderType.ToString(),
						AutohideScale = (byte)worldStaticOccluderMeshNode2.AutohideDistanceScale
					};
					string name7 = text;
					MeshReference mesh6 = meshReference;
					PlacementTransform transform6 = placementTransform;
					int support4 = ((meshReference.Hash != 0L) ? 3 : 0);
					ElementProperties element = ((text4.Length > 0) ? elementProperties3 : null);
					Add(sourceAnchor, name7, mesh6, transform6, (PlacementSupport)support4, null, 0f, null, default, default, element, null, default, 0uL, occluderNode: true);
					continue;
				}
				if (chunk is worldInstancedOccluderNode worldInstancedOccluderNode2)
				{
					meshReference = Mesh(worldInstancedOccluderNode2.Mesh, "default", resolve);
					ImmutableArray<PlacementTransform>.Builder builder3 = ImmutableArray.CreateBuilder<PlacementTransform>(worldInstancedOccluderNode2.Buffer.Count);
					foreach (worldInstancedOccluderNode_Buffer item3 in worldInstancedOccluderNode2.Buffer)
					{
						Matrix4x4 game = new Matrix4x4(item3.Unknown1.X, item3.Unknown1.Y, item3.Unknown1.Z, 0f, item3.Unknown2.X, item3.Unknown2.Y, item3.Unknown2.Z, 0f, item3.Unknown3.X, item3.Unknown3.Y, item3.Unknown3.Z, 0f, item3.Unknown4.X, item3.Unknown4.Y, item3.Unknown4.Z, 1f);
						try
						{
							builder3.Add(PlacementTransform.FromGameMatrix(game));
						}
						catch (InvalidDataException)
						{
						}
					}
					string name8 = text;
					MeshReference mesh7 = meshReference;
					PlacementTransform transform7 = placementTransform;
					int support5 = ((meshReference.Hash != 0L) ? 3 : 0);
					string diagnostic4 = ((meshReference.Hash == 0L) ? null : $"Instanced occluder ({builder3.Count} occluders): deleted as a whole, or turned into individual occluders.");
					ImmutableArray<PlacementTransform> offsets = builder3.ToImmutable();
					Add(sourceAnchor, name8, mesh7, transform7, (PlacementSupport)support5, diagnostic4, 0f, null, default, offsets, null, null, default, 0uL, occluderNode: true);
					continue;
				}
				(CResourceAsyncReference<CMesh>, string, string)? tuple2 = DisplayMesh(chunk);
				if (tuple2.HasValue)
				{
					(CResourceAsyncReference<CMesh>, string, string) valueOrDefault2 = tuple2.GetValueOrDefault();
					meshReference = Mesh(valueOrDefault2.Item1, valueOrDefault2.Item2, resolve);
					if (meshReference.Hash == 0L)
					{
						meshReference = null;
					}
					if (text2 == null && (object)meshReference != null)
					{
						num11 = (NodeFamilies.WholeNode.Contains(name) ? 1 : 0);
						if (num11 != 0)
						{
							goto IL_13cc;
						}
					}
					else
					{
						num11 = 0;
					}
					if (text2 == null)
					{
						text2 = valueOrDefault2.Item3 ?? (name + " is displayed but not editable.");
					}
					goto IL_13cc;
				}
				worldCollisionNode worldCollisionNode2 = (chunk as worldCollisionNode) ?? ((chunk is worldCookedCollisionNode node2) ? CookedNodes.Collision(node2, setup) : null);
				if (worldCollisionNode2 != null)
				{
					DataBuffer compiledData = worldCollisionNode2.CompiledData;
					if (compiledData != null)
					{
						RedBuffer buffer = compiledData.Buffer;
						if (buffer != null && buffer.Data is CollisionBuffer collisionBuffer && collisionBuffer.Actors.Count > 0)
						{
							for (int num12 = 0; num12 < collisionBuffer.Actors.Count; num12++)
							{
								ImmutableArray<NCWE.Core.CollisionShape> shapes;
								PlacementTransform placementTransform2;
								(placementTransform2, shapes) = CollisionActor(collisionBuffer.Actors[num12]);
								try
								{
									placementTransform2 = placementTransform2.Validated();
								}
								catch (InvalidDataException)
								{
									continue;
								}
								builder.Add(new CollisionActorRecord(num2, num, setup.PlacementId(), num12, collisionBuffer.Actors.Count, text, placementTransform2, shapes, worldCollisionNode2.SectorHash, name));
							}
							Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Collision node: its actors are deleted with the meshes at their transforms.", 0f, null, default, default, null, null, default, 0uL);
							continue;
						}
					}
				}
				if (chunk is worldCookedCollisionNode)
				{
					Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Cooked collision without readable actors; not shown.", 0f, null, default, default, null, null, default, 0uL);
					continue;
				}
				if (chunk is worldCookedStaticDecalNode)
				{
					if (!(CookedNodes.TryUncook(chunk, setup) is worldStaticDecalNode worldStaticDecalNode2))
					{
						Add(sourceAnchor, text, null, placementTransform, PlacementSupport.Unsupported, "Cooked decal without its entry; not displayed.", 0f, null, default, default, null, null, default, 0uL);
						continue;
					}
					string name9 = text;
					PlacementTransform transform8 = placementTransform;
					DebugMarker? marker4 = Marker(worldStaticDecalNode2);
					ElementProperties element = Element(worldStaticDecalNode2);
					worldStaticDecalNode decal = worldStaticDecalNode2;
					Add(sourceAnchor, name9, null, transform8, PlacementSupport.NodeTransform, null, 0f, marker4, default, default, element, null, default, 0uL, occluderNode: false, 0f, decal);
					continue;
				}
				DebugMarker debugMarker = Marker(chunk);
				if ((object)debugMarker != null)
				{
					bool flag2 = text2 == null && NodeFamilies.WholeNode.Contains(name);
					if (!flag2 && text2 == null)
					{
						text2 = name + " is shown as a debug marker; not editable.";
					}
					string name10 = text;
					PlacementTransform transform9 = placementTransform;
					int support6 = (flag2 ? 3 : 0);
					string diagnostic5 = text2;
					ElementProperties element = Element(chunk);
					Add(sourceAnchor, name10, null, transform9, (PlacementSupport)support6, diagnostic5, 0f, debugMarker, default, default, element, null, default, 0uL);
					continue;
				}
				if (text2 == null)
				{
					text2 = name + " is not editable in the static-placement adapter.";
				}
			}
			goto IL_1715;
			IL_1715:
			Add(sourceAnchor, text, meshReference, placementTransform, placementSupport, text2, 0f, null, default, default, null, null, default, 0uL);
			continue;
			IL_13cc:
			placementSupport = ((num11 != 0) ? PlacementSupport.NodeTransform : PlacementSupport.Unsupported);
			if (chunk is worldInstancedDestructibleMeshNode node3)
			{
				string name11 = text;
				MeshReference mesh8 = meshReference;
				PlacementTransform transform10 = placementTransform;
				PlacementSupport support7 = placementSupport;
				string diagnostic6 = text2;
				ImmutableArray<PlacementTransform> offsets = DestructibleOffsets(node3);
				Add(sourceAnchor, name11, mesh8, transform10, support7, diagnostic6, 0f, null, default, offsets, null, null, default, 0uL);
				continue;
			}
			goto IL_1715;
		}
		return new SectorSnapshot(source, setups.Count, sector.Level, sector.Category.ToString(), placements.ToImmutable(), builder2.ToImmutable())
		{
			RangeStarts = ranges,
			PersistentRangeIndex = sector.PersisentNodeIndex,
			CollisionActors = builder.ToImmutable()
		};
		void Add(SourceAnchor sourceAnchor2, string name12, MeshReference? meshReference2, PlacementTransform transform11, PlacementSupport support8, string? diagnostic7, float nearHideDistance = 0f, DebugMarker? marker5 = null, ImmutableArray<Matrix4x4> deformation = default(ImmutableArray<Matrix4x4>), ImmutableArray<PlacementTransform> immutableArray = default(ImmutableArray<PlacementTransform>), ElementProperties? element2 = null, EntityInfo? entity2 = null, ImmutableArray<EntityPart> immutableArray2 = default(ImmutableArray<EntityPart>), ulong proxyOwner2 = 0uL, bool occluderNode = false, float num13 = 0f, worldStaticDecalNode? worldStaticDecalNode4 = null)
		{
			if (placements.Count - Math.Min(plants, 60000) >= maximumPlacements)
			{
				throw new NotSupportedException("Sector exceeds the placement expansion limit.");
			}
			try
			{
				transform11 = transform11.Validated();
			}
			catch (InvalidDataException ex3)
			{
				support8 = PlacementSupport.Unsupported;
				diagnostic7 = ex3.Message;
				transform11 = PlacementTransform.Identity with
				{
					Position = FinitePosition(transform11.Position)
				};
			}
			if ((object)meshReference2 != null && meshReference2.Hash == 0L)
			{
				support8 = PlacementSupport.Unsupported;
				diagnostic7 = "Mesh reference is empty.";
			}
			else if ((object)meshReference2 != null)
			{
				MeshReference meshReference3 = JunctionProxy(meshReference2, resolve);
				if ((object)meshReference3 != null)
				{
					meshReference2 = meshReference3;
					support8 = PlacementSupport.Unsupported;
					diagnostic7 = "Road junction generated by the engine; its proxy mesh is shown.";
				}
			}
			int rangeIndex = 0;
			for (int i = 0; i < ranges.Length && ranges[i] <= sourceAnchor2.PlacementIndex; i++)
			{
				rangeIndex = i;
			}
			worldCompiledNodeInstanceSetupInfo setup2 = setups[sourceAnchor2.PlacementIndex];
			worldNode chunk2 = sector.Nodes[sourceAnchor2.NodeIndex].Chunk;
			ImmutableArray<SourcePlacement>.Builder builder4 = placements;
			SourcePlacement sourcePlacement = new SourcePlacement(sourceAnchor2, name12, meshReference2, transform11, support8, diagnostic7)
			{
				RangeIndex = rangeIndex,
				QuestPrefabRef = setup2.GlobalRef()
			};
			ulong populationId;
			if (chunk2 is worldCompiledCommunityAreaNode worldCompiledCommunityAreaNode2)
			{
				populationId = worldCompiledCommunityAreaNode2.SourceObjectId.Hash;
			}
			else
			{
				bool flag3 = ((chunk2 is worldAISpotNode || chunk2 is worldPopulationSpawnerNode) ? true : false);
				populationId = (flag3 ? setup2.GlobalRef() : 0);
			}
			sourcePlacement.PopulationId = populationId;
			sourcePlacement.MaxStreamingDistance = ((num13 > 0f) ? num13 : setup2.Streaming());
			sourcePlacement.NearHideDistance = nearHideDistance;
			sourcePlacement.Marker = marker5;
			sourcePlacement.Deformation = (deformation.IsDefault ? ImmutableArray<Matrix4x4>.Empty : deformation);
			sourcePlacement.InstanceOffsets = (immutableArray.IsDefault ? ImmutableArray<PlacementTransform>.Empty : immutableArray);
			sourcePlacement.Element = element2;
			sourcePlacement.Entity = entity2;
			sourcePlacement.EntityParts = (immutableArray2.IsDefault ? ImmutableArray<EntityPart>.Empty : immutableArray2);
			sourcePlacement.ProxyOwner = proxyOwner2;
			sourcePlacement.OccluderNode = occluderNode;
			SourcePlacement sourcePlacement2 = sourcePlacement;
			worldStaticDecalNode worldStaticDecalNode3 = worldStaticDecalNode4 ?? (chunk2 as worldStaticDecalNode);
			DecalInfo decal2;
			if (worldStaticDecalNode3 != null)
			{
				DecalInfo decalInfo = new DecalInfo(worldStaticDecalNode3.Material.DepotPath.GetRedHash(), worldStaticDecalNode3.HorizontalFlip, worldStaticDecalNode3.VerticalFlip, float.IsFinite(worldStaticDecalNode3.AutoHideDistance) ? Math.Max(0f, worldStaticDecalNode3.AutoHideDistance) : 0f, (ushort)worldStaticDecalNode3.OrderNo, worldStaticDecalNode3.IsStretchingEnabled)
				{
					NormalThreshold = ((!worldStaticDecalNode3.EnableNormalTreshold) ? (-1f) : (float.IsFinite(worldStaticDecalNode3.NormalThreshold) ? Math.Clamp(worldStaticDecalNode3.NormalThreshold, 0f, 90f) : 1f))
				};
				DecalInfo decalInfo2 = decalInfo;
				decalInfo2.Objects = ((Enums.EDecalRenderMode)worldStaticDecalNode3.DecalRenderMode) switch
				{
					Enums.EDecalRenderMode.DRM_ObjectType => DecalObjects.OfType, 
					Enums.EDecalRenderMode.DRM_AllDynamic => DecalObjects.Dynamic, 
					Enums.EDecalRenderMode.DRM_All => DecalObjects.All, 
					_ => DecalObjects.Static, 
				};
				decalInfo.ObjectType = (byte)(Enums.ERenderObjectType)worldStaticDecalNode3.SurfaceType;
				decal2 = decalInfo;
			}
			else
			{
				decal2 = null;
			}
			sourcePlacement2.Decal = decal2;
			worldNode worldNode2 = chunk2;
			MeshOccluder occluder;
			if (!(worldNode2 is worldCookedStaticMeshNode worldCookedStaticMeshNode3))
			{
				if (!(worldNode2 is worldMeshNode { OccluderType: var occluderType } worldMeshNode2))
				{
					if (!(worldNode2 is worldStaticOccluderMeshNode { OccluderType: var occluderType2 } worldStaticOccluderMeshNode3))
					{
						if (!(worldNode2 is worldInstancedOccluderNode { OccluderType: var occluderType3 } worldInstancedOccluderNode3))
						{
							goto IL_0492;
						}
						occluder = new MeshOccluder(occluderType3.ToString(), (byte)worldInstancedOccluderNode3.AutohideDistanceScale);
					}
					else
					{
						occluder = new MeshOccluder(occluderType2.ToString(), (byte)worldStaticOccluderMeshNode3.AutohideDistanceScale);
					}
				}
				else
				{
					occluder = new MeshOccluder(occluderType.ToString(), (byte)worldMeshNode2.OccluderAutohideDistanceScale);
				}
			}
			else
			{
				worldCookedMeshNode_Class1 worldCookedMeshNode_Class3 = CookedNodes.Entry((worldCookedStaticMeshNode3.Buffer.Data is worldCookedStaticMeshNode_Buffer worldCookedStaticMeshNode_Buffer3) ? worldCookedStaticMeshNode_Buffer3.Unknown1 : null, setup2);
				if (worldCookedMeshNode_Class3 == null)
				{
					goto IL_0492;
				}
				occluder = new MeshOccluder(worldCookedMeshNode_Class3.Unknown5.ToString(), (byte)worldCookedMeshNode_Class3.Unknown6);
			}
			goto IL_0495;
			IL_0492:
			occluder = null;
			goto IL_0495;
			IL_0495:
			sourcePlacement.Occluder = occluder;
			builder4.Add(sourcePlacement);
		}
		void BendedPlacement(SourceAnchor anchor2, string name12, CResourceAsyncReference<CMesh> resource, string appearance, ImmutableArray<Matrix4x4> deformation, bool cable, PlacementTransform transform11)
		{
			string text5 = resource.DepotPath.GetResolvedText() ?? "";
			if (RoadBending.TemplateFileName(text5) != null && (object)resolve(resource.DepotPath.GetRedHash()) != null && !deformation.IsEmpty)
			{
				Add(anchor2, name12, Mesh(resource, appearance, resolve), transform11, PlacementSupport.Unsupported, "Bended mesh from the archives; display only.", 0f, null, deformation, default, null, null, default, 0uL);
			}
			else
			{
				string text6 = RoadBending.TemplateFileName(text5);
				ArchiveResource archiveResource = ((text6 == null) ? resolve(resource.DepotPath.GetRedHash()) : template?.Invoke(text6));
				if ((object)archiveResource == null || deformation.IsEmpty)
				{
					Add(anchor2, name12, null, transform11, PlacementSupport.Unsupported, "Bended mesh template not found for " + Path.GetFileName(text5) + ".", 0f, null, default, default, null, null, default, 0uL);
				}
				else
				{
					Add(anchor2, name12, new MeshReference(archiveResource.Hash, archiveResource.Path, appearance), transform11, PlacementSupport.Unsupported, cable ? "Cable bent along its curve; display only." : "Bended (road) mesh rebuilt from its template; display only.", 0f, null, deformation, default, null, null, default, 0uL);
				}
			}
		}
	}

	private static (CResourceAsyncReference<CMesh> Mesh, string Appearance, string? Note)? DisplayMesh(worldNode node)
	{
		if (!(node is worldStaticOccluderMeshNode) && !(node is worldInstancedOccluderNode))
		{
			if (!(node is worldInstancedDestructibleMeshNode { Mesh: var mesh, MeshAppearance: var meshAppearance }))
			{
				if (!(node is worldStaticMeshNode { Mesh: var mesh2, MeshAppearance: var meshAppearance2 }))
				{
					if (!(node is worldMeshNode { Mesh: var mesh3, MeshAppearance: var meshAppearance3 }))
					{
						if (!(node is worldPhysicalDestructionNode { Mesh: var mesh4, MeshAppearance: var meshAppearance4 }))
						{
							if (node is worldTerrainMeshNode worldTerrainMeshNode2)
							{
								return (worldTerrainMeshNode2.MeshRef, "default", "Terrain cell; display only.");
							}
							return null;
						}
						return (mesh4, meshAppearance4.ToString() ?? "default", "Physical destruction mesh; display only.");
					}
					return (mesh3, meshAppearance3.ToString() ?? "default", null);
				}
				return (mesh2, meshAppearance2.ToString() ?? "default", node.GetType().Name + " is displayed; only exact worldStaticMeshNode is editable.");
			}
			return (mesh, meshAppearance.ToString() ?? "default", "Destructible mesh; display only.");
		}
		return null;
	}

	private static MeshReference? JunctionProxy(MeshReference mesh, Func<ulong, ArchiveResource?> resolve)
	{
		if ((object)resolve(mesh.Hash) != null || !mesh.Path.Contains("\\road_meshes\\i_roadintersection", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string value = Path.Combine(Path.GetDirectoryName(mesh.Path) ?? "", "prx.mesh");
		ArchiveResource archiveResource = resolve(FNV1A64HashAlgorithm.HashString(value));
		if ((object)archiveResource != null)
		{
			return new MeshReference(archiveResource.Hash, archiveResource.Path);
		}
		return null;
	}

	private static ImmutableArray<PlacementTransform> DestructibleOffsets(worldInstancedDestructibleMeshNode node)
	{
		if (node.InstanceTransforms.Count <= 0)
		{
			return ImmutableArray<PlacementTransform>.Empty;
		}
		return node.InstanceTransforms.Take(1024).Select(Local).ToImmutableArray();
		static PlacementTransform Local(Transform t)
		{
			return new PlacementTransform(new System.Numerics.Vector3(t.Position.X, t.Position.Y, t.Position.Z), new System.Numerics.Quaternion(t.Orientation.I, t.Orientation.J, t.Orientation.K, t.Orientation.R), System.Numerics.Vector3.One);
		}
	}

	internal static System.Numerics.Vector4 DoorColor(DoorSettings door)
	{
		if (door.Decorative)
		{
			return new System.Numerics.Vector4(0.62f, 0.64f, 0.7f, 1f);
		}
		return door.InitialState switch
		{
			"LOCKED" => new System.Numerics.Vector4(1f, 0.62f, 0.2f, 1f), 
			"SEALED" => new System.Numerics.Vector4(1f, 0.32f, 0.3f, 1f), 
			"OPENED" => new System.Numerics.Vector4(0.4f, 0.9f, 0.5f, 1f), 
			_ => new System.Numerics.Vector4(0.88f, 0.9f, 0.95f, 1f), 
		};
	}

	internal static ElementProperties? Element(worldNode node)
	{
		if (!(node is worldReflectionProbeNode worldReflectionProbeNode2))
		{
			if (!(node is worldStaticLightNode worldStaticLightNode2))
			{
				if (!(node is worldStaticParticleNode worldStaticParticleNode2))
				{
					if (!(node is worldEffectNode worldEffectNode2))
					{
						if (!(node is worldStaticSoundEmitterNode worldStaticSoundEmitterNode2))
						{
							if (node is worldStaticDecalNode worldStaticDecalNode2)
							{
								return new ElementProperties(ElementKind.Decal)
								{
									Resource = (worldStaticDecalNode2.Material.DepotPath.GetResolvedText() ?? ""),
									Alpha = worldStaticDecalNode2.Alpha,
									Color = new System.Numerics.Vector3(worldStaticDecalNode2.DiffuseColorScale.Red, worldStaticDecalNode2.DiffuseColorScale.Green, worldStaticDecalNode2.DiffuseColorScale.Blue)
								};
							}
							return null;
						}
						return new ElementProperties(ElementKind.Sound)
						{
							Radius = (((float)worldStaticSoundEmitterNode2.Radius > 0f) ? ((float)worldStaticSoundEmitterNode2.Radius) : 0.01f),
							SoundEvent = SoundEvent(worldStaticSoundEmitterNode2)
						};
					}
					return new ElementProperties(ElementKind.Effect)
					{
						Resource = (worldEffectNode2.Effect.DepotPath.GetResolvedText() ?? "")
					};
				}
				return new ElementProperties(ElementKind.Particle)
				{
					Resource = (worldStaticParticleNode2.ParticleSystem.DepotPath.GetResolvedText() ?? "")
				};
			}
			ElementProperties elementProperties = new ElementProperties(ElementKind.Light);
			ElementProperties elementProperties2 = elementProperties;
			string text = worldStaticLightNode2.Type.ToString();
			LightKind lightType = ((text == "LT_Spot") ? LightKind.Spot : ((text == "LT_Area") ? LightKind.Area : LightKind.Point));
			elementProperties2.LightType = lightType;
			elementProperties.Color = new System.Numerics.Vector3((float)(int)(byte)worldStaticLightNode2.Color.Red / 255f, (float)(int)(byte)worldStaticLightNode2.Color.Green / 255f, (float)(int)(byte)worldStaticLightNode2.Color.Blue / 255f);
			elementProperties.Temperature = worldStaticLightNode2.Temperature;
			elementProperties.Intensity = worldStaticLightNode2.Intensity;
			elementProperties.Radius = (((float)worldStaticLightNode2.Radius > 0f) ? ((float)worldStaticLightNode2.Radius) : 0.01f);
			elementProperties.InnerAngle = worldStaticLightNode2.InnerAngle;
			elementProperties.OuterAngle = worldStaticLightNode2.OuterAngle;
			elementProperties.Shadows = worldStaticLightNode2.EnableLocalShadows;
			return elementProperties;
		}
		return new ElementProperties(ElementKind.ReflectionProbe)
		{
			Resource = (worldReflectionProbeNode2.ProbeDataRef.DepotPath.GetResolvedText() ?? ""),
			Probe = new ReflectionProbeSettings
			{
				EdgeScale = new System.Numerics.Vector3(worldReflectionProbeNode2.EdgeScale.X, worldReflectionProbeNode2.EdgeScale.Y, worldReflectionProbeNode2.EdgeScale.Z),
				AmbientMode = worldReflectionProbeNode2.AmbientMode.ToString(),
				NeighborMode = worldReflectionProbeNode2.NeighborMode.ToString(),
				EmissiveScale = worldReflectionProbeNode2.EmissiveScale,
				StreamingDistance = worldReflectionProbeNode2.StreamingDistance,
				Priority = (byte)worldReflectionProbeNode2.Priority,
				AllInShadow = worldReflectionProbeNode2.AllInShadow,
				LightChannels = (uint)(Enums.rendLightChannel)worldReflectionProbeNode2.LightChannels,
				VolumeChannels = (uint)(Enums.rendLightChannel)worldReflectionProbeNode2.VolumeChannels
			}
		};
	}

	internal static string SoundEvent(worldStaticSoundEmitterNode node)
	{
		audioAmbientAreaSettings audioAmbientAreaSettings2 = node.Settings?.Chunk;
		if (audioAmbientAreaSettings2 == null)
		{
			return "";
		}
		foreach (audioAudEventStruct item in audioAmbientAreaSettings2.EventsOnActive)
		{
			string text = item.Event.ToString();
			if (text != null && text.Length > 0 && text != "None")
			{
				return text;
			}
		}
		return "";
	}

	private static DebugMarker? Marker(worldNode node)
	{
		if (!(node is worldReflectionProbeNode))
		{
			if (!(node is worldStaticLightNode worldStaticLightNode2))
			{
				if (!(node is worldStaticSoundEmitterNode worldStaticSoundEmitterNode2))
				{
					if (!(node is worldStaticParticleNode) && !(node is worldEffectNode))
					{
						if (node is worldStaticDecalNode)
						{
							return new DebugMarker("Decal", new System.Numerics.Vector4(0.78f, 0.82f, 0.58f, 1f), 0f);
						}
						return null;
					}
					return new DebugMarker("Effect", new System.Numerics.Vector4(1f, 0.45f, 0.85f, 1f), 0f);
				}
				return new DebugMarker("Sound", new System.Numerics.Vector4(0.35f, 0.75f, 1f, 1f), worldStaticSoundEmitterNode2.Radius);
			}
			return new DebugMarker("Light", new System.Numerics.Vector4(Element(worldStaticLightNode2).DisplayColor, 1f), worldStaticLightNode2.Radius);
		}
		return new DebugMarker("ENV probe", new System.Numerics.Vector4(0.35f, 0.85f, 1f, 1f), 0f);
	}

	private static (PlacementTransform Transform, ImmutableArray<NCWE.Core.CollisionShape> Shapes) CollisionActor(CollisionActor actor)
	{
		System.Numerics.Vector3 position = new System.Numerics.Vector3(actor.Position.X, actor.Position.Y, actor.Position.Z);
		System.Numerics.Quaternion value = new System.Numerics.Quaternion(actor.Orientation.I, actor.Orientation.J, actor.Orientation.K, actor.Orientation.R);
		System.Numerics.Quaternion rotation = ((value.LengthSquared() > 1E-08f) ? System.Numerics.Quaternion.Normalize(value) : System.Numerics.Quaternion.Identity);
		System.Numerics.Vector3 scale = new System.Numerics.Vector3(actor.Scale.X, actor.Scale.Y, actor.Scale.Z);
		if (MathF.Abs(scale.X) < 1E-05f || MathF.Abs(scale.Y) < 1E-05f || MathF.Abs(scale.Z) < 1E-05f)
		{
			scale = System.Numerics.Vector3.One;
		}
		ImmutableArray<NCWE.Core.CollisionShape>.Builder builder = ImmutableArray.CreateBuilder<NCWE.Core.CollisionShape>(actor.Shapes.Count);
		foreach (WolvenKit.RED4.Archive.Buffer.CollisionShape shape in actor.Shapes)
		{
			CollisionShapeKind? collisionShapeKind = ((Enums.physicsShapeType)shape.ShapeType) switch
			{
				Enums.physicsShapeType.Box => (CollisionShapeKind?)CollisionShapeKind.Box, 
				Enums.physicsShapeType.Sphere => CollisionShapeKind.Sphere, 
				Enums.physicsShapeType.Capsule => CollisionShapeKind.Capsule, 
				Enums.physicsShapeType.ConvexMesh => CollisionShapeKind.ConvexMesh, 
				Enums.physicsShapeType.TriangleMesh => CollisionShapeKind.TriangleMesh, 
				_ => null, 
			};
			if (collisionShapeKind.HasValue)
			{
				CollisionShapeKind valueOrDefault = collisionShapeKind.GetValueOrDefault();
				System.Numerics.Quaternion value2 = new System.Numerics.Quaternion(shape.Rotation.I, shape.Rotation.J, shape.Rotation.K, shape.Rotation.R);
				System.Numerics.Vector3 size = ((shape is CollisionShapeSimple collisionShapeSimple) ? new System.Numerics.Vector3(collisionShapeSimple.Size.X, collisionShapeSimple.Size.Y, collisionShapeSimple.Size.Z) : System.Numerics.Vector3.Zero);
				builder.Add(new NCWE.Core.CollisionShape(valueOrDefault, new System.Numerics.Vector3(shape.Position.X, shape.Position.Y, shape.Position.Z), (value2.LengthSquared() > 1E-08f) ? System.Numerics.Quaternion.Normalize(value2) : System.Numerics.Quaternion.Identity, size)
				{
					MeshHash = ((shape is CollisionShapeMesh collisionShapeMesh) ? ((ulong)collisionShapeMesh.Hash) : 0),
					Preset = (shape.Preset.GetResolvedText() ?? ""),
					Material = ((shape.Materials.Count > 0) ? (shape.Materials[0].GetResolvedText() ?? "") : "")
				});
			}
		}
		return (Transform: new PlacementTransform(position, rotation, scale), Shapes: builder.ToImmutable());
	}

	private static System.Numerics.Vector3 FinitePosition(System.Numerics.Vector3 v)
	{
		if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
		{
			return System.Numerics.Vector3.Zero;
		}
		return v;
	}

	private static MeshReference Mesh(CResourceAsyncReference<CMesh> resource, string appearance, Func<ulong, ArchiveResource?> resolve)
	{
		ulong redHash = resource.DepotPath.GetRedHash();
		string path = resolve(redHash)?.Path ?? resource.DepotPath.GetResolvedText() ?? $"{redHash}.mesh";
		return new MeshReference(redHash, path, appearance);
	}
}
