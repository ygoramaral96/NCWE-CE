// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;

namespace NCWE.Core.Import;

public static class ArchiveXlReader
{
	public static IReadOnlyList<string> Read(JsonNode? root, WorldImport import)
	{
		List<string> list = new List<string>();
		if (!(root is JsonObject jsonObject))
		{
			return list;
		}
		string[] array = (from p in jsonObject
			select p.Key into k
			where k != "streaming"
			select k).Order(StringComparer.Ordinal).ToArray();
		if (array.Length != 0)
		{
			import.Note("Only the world changes of an ArchiveXL file are imported (streaming); it also has: " + string.Join(", ", array) + ".");
		}
		if (!(jsonObject["streaming"] is JsonObject jsonObject2))
		{
			return list;
		}
		foreach (JsonNode item in (jsonObject2["blocks"] as JsonArray) ?? new JsonArray())
		{
			string text = WorldBuilderReader.Text(item);
			if (text != null && text.Length > 0)
			{
				list.Add(text);
			}
		}
		foreach (JsonNode item2 in (jsonObject2["sectors"] as JsonArray) ?? new JsonArray())
		{
			if (!(item2 is JsonObject jsonObject3))
			{
				continue;
			}
			string text2 = WorldBuilderReader.Text(jsonObject3["path"]);
			if (text2 == null || text2.Length <= 0)
			{
				continue;
			}
			int expected = (int)WorldBuilderReader.Number(jsonObject3["expectedNodes"], -1.0);
			foreach (JsonNode item3 in (jsonObject3["nodeDeletions"] as JsonArray) ?? new JsonArray())
			{
				if (item3 is JsonObject node)
				{
					ImportedEdit importedEdit = Edit(text2, expected, node, deletion: true);
					if ((object)importedEdit != null)
					{
						import.Edits.Add(importedEdit);
					}
				}
			}
			foreach (JsonNode item4 in (jsonObject3["nodeMutations"] as JsonArray) ?? new JsonArray())
			{
				if (item4 is JsonObject node2)
				{
					ImportedEdit importedEdit2 = Edit(text2, expected, node2, deletion: false);
					if ((object)importedEdit2 != null)
					{
						import.Edits.Add(importedEdit2);
					}
				}
			}
		}
		return list;
	}

	private static ImportedEdit? Edit(string sector, int expected, JsonObject node, bool deletion)
	{
		int num = (int)WorldBuilderReader.Number(node["index"], -1.0);
		if (num < 0)
		{
			return null;
		}
		string nodeType = WorldBuilderReader.Text(node["type"]) ?? "";
		string name = WorldBuilderReader.Text(node["debugName"]) ?? "";
		ImmutableArray<ImportedPartEdit>.Builder builder = ImmutableArray.CreateBuilder<ImportedPartEdit>();
		int expectedParts = -1;
		if (deletion)
		{
			foreach (JsonNode item in (node["actorDeletions"] as JsonArray) ?? new JsonArray())
			{
				if (item is JsonArray { Count: >=2 } jsonArray)
				{
					builder.Add(new ImportedPartEdit((int)WorldBuilderReader.Number(jsonArray[0], -1.0), Deleted: true)
					{
						Shape = (int)WorldBuilderReader.Number(jsonArray[1], -1.0)
					});
				}
				else if (item is JsonValue)
				{
					builder.Add(new ImportedPartEdit((int)WorldBuilderReader.Number(item, -1.0), Deleted: true));
				}
			}
			foreach (JsonNode item2 in (node["instanceDeletions"] as JsonArray) ?? new JsonArray())
			{
				if (item2 is JsonValue)
				{
					builder.Add(new ImportedPartEdit((int)WorldBuilderReader.Number(item2, -1.0), Deleted: true));
				}
			}
			if (builder.Count != 0)
			{
				expectedParts = (int)WorldBuilderReader.Number(node["expectedActors"] ?? node["expectedInstances"], -1.0);
			}
			return new ImportedEdit(sector, expected, num, nodeType, builder.Count == 0)
			{
				Name = name,
				ExpectedParts = expectedParts,
				Parts = builder.ToImmutable()
			};
		}
		foreach (JsonNode item3 in ((node["actorMutations"] ?? node["instanceMutations"]) as JsonArray) ?? new JsonArray())
		{
			if (item3 is JsonObject jsonObject)
			{
				builder.Add(new ImportedPartEdit((int)WorldBuilderReader.Number(jsonObject["index"], -1.0), Deleted: false)
				{
					Position = Vector(jsonObject["position"]),
					Rotation = Turn(jsonObject["orientation"]),
					Scale = Vector(jsonObject["scale"])
				});
			}
		}
		if (builder.Count != 0)
		{
			expectedParts = (int)WorldBuilderReader.Number(node["expectedActors"] ?? node["expectedInstances"], -1.0);
		}
		Vector3? position = Vector(node["position"]);
		Vector3? scale = Vector(node["scale"]);
		Quaternion? rotation = Turn(node["orientation"]);
		if (builder.Count == 0 && !position.HasValue && !rotation.HasValue && !scale.HasValue)
		{
			return null;
		}
		return new ImportedEdit(sector, expected, num, nodeType, Deleted: false)
		{
			Name = name,
			Position = position,
			Rotation = rotation,
			Scale = scale,
			ExpectedParts = expectedParts,
			Parts = builder.ToImmutable()
		};
	}

	private static Vector3? Vector(JsonNode? node)
	{
		if (node is JsonArray jsonArray)
		{
			if (jsonArray.Count >= 3)
			{
				return new Vector3((float)WorldBuilderReader.Number(jsonArray[0]), (float)WorldBuilderReader.Number(jsonArray[1]), (float)WorldBuilderReader.Number(jsonArray[2]));
			}
		}
		else if (node is JsonObject)
		{
			return WorldBuilderReader.Vector(node);
		}
		return null;
	}

	private static Quaternion? Turn(JsonNode? node)
	{
		Quaternion value;
		if (node is JsonArray { Count: >=4 } jsonArray)
		{
			value = new Quaternion((float)WorldBuilderReader.Number(jsonArray[0]), (float)WorldBuilderReader.Number(jsonArray[1]), (float)WorldBuilderReader.Number(jsonArray[2]), (float)WorldBuilderReader.Number(jsonArray[3], 1.0));
		}
		else
		{
			if (!(node is JsonObject jsonObject) || !jsonObject.ContainsKey("r"))
			{
				return null;
			}
			value = new Quaternion((float)WorldBuilderReader.Number(jsonObject["i"]), (float)WorldBuilderReader.Number(jsonObject["j"]), (float)WorldBuilderReader.Number(jsonObject["k"]), (float)WorldBuilderReader.Number(jsonObject["r"], 1.0));
		}
		return (value.LengthSquared() < 1E-08f) ? Quaternion.Identity : Quaternion.Normalize(value);
	}
}
