// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Formats.Terrain;

namespace NCWE.Export;

public static class ArchiveXlConfiguration
{
	public const string TargetVersion = "1.28.0";

	public const string ReleasesUrl = "https://github.com/Open2077/archive-xl/releases";

	public static string Build(ProjectData project, IReadOnlyDictionary<ulong, SectorSnapshot> freshSources, string? addedBlock, IReadOnlyDictionary<string, string>? patches = null, string? texts = null, IReadOnlyCollection<ExtraNodeDeletion>? extraDeletions = null, IReadOnlyCollection<ProxyCorrection>? proxies = null, ICollection<string>? warnings = null)
	{
		ImmutableArray<string> immutableArray = ExportPreparation.Validate(project, freshSources);
		if (immutableArray.Length != 0)
		{
			throw new InvalidDataException(string.Join(Environment.NewLine, immutableArray));
		}
		JsonObject jsonObject = new JsonObject();
		if (addedBlock != null)
		{
			jsonObject["blocks"] = new JsonArray((JsonNode)JsonValue.Create(addedBlock));
		}
		JsonArray jsonArray = new JsonArray();
		string key;
		foreach (IGrouping<ulong, PlacementEdit> item in from e in project.Changes.Modified.Values
			group e by e.Source.Sector.Hash into g
			orderby g.Key
			select g)
		{
			SectorSnapshot sectorSnapshot = freshSources[item.Key];
			JsonArray jsonArray2 = new JsonArray();
			JsonArray jsonArray3 = new JsonArray();
			foreach (IGrouping<int, PlacementEdit> item2 in from e in item
				group e by e.Source.PlacementIndex into g
				orderby g.Key
				select g)
			{
				SourceAnchor anchor = item2.First().Source;
				bool instanced = anchor.NodeType == "worldInstancedMeshNode";
				bool flag = ExportPreparation.IsBended(anchor.NodeType);
				bool collision = NodeFamilies.IsCollision(anchor.NodeType);
				bool flag2 = NodeFamilies.WholeNode.Contains(anchor.NodeType);
				key = anchor.NodeType;
				bool flag3;
				switch (key)
				{
				case "worldAISpotNode":
				case "worldPopulationSpawnerNode":
				case "worldCompiledCommunityAreaNode":
				case "worldCompiledCommunityAreaNode_Streamable":
				case "worldCrowdNullAreaNode":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				SourcePlacement sourcePlacement;
				int num;
				if (flag3)
				{
					sourcePlacement = sectorSnapshot.Placements.FirstOrDefault((SourcePlacement p) => p.Id == anchor.ObjectId);
					flag3 = flag2;
					if ((object)sourcePlacement != null && sourcePlacement.Support == PlacementSupport.NodeTransform)
					{
						ElementProperties element = sourcePlacement.Element;
						if ((object)element != null)
						{
							num = (PopulationRules.IsPopulation(element.Kind) ? 1 : 0);
							goto IL_0296;
						}
					}
					num = 0;
					goto IL_0296;
				}
				goto IL_02e9;
				IL_0296:
				bool flag4 = (byte)num != 0;
				if (flag4)
				{
					key = anchor.NodeType;
					bool flag5 = ((key == "worldPopulationSpawnerNode" || key == "worldCrowdNullAreaNode") ? true : false);
					flag4 = flag5 || sourcePlacement.PopulationId != 0;
				}
				flag2 = flag3 & flag4;
				goto IL_02e9;
				IL_02e9:
				if ((!instanced && !flag && !flag2 && !collision && !NodeFamilies.IsStaticMesh(anchor.NodeType)) || (flag && item2.Any((PlacementEdit e) => !e.Deleted)) || item2.Any((PlacementEdit e) => e.Source.InstanceIndex >= 0 != (instanced | collision) || e.Source.NodeType != anchor.NodeType || e.Source.ExpectedInstances != anchor.ExpectedInstances || e.Source.NodeIndex != anchor.NodeIndex))
				{
					throw new NotSupportedException("Unsupported ArchiveXL edit target: " + anchor.ObjectId);
				}
				if (collision)
				{
					JsonArray jsonArray4 = new JsonArray();
					foreach (PlacementEdit item3 in item2.OrderBy((PlacementEdit e) => e.Source.InstanceIndex))
					{
						if (item3.Deleted)
						{
							jsonArray4.Add(JsonValue.Create(item3.Source.InstanceIndex));
							continue;
						}
						foreach (int item4 in item3.DisabledShapes.IsDefault ? ImmutableArray<int>.Empty : item3.DisabledShapes)
						{
							InlineArray2<JsonNode> buffer = default;
							buffer[0] = item3.Source.InstanceIndex;
							buffer[1] = item4;
							jsonArray4.Add(new JsonArray(buffer));
						}
					}
					if (jsonArray4.Count != 0)
					{
						JsonObject jsonObject2 = Node(anchor);
						jsonObject2["expectedActors"] = anchor.ExpectedInstances;
						jsonObject2["actorDeletions"] = jsonArray4;
						jsonArray3.Add(jsonObject2);
					}
					PlacementEdit[] array = (from e in item2
						where !e.Deleted && e.Transform.HasValue
						orderby e.Source.InstanceIndex
						select e).ToArray();
					if (array.Length != 0)
					{
						JsonObject jsonObject3 = Node(anchor);
						jsonObject3["expectedActors"] = anchor.ExpectedInstances;
						JsonArray jsonArray5 = new JsonArray();
						PlacementEdit[] array2 = array;
						foreach (PlacementEdit placementEdit in array2)
						{
							PlacementTransform placementTransform = placementEdit.Transform.Value.Validated();
							JsonObject jsonObject4 = new JsonObject { ["index"] = placementEdit.Source.InstanceIndex };
							InlineArray4<JsonNode> buffer2 = default;
							buffer2[0] = placementTransform.Position.X;
							buffer2[1] = placementTransform.Position.Y;
							buffer2[2] = placementTransform.Position.Z;
							buffer2[3] = 0f;
							jsonObject4["position"] = new JsonArray(buffer2);
							InlineArray4<JsonNode> buffer3 = default;
							buffer3[0] = placementTransform.Rotation.X;
							buffer3[1] = placementTransform.Rotation.Y;
							buffer3[2] = placementTransform.Rotation.Z;
							buffer3[3] = placementTransform.Rotation.W;
							jsonObject4["orientation"] = new JsonArray(buffer3);
							jsonArray5.Add(jsonObject4);
						}
						jsonObject3["actorMutations"] = jsonArray5;
						jsonArray2.Add(jsonObject3);
					}
					continue;
				}
				if (instanced)
				{
					PlacementEdit[] array3 = (from e in item2
						where !e.Deleted && e.Transform.HasValue
						orderby e.Source.InstanceIndex
						select e).ToArray();
					if (array3.Length != 0)
					{
						JsonObject jsonObject5 = Node(anchor);
						jsonObject5["expectedInstances"] = anchor.ExpectedInstances;
						JsonArray jsonArray6 = new JsonArray();
						PlacementEdit[] array2 = array3;
						foreach (PlacementEdit placementEdit2 in array2)
						{
							JsonObject jsonObject6 = new JsonObject { ["index"] = placementEdit2.Source.InstanceIndex };
							Transform(jsonObject6, placementEdit2.Transform.Value);
							jsonArray6.Add(jsonObject6);
						}
						jsonObject5["instanceMutations"] = jsonArray6;
						jsonArray2.Add(jsonObject5);
					}
					PlacementEdit[] array4 = (from e in item2
						where e.Deleted
						orderby e.Source.InstanceIndex
						select e).ToArray();
					if (array4.Length != 0)
					{
						JsonObject jsonObject7 = Node(anchor);
						jsonObject7["expectedInstances"] = anchor.ExpectedInstances;
						jsonObject7["instanceDeletions"] = new JsonArray(((IEnumerable<PlacementEdit>)array4).Select((Func<PlacementEdit, JsonNode>)((PlacementEdit e) => JsonValue.Create(e.Source.InstanceIndex))).ToArray());
						jsonArray3.Add(jsonObject7);
					}
					continue;
				}
				PlacementEdit placementEdit3 = item2.Single();
				JsonObject jsonObject8 = Node(anchor);
				if (placementEdit3.Deleted)
				{
					jsonArray3.Add(jsonObject8);
					continue;
				}
				PlacementTransform? transform = placementEdit3.Transform;
				if (transform.HasValue)
				{
					PlacementTransform valueOrDefault = transform.GetValueOrDefault();
					Transform(jsonObject8, valueOrDefault);
					jsonArray2.Add(jsonObject8);
				}
			}
			if (jsonArray2.Count != 0 || jsonArray3.Count != 0)
			{
				JsonObject jsonObject9 = new JsonObject
				{
					["path"] = sectorSnapshot.Resource.Path,
					["expectedNodes"] = sectorSnapshot.NodeCount
				};
				if (jsonArray2.Count != 0)
				{
					jsonObject9["nodeMutations"] = jsonArray2;
				}
				if (jsonArray3.Count != 0)
				{
					jsonObject9["nodeDeletions"] = jsonArray3;
				}
				jsonArray.Add(jsonObject9);
			}
		}
		foreach (IGrouping<string, ExtraNodeDeletion> group in (extraDeletions ?? Array.Empty<ExtraNodeDeletion>()).GroupBy((ExtraNodeDeletion d) => d.SectorPath, StringComparer.OrdinalIgnoreCase).OrderBy((IGrouping<string, ExtraNodeDeletion> g) => g.Key, StringComparer.Ordinal))
		{
			int expected = group.First().ExpectedNodes;
			if (group.Any((ExtraNodeDeletion d) => d.ExpectedNodes != expected))
			{
				throw new InvalidDataException("Conflicting node counts for " + group.Key + ".");
			}
			JsonObject jsonObject10 = jsonArray.OfType<JsonObject>().FirstOrDefault((JsonObject s) => string.Equals((string?)s["path"], group.Key, StringComparison.OrdinalIgnoreCase));
			if (jsonObject10 == null)
			{
				jsonObject10 = new JsonObject
				{
					["path"] = group.Key,
					["expectedNodes"] = expected
				};
				jsonArray.Add(jsonObject10);
			}
			else if ((int?)jsonObject10["expectedNodes"] != expected)
			{
				throw new InvalidDataException("The project's edits and the terrain disagree on " + group.Key + "'s node count.");
			}
			JsonArray jsonArray7 = jsonObject10["nodeDeletions"] as JsonArray;
			if (jsonArray7 == null)
			{
				jsonArray7 = (JsonArray)(jsonObject10["nodeDeletions"] = new JsonArray());
			}
			foreach (ExtraNodeDeletion deletion in group.OrderBy((ExtraNodeDeletion d) => d.Placement))
			{
				if (!jsonArray7.OfType<JsonObject>().Any((JsonObject d) => (int?)d["index"] == deletion.Placement))
				{
					jsonArray7.Add(new JsonObject
					{
						["type"] = deletion.NodeType,
						["index"] = deletion.Placement
					});
				}
			}
		}
		foreach (IGrouping<string, ProxyCorrection> group2 in (proxies ?? Array.Empty<ProxyCorrection>()).GroupBy((ProxyCorrection p) => p.SectorPath, StringComparer.OrdinalIgnoreCase).OrderBy((IGrouping<string, ProxyCorrection> g) => g.Key, StringComparer.Ordinal))
		{
			int expected2 = group2.First().ExpectedNodes;
			if (group2.Any((ProxyCorrection p) => p.ExpectedNodes != expected2))
			{
				throw new InvalidDataException("Conflicting node counts for " + group2.Key + ".");
			}
			JsonObject jsonObject11 = jsonArray.OfType<JsonObject>().FirstOrDefault((JsonObject s) => string.Equals((string?)s["path"], group2.Key, StringComparison.OrdinalIgnoreCase));
			if (jsonObject11 == null)
			{
				jsonObject11 = new JsonObject
				{
					["path"] = group2.Key,
					["expectedNodes"] = expected2
				};
				jsonArray.Add(jsonObject11);
			}
			else if ((int?)jsonObject11["expectedNodes"] != expected2)
			{
				throw new InvalidDataException("The project's edits and the proxies disagree on " + group2.Key + "'s node count.");
			}
			JsonArray jsonArray8 = jsonObject11["nodeMutations"] as JsonArray;
			if (jsonArray8 == null)
			{
				jsonArray8 = (JsonArray)(jsonObject11["nodeMutations"] = new JsonArray());
			}
			foreach (ProxyCorrection item5 in group2.OrderBy((ProxyCorrection p) => p.NodeIndex))
			{
				jsonArray8.Add(new JsonObject
				{
					["type"] = item5.NodeType,
					["index"] = item5.NodeIndex,
					["nodeRefHash"] = item5.NodeRef.ToString(),
					["nbNodesUnderProxyDiff"] = item5.Diff
				});
			}
		}
		if (jsonArray.Count != 0)
		{
			jsonObject["sectors"] = jsonArray;
		}
		if (jsonObject.Count == 0)
		{
			throw new InvalidOperationException("The project has no exportable changes.");
		}
		JsonObject jsonObject12 = new JsonObject { ["streaming"] = jsonObject };
		if (patches != null && patches.Count > 0)
		{
			JsonObject jsonObject13 = new JsonObject();
			foreach (KeyValuePair<string, string> item6 in patches.OrderBy((KeyValuePair<string, string> p) => p.Key, StringComparer.Ordinal))
			{
				item6.Deconstruct(out key, out var value);
				string propertyName = key;
				string value2 = value;
				jsonObject13[propertyName] = new JsonArray((JsonNode)JsonValue.Create(value2));
			}
			jsonObject12["resource"] = new JsonObject { ["patch"] = jsonObject13 };
		}
		if (texts != null)
		{
			JsonObject jsonObject14 = new JsonObject();
			foreach (string language in ElevatorNodes.Languages)
			{
				jsonObject14[language] = texts;
			}
			jsonObject12["localization"] = new JsonObject { ["onscreens"] = jsonObject14 };
		}
		return jsonObject12.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true
		});
	}

	private static JsonObject Node(SourceAnchor anchor)
	{
		return new JsonObject
		{
			["type"] = anchor.NodeType,
			["index"] = anchor.PlacementIndex
		};
	}

	private static void Transform(JsonObject node, PlacementTransform value)
	{
		PlacementTransform placementTransform = value.Validated();
		InlineArray4<JsonNode> buffer = default;
		buffer[0] = placementTransform.Position.X;
		buffer[1] = placementTransform.Position.Y;
		buffer[2] = placementTransform.Position.Z;
		buffer[3] = 0f;
		node["position"] = new JsonArray(buffer);
		InlineArray4<JsonNode> buffer2 = default;
		buffer2[0] = placementTransform.Rotation.X;
		buffer2[1] = placementTransform.Rotation.Y;
		buffer2[2] = placementTransform.Rotation.Z;
		buffer2[3] = placementTransform.Rotation.W;
		node["orientation"] = new JsonArray(buffer2);
		InlineArray3<JsonNode> buffer3 = default;
		buffer3[0] = placementTransform.Scale.X;
		buffer3[1] = placementTransform.Scale.Y;
		buffer3[2] = placementTransform.Scale.Z;
		node["scale"] = new JsonArray(buffer3);
	}
}
