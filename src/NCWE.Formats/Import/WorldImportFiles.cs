// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using NCWE.Core;
using NCWE.Core.Import;
using WolvenKit.Common.FNV1A;
using WolvenKit.Common.Services;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;
using WolvenKit.RED4.Types.Pools;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace NCWE.Formats.Import;

public static class WorldImportFiles
{
	private sealed class Seen
	{
		public readonly HashSet<ulong> Paths = new HashSet<ulong>();

		public readonly HashSet<string> Contents = new HashSet<string>();
	}

	public static readonly ImmutableArray<string> Extensions;

	private const long MaximumSector = 100663296L;

	private const int MaximumFiles = 4000;

	private static readonly JsonDocumentOptions Lenient;

	private static readonly HashSet<string> MeshNodes;

	static WorldImportFiles()
	{
		Extensions = ImmutableCollectionsMarshal.AsImmutableArray(new string[7] { ".json", ".xl", ".yaml", ".yml", ".archive", ".zip", ".streamingsector" });
		Lenient = new JsonDocumentOptions
		{
			AllowTrailingCommas = true,
			CommentHandling = JsonCommentHandling.Skip
		};
		MeshNodes = new HashSet<string>(StringComparer.Ordinal)
		{
			"worldMeshNode", "worldStaticMeshNode", "worldInstancedMeshNode", "worldRotatingMeshNode", "worldDynamicMeshNode", "worldClothMeshNode", "worldInstancedDestructibleMeshNode", "worldPhysicalDestructionNode", "worldBuildingProxyMeshNode", "worldGenericProxyMeshNode",
			"worldTerrainProxyMeshNode", "worldDestructibleEntityProxyMeshNode", "worldDecorationMeshNode", "worldFoliageNode"
		};
		foreach (string item in WorldBuilderReader.Presets.Concat(WorldBuilderReader.Materials))
		{
			CNamePool.AddOrGetHash(item);
		}
	}

