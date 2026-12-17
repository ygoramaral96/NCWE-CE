// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using NCWE.Core.Animation.Locomotion;

namespace NCWE.Formats.Animation;

public static class LocomotionCollection
{
	private sealed record Source(string Id, string Name, string Kind, string GraphJson, LocomotionGraph Graph, JsonObject Metadata, string Zip, string Entry, long Length, string ArchiveHash);

	public const int MaximumStyles = 1024;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public static LocomotionCollectionResult Export(string id, string name, IReadOnlyList<string> resources, string outputDirectory, CancellationToken ct = default(CancellationToken))
	{
		if (!LocomotionGraph.IsIdentifier(id) || string.IsNullOrWhiteSpace(name) || name.Length > 120)
		{
			throw new InvalidDataException("A collection needs a valid id and a name of 1 to 120 characters.");
		}
		int count = resources.Count;
		if ((count < 1 || count > 1024) ? true : false)
		{
			throw new InvalidDataException($"Choose between 1 and {1024} exported packages.");
		}
		string text = "open77_locomotion_collection_" + id;
		if (text.Length > 64)
		{
			throw new InvalidDataException("The collection id is too long: the generated resource name must fit in 64 characters.");
		}
		string fullPath = Path.GetFullPath(outputDirectory);
		string text2 = Path.Combine(fullPath, text);
		if (Directory.Exists(text2) || File.Exists(text2))
		{
			throw new IOException("The collection already exists; choose a new output folder: " + text2);
		}
		foreach (string resource in resources)
		{
			string text3 = Path.TrimEndingDirectorySeparator(Path.GetFullPath(resource));
			if (text2.StartsWith(text3 + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException("Choose an output folder outside the original exported resources.");
			}
		}
		Source[] array = resources.Select((string path) => Read(path, ct)).ToArray();
		if (array.Select((Source s) => s.Id).Distinct(StringComparer.Ordinal).Count() != array.Length)
		{
			throw new InvalidDataException("Two packages have the same style id. Keep one revision of each style.");
		}
		if (array.Select((Source s) => s.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != array.Length)
		{
			throw new InvalidDataException("Style ids must not differ only by letter case in a collection.");
		}
		Dictionary<string, Source> dictionary = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
		Source[] array2 = array;
		foreach (Source source in array2)
		{
			if (dictionary.TryGetValue(source.Entry, out var value) && (value.ArchiveHash != source.ArchiveHash || value.Length != source.Length))
			{
				throw new InvalidDataException("Conflicting native archive filename: " + source.Entry);
			}
			dictionary.TryAdd(source.Entry, source);
		}
		Directory.CreateDirectory(fullPath);
		string text4 = Path.Combine(fullPath, "." + text + ".staging-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text4);
		try
		{
			Directory.CreateDirectory(Path.Combine(text4, "dist"));
			string text5 = "dist/" + id + ".zip";
			string text6 = Path.Combine(text4, text5);
			using (ZipArchive zipArchive = ZipFile.Open(text6, ZipArchiveMode.Create))
			{
				foreach (Source value2 in dictionary.Values)
				{
					ct.ThrowIfCancellationRequested();
					using ZipArchive zipArchive2 = ZipFile.OpenRead(value2.Zip);
					using Stream input = (zipArchive2.GetEntry(value2.Entry) ?? throw new InvalidDataException("An input archive changed during export.")).Open();
					using Stream output = zipArchive.CreateEntry(value2.Entry, CompressionLevel.Optimal).Open();
					if (CopyHash(input, output, ct) != value2.ArchiveHash)
					{
						throw new InvalidDataException("An input archive changed during export: " + value2.Id);
					}
				}
			}
			string text7 = FileHash(text6);
			List<object> list = new List<object>();
			StringBuilder stringBuilder = new StringBuilder("-- Generated catalogue; each style keeps its own state machine.\nOpen77LocomotionCollection = {\n  id = ").Append(Quote(id)).Append(", name = ").Append(Quote(name))
				.Append(", styles = {\n");
			array2 = array;
			foreach (Source source2 in array2)
			{
				ct.ThrowIfCancellationRequested();
				string text8 = "styles/" + source2.Id;
				Directory.CreateDirectory(Path.Combine(text4, text8));
				File.WriteAllText(Path.Combine(text4, text8, "graph.locomotion.json"), source2.GraphJson);
				source2.Metadata["graph"] = "graph.locomotion.json";
				source2.Metadata["archive"] = "../../" + text5;
				source2.Metadata["archiveEntry"] = source2.Entry;
				source2.Metadata["zipSha256"] = text7;
				File.WriteAllText(Path.Combine(text4, text8, "package.json"), source2.Metadata.ToJsonString(Json));
				var clips = source2.Graph.Clips.Select((LocomotionClip c) => new
				{
					id = c.Id,
					name = c.Name
				}).ToArray();
				list.Add(new
				{
					id = source2.Id,
					name = source2.Name,
					kind = source2.Kind,
					package = text8 + "/package.json",
					clips = clips
				});
				stringBuilder.Append("    { id = ").Append(Quote(source2.Id)).Append(", name = ")
					.Append(Quote(source2.Name))
					.Append(", kind = ")
					.Append(Quote(source2.Kind))
					.Append(", package = ")
					.Append(Quote(text8 + "/package.json"))
					.Append(", clips = {\n");
				LocomotionClip[] clips2 = source2.Graph.Clips;
				foreach (LocomotionClip locomotionClip in clips2)
				{
					stringBuilder.Append("      { id = ").Append(Quote(locomotionClip.Id)).Append(", name = ")
						.Append(Quote(locomotionClip.Name))
						.Append(" },\n");
				}
				stringBuilder.Append("    } },\n");
			}
			stringBuilder.Append("  }\n}\n");
			File.WriteAllText(Path.Combine(text4, "catalogue.lua"), stringBuilder.ToString());
			File.WriteAllText(Path.Combine(text4, "collection.json"), JsonSerializer.Serialize(new
			{
				schema = "open77.locomotion-collection/1",
				id = id,
				name = name,
				styles = list,
				archive = text5,
				zipSha256 = text7,
				runtimeValidated = false
			}, Json));
			File.WriteAllText(Path.Combine(text4, "register.lua"), "for _, entry in ipairs(Open77LocomotionCollection.styles) do\r\n    local registered, reason = Open77.locomotion.register(entry.package)\r\n    assert(registered == entry.id, 'Collection registration failed for ' .. entry.id .. ': ' .. tostring(reason))\r\nend\r\nexports('catalogue', function() return Open77LocomotionCollection end)\n");
			StringBuilder stringBuilder2 = new StringBuilder("resource ").Append(Quote(text)).Append("\nversion '1.0.0'\n").Append("shared_script 'catalogue.lua'\nshared_script 'register.lua'\npermission 'locomotion.register'\npreload_mod ")
				.Append(Quote(text5))
				.Append("\nfiles { 'collection.json',\n");
			array2 = array;
			foreach (Source source3 in array2)
			{
				stringBuilder2.Append("  ").Append(Quote("styles/" + source3.Id + "/package.json")).Append(", ")
					.Append(Quote("styles/" + source3.Id + "/graph.locomotion.json"))
					.Append(",\n");
			}
			stringBuilder2.Append("}\n");
			File.WriteAllText(Path.Combine(text4, "open77.lua"), stringBuilder2.ToString());
			File.WriteAllText(Path.Combine(text4, "README.txt"), $"{name} — {array.Length} independent Open77 styles in one resource / one preload ZIP.\r\n\r\nInstall {text} and stop the original resources for these style IDs.\r\nDo not run the original per-package example controllers alongside your menu.\r\nKeep the original exports as backups. This export does not modify them.\r\nClients restart after installing the preload ZIP. More than 64 simultaneous\r\npackages requires the Open77 collection-capable client/server update (1024 limit).\r\n\r\nIn your menu resource:\r\n  dependency '{text}'\r\n  permissions {{ 'locomotion.control', 'locomotion.read' }}\r\n\r\nServer Lua (inside a started thread, command or event callback):\r\n  -- Do not call another resource's exports during top-level initialization.\r\n  local catalogue = exports['{text}']:catalogue()\r\n  -- catalogue.styles: {{ id, name, kind, package, clips = {{ {{id, name}}, ... }} }}\r\n  -- Validate the player's requested style against this catalogue, then:\r\n  local ok, reason = Open77.locomotion.set(playerId, catalogue.styles[1].id)\r\n  -- A kind='style' entry follows its own movement states and transitions.\r\n  -- For kind='clips', set its style first, then play a declared clip:\r\n  -- Open77.locomotion.playClip(playerId, clipId, {{ blendInMs=120, blendOutMs=160 }})\r\n  -- Open77.locomotion.reset(playerId) restores native movement.\r\n\r\nUse one controller resource for all menu selections: assignments are resource-owned.\r\nEach original graph, clip selector, revision and native archive is preserved.\r\nChanging styles is the existing package switch; it does not add a crossfade\r\nbetween separate graphs. Transitions inside each style remain intact.\r\nExport checks structure and hashes, not foot sliding or native playback.\r\nTest your chosen styles in game on both body families and a second viewer." + "\n");
			ct.ThrowIfCancellationRequested();
			Directory.Move(text4, text2);
			return new LocomotionCollectionResult(text2, text, Path.Combine(text2, text5), array.Length, array.Sum((Source s) => s.Graph.Clips.Length), dictionary.Count);
		}
		finally
		{
			if (Directory.Exists(text4))
			{
				Directory.Delete(text4, recursive: true);
			}
		}
	}

	private static Source Read(string directory, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();
		string fullPath = Path.GetFullPath(directory);
		JsonObject meta = (JsonNode.Parse(ReadJson(SafeFile(fullPath, "package.json"))) as JsonObject) ?? throw new InvalidDataException("Expected package.json object.");
		string text = Text("id");
		string text2 = Text("revision");
		if (!(Text("schema") != "open77.locomotion-package/1") && LocomotionGraph.IsIdentifier(text) && Digest(text2) && !(Text("channelPrefix") != "open77Locomotion"))
		{
			JsonNode? jsonNode = meta["sampleSlots"];
			if (jsonNode != null && jsonNode.GetValue<int>() == 8)
			{
				string text3 = ReadJson(SafeFile(fullPath, Text("graph")));
				LocomotionGraph locomotionGraph = LocomotionGraph.FromJson(text3);
				locomotionGraph.RequireValid();
				if (locomotionGraph.Id != text || locomotionGraph.Clips.Length == 0)
				{
					throw new InvalidDataException("Package and graph identity differ: " + text);
				}
				JsonArray jsonArray = (meta["clips"] as JsonArray) ?? throw new InvalidDataException("Missing package clips.");
				if (jsonArray.Count != locomotionGraph.Clips.Length)
				{
					throw new InvalidDataException("Package and graph clips differ: " + text);
				}
				int num = 0;
				while (num < jsonArray.Count)
				{
					if (!(jsonArray[num]?["id"]?.GetValue<string>() != locomotionGraph.Clips[num].Id))
					{
						JsonNode? jsonNode2 = jsonArray[num];
						if (jsonNode2 != null && jsonNode2["selector"]?.GetValue<int>() == num && !(jsonArray[num]?["animation"]?.GetValue<string>() != "open77__" + text + "_" + locomotionGraph.Clips[num].Id) && jsonArray[num]?["duration"] is JsonValue jsonValue && jsonValue.TryGetValue<double>(out var value) && double.IsFinite(value) && !(Math.Abs(value - locomotionGraph.Clips[num].Duration) > 1E-06))
						{
							num++;
							continue;
						}
					}
					throw new InvalidDataException("Package selector/duration differs from its graph: " + text);
				}
				JsonArray jsonArray2 = (meta["variants"] as JsonArray) ?? throw new InvalidDataException("Missing proxy variants.");
				HashSet<string> hashSet = new HashSet<string>(new string[4] { "Male/native", "Female/native", "Male/mirror", "Female/mirror" });
				foreach (JsonNode item in jsonArray2)
				{
					string text4 = item?["gender"]?.GetValue<string>() ?? "";
					string text5 = item?["mode"]?.GetValue<string>() ?? "";
					string text6 = "open77\\locomotion\\" + text + "\\" + text2.Substring(0, 12) + "\\" + ((text4 == "Male") ? "ma" : "wa") + "\\" + text5;
					if (!hashSet.Remove(text4 + "/" + text5) || item?["entity"]?.GetValue<string>() != text6 + ".ent" || item?["graph"]?.GetValue<string>() != text6 + ".animgraph")
					{
						throw new InvalidDataException("Invalid proxy variant: " + text);
					}
				}
				if (hashSet.Count != 0)
				{
					throw new InvalidDataException("Incomplete proxy variants: " + text);
				}
				string text7 = SafeFile(fullPath, Text("archive"));
				string text8 = Text("archiveSha256");
				if (!Digest(text8) || !Digest(Text("zipSha256")) || FileHash(text7) != Text("zipSha256"))
				{
					throw new InvalidDataException("Package archive hash mismatch: " + text);
				}
				using ZipArchive zipArchive = ZipFile.OpenRead(text7);
				if (zipArchive.Entries.Count != 1)
				{
					throw new InvalidDataException("Expected one native archive in the original package: " + text);
				}
				ZipArchiveEntry zipArchiveEntry = zipArchive.Entries[0];
				bool flag = !zipArchiveEntry.FullName.StartsWith("archive/pc/mod/", StringComparison.Ordinal) || !zipArchiveEntry.FullName.EndsWith(".archive", StringComparison.OrdinalIgnoreCase) || zipArchiveEntry.FullName.Substring(15).Any((char c) =>
				{
					bool flag3 = char.IsAsciiLetterOrDigit(c);
					if (!flag3)
					{
						bool flag4 = ((c == '-' || c == '.' || c == '_') ? true : false);
						flag3 = flag4;
					}
					return !flag3;
				});
				if (!flag)
				{
					long length = zipArchiveEntry.Length;
					bool flag2 = ((length <= 0 || length > 1073741824) ? true : false);
					flag = flag2;
				}
				if (flag)
				{
					throw new InvalidDataException("Unexpected native archive entry: " + zipArchiveEntry.FullName);
				}
				using Stream input = zipArchiveEntry.Open();
				if (CopyHash(input, Stream.Null, ct) != text8)
				{
					throw new InvalidDataException("Native archive hash mismatch: " + text);
				}
				string kind = ((locomotionGraph.Transitions.Length == 0 && locomotionGraph.States.All((LocomotionState s) => s.Motion.Type == "native")) ? "clips" : "style");
				return new Source(text, Text("name"), kind, text3, locomotionGraph, meta, text7, zipArchiveEntry.FullName, zipArchiveEntry.Length, text8);
			}
		}
		throw new InvalidDataException("Invalid locomotion package: " + fullPath);
		string Text(string key)
		{
			return meta[key]?.GetValue<string>() ?? throw new InvalidDataException("Missing package field: " + key);
		}
	}

	private static string SafeFile(string root, string relative)
	{
		if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
		{
			throw new InvalidDataException("Expected a relative package path.");
		}
		string fullPath = Path.GetFullPath(Path.Combine(root, relative));
		if (!fullPath.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("A package path escapes its resource.");
		}
		string text = fullPath;
		while (text != null && text.Length >= root.Length)
		{
			if ((File.GetAttributes(text) & FileAttributes.ReparsePoint) != 0)
			{
				throw new InvalidDataException("Package paths cannot use symbolic links.");
			}
			text = Path.GetDirectoryName(text);
		}
		return fullPath;
	}

	private static string ReadJson(string path)
	{
		if (new FileInfo(path).Length > 2097152)
		{
			throw new InvalidDataException("Package JSON exceeds 2 MiB.");
		}
		return File.ReadAllText(path);
	}

	private static bool Digest(string s)
	{
		if (s.Length == 64)
		{
			return s.All((char c) =>
			{
				switch (c)
				{
				case '0':
				case '1':
				case '2':
				case '3':
				case '4':
				case '5':
				case '6':
				case '7':
				case '8':
				case '9':
				case 'a':
				case 'b':
				case 'c':
				case 'd':
				case 'e':
				case 'f':
					return true;
				default:
					return false;
				}
			});
		}
		return false;
	}

	private static string FileHash(string path)
	{
		using FileStream source = File.OpenRead(path);
		return Convert.ToHexStringLower(SHA256.HashData(source));
	}

	private static string CopyHash(Stream input, Stream output, CancellationToken ct)
	{
		using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		byte[] array = new byte[131072];
		int count;
		while ((count = input.Read(array)) > 0)
		{
			ct.ThrowIfCancellationRequested();
			output.Write(array, 0, count);
			incrementalHash.AppendData(array, 0, count);
		}
		return Convert.ToHexStringLower(incrementalHash.GetHashAndReset());
	}

	private static string Quote(string s)
	{
		StringBuilder stringBuilder = new StringBuilder("\"");
		foreach (char c in s)
		{
			if ((c == '"' || c == '\\') ? true : false)
			{
				stringBuilder.Append('\\').Append(c);
			}
			else if (char.IsControl(c))
			{
				StringBuilder stringBuilder2 = stringBuilder.Append('\\');
				int num = c;
				stringBuilder2.Append(num.ToString("D3", CultureInfo.InvariantCulture));
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.Append('"').ToString();
	}
}
