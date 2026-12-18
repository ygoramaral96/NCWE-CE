using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;

namespace NCWE.Studio.Session;

internal static class PrefabLibrary
{
	public sealed record Entry(string Name, string Description, DateTimeOffset Saved, int Items, string Path, string? Thumbnail, string Contents);

	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		IncludeFields = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public static string Directory => Path.Combine(StudioSettings.StateDirectory, "Prefabs");

	[GeneratedRegex("[^\\w\\- ]")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex Unsafe()
	{
		return _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Unsafe_4.Instance;
	}

	public static string PathOf(string name)
	{
		string text = Unsafe().Replace(name.Trim(), "_").Trim();
		if (text.Length == 0)
		{
			throw new InvalidOperationException("A prefab needs a name.");
		}
		return Path.Combine(Directory, text + ".ncwe-prefab.json");
	}

	public static string ThumbnailOf(string path)
	{
		int length = ".json".Length;
		return path.Substring(0, path.Length - length) + ".png";
	}

	public static IReadOnlyList<Entry> List()
	{
		List<Entry> list = new List<Entry>();
		if (!System.IO.Directory.Exists(Directory))
		{
			return list;
		}
		foreach (string item in System.IO.Directory.EnumerateFiles(Directory, "*.ncwe-prefab.json"))
		{
			try
			{
				JsonNode jsonNode = JsonNode.Parse(File.ReadAllText(item));
				JsonArray jsonArray = jsonNode["prefab"]?["Items"]?.AsArray();
				IEnumerable<string> enumerable = ((jsonArray != null) ? (from i in jsonArray
					group i by i?["Kind"]?.GetValue<string>() ?? "?" into g
					select $"{g.Count()} {g.Key}{((g.Count() == 1) ? "" : ((g.Key == "mesh") ? "es" : "s"))}") : null);
				DateTimeOffset.TryParse(jsonNode["saved"]?.GetValue<string>(), out var result);
				string text = ThumbnailOf(item);
				list.Add(new Entry(jsonNode["name"]?.GetValue<string>() ?? Path.GetFileName(item), jsonNode["description"]?.GetValue<string>() ?? "", result, jsonArray?.Count ?? 0, item, File.Exists(text) ? text : null, (enumerable == null) ? "" : string.Join(" · ", enumerable)));
			}
			catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is InvalidOperationException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		}
		return list.OrderByDescending((Entry e) => e.Saved).ToList();
	}

	public static StudioSession.Prefab Load(string path)
	{
		return (JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty prefab file."))["prefab"].Deserialize<StudioSession.Prefab>(Json) ?? throw new InvalidDataException("This prefab file has no prefab.");
	}

	public static string Save(StudioSession.Prefab prefab, string name, string description)
	{
		System.IO.Directory.CreateDirectory(Directory);
		string text = PathOf(name);
		JsonObject jsonObject = new JsonObject
		{
			["name"] = name.Trim(),
			["description"] = description,
			["saved"] = DateTimeOffset.Now.ToString("O"),
			["items"] = prefab.Items.Length,
			["prefab"] = JsonSerializer.SerializeToNode(prefab with
			{
				Name = name.Trim()
			}, Json)
		};
		File.WriteAllText(text + ".tmp", jsonObject.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		File.Move(text + ".tmp", text, overwrite: true);
		return text;
	}

	public static void Delete(string path)
	{
		File.Delete(path);
		if (File.Exists(ThumbnailOf(path)))
		{
			File.Delete(ThumbnailOf(path));
		}
	}

	public static string Rename(string path, string name)
	{
		JsonNode jsonNode = JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty prefab file.");
		string text = PathOf(name);
		if (!string.Equals(text, path, StringComparison.OrdinalIgnoreCase) && File.Exists(text))
		{
			throw new InvalidOperationException("A prefab already has this name.");
		}
		jsonNode["name"] = name.Trim();
		if (jsonNode["prefab"] is JsonObject jsonObject)
		{
			jsonObject["Name"] = name.Trim();
		}
		File.WriteAllText(text + ".tmp", jsonNode.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		File.Move(text + ".tmp", text, overwrite: true);
		if (!string.Equals(text, path, StringComparison.OrdinalIgnoreCase))
		{
			if (File.Exists(ThumbnailOf(path)))
			{
				File.Move(ThumbnailOf(path), ThumbnailOf(text), overwrite: true);
			}
			File.Delete(path);
		}
		return text;
	}
}
