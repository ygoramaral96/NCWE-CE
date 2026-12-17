// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.CR2W.JSON;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Puppets;

public static class NifSceneReader
{
	public static NifPreviewScene Read(Stream stream, string path)
	{
		using CR2WReader cR2WReader = new CR2WReader(stream);
		if (cR2WReader.ReadFile(out CR2WFile file) != EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException("NIF scene cannot be read: " + path);
		}
		using (file)
		{
			if (!(file.RootChunk is scnSceneResource))
			{
				throw new InvalidDataException("Resource is not a NIF scene.");
			}
			return Parse(JsonNode.Parse(RedJsonSerializer.Serialize(file.RootChunk)), path);
		}
	}

	public static NifPreviewScene Parse(JsonNode scene, string path)
	{
		Dictionary<string, JsonNode> handles = (from n in Walk(scene)
			where n["HandleId"] != null && n["Data"] is JsonObject
			group n by n["HandleId"].ToString()).ToDictionary((IGrouping<string, JsonObject> g) => g.Key, (IGrouping<string, JsonObject> g) => g.First()["Data"]);
		HashSet<double> hashSet = (from p in scene["debugSymbols"]?["performersDebugSymbols"]?.AsArray() ?? new JsonArray()
			where Text(p?["entityRef"]?["reference"]) == "#player"
			select Number(p?["performerId"]?["id"])).ToHashSet();
		JsonNode jsonNode = scene["resouresReferences"];
		List<NifPreviewBank> list = new List<NifPreviewBank>();
		string[] array = new string[2] { "cinematic", "gameplay" };
		foreach (string text in array)
		{
			JsonArray jsonArray = jsonNode?[text + "AnimSets"]?.AsArray() ?? new JsonArray();
			JsonArray jsonArray2 = jsonNode?[text + "AnimNames"]?.AsArray() ?? new JsonArray();
			for (int num2 = 0; num2 < jsonArray.Count; num2++)
			{
				string text2 = Text(jsonArray[num2]?["asyncAnimSet"]?["DepotPath"]);
				if (text2.EndsWith(".anims", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(new NifPreviewBank(text2, (int)Number(jsonArray[num2]?["priority"]), (num2 < jsonArray2.Count) ? (jsonArray2[num2]?["animationNames"]?.AsArray() ?? new JsonArray()).Select(Text).Where(ValidName).Distinct()
						.ToArray() : Array.Empty<string>()));
				}
			}
		}
		List<NifSceneClip> list2 = new List<NifSceneClip>();
		Dictionary<double, JsonObject> dictionary = (Data(scene["sceneGraph"])?["graph"]?.AsArray() ?? new JsonArray()).Select(Data).OfType<JsonObject>().ToDictionary((JsonObject n) => Number(n["nodeId"]?["id"]));
		HashSet<double> reachable = new HashSet<double>();
		Queue<double> queue = new Queue<double>();
		foreach (JsonNode item in scene["entryPoints"]?.AsArray() ?? new JsonArray())
		{
			queue.Enqueue(Number(item?["nodeId"]?["id"]));
		}
		double result;
		while (queue.TryDequeue(out result))
		{
			if (!reachable.Add(result) || !dictionary.TryGetValue(result, out var value))
			{
				continue;
			}
			foreach (JsonNode item2 in value["outputSockets"]?.AsArray() ?? new JsonArray())
			{
				foreach (JsonNode item3 in item2?["destinations"]?.AsArray() ?? new JsonArray())
				{
					queue.Enqueue(Number(item3?["nodeId"]?["id"]));
				}
			}
		}
		JsonObject[] array2 = (from pair in dictionary
			where reachable.Contains(pair.Key)
			select pair.Value).ToArray();
		JsonObject[] array3 = array2;
		foreach (JsonObject jsonObject in array3)
		{
			foreach (JsonNode item4 in jsonObject?["events"]?.AsArray() ?? new JsonArray())
			{
				JsonNode jsonNode2 = Data(item4);
				if (jsonNode2?["$type"]?.ToString() != "scnPlaySkAnimEvent" || !hashSet.Contains(Number(jsonNode2["performer"]?["id"])))
				{
					continue;
				}
				string text3 = Text(jsonNode2["actorComponent"]);
				bool flag;
				switch (text3)
				{
				default:
					if (text3.Length == 0)
					{
						goto case "body";
					}
					goto case null;
				case "body":
				case "None":
					flag = true;
					break;
				case null:
					flag = false;
					break;
				}
				if (flag)
				{
					JsonNode? jsonNode3 = Data(jsonNode2["animName"]);
					object node;
					if (jsonNode3 == null)
					{
						node = null;
					}
					else
					{
						JsonNode? jsonNode4 = jsonNode3["unk1"];
						node = ((jsonNode4 != null) ? jsonNode4.AsArray().FirstOrDefault() : null);
					}
					string text4 = Text((JsonNode?)node);
					if (ValidName(text4))
					{
						string id = $"scene:{Number(jsonObject?["nodeId"]?["id"])}:{Number(jsonNode2["id"]?["id"])}:{list2.Count}";
						JsonNode jsonNode5 = jsonNode2["animData"]?["basic"];
						list2.Add(new NifSceneClip(id, text4, text3, Offset(jsonNode2["rootMotionData"]?["originOffset"]), (float)Number(jsonNode2["duration"]) / 1000f, Float(jsonNode5?["clipFront"]), Float(jsonNode5?["clipEnd"]), (jsonNode5?["stretch"] == null) ? 1f : Float(jsonNode5["stretch"]), Number(jsonNode2["rootMotionData"]?["enabled"]) != 0.0));
					}
				}
			}
		}
		Dictionary<double, string> dictionary2 = (from w in (scene["workspots"]?.AsArray() ?? new JsonArray()).Select(Data)
			where w != null
			select w).ToDictionary((JsonNode w) => Number(w["dataId"]?["id"]), (JsonNode w) => Text(w["workspotResource"]?["DepotPath"]));
		JsonObject[] source = (from n in array2.SelectMany(Walk)
			where n["$type"]?.ToString() == "scnUseSceneWorkspotParamsV1" && Number(n["isPlayer"]) != 0.0
			select n).ToArray();
		List<NifSceneWorkspot> list3 = new List<NifSceneWorkspot>();
		foreach (JsonNode item5 in scene["workspotInstances"]?.AsArray() ?? new JsonArray())
		{
			uint id2 = (uint)Number(item5?["workspotInstanceId"]?["id"]);
			uint[] array4 = (from c in source
				where Number(c["workspotInstanceId"]?["id"]) == (double)id2
				select (uint)Number(c["entryId"]?["id"])).Distinct().ToArray();
			if (array4.Length != 0 && dictionary2.TryGetValue(Number(item5?["dataId"]?["id"]), out var value2) && value2.EndsWith(".workspot", StringComparison.OrdinalIgnoreCase))
			{
				list3.Add(new NifSceneWorkspot(id2.ToString(CultureInfo.InvariantCulture), value2, Offset(item5?["localTransform"]), array4));
			}
		}
		return new NifPreviewScene(path, list.ToArray(), list2.ToArray(), list3.ToArray());
		JsonNode? Data(JsonNode? jsonNode7)
		{
			JsonNode? jsonNode6 = jsonNode7?["Data"];
			if (jsonNode6 == null)
			{
				JsonNode jsonNode8 = jsonNode7?["HandleRefId"];
				if (jsonNode8 == null)
				{
					return jsonNode7;
				}
				jsonNode6 = handles.GetValueOrDefault(jsonNode8.ToString());
			}
			return jsonNode6;
		}
	}

	private static NifPreviewOffset Offset(JsonNode? transform)
	{
		JsonNode jsonNode = transform?["position"];
		JsonNode jsonNode2 = transform?["orientation"];
		return new NifPreviewOffset(new float[3]
		{
			Float(jsonNode?["X"]),
			Float(jsonNode?["Y"]),
			Float(jsonNode?["Z"])
		}, new float[4]
		{
			Float(jsonNode2?["i"]),
			Float(jsonNode2?["j"]),
			Float(jsonNode2?["k"]),
			(jsonNode2?["r"] == null) ? 1f : Float(jsonNode2["r"])
		});
	}

	internal static IEnumerable<JsonObject> Walk(JsonNode? node)
	{
		if (node is JsonObject obj)
		{
			yield return obj;
			foreach (KeyValuePair<string, JsonNode> item in obj)
			{
				foreach (JsonObject item2 in Walk(item.Value))
				{
					yield return item2;
				}
			}
		}
		else
		{
			if (!(node is JsonArray jsonArray))
			{
				yield break;
			}
			foreach (JsonNode item3 in jsonArray)
			{
				foreach (JsonObject item4 in Walk(item3))
				{
					yield return item4;
				}
			}
		}
	}

	internal static string Text(JsonNode? node)
	{
		object obj;
		if (node is JsonObject jsonObject)
		{
			obj = jsonObject["$value"]?.ToString() ?? "";
		}
		else
		{
			obj = node?.ToString();
			if (obj == null)
			{
				return "";
			}
		}
		return (string)obj;
	}

	internal static double Number(JsonNode? node)
	{
		if (!(node is JsonValue jsonValue) || !jsonValue.TryGetValue<double>(out var value))
		{
			return 0.0;
		}
		return value;
	}

	private static float Float(JsonNode? node)
	{
		return (float)Number(node);
	}

	internal static bool ValidName(string value)
	{
		if (value == null || value.Length != 0)
		{
			switch (value)
			{
			case "None":
			case "0":
			case "(None)":
				break;
			default:
				goto IL_0036;
			}
		}
		bool flag = true;
		goto IL_0038;
		IL_0038:
		return !flag;
		IL_0036:
		flag = false;
		goto IL_0038;
	}
}
