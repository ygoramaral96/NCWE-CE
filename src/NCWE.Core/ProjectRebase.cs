// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NCWE.Core;

public static class ProjectRebase
{
	public enum Outcome
	{
		Same,
		Moved,
		Unverified,
		Missing,
		Ambiguous
	}

	public sealed record Result(ProjectData Project, int Sectors, int Kept, int Moved, int Unverified, ImmutableArray<string> Dropped)
	{
		public bool Changed => Sectors > 0;
	}

	private static readonly Dictionary<string, string> Cooked = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["worldStaticMeshNode"] = "worldCookedStaticMeshNode",
		["worldStaticDecalNode"] = "worldCookedStaticDecalNode",
		["worldCollisionNode"] = "worldCookedCollisionNode",
		["worldBendedMeshNode"] = "worldCookedBendedMeshNode",
		["worldCableMeshNode"] = "worldCookedCableMeshNode",
		["worldGenericProxyMeshNode"] = "worldCookedGenericProxyMeshNode"
	};

	private const float Near = 0.02f;

	public static bool SameKind(string before, string after)
	{
		if (!(before == after))
		{
			if (Cooked.TryGetValue(before, out string value))
			{
				return value == after;
			}
			return false;
		}
		return true;
	}

	public static (SourceAnchor? Anchor, Outcome Outcome) Match(SourceAnchor old, SectorSnapshot current, SectorSnapshot? before)
	{
		SourcePlacement sourcePlacement = before?.Find(old.ObjectId);
		if ((object)sourcePlacement != null)
		{
			return ByContent(old, sourcePlacement, current);
		}
		return ByIndex(old, current);
	}

	private static (SourceAnchor?, Outcome) ByContent(SourceAnchor old, SourcePlacement was, SectorSnapshot current)
	{
		List<SourceAnchor> list = new List<SourceAnchor>();
		if (was.IsCollisionActor)
		{
			foreach (CollisionActorRecord collisionActor in current.CollisionActors)
			{
				if (SameKind(old.NodeType, collisionActor.NodeType ?? "worldCollisionNode") && Close(collisionActor.Transform, was.Transform) && collisionActor.Shapes.Length == (was.Collision?.Shapes.Length ?? (-1)))
				{
					list.Add(current.CollisionPlacement(collisionActor).Source);
				}
			}
		}
		else
		{
			foreach (SourcePlacement placement in current.Placements)
			{
				if (SameKind(old.NodeType, placement.Source.NodeType) && placement.Source.InstanceIndex >= 0 == old.InstanceIndex >= 0 && string.Equals(placement.Mesh?.Path, was.Mesh?.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(placement.Entity?.Template, was.Entity?.Template, StringComparison.OrdinalIgnoreCase) && Close(placement.Transform, was.Transform))
				{
					list.Add(placement.Source);
				}
			}
		}
		if (list.Count > 1)
		{
			list = list.Where((SourceAnchor a) => a.PlacementIndex == old.PlacementIndex && a.InstanceIndex == old.InstanceIndex).ToList();
		}
		if (list.Count != 1)
		{
			return (null, (list.Count == 0) ? Outcome.Missing : Outcome.Ambiguous);
		}
		return (list[0], (!Same(old, list[0])) ? Outcome.Moved : Outcome.Same);
	}

	private static (SourceAnchor?, Outcome) ByIndex(SourceAnchor old, SectorSnapshot current)
	{
		if (old.ExpectedNodes != current.NodeCount)
		{
			return (null, Outcome.Missing);
		}
		SourceAnchor sourceAnchor = null;
		if (NodeFamilies.IsCollision(old.NodeType))
		{
			CollisionActorRecord collisionActorRecord = current.CollisionActors.FirstOrDefault((CollisionActorRecord a) => a.PlacementIndex == old.PlacementIndex && a.ActorIndex == old.InstanceIndex);
			if ((object)collisionActorRecord != null && collisionActorRecord.ActorCount == old.ExpectedInstances)
			{
				sourceAnchor = current.CollisionPlacement(collisionActorRecord).Source;
			}
		}
		else
		{
			sourceAnchor = current.Placements.FirstOrDefault((SourcePlacement p) => p.Source.PlacementIndex == old.PlacementIndex && p.Source.InstanceIndex == old.InstanceIndex)?.Source;
		}
		if ((object)sourceAnchor == null || !SameKind(old.NodeType, sourceAnchor.NodeType) || (old.InstanceIndex >= 0 && sourceAnchor.ExpectedInstances != old.ExpectedInstances))
		{
			return (null, Outcome.Missing);
		}
		return (sourceAnchor, Outcome.Unverified);
	}

	private static bool Close(PlacementTransform a, PlacementTransform b)
	{
		if (Vector3.Distance(a.Position, b.Position) < 0.02f && MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a.Rotation), Quaternion.Normalize(b.Rotation))) > 0.9995f)
		{
			return Vector3.Distance(a.Scale, b.Scale) < 0.001f;
		}
		return false;
	}

	private static bool Same(SourceAnchor a, SourceAnchor b)
	{
		if (a.NodeIndex == b.NodeIndex && a.PlacementIndex == b.PlacementIndex && a.InstanceIndex == b.InstanceIndex && a.NodeType == b.NodeType && a.ExpectedNodes == b.ExpectedNodes)
		{
			return a.ExpectedInstances == b.ExpectedInstances;
		}
		return false;
	}

	public static IReadOnlyList<ResourceIdentity> Outdated(ProjectData project, Func<ulong, ResourceIdentity?> installed)
	{
		return project.Sources.Values.Where((ResourceIdentity s) =>
		{
			ResourceIdentity resourceIdentity = installed(s.Hash);
			return (object)resourceIdentity == null || resourceIdentity.Fingerprint != s.Fingerprint;
		}).OrderBy((ResourceIdentity s) => s.Path, StringComparer.Ordinal).ToList();
	}

	public static Result Rebase(ProjectData project, Func<ulong, SectorSnapshot?> current, Func<ResourceIdentity, SectorSnapshot?> baseline)
	{
		Dictionary<string, SourceAnchor> dictionary = new Dictionary<string, SourceAnchor>(StringComparer.Ordinal);
		Dictionary<ulong, ResourceIdentity> dictionary2 = new Dictionary<ulong, ResourceIdentity>();
		ImmutableArray<string>.Builder builder = ImmutableArray.CreateBuilder<string>();
		JsonNode node = JsonSerializer.SerializeToNode(project, ProjectStorage.JsonOptions);
		List<SourceAnchor> list = new List<SourceAnchor>();
		Collect(node, list);
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		foreach (ResourceIdentity source in project.Sources.Values)
		{
			SectorSnapshot sectorSnapshot = current(source.Hash);
			if ((object)sectorSnapshot != null && sectorSnapshot.Resource.Fingerprint == source.Fingerprint)
			{
				continue;
			}
			num4++;
			SectorSnapshot before = baseline(source);
			if ((object)sectorSnapshot != null)
			{
				dictionary2[source.Hash] = sectorSnapshot.Resource;
			}
			foreach (SourceAnchor item in list.Where((SourceAnchor a) => a.Sector.Hash == source.Hash).DistinctBy((SourceAnchor a) => a.ObjectId))
			{
				SourceAnchor value;
				Outcome outcome;
				if ((object)sectorSnapshot != null)
				{
					(value, outcome) = Match(item, sectorSnapshot, before);
				}
				else
				{
					value = null;
					outcome = Outcome.Missing;
				}
				dictionary[item.ObjectId] = value;
				switch (outcome)
				{
				case Outcome.Same:
					num++;
					continue;
				case Outcome.Moved:
					num2++;
					continue;
				case Outcome.Unverified:
					num3++;
					continue;
				}
				builder.Add($"{Path.GetFileName(source.Path)}: {item.NodeType} #{item.PlacementIndex}{((item.InstanceIndex >= 0) ? ("/" + item.InstanceIndex) : "")} ({(((object)sectorSnapshot == null) ? "sector gone" : ((outcome == Outcome.Ambiguous) ? "several matches" : "not found"))})");
			}
		}
		if (num4 == 0)
		{
			return new Result(project, 0, 0, 0, 0, ImmutableArray<string>.Empty);
		}
		JsonNode jsonNode = Rewrite(node, dictionary);
		DropOrphanSounds(jsonNode, builder);
		JsonObject jsonObject = jsonNode["Sources"].AsObject();
		foreach (var (num6, value2) in dictionary2)
		{
			jsonObject[num6.ToString()] = JsonSerializer.SerializeToNode(value2, ProjectStorage.JsonOptions);
		}
		ProjectData? project2 = jsonNode.Deserialize<ProjectData>(ProjectStorage.JsonOptions) ?? throw new InvalidDataException("The rebased project could not be read.");
		EditorDocument.ValidateProject(project2);
		return new Result(project2, num4, num, num2, num3, builder.ToImmutable());
	}

	private static void DropOrphanSounds(JsonNode root, ImmutableArray<string>.Builder dropped)
	{
		if (!(root["Changes"]?["Elements"] is JsonObject jsonObject))
		{
			return;
		}
		foreach (var (text2, jsonNode2) in jsonObject.ToList())
		{
			if (jsonNode2 is JsonObject jsonObject2 && jsonObject2["Template"] == null)
			{
				JsonNode? jsonNode3 = jsonObject2["Properties"];
				if (jsonNode3 != null && jsonNode3["Kind"]?.GetValue<int>() == 3)
				{
					jsonObject.Remove(text2);
					dropped.Add("sound \"" + (jsonObject2["Name"]?.GetValue<string>() ?? text2) + "\" (its game template is gone)");
				}
			}
		}
	}

	private static bool IsAnchor(JsonObject o)
	{
		if (o.ContainsKey("Sector") && o.ContainsKey("PlacementIndex") && o.ContainsKey("PlacementId"))
		{
			return o.ContainsKey("NodeType");
		}
		return false;
	}

	private static void Collect(JsonNode node, List<SourceAnchor> found)
	{
		if (node is JsonObject jsonObject)
		{
			if (IsAnchor(jsonObject))
			{
				SourceAnchor sourceAnchor = jsonObject.Deserialize<SourceAnchor>(ProjectStorage.JsonOptions);
				if ((object)sourceAnchor != null)
				{
					found.Add(sourceAnchor);
				}
			}
			{
				foreach (var (_, jsonNode2) in jsonObject)
				{
					if (jsonNode2 != null)
					{
						Collect(jsonNode2, found);
					}
				}
				return;
			}
		}
		if (!(node is JsonArray jsonArray))
		{
			return;
		}
		foreach (JsonNode item in jsonArray)
		{
			if (item != null)
			{
				Collect(item, found);
			}
		}
	}

	private static JsonNode? Rewrite(JsonNode? node, Dictionary<string, SourceAnchor?> map)
	{
		if (!(node is JsonObject jsonObject))
		{
			if (!(node is JsonArray jsonArray))
			{
				if (node is JsonValue jsonValue && jsonValue.TryGetValue<string>(out string value) && map.TryGetValue(value, out SourceAnchor value2))
				{
					if ((object)value2 != null)
					{
						return JsonValue.Create(value2.ObjectId);
					}
					return JsonValue.Create(value);
				}
				return node?.DeepClone();
			}
			JsonArray jsonArray2 = new JsonArray();
			{
				foreach (JsonNode item in jsonArray)
				{
					if (item is JsonValue jsonValue2 && jsonValue2.TryGetValue<string>(out string value3) && map.TryGetValue(value3, out SourceAnchor value4))
					{
						if ((object)value4 != null)
						{
							jsonArray2.Add(JsonValue.Create(value4.ObjectId));
						}
						continue;
					}
					JsonNode jsonNode = Rewrite(item, map);
					if (jsonNode != null || !(item is JsonObject))
					{
						jsonArray2.Add(jsonNode);
					}
				}
				return jsonArray2;
			}
		}
		JsonObject jsonObject2 = jsonObject;
		if (IsAnchor(jsonObject2))
		{
			SourceAnchor sourceAnchor = jsonObject2.Deserialize<SourceAnchor>(ProjectStorage.JsonOptions);
			if (!map.TryGetValue(sourceAnchor.ObjectId, out SourceAnchor value5))
			{
				return jsonObject2.DeepClone();
			}
			if ((object)value5 != null)
			{
				return JsonSerializer.SerializeToNode(value5, ProjectStorage.JsonOptions);
			}
			return null;
		}
		JsonObject jsonObject3 = new JsonObject();
		foreach (var (text2, jsonNode3) in jsonObject)
		{
			string propertyName = text2;
			if (map.TryGetValue(text2, out SourceAnchor value6))
			{
				if ((object)value6 == null)
				{
					continue;
				}
				propertyName = value6.ObjectId;
			}
			JsonNode jsonNode4 = Rewrite(jsonNode3, map);
			if (jsonNode4 != null || !(jsonNode3 is JsonObject jsonObject4) || !(jsonObject4["Source"] is JsonObject o) || !IsAnchor(o))
			{
				if (jsonNode4 == null && jsonNode3 is JsonObject o2 && IsAnchor(o2) && text2 == "Source")
				{
					return null;
				}
				jsonObject3[propertyName] = jsonNode4;
			}
		}
		return jsonObject3;
	}
}
