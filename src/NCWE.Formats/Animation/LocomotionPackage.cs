// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using NCWE.Core.Animation;
using NCWE.Core.Animation.Locomotion;
using NCWE.Formats.CustomMeshes;
using WolvenKit.Common.Conversion;
using WolvenKit.Common.FNV1A;
using WolvenKit.Common.Services;
using WolvenKit.Core.Interfaces;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.CR2W.JSON;

namespace NCWE.Formats.Animation;

public static class LocomotionPackage
{
	private static readonly string[] Templates = new string[4] { "player_proxy_ma_mobility", "player_proxy_wa_female", "player_proxy_ma_mobility_mirror", "player_proxy_wa_female_mirror" };

	private static readonly JsonSerializerOptions PackageJson = new JsonSerializerOptions
	{
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	public static string ArchivePath(string gameDirectory)
	{
		InlineArray5<string> buffer = default;
		buffer[0] = gameDirectory;
		buffer[1] = "archive";
		buffer[2] = "pc";
		buffer[3] = "mod";
		buffer[4] = "Open77Mirror.archive";
		return Path.Combine(buffer);
	}

	public static LocomotionPackageResult Export(GameArchiveIndex index, string gameDirectory, LocomotionGraph graph, IReadOnlyDictionary<string, (RigAnimation Male, RigAnimation Female)> clips, string outputDirectory, IProgress<string>? progress, CancellationToken ct)
	{
		string text = ArchivePath(gameDirectory);
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("Install the Open77 client before exporting a locomotion package (Open77Mirror.archive is missing).", text);
		}
		if (graph.Clips.Length == 0)
		{
			throw new InvalidDataException("A locomotion package needs at least one clip.");
		}
		LocomotionClip[] clips2 = graph.Clips;
		foreach (LocomotionClip locomotionClip in clips2)
		{
			if (!clips.TryGetValue(locomotionClip.Id, out (RigAnimation, RigAnimation) value))
			{
				throw new InvalidDataException("The clip " + locomotionClip.Id + " has no animation.");
			}
			if (value.Item1.Rig.Body != AnimBody.Male || value.Item2.Rig.Body != AnimBody.Female)
			{
				throw new InvalidDataException("The clip " + locomotionClip.Id + " needs one animation on each body.");
			}
		}
		graph = graph with
		{
			Clips = graph.Clips.Select((LocomotionClip c) => c with
			{
				Duration = Math.Round(clips[c.Id].Male.Duration, 6),
				Animation = "open77__" + graph.Id + "_" + c.Id
			}).ToArray()
		};
		graph.RequireValid();
		string[] names = graph.Clips.Select((LocomotionClip c) => "open77__" + graph.Id + "_" + c.Id).ToArray();
		if (names.Any((string n) => n.Length > 128))
		{
			throw new InvalidDataException("The style's id and a clip's id together exceed the game's 128-character animation name.");
		}
		string text2 = "open77_locomotion_" + graph.Id;
		string text3 = Path.Combine(outputDirectory, text2);
		if (Directory.Exists(text3) || File.Exists(text3))
		{
			throw new IOException("The package folder already exists: " + text3);
		}
		Directory.CreateDirectory(outputDirectory);
		Dictionary<(string, string), byte[]> dictionary = new Dictionary<(string, string), byte[]>();
		clips2 = graph.Clips;
		foreach (LocomotionClip locomotionClip2 in clips2)
		{
			(string, RigAnimation)[] array = new (string, RigAnimation)[2]
			{
				("ma", clips[locomotionClip2.Id].Male),
				("wa", clips[locomotionClip2.Id].Female)
			};
			for (int num = 0; num < array.Length; num++)
			{
				var (text4, animation) = array[num];
				ct.ThrowIfCancellationRequested();
				progress?.Report($"Cooking {locomotionClip2.Id} ({((text4 == "ma") ? "male" : "female")})");
				dictionary[(locomotionClip2.Id, text4)] = AnimsCooker.Cook(index, animation, "open77__" + graph.Id + "_" + locomotionClip2.Id, ct).Bytes;
			}
		}
		string text5 = graph.ToJson();
		string text6 = Sha(File.ReadAllBytes(text));
		string text7 = Sha(Encoding.UTF8.GetBytes(string.Concat("open77.locomotion-compiler/2", text6, text5, string.Concat(dictionary.OrderBy((KeyValuePair<(string Clip, string Family), byte[]> kv) => kv.Key.Clip, StringComparer.Ordinal).ThenBy((KeyValuePair<(string Clip, string Family), byte[]> kv) => kv.Key.Family, StringComparer.Ordinal).Select((KeyValuePair<(string Clip, string Family), byte[]> kv) => Sha(kv.Value))))));
		string depotRoot = "open77\\locomotion\\" + graph.Id + "\\" + text7.Substring(0, 12);
		string text8 = "Open77Locomotion_" + graph.Id + "_" + text7.Substring(0, 12);
		List<CookedFile> list = new List<CookedFile>();
		foreach (var (tuple3, array3) in dictionary)
		{
			string item = tuple3.Item1;
			string item2 = tuple3.Item2;
			byte[] bytes = array3;
			list.Add(new CookedFile(depotRoot + "\\" + item2 + "\\" + item + ".anims", bytes));
		}
		List<object> list2 = new List<object>();
		List<string> list3 = new List<string>();
		HashService hashService = new HashService(autoLoad: false);
		OodleBootstrap.LoadFromGame(gameDirectory);
		EFileReadErrorCodes eFileReadErrorCodes = new ArchiveReader().ReadArchive(text, hashService, out Archive ar);
		if (eFileReadErrorCodes != EFileReadErrorCodes.NoError || ar == null)
		{
			throw new InvalidDataException("Open77Mirror.archive could not be read: " + eFileReadErrorCodes);
		}
		using (ar)
		{
			for (int num2 = 0; num2 < Templates.Length; num2++)
			{
				ct.ThrowIfCancellationRequested();
				string text9 = ((num2 % 2 == 0) ? "Male" : "Female");
				string family = ((num2 % 2 == 0) ? "ma" : "wa");
				string text10 = ((num2 < 2) ? "native" : "mirror");
				progress?.Report($"Building the {text9.ToLowerInvariant()} {text10} proxy");
				JsonObject jsonObject = Serialize(Extract(ar, "cyberm\\entities\\" + Templates[num2] + ".ent"));
				string depot = NativeGraph.GraphPath(jsonObject);
				JsonObject document = Serialize(Extract(ar, depot));
				int addedNodes = NativeGraph.Graft(document, names);
				string text11 = depotRoot + "\\" + family + "\\" + text10;
				string graphDepot = text11 + ".animgraph";
				string text12 = text11 + ".ent";
				string[] bankPaths = graph.Clips.Select((LocomotionClip c) => depotRoot + "\\" + family + "\\" + c.Id + ".anims").ToArray();
				NativeGraph.Mount(jsonObject, graphDepot, bankPaths);
				byte[] bytes2 = Deserialize(document);
				byte[] bytes3 = Deserialize(jsonObject);
				NativeGraph.Validate(Serialize(bytes2), names);
				JsonObject[] array4 = (from n in NativeGraph.Walk(Serialize(bytes3))
					where NativeGraph.Text(n["$type"]) == "entAnimatedComponent" && NativeGraph.Text(n["name"]?["$value"]) == "root"
					select n).ToArray();
				if (array4.Length != 2 || array4.Any((JsonObject n) => NativeGraph.Depot(NativeGraph.Text(n["graph"]?["DepotPath"]?["$value"])) != graphDepot || NativeGraph.Text(n["animations"]?["hash"]) != NativeGraph.AnimationSetupHash(n["animations"]["gameplay"].AsArray()) || bankPaths.Any((string b) => !n["animations"]["gameplay"].AsArray().Any((JsonNode e) => NativeGraph.Depot(NativeGraph.Text(e?["animSet"]?["DepotPath"]?["$value"])) == b && e?["variableNames"] is JsonArray { Count: 0 } && e != null && e["priority"]?.GetValue<int>() == 200))))
				{
					throw new InvalidDataException("The cooked proxy does not keep the graph and the animation mounts asked for.");
				}
				list.Add(new CookedFile(graphDepot, bytes2));
				list.Add(new CookedFile(text12, bytes3));
				list2.Add(new
				{
					gender = text9,
					mode = text10,
					entity = text12,
					graph = graphDepot,
					addedNodes = addedNodes,
					entitySha256 = Sha(bytes3),
					graphSha256 = Sha(bytes2)
				});
				list3.Add(text9 + " / " + text10);
			}
		}
		progress?.Report("Packing " + text8);
		string path = Path.Combine(text3, "build");
		string text13 = Path.Combine(path, text8);
		if (Directory.Exists(text13))
		{
			Directory.Delete(text13, recursive: true);
		}
		Directory.CreateDirectory(text13);
		string text14 = Path.Combine(path, text8 + ".archive");
		if (File.Exists(text14))
		{
			File.Delete(text14);
		}
		WorldResourceWriter.Pack(gameDirectory, new GeneratedWorld("", Array.Empty<GeneratedResource>(), Array.Empty<AuthoredResourceLocation>()), text13, text14, ct, list);
		byte[] bytes4 = File.ReadAllBytes(text14);
		Directory.Delete(text13, recursive: true);
		Directory.CreateDirectory(Path.Combine(text3, "dist"));
		string text15 = Path.Combine(text3, "dist", text8 + ".zip");
		using (ZipArchive destination = ZipFile.Open(text15, ZipArchiveMode.Create))
		{
			destination.CreateEntryFromFile(text14, "archive/pc/mod/" + text8 + ".archive", CompressionLevel.Optimal);
		}
		File.WriteAllText(Path.Combine(text3, "graph.locomotion.json"), text5);
		var value2 = new
		{
			schema = "open77.locomotion-package/1",
			id = graph.Id,
			name = graph.Name,
			revision = text7,
			graph = "graph.locomotion.json",
			channelPrefix = "open77Locomotion",
			sampleSlots = 8,
			clips = graph.Clips.Select((LocomotionClip c, int num3) => new
			{
				id = c.Id,
				selector = num3,
				animation = names[num3],
				duration = c.Duration
			}),
			variants = list2,
			archive = "dist/" + Path.GetFileName(text15),
			archiveSha256 = Sha(bytes4),
			zipSha256 = Sha(File.ReadAllBytes(text15)),
			sourceArchiveSha256 = text6
		};
		File.WriteAllText(Path.Combine(text3, "package.json"), JsonSerializer.Serialize(value2, PackageJson));
		WriteResource(text3, graph.Id, Path.GetFileName(text15));
		File.WriteAllText(Path.Combine(path, "package-receipt.json"), JsonSerializer.Serialize(new
		{
			schema = "open77.locomotion-package-validation/1",
			nativeAssetsValidated = true,
			runtimeValidated = false,
			style = graph.Id,
			revision = text7,
			assets = list.Count,
			sourceArchiveSha256 = text6,
			archiveSha256 = Sha(bytes4),
			variants = list2
		}, PackageJson));
		progress?.Report("Package ready: " + text3);
		return new LocomotionPackageResult(text3, text2, text7, text14, Sha(bytes4), text15, graph.Clips.Length, list.Count, list3);
	}

