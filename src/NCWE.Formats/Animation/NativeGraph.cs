// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NCWE.Formats.Animation;

public static class NativeGraph
{
	public const int SampleSlots = 8;

	public const string ChannelPrefix = "open77Locomotion";

	public const string Revision = "open77.locomotion-compiler/2";

	public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		MaxDepth = 4096,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	public static IEnumerable<JsonObject> Walk(JsonNode? document)
	{
		Stack<JsonNode> pending = new Stack<JsonNode>();
		if (document != null)
		{
			pending.Push(document);
		}
		while (pending.Count > 0)
		{
			JsonNode jsonNode = pending.Pop();
			if (jsonNode is JsonObject obj)
			{
				yield return obj;
				foreach (KeyValuePair<string, JsonNode> item in obj.Reverse())
				{
					if (item.Value != null)
					{
						pending.Push(item.Value);
					}
				}
			}
			else
			{
				if (!(jsonNode is JsonArray source))
				{
					continue;
				}
				foreach (JsonNode item2 in source.Reverse())
				{
					if (item2 != null)
					{
						pending.Push(item2);
					}
				}
			}
		}
	}

	public static string Text(JsonNode? value)
	{
		if (!(value is JsonValue jsonValue) || !jsonValue.TryGetValue<string>(out string value2))
		{
			if (!(value is JsonValue jsonValue2))
			{
				return "";
			}
			return jsonValue2.ToJsonString();
		}
		return value2;
	}

	private static double Number(JsonNode? value)
	{
		if (value != null)
		{
			return double.Parse(value.ToJsonString().Trim('"'), CultureInfo.InvariantCulture);
		}
		return double.NaN;
	}

	public static string Depot(string path)
	{
		path = path.Replace('/', '\\');
		while (path.Contains("\\\\", StringComparison.Ordinal))
		{
			path = path.Replace("\\\\", "\\");
		}
		return path;
	}

	private static JsonObject CName(string value)
	{
		return new JsonObject
		{
			["$type"] = "CName",
			["$storage"] = "string",
			["$value"] = value
		};
	}

	private static JsonObject Link(string type, JsonNode? node)
	{
		return new JsonObject
		{
			["$type"] = type,
			["node"] = node
		};
	}

	private static Dictionary<string, JsonObject> Definitions(JsonNode document)
	{
		Dictionary<string, JsonObject> dictionary = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
		foreach (JsonObject item in Walk(document))
		{
			JsonNode jsonNode = item["HandleId"];
			if (jsonNode != null && item["Data"] is JsonObject value && !dictionary.TryAdd(Text(jsonNode), value))
			{
				throw new InvalidDataException("Duplicate native handle: " + Text(jsonNode));
			}
		}
		return dictionary;
	}

	private static JsonObject? Resolve(JsonNode? wrapper, Dictionary<string, JsonObject> definitions)
	{
		object obj = wrapper?["Data"] as JsonObject;
		if (obj == null)
		{
			if (!definitions.TryGetValue(Text(wrapper?["HandleRefId"]), out JsonObject value))
			{
				return null;
			}
			obj = value;
		}
		return (JsonObject?)obj;
	}

	public static string GraphPath(JsonObject entity)
	{
		string[] array = (from n in Roots(entity)
			select Depot(Text(n["graph"]?["DepotPath"]?["$value"]))).Distinct().ToArray();
		if (array.Length != 1 || !array[0].StartsWith("cyberm\\animgraphs\\", StringComparison.Ordinal) || !array[0].EndsWith(".animgraph", StringComparison.Ordinal))
		{
			throw new InvalidDataException("The Open77 proxy's graph layout is not one this exporter knows.");
		}
		return array[0];
	}

	private static JsonObject[] Roots(JsonNode entity)
	{
		JsonObject[] array = (from n in Walk(entity)
			where Text(n["$type"]) == "entAnimatedComponent" && Text(n["name"]?["$value"]) == "root"
			select n).ToArray();
		if (array.Length != 2)
		{
			throw new InvalidDataException("Expected both Open77 root animation components.");
		}
		return array;
	}