	public static WorldImport Read(GameArchiveIndex index, string path, CancellationToken cancellation = default(CancellationToken))
	{
		path = Path.GetFullPath(path);
		if (Directory.Exists(path))
		{
			WorldImport worldImport = new WorldImport(IsWolvenKitProject(path) ? "WolvenKit project" : "mod folder", Path.GetFileName(Path.TrimEndingDirectorySeparator(path)));
			ReadFolder(index, path, worldImport, cancellation);
			return worldImport;
		}
		if (!File.Exists(path))
		{
			throw new FileNotFoundException("The file to import does not exist.", path);
		}
		string name = Path.GetFileNameWithoutExtension(path);
		switch (Path.GetExtension(path).ToLowerInvariant())
		{
		case ".json":
		{
			JsonNode jsonNode = ParseJson(File.ReadAllText(path)) ?? throw new InvalidDataException("The file is empty.");
			if (WorldBuilderReader.Detect(jsonNode) == WorldBuilderReader.FileKind.Unknown && jsonNode["streaming"] is JsonObject)
			{
				WorldImport worldImport5 = new WorldImport("ArchiveXL file", name);
				ArchiveXlReader.Read(jsonNode, worldImport5);
				return worldImport5;
			}
			string folder = Path.GetDirectoryName(path);
			return WorldBuilderReader.Read(jsonNode, Path.GetFileName(path), (string group) =>
			{
				string text2 = SafeName(group) + ".json";
				string[] array3 = new string[3]
				{
					Path.Combine(folder, "..", "objects", text2),
					Path.Combine(folder, text2),
					Path.Combine(folder, "objects", text2)
				};
				foreach (string path3 in array3)
				{
					if (File.Exists(path3))
					{
						return ParseJson(File.ReadAllText(path3));
					}
				}
				return (JsonNode?)null;
			});
		}
		case ".yaml":
		case ".yml":
		case ".xl":
		{
			WorldImport worldImport6 = new WorldImport("ArchiveXL mod", StripArchiveSuffix(name));
			IReadOnlyList<string> readOnlyList = ArchiveXlReader.Read(ParseXl(File.ReadAllText(path)), worldImport6);
			string[] array = (from a in Directory.EnumerateFiles(Path.GetDirectoryName(path), "*.archive")
				where Path.GetFileNameWithoutExtension(a).Equals(StripArchiveSuffix(name), StringComparison.OrdinalIgnoreCase)
				select a).ToArray();
			string[] array2 = array;
			foreach (string path2 in array2)
			{
				ReadArchive(index, path2, worldImport6, cancellation);
			}
			if (readOnlyList.Count != 0 && array.Length == 0)
			{
				worldImport6.Note("The file adds sectors of its own; they are in an .archive that is not beside it under the same name (import that archive, or the mod's folder).");
			}
			return worldImport6;
		}
		case ".archive":
		{
			WorldImport worldImport4 = new WorldImport("ArchiveXL mod", name);
			ReadArchive(index, path, worldImport4, cancellation);
			{
				foreach (string item in Directory.EnumerateFiles(Path.GetDirectoryName(path)).Where((string f) =>
				{
					bool flag;
					switch (Path.GetExtension(f).ToLowerInvariant())
					{
					case ".xl":
					case ".yaml":
					case ".yml":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					return flag && StripArchiveSuffix(Path.GetFileNameWithoutExtension(f)).Equals(name, StringComparison.OrdinalIgnoreCase);
				}))
				{
					ArchiveXlReader.Read(ParseXl(File.ReadAllText(item)), worldImport4);
				}
				return worldImport4;
			}
		}
		case ".streamingsector":
		{
			WorldImport worldImport3 = new WorldImport("sector file", name);
			ReadLooseSector(index, path, worldImport3);
			return worldImport3;
		}
		case ".zip":
		{
			WorldImport worldImport2 = new WorldImport("mod archive (.zip)", name);
			string text = Path.Combine(Path.GetTempPath(), "ncwe-import-" + Guid.NewGuid().ToString("N"));
			try
			{
				Directory.CreateDirectory(text);
				ZipFile.ExtractToDirectory(path, text);
				ReadFolder(index, text, worldImport2, cancellation);
				return worldImport2;
			}
			finally
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
				}
			}
		}
		default:
			throw new NotSupportedException("Import takes a World Builder file (.json), an ArchiveXL mod (.archive, .xl, .zip or its folder) or a sector file (.streamingsector).");
		}
	}

	private static bool IsWolvenKitProject(string folder)
	{
		if (!Directory.Exists(Path.Combine(folder, "source", "archive")))
		{
			return Directory.EnumerateFiles(folder, "*.cpmodproj").Any();
		}
		return true;
	}

	private static void ReadFolder(GameArchiveIndex index, string folder, WorldImport import, CancellationToken cancellation)
	{
		string[] array = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Take(4001).ToArray();
		if (array.Length > 4000)
		{
			throw new InvalidDataException($"The folder holds more than {4000} files: choose the mod's own folder.");
		}
		Array.Sort(array, StringComparer.OrdinalIgnoreCase);
		Seen seen = new Seen();
		int num = 0;
		foreach (string item in array.Where((string f) => Path.GetExtension(f).Equals(".streamingsector", StringComparison.OrdinalIgnoreCase)))
		{
			cancellation.ThrowIfCancellationRequested();
			string text = Path.GetRelativePath(folder, item).ToLowerInvariant();
			InlineArray2<char> buffer = default;
			buffer[0] = Path.DirectorySeparatorChar;
			buffer[1] = Path.AltDirectorySeparatorChar;
			string[] array2 = text.Split(buffer);
			for (int num2 = 0; num2 < array2.Length; num2++)
			{
				seen.Paths.Add(FNV1A64HashAlgorithm.HashString(string.Join('\\', array2[num2..])));
			}
			ReadLooseSector(index, item, import, seen);
			num++;
		}
		foreach (string item2 in array.Where((string f) => Path.GetExtension(f).Equals(".archive", StringComparison.OrdinalIgnoreCase)))
		{
			cancellation.ThrowIfCancellationRequested();
			ReadArchive(index, item2, import, cancellation, seen);
			num++;
		}
		foreach (string item3 in array.Where((string f) =>
		{
			switch (Path.GetExtension(f).ToLowerInvariant())
			{
			case ".xl":
			case ".yaml":
			case ".yml":
				return true;
			default:
				return false;
			}
		}))
		{
			cancellation.ThrowIfCancellationRequested();
			if (ParseXl(File.ReadAllText(item3)) is JsonObject jsonObject && jsonObject["streaming"] is JsonObject)
			{
				ArchiveXlReader.Read(jsonObject, import);
				num++;
			}
		}
		if (num == 0)
		{
			throw new InvalidDataException("No archive, ArchiveXL file or sector was found there.");
		}
	}

	public static JsonNode? ParseJson(string text)
	{
		return JsonNode.Parse(text.TrimStart('\ufeff'), null, Lenient);
	}

	public static JsonNode? ParseXl(string text)
	{
		text = text.TrimStart('\ufeff');
		if (text.TrimStart().StartsWith('{'))
		{
			try
			{
				return JsonNode.Parse(text, null, Lenient);
			}
			catch (JsonException)
			{
			}
		}
		YamlStream yamlStream = new YamlStream();
		try
		{
			yamlStream.Load(new StringReader(text));
		}
		catch (YamlException ex2)
		{
			throw new InvalidDataException("The ArchiveXL file is not valid YAML: " + ex2.Message, ex2);
		}
		if (yamlStream.Documents.Count != 0)
		{
			return Convert(yamlStream.Documents[0].RootNode);
		}
		return null;
	}

	private static JsonNode? Convert(YamlNode node)
	{
		if (!(node is YamlMappingNode { Children: var children }))
		{
			if (!(node is YamlSequenceNode { Children: var children2 }))
			{
				if (node is YamlScalarNode yamlScalarNode)
				{
					return (yamlScalarNode.Value == null) ? null : JsonValue.Create(yamlScalarNode.Value);
				}
				return null;
			}
			return new JsonArray(children2.Select(Convert).ToArray());
		}
		return new JsonObject(from p in children
			where p.Key is YamlScalarNode
			group p by ((YamlScalarNode)p.Key).Value ?? "" into g
			select KeyValuePair.Create(g.Key, Convert(g.Last().Value)));
	}

	private static string StripArchiveSuffix(string name)
	{
		if (!name.EndsWith(".archive", StringComparison.OrdinalIgnoreCase))
		{
			return name;
		}
		return name.Substring(0, name.Length - 8);
	}

	private static string SafeName(string name)
	{
		return string.Concat(name.Select((char c) => (!Path.GetInvalidFileNameChars().Contains(c)) ? c : '_'));
	}

	private static void ReadArchive(GameArchiveIndex index, string path, WorldImport import, CancellationToken cancellation, Seen? seen = null)
	{
		EFileReadErrorCodes eFileReadErrorCodes = new ArchiveReader().ReadArchive(path, new HashService(autoLoad: false), out Archive ar);
		if (eFileReadErrorCodes != EFileReadErrorCodes.NoError || ar == null)
		{
			ar?.Dispose();
			throw new InvalidDataException($"{Path.GetFileName(path)} is not a readable archive ({eFileReadErrorCodes}).");
		}
		using (ar)
		{
			List<(FileEntry, byte[])> list = new List<(FileEntry, byte[])>();
			Dictionary<ulong, string> dictionary = new Dictionary<ulong, string>();
			int num = 0;
			foreach (FileEntry item in from e in ar.Files.Values.OfType<FileEntry>()
				orderby e.Key
				select e)
			{
				cancellation.ThrowIfCancellationRequested();
				if ((long)item.Size > 100663296L)
				{
					num++;
					continue;
				}
				using MemoryStream memoryStream = new MemoryStream();
				try
				{
					item.Extract(memoryStream);
				}
				catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is NotSupportedException) ? true : false)
				{
					num++;
					goto end_IL_00ec;
				}
				byte[] array = memoryStream.ToArray();
				string text = RootClass(array);
				if (!(text == "worldStreamingSector"))
				{
					if (text == "worldStreamingBlock")
					{
						foreach (string item2 in BlockSectors(array))
						{
							dictionary[FNV1A64HashAlgorithm.HashString(item2)] = item2;
						}
					}
					else
					{
						num++;
					}
				}
				else
				{
					list.Add((item, array));
				}
				end_IL_00ec:;
			}
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
			foreach (var (fileEntry, bytes) in list)
			{
				cancellation.ThrowIfCancellationRequested();
				string path2 = dictionary.GetValueOrDefault(fileEntry.Key) ?? $"{fileNameWithoutExtension}\\{fileEntry.Key:x16}.streamingsector";
				if (seen == null || !seen.Paths.Contains(fileEntry.Key))
				{
					ArchiveResource archiveResource = index.Find(fileEntry.Key);
					if ((object)archiveResource != null)
					{
						import.Skip("sectors that replace a game sector whole");
						import.Note("The archive replaces game sectors whole (first: " + archiveResource.Path + "): a replaced sector is not imported, only sectors a mod adds and the changes of its ArchiveXL file are.");
					}
					else
					{
						ReadSector(index, bytes, fileEntry.Key, path2, import, (list.Count > 1) ? Path.GetFileNameWithoutExtension(path2) : null, seen);
					}
				}
			}
			if (list.Count == 0 && num > 0)
			{
				import.Note($"{Path.GetFileName(path)} adds no sector (it holds {num} other files: meshes, textures...).");
			}
		}
	}

	private static void ReadLooseSector(GameArchiveIndex index, string path, WorldImport import, Seen? seen = null)
	{
		byte[] bytes = File.ReadAllBytes(path);
		if (RootClass(bytes) != "worldStreamingSector")
		{
			import.Skip("files that are not sectors");
			return;
		}
		string fileName = Path.GetFileName(path);
		int num = path.Replace('/', '\\').IndexOf("\\source\\archive\\", StringComparison.OrdinalIgnoreCase);
		string text = ((num >= 0) ? path.Replace('/', '\\').Substring(num + 16) : fileName);
		ulong hash = FNV1A64HashAlgorithm.HashString(text);
		ArchiveResource archiveResource = index.Find(hash);
		if ((object)archiveResource != null)
		{
			import.Skip("sectors that replace a game sector whole");
			import.Note(archiveResource.Path + " is one of the game's sectors, replaced whole: it is not imported (only sectors a mod adds are).");
		}
		else
		{
			ReadSector(index, bytes, hash, text, import, Path.GetFileNameWithoutExtension(fileName), seen);
		}
	}

	private static string? RootClass(byte[] bytes)
	{
		if (bytes.Length < 160 || bytes[0] != 67 || bytes[1] != 82 || bytes[2] != 50 || bytes[3] != 87)
		{
			return null;
		}
		try
		{
			using MemoryStream input = new MemoryStream(bytes, writable: false);
			using CR2WReader cR2WReader = new CR2WReader(input);
			if (cR2WReader.ReadFileInfo(out CR2WFileInfo info) != EFileReadErrorCodes.NoError || info == null || info.ExportInfo.Length == 0)
			{
				return null;
			}
			int className = info.ExportInfo[0].className;
			string value;
			return (className < info.NameInfo.Length && info.StringDict.TryGetValue(info.NameInfo[className].offset, out value)) ? value : null;
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is NullReferenceException || ex is IndexOutOfRangeException) ? true : false)
		{
			return null;
		}
	}

	private static CR2WFile? ReadResource(byte[] bytes)
	{
		using MemoryStream input = new MemoryStream(bytes, writable: false);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		CR2WFile file;
		return (cR2WReader.ReadFile(out file) == EFileReadErrorCodes.NoError) ? file : null;
	}

	private static IEnumerable<string> BlockSectors(byte[] bytes)
	{
		using CR2WFile file = ReadResource(bytes);
		if (!(file?.RootChunk is worldStreamingBlock worldStreamingBlock2))
		{
			yield break;
		}
		foreach (worldStreamingSectorDescriptor descriptor in worldStreamingBlock2.Descriptors)
		{
			string resolvedText = descriptor.Data.DepotPath.GetResolvedText();
			if (resolvedText != null && resolvedText.Length > 0)
			{
				yield return resolvedText;
			}
		}
	}

	private static void ReadSector(GameArchiveIndex index, byte[] bytes, ulong hash, string path, WorldImport import, string? folder, Seen? seen = null)
	{
		string text = System.Convert.ToHexString(SHA256.HashData(bytes));
		if (seen != null && !seen.Contents.Add(text))
		{
			return;
		}
		using CR2WFile cR2WFile = ReadResource(bytes);
		RedBaseClass redBaseClass = cR2WFile?.RootChunk;
		worldStreamingSector sector = redBaseClass as worldStreamingSector;
		if (sector == null)
		{
			import.Skip("sectors that could not be read");
			return;
		}
		SectorSnapshot sector2;
		try
		{
			sector2 = index.ConvertForeignSector(cR2WFile, sector, hash, path, text);
		}
		catch (Exception ex) when ((ex is NotSupportedException || ex is InvalidDataException) ? true : false)
		{
			import.Skip("sectors that could not be read");
			import.Note(Path.GetFileName(path) + ": " + ex.Message);
			return;
		}
		WorldImport worldImport = new WorldImport(import.Format, import.Name);
		FromSector(sector2, worldImport, (int node) =>
		{
			if (node >= 0 && node < sector.Nodes.Count && sector.Nodes[node].Chunk is worldEntityNode { EntityTemplate: { DepotPath: var depotPath } } worldEntityNode2)
			{
				string resolvedText = depotPath.GetResolvedText();
				if (resolvedText != null && resolvedText.Length > 0)
				{
					return (resolvedText, worldEntityNode2.AppearanceName.ToString() ?? "");
				}
			}
			return ((string Template, string Appearance)?)null;
		});
		import.Add(worldImport, folder);
	}

	public static void FromSector(SectorSnapshot sector, WorldImport import, Func<int, (string Template, string Appearance)?>? entityOf = null)
	{
		if (sector.RangeStarts.Length > 1)
		{
			import.Note("The mod's sectors have variants (states a quest switches): their nodes are imported as plain objects.");
		}
		foreach (SourcePlacement placement in sector.Placements)
		{
			string nodeType = placement.Source.NodeType;
			string name = (string.IsNullOrWhiteSpace(placement.Name) ? nodeType : placement.Name);
			if (placement.ProxyOwner != 0L || nodeType == "worldEntityProxyMeshNode")
			{
				import.Skip("distant stand-ins of entities");
				continue;
			}
			EntityInfo entity = placement.Entity;
			if ((object)entity != null)
			{
				if (nodeType == "worldDeviceNode")
				{
					import.Note("Devices are imported as plain entities: their connections to other devices are not kept.");
				}
				List<ImportedObject> objects = import.Objects;
				DoorSettings door = entity.Door;
				ImportedObject importedObject =  new ImportedObject(ImportedKind.Entity, name, placement.Transform)
				{
					Resource = entity.Template,
					Appearance = (string.IsNullOrEmpty(entity.Appearance) ? "default" : entity.Appearance),
					Properties = (((object)door != null) ? new ElementProperties(ElementKind.Door)
				{
					Resource = entity.Template,
					Appearance = entity.Appearance,
					Door = door
				} : null)
				};
				objects.Add(importedObject);
				continue;
			}
			bool flag = (object)placement.Entity == null;
			if (flag)
			{
				bool flag2 = ((nodeType == "worldEntityNode" || nodeType == "worldDeviceNode") ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				(string, string)? tuple = entityOf?.Invoke(placement.Source.NodeIndex);
				if (tuple.HasValue)
				{
					(string, string) valueOrDefault = tuple.GetValueOrDefault();
					if (nodeType == "worldDeviceNode")
					{
						import.Note("Devices are imported as plain entities: their connections to other devices are not kept.");
					}
					List<ImportedObject> objects2 = import.Objects;
					string item = valueOrDefault.Item2;
					ImportedObject importedObject2 =  new ImportedObject(ImportedKind.Entity, name, placement.Transform)
					{
						Resource = valueOrDefault.Item1,
						Appearance = ((item != null && item.Length > 0 && !(item == "None")) ? valueOrDefault.Item2 : "default")
					};
					objects2.Add(importedObject2);
					continue;
				}
			}
			if (nodeType == "worldCollisionNode")
			{
				continue;
			}
			ElementProperties element = placement.Element;
			if ((object)element != null && element.Kind == ElementKind.Occluder && (object)placement.Mesh != null)
			{
				MeshOccluder occluder = new MeshOccluder(MeshOccluder.Types.Contains(element.OccluderType) ? element.OccluderType : "Default", Math.Clamp(element.AutohideScale, 0, 255));
				foreach (PlacementTransform item2 in placement.InstanceOffsets.IsDefaultOrEmpty ? ImmutableCollectionsMarshal.AsImmutableArray(new PlacementTransform[1] { PlacementTransform.Identity }) : placement.InstanceOffsets)
				{
					import.Objects.Add(new ImportedObject(ImportedKind.Occluder, name, placement.InstanceOffsets.IsDefaultOrEmpty ? placement.Transform : placement.Transform.Apply(item2))
					{
						Resource = placement.Mesh.Path,
						Occluder = occluder
					});
				}
				continue;
			}
			ElementProperties element2 = placement.Element;
			if ((object)element2 != null)
			{
				switch (element2.Kind)
				{
				case ElementKind.Light:
					import.Objects.Add(new ImportedObject(ImportedKind.Light, name, placement.Transform)
					{
						Properties = element2
					});
					break;
				case ElementKind.Decal:
					import.Objects.Add(new ImportedObject(ImportedKind.Decal, name, placement.Transform)
					{
						Resource = element2.Resource,
						Properties = element2
					});
					break;
				case ElementKind.Particle:
					import.Objects.Add(new ImportedObject(ImportedKind.Particle, name, placement.Transform)
					{
						Resource = element2.Resource
					});
					break;
				case ElementKind.Effect:
					import.Objects.Add(new ImportedObject(ImportedKind.Effect, name, placement.Transform)
					{
						Resource = element2.Resource
					});
					break;
				case ElementKind.Zone:
					import.Skip(nodeType);
					break;
				default:
					import.Skip("sound emitters");
					import.Note("Sound emitters are not imported: in Studio a game sound is placed by copying one of the game's emitters.");
					break;
				}
				continue;
			}
			if ((object)placement.Mesh == null || (placement.Support == PlacementSupport.Unsupported && !MeshNodes.Contains(nodeType)))
			{
				import.Skip(nodeType);
				continue;
			}
			if (placement.OccluderNode)
			{
				foreach (PlacementTransform item3 in placement.InstanceOffsets.IsDefaultOrEmpty ? ImmutableCollectionsMarshal.AsImmutableArray(new PlacementTransform[1] { PlacementTransform.Identity }) : placement.InstanceOffsets)
				{
					import.Objects.Add(new ImportedObject(ImportedKind.Occluder, name, placement.InstanceOffsets.IsDefaultOrEmpty ? placement.Transform : placement.Transform.Apply(item3))
					{
						Resource = placement.Mesh.Path,
						Occluder = (placement.Occluder ?? new MeshOccluder("Default"))
					});
				}
				continue;
			}
			if (!placement.Deformation.IsDefaultOrEmpty)
			{
				import.Skip("bent meshes (road pieces, cables)");
				continue;
			}
			if (!MeshNodes.Contains(nodeType))
			{
				import.Skip(nodeType);
				continue;
			}
			switch (nodeType)
			{
			case "worldMeshNode":
			case "worldStaticMeshNode":
			case "worldInstancedMeshNode":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				import.Note("Meshes of other node kinds (destructible, rotating, cloth, proxies, plants) are imported as static meshes.");
			}
			MeshOccluder occluder2 = placement.Occluder;
			MeshOccluder occluder3 = (((object)occluder2 != null && !(occluder2.Type == "Default")) ? occluder2 : null);
			if (placement.InstanceOffsets.IsDefaultOrEmpty)
			{
				import.Objects.Add(new ImportedObject(ImportedKind.Mesh, name, placement.Transform)
				{
					Resource = placement.Mesh.Path,
					Appearance = placement.Mesh.Appearance,
					Occluder = occluder3
				});
				continue;
			}
			foreach (PlacementTransform instanceOffset in placement.InstanceOffsets)
			{
				import.Objects.Add(new ImportedObject(ImportedKind.Mesh, name, placement.Transform.Apply(instanceOffset))
				{
					Resource = placement.Mesh.Path,
					Appearance = placement.Mesh.Appearance,
					Occluder = occluder3
				});
			}
		}
		foreach (CollisionActorRecord collisionActor in sector.CollisionActors)
		{
			if (!collisionActor.Shapes.IsDefaultOrEmpty)
			{
				string text = ((collisionActor.ActorCount <= 1) ? collisionActor.Node : $"{collisionActor.Node} / {collisionActor.ActorIndex}");
				import.Objects.Add(new ImportedObject(ImportedKind.Collision, (text.Length > 0) ? text : "Collision", collisionActor.Transform)
				{
					Shapes = collisionActor.Shapes,
					CookedSector = collisionActor.CookedSector
				});
			}
		}
	}
}