	public static string WriteAnims(GameArchiveIndex index, RigAnimation a, string name, string folder)
	{
		CookedAnims cookedAnims = AnimsCooker.Cook(index, a, name);
		Directory.CreateDirectory(folder);
		string text = Path.Combine(folder, name + ".anims");
		File.WriteAllBytes(text, cookedAnims.Bytes);
		File.WriteAllText(text + ".validation.json", JsonSerializer.Serialize(new
		{
			passed = true,
			rig = cookedAnims.Rig,
			rigPath = a.Rig.DepotPath,
			animation = name,
			jointCount = cookedAnims.Joints,
			duration = cookedAnims.Duration,
			positionError = cookedAnims.PositionError,
			rotationError = cookedAnims.RotationError,
			sha256 = Sha(cookedAnims.Bytes)
		}, PackageJson));
		return text;
	}

	public static void WriteResource(string resourceDirectory, string id, string zipName)
	{
		if (!LocomotionGraph.IsIdentifier(id) || Path.GetFileName(zipName) != zipName || !zipName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || zipName.Any((char c) =>
		{
			bool flag = char.IsAsciiLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '.' || c == '_') ? true : false);
				flag = flag2;
			}
			return !flag;
		}))
		{
			throw new InvalidDataException("Invalid locomotion resource name.");
		}
		string[] array = new string[3]
		{
			"package.json",
			"graph.locomotion.json",
			"dist/" + zipName
		};
		foreach (string text in array)
		{
			if (!File.Exists(Path.Combine(resourceDirectory, text)))
			{
				throw new InvalidDataException("Missing package file: " + text);
			}
		}
		File.WriteAllText(Path.Combine(resourceDirectory, "open77.lua"), $"resource 'open77_locomotion_{id}'\r\nversion '1.0.0'\r\ndescription 'Custom locomotion exported by NCWE Studio'\r\nshared_script 'register.lua'\r\nfiles {{ 'package.json', 'graph.locomotion.json' }}\r\npreload_mod 'dist/{zipName}'\r\npermissions {{ 'locomotion.register' }}" + "\n");
		File.WriteAllText(Path.Combine(resourceDirectory, "register.lua"), "local style, reason = Open77.locomotion.register('package.json')\r\nassert(style, 'Locomotion package registration failed: ' .. tostring(reason))\n");
		File.WriteAllText(Path.Combine(resourceDirectory, "README.txt"), $"{id} - Open77 custom locomotion (made with NCWE Studio)\r\n\r\nExtract this resource into your server's resources directory and ensure\r\nopen77_locomotion_{id}. The launcher installs its preload archive before\r\nstarting Cyberpunk. Already running clients must restart after installation.\r\n\r\nIn the resource that controls player styles, declare:\r\n  dependency 'open77_locomotion_{id}'\r\n  permissions {{ 'locomotion.control', 'locomotion.read' }}\r\n\r\nServer Lua:\r\n  local ok, reason = Open77.locomotion.set(playerId, '{id}')\r\n  local selected = Open77.locomotion.get(playerId)\r\n  Open77.locomotion.reset(playerId)\r\n\r\nPlay one of the package's clips (after set):\r\n  local ok, handle = Open77.locomotion.playClip(playerId, '<clip id>', {{ speed = 1.0, blendInMs = 80, blendOutMs = 120 }})\r\n  Open77.locomotion.stopClip(playerId, handle)\r\n\r\nset also accepts {{ durationMs = 60000, resetOnDeath = true }}.\r\nThe assigning resource owns the selection and releases it on stop.\r\nNative movement, collision and gameplay remain authoritative. The graph\r\ndrives presentation bodies (remote players and local third-person view).\r\nVehicle/workspot, airborne, traversal, swimming and combat poses retain\r\nnative ownership. A missing/unregistered package keeps the native gait.\r\n\r\nBuilt-in parameters: speed (m/s), directionX/directionY (unit direction\r\nin the rendered body basis), grounded, crouched and sprinting. mounted\r\nremains false while custom locomotion is active. Other parameters keep\r\ntheir authored defaults.\r\n\r\nThe export validates native asset structure and archive round trips.\r\nTest your clips on both bodies in game before distributing.\r\nAn Open77 client and server with locomotion package v1 support are required." + "\n");
	}

	private static byte[] Extract(Archive archive, string depot)
	{
		ulong key = FNV1A64HashAlgorithm.HashString(NativeGraph.Depot(depot));
		if (!archive.Files.TryGetValue(key, out IGameFile value))
		{
			throw new InvalidDataException("The installed Open77 archive has no " + depot + ".");
		}
		using MemoryStream memoryStream = new MemoryStream();
		value.Extract(memoryStream);
		return memoryStream.ToArray();
	}

	public static JsonObject Serialize(byte[] bytes)
	{
		using CR2WFile cr2w = CustomCr2w.Read(bytes);
		string json = RedJsonSerializer.Serialize(new RedFileDto(cr2w));
		JsonDocumentOptions documentOptions = new JsonDocumentOptions
		{
			MaxDepth = 4096
		};
		return JsonNode.Parse(json, null, documentOptions).AsObject();
	}

	public static byte[] Deserialize(JsonObject document)
	{
		CR2WFile file = (RedJsonSerializer.Deserialize<RedFileDto>(document.ToJsonString(NativeGraph.JsonOptions)) ?? throw new InvalidDataException("A native resource could not be rebuilt.")).Data ?? throw new InvalidDataException("A native resource has no data.");
		using MemoryStream memoryStream = new MemoryStream();
		using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			cR2WWriter.WriteFile(file);
		}
		return memoryStream.ToArray();
	}

	private static string Sha(byte[] bytes)
	{
		return Convert.ToHexStringLower(SHA256.HashData(bytes));
	}
}