	public static void Mount(JsonObject entity, string graphPath, IReadOnlyList<string> banks)
	{
		int count = banks.Count;
		bool flag = ((count < 1 || count > 128) ? true : false);
		if (flag || banks.Distinct(StringComparer.Ordinal).Count() != banks.Count)
		{
			throw new InvalidDataException("Invalid animation bank list.");
		}
		JsonObject[] array = Roots(entity);
		foreach (JsonObject jsonObject in array)
		{
			JsonArray jsonArray = jsonObject["animations"]["gameplay"].AsArray();
			JsonNode jsonNode = jsonArray.FirstOrDefault((JsonNode n) => Depot(Text(n?["animSet"]?["DepotPath"]?["$value"])).StartsWith("cyberm\\animations\\", StringComparison.Ordinal)) ?? throw new InvalidDataException("The Open77 animation mount prototype is missing.");
			foreach (string bank in banks)
			{
				JsonNode jsonNode2 = jsonNode.DeepClone();
				jsonNode2["animSet"]["DepotPath"]["$value"] = Depot(bank);
				jsonNode2["variableNames"] = new JsonArray();
				jsonNode2["priority"] = 200;
				jsonArray.Add(jsonNode2);
			}
			jsonObject["animations"]["hash"] = AnimationSetupHash(jsonArray);
			jsonObject["graph"]["DepotPath"]["$value"] = Depot(graphPath);
		}
	}

	public static string AnimationSetupHash(JsonArray entries)
	{
		JsonNode jsonNode = entries.DeepClone();
		foreach (JsonObject item in Walk(jsonNode))
		{
			if (Text(item["$type"]) == "ResourcePath")
			{
				item["$value"] = Depot(Text(item["$value"]));
			}
		}
		using MemoryStream memoryStream = new MemoryStream();
		Utf8JsonWriter writer = new Utf8JsonWriter(memoryStream, new JsonWriterOptions
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
		});
		try
		{
			WriteSorted(jsonNode);
		}
		finally
		{
			if (writer != null)
			{
				((IDisposable)writer).Dispose();
			}
		}
		return Hash(memoryStream.ToArray()).ToString(CultureInfo.InvariantCulture);
		void WriteSorted(JsonNode? n)
		{
			if (n is JsonObject source)
			{
				writer.WriteStartObject();
				foreach (var (propertyName, n2) in source.OrderBy((KeyValuePair<string, JsonNode> kv) => kv.Key, StringComparer.Ordinal))
				{
					writer.WritePropertyName(propertyName);
					WriteSorted(n2);
				}
				writer.WriteEndObject();
			}
			else if (n is JsonArray jsonArray)
			{
				writer.WriteStartArray();
				foreach (JsonNode item2 in jsonArray)
				{
					WriteSorted(item2);
				}
				writer.WriteEndArray();
			}
			else if (n != null)
			{
				n.WriteTo(writer, JsonOptions);
			}
			else
			{
				writer.WriteNullValue();
			}
		}
	}

	public static ulong Hash(ReadOnlySpan<byte> bytes)
	{
		ulong num = 14695981039346656037uL;
		ReadOnlySpan<byte> readOnlySpan = bytes;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b = readOnlySpan[i];
			num = (num ^ b) * 1099511628211L;
		}
		return num;
	}

	public static int Graft(JsonObject document, IReadOnlyList<string> animations)
	{
		int count = animations.Count;
		bool flag = ((count < 1 || count > 128) ? true : false);
		if (flag || animations.Distinct(StringComparer.Ordinal).Count() != animations.Count || animations.Any(string.IsNullOrWhiteSpace))
		{
			throw new InvalidDataException("Expected 1 to 128 unique native animation names.");
		}
		JsonObject jsonObject = document["Data"]["RootChunk"].AsObject();
		JsonArray jsonArray = jsonObject["animFeatures"].AsArray();
		if (jsonArray.Any((JsonNode f) => Text(f?["name"]?["$value"]).StartsWith("open77Locomotion", StringComparison.Ordinal)))
		{
			throw new InvalidDataException("This graph already holds a custom locomotion layer.");
		}
		Dictionary<string, JsonObject> definitions = Definitions(document);
		JsonObject[] array = definitions.Values.Where((JsonObject n) => Text(n["$type"]) == "animAnimNode_PoseCorrection").ToArray();
		if (array.Length != 1)
		{
			throw new InvalidDataException("Expected one native pose correction.");
		}
		JsonObject jsonObject2 = array[0]["inputLink"].AsObject();
		HashSet<JsonObject> hashSet = new HashSet<JsonObject>(ReferenceEqualityComparer.Instance);
		while (true)
		{
			JsonObject jsonObject3 = Resolve(jsonObject2["node"], definitions);
			if (jsonObject3 == null)
			{
				break;
			}
			if (!hashSet.Add(jsonObject3))
			{
				throw new InvalidDataException("Cyclic native pose controls.");
			}
			string text = Text(Resolve(jsonObject3["weightNode"]?["node"], definitions)?["group"]?["$value"]);
			if (Text(jsonObject3["$type"]) == "animAnimNode_BlendMultiple" && text == "open77SwimmingWeight")
			{
				JsonNode? jsonNode = jsonObject3["inputNodes"];
				if (jsonNode == null || jsonNode.AsArray().Count != 2 || Number(jsonObject3["minWeight"]) != 0.0 || Number(jsonObject3["maxWeight"]) != 1.0)
				{
					throw new InvalidDataException("Unexpected swimming pose selector.");
				}
				jsonObject2 = jsonObject3["inputNodes"][0].AsObject();
				continue;
			}
			flag = Text(jsonObject3["$type"]) == "animAnimNode_Ik2";
			if (flag)
			{
				bool flag2 = ((text == "open77RpContactWeight" || text == "open77Pointing") ? true : false);
				flag = flag2;
			}
			if (!flag)
			{
				break;
			}
			jsonObject2 = jsonObject3["inputPoseNode"].AsObject();
		}
		string[] array2 = new string[2] { "r_arm_LS", "l_arm_LS" };
		foreach (string text2 in array2)
		{
			JsonObject jsonObject4 = Resolve(jsonObject2["node"], definitions);
			if (jsonObject4 == null || Text(jsonObject4["$type"]) != "animAnimNode_BlendOverride" || Text(Resolve(jsonObject4["blendMethod"], definitions)?["maskName"]?["$value"]) != text2)
			{
				throw new InvalidDataException("The Open77 carrier arm layer is missing or incompatible.");
			}
			jsonObject2 = jsonObject4["inputNode"].AsObject();
		}
		long handleId = definitions.Keys.Select(long.Parse).Max() + 1;
		List<string> minted = new List<string>();
		JsonNode jsonNode2 = jsonObject2["node"] ?? throw new InvalidDataException("Missing base pose.");
		jsonObject2["node"] = null;
		for (int num = 0; num < 8; num++)
		{
			string text3 = "open77Locomotion" + num;
			List<JsonNode> list = new List<JsonNode>();
			foreach (string animation in animations)
			{
				JsonObject jsonObject5 = Node("animAnimNode_SkFrameAnim");
				JsonNode jsonNode3 = jsonObject5["Data"];
				jsonNode3["animation"] = CName(animation);
				array2 = new string[9] { "isLooped", "applyMotion", "collectEvents", "fireAnimLoopEvent", "clipFront", "clipEnd", "resume", "fireAnimEndOnceOnAnimEnd", "convertToAdditive" };
				foreach (string propertyName in array2)
				{
					jsonNode3[propertyName] = 0;
				}
				array2 = new string[5] { "clipFrontByEvent", "clipEndByEvent", "popDataByTag", "pushDataByTag", "pushSafeCutTag" };
				foreach (string propertyName2 in array2)
				{
					jsonNode3[propertyName2] = CName("None");
				}
				jsonNode3["progressLink"] = Link("animFloatLink", null);
				jsonNode3["frameLink"] = Link("animFloatLink", null);
				jsonNode3["timeLink"] = Float(text3, "playbackTime");
				list.Add(jsonObject5);
			}
			JsonNode jsonNode4 = ((list.Count == 1) ? list[0] : Blend(list, Selector(text3)));
			jsonNode2 = Blend(new _003C_003Ez__ReadOnlyArray<JsonNode>(new JsonNode[2] { jsonNode2, jsonNode4 }), Float(text3 + "Weight", "rotateDegree"));
			(string, string)[] array3 = new (string, string)[2]
			{
				(text3, "animAnimFeature_NPCExploration"),
				(text3 + "Weight", "AnimFeature_PhotomodeBodyPartRotate")
			};
			for (count = 0; count < array3.Length; count++)
			{
				var (value, value2) = array3[count];
				jsonArray.Add(new JsonObject
				{
					["$type"] = "animAnimFeatureEntry",
					["name"] = CName(value),
					["className"] = CName(value2),
					["debugEnabled"] = 0,
					["forceAllocate"] = 0
				});
			}
		}
		jsonObject2["node"] = jsonNode2;
		foreach (string item in minted)
		{
			jsonObject["nodesToInit"].AsArray().Add(new JsonObject { ["HandleRefId"] = item });
		}
		Canonicalize(jsonObject, Definitions(document));
		Validate(document, animations);
		return minted.Count;
		JsonObject Blend(IEnumerable<JsonNode> nodes, JsonObject weight)
		{
			JsonNode[] array4 = nodes.ToArray();
			JsonObject jsonObject6 = Node("animAnimNode_BlendMultiple");
			JsonNode jsonNode5 = jsonObject6["Data"];
			jsonNode5["inputValues"] = new JsonArray(new ReadOnlySpan<JsonNode>(((IEnumerable<JsonNode>)array4).Select((Func<JsonNode, int, JsonNode>)((JsonNode _, int i) => JsonValue.Create(i))).ToArray()));
			jsonNode5["sortedInputValues"] = jsonNode5["inputValues"].DeepClone();
			jsonNode5["minWeight"] = 0;
			jsonNode5["maxWeight"] = array4.Length - 1;
			jsonNode5["radialBlending"] = 0;
			jsonNode5["timeWarpingEnabled"] = 0;
			jsonNode5["weightNode"] = weight;
			jsonNode5["inputNodes"] = new JsonArray(new ReadOnlySpan<JsonNode>(((IEnumerable<JsonNode>)array4).Select((Func<JsonNode, JsonNode>)((JsonNode p) => Link("animPoseLink", p))).ToArray()));
			return jsonObject6;
		}
		JsonObject Float(string group, string field)
		{
			JsonObject jsonObject6 = Node("animAnimNode_FloatInput");
			jsonObject6["Data"]["group"] = CName(group);
			jsonObject6["Data"]["name"] = CName(field);
			return Link("animFloatLink", jsonObject6);
		}
		static bool IsLink(JsonNode? n)
		{
			if (n is JsonObject jsonObject6)
			{
				return Text(jsonObject6["$type"]).EndsWith("Link", StringComparison.Ordinal);
			}
			return false;
		}
		JsonObject Node(string type)
		{
			JsonObject? jsonObject6 = definitions.Values.FirstOrDefault((JsonObject n) => Text(n["$type"]) == type) ?? throw new InvalidDataException("Missing native node prototype: " + type);
			JsonObject jsonObject7 = new JsonObject();
			foreach (var (propertyName3, jsonNode6) in jsonObject6)
			{
				if (!IsLink(jsonNode6) && (!(jsonNode6 is JsonArray source) || !source.Any(IsLink)))
				{
					jsonObject7[propertyName3] = jsonNode6?.DeepClone();
				}
			}
			string[] array4 = new string[4] { "motionProvider", "syncMethod", "poseInfoLogger", "visMask" };
			foreach (string propertyName4 in array4)
			{
				if (jsonObject7.ContainsKey(propertyName4))
				{
					jsonObject7[propertyName4] = null;
				}
			}
			string text5 = (handleId++).ToString(CultureInfo.InvariantCulture);
			minted.Add(text5);
			return new JsonObject
			{
				["HandleId"] = text5,
				["Data"] = jsonObject7
			};
		}
		JsonObject Selector(string group)
		{
			JsonObject jsonObject6 = Node("animAnimNode_IntInput");
			jsonObject6["Data"]["group"] = CName(group);
			jsonObject6["Data"]["name"] = CName("explorationType");
			JsonObject jsonObject7 = Node("animAnimNode_IntToFloatConverter");
			jsonObject7["Data"]["inputNode"] = Link("animIntLink", jsonObject6);
			return Link("animFloatLink", jsonObject7);
		}
	}

	private static void Canonicalize(JsonNode root, Dictionary<string, JsonObject> definitions)
	{
		HashSet<string> placed = new HashSet<string>(StringComparer.Ordinal);
		Visit(root);
		void Visit(JsonNode? node)
		{
			if (node is JsonObject jsonObject)
			{
				string text = Text(jsonObject["HandleId"]);
				string text2 = Text(jsonObject["HandleRefId"]);
				JsonObject value;
				if (text.Length > 0 && jsonObject["Data"] is JsonObject)
				{
					if (!placed.Add(text))
					{
						jsonObject.Remove("HandleId");
						jsonObject.Remove("Data");
						jsonObject["HandleRefId"] = text;
						return;
					}
				}
				else if (text2.Length > 0 && definitions.TryGetValue(text2, out value) && placed.Add(text2))
				{
					jsonObject.Remove("HandleRefId");
					jsonObject["HandleId"] = text2;
					jsonObject["Data"] = value.DeepClone();
				}
				KeyValuePair<string, JsonNode>[] array = jsonObject.ToArray();
				foreach (KeyValuePair<string, JsonNode> keyValuePair in array)
				{
					Visit(keyValuePair.Value);
				}
			}
			else if (node is JsonArray jsonArray)
			{
				foreach (JsonNode item in jsonArray)
				{
					Visit(item);
				}
			}
		}
	}

	public static void Validate(JsonObject document, IReadOnlyList<string> animations)
	{
		Dictionary<string, JsonObject> definitions = Definitions(document);
		foreach (JsonObject item4 in Walk(document))
		{
			JsonNode jsonNode = item4["HandleRefId"];
			if (jsonNode != null && Text(jsonNode) != "-1" && !definitions.ContainsKey(Text(jsonNode)))
			{
				throw new InvalidDataException("Dangling native graph reference: " + Text(jsonNode));
			}
		}
		JsonNode? jsonNode2 = document["Data"]["RootChunk"];
		HashSet<string> hashSet = (from n in jsonNode2["nodesToInit"].AsArray()
			select Text(n?["HandleId"] ?? n?["HandleRefId"])).ToHashSet(StringComparer.Ordinal);
		string[] source = (from n in jsonNode2["animFeatures"].AsArray()
			select Text(n?["name"]?["$value"])).ToArray();
		for (int num = 0; num < 8; num++)
		{
			string group = "open77Locomotion" + num;
			if (source.Count((string n) => n == group) != 1 || source.Count((string n) => n == group + "Weight") != 1)
			{
				throw new InvalidDataException("Missing or duplicate locomotion feature channel.");
			}
			KeyValuePair<string, JsonObject>[] array = definitions.Where((KeyValuePair<string, JsonObject> kv) => Text(kv.Value["$type"]) == "animAnimNode_SkFrameAnim" && Text(Resolve(kv.Value["timeLink"]?["node"], definitions)?["group"]?["$value"]) == group).ToArray();
			if (array.Length != animations.Count || !array.Select((KeyValuePair<string, JsonObject> kv) => Text(kv.Value["animation"]?["$value"])).ToHashSet().SetEquals(animations))
			{
				throw new InvalidDataException("The native sample bank does not hold every animation asked for.");
			}
			KeyValuePair<string, JsonObject>[] array2 = array;
			string key;
			JsonObject value;
			foreach (KeyValuePair<string, JsonObject> keyValuePair in array2)
			{
				keyValuePair.Deconstruct(out key, out value);
				string item = key;
				JsonObject jsonObject = value;
				if (!hashSet.Contains(item) || Number(jsonObject["applyMotion"]) != 0.0 || Number(jsonObject["collectEvents"]) != 0.0 || Number(jsonObject["isLooped"]) != 0.0)
				{
					throw new InvalidDataException("Unsafe or unregistered custom animation sampler.");
				}
			}
			foreach (KeyValuePair<string, JsonObject> item5 in definitions.Where((KeyValuePair<string, JsonObject> kv) =>
			{
				string text = Text(kv.Value["group"]?["$value"]);
				return text == group || text == group + "Weight";
			}))
			{
				item5.Deconstruct(out key, out value);
				string item2 = key;
				if (!hashSet.Contains(item2))
				{
					throw new InvalidDataException("A custom animation input was not registered.");
				}
			}
			KeyValuePair<string, JsonObject>[] array3 = definitions.Where((KeyValuePair<string, JsonObject> kv) => Text(kv.Value["$type"]) == "animAnimNode_BlendMultiple" && Text(Resolve(Resolve(kv.Value["weightNode"]?["node"], definitions)?["inputNode"]?["node"], definitions)?["group"]?["$value"]) == group).ToArray();
			if (array3.Length != ((animations.Count > 1) ? 1 : 0))
			{
				throw new InvalidDataException("Missing or duplicate custom clip selector.");
			}
			array2 = array3;
			foreach (KeyValuePair<string, JsonObject> keyValuePair in array2)
			{
				keyValuePair.Deconstruct(out key, out value);
				string item3 = key;
				JsonObject jsonObject2 = value;
				JsonArray jsonArray = jsonObject2["inputValues"]?.AsArray();
				JsonArray jsonArray2 = jsonObject2["sortedInputValues"]?.AsArray();
				JsonArray jsonArray3 = jsonObject2["inputNodes"]?.AsArray();
				if (!hashSet.Contains(item3) || jsonArray?.Count != animations.Count || jsonArray2?.Count != animations.Count || jsonArray3?.Count != animations.Count || Number(jsonObject2["minWeight"]) != 0.0 || Number(jsonObject2["maxWeight"]) != (double)(animations.Count - 1) || Number(jsonObject2["timeWarpingEnabled"]) != 0.0 || jsonObject2["motionProvider"] != null || jsonObject2["syncMethod"] != null)
				{
					throw new InvalidDataException("Invalid custom clip selector bounds or synchronization.");
				}
				for (int num3 = 0; num3 < animations.Count; num3++)
				{
					if (Number(jsonArray[num3]) != (double)num3 || Number(jsonArray2[num3]) != (double)num3 || Text(Resolve(jsonArray3[num3]?["node"], definitions)?["animation"]?["$value"]) != animations[num3])
					{
						throw new InvalidDataException("The custom clip selector's order changed.");
					}
				}
			}
		}
	}
}
