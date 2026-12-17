// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using NCWE.Core;
using NCWE.Formats.CustomDecals;
using NCWE.Formats.CustomMeshes;
using NCWE.Formats.CustomSounds;

namespace NCWE.Formats;

public static class ProjectPackage
{
	public const string ContentType = "application/vnd.ncwe.project+zip";

	public const string ProjectEntry = "project.ncwe.json";

	public const long MaxUnpackedBytes = 2147483648L;

	public const int MaxEntries = 20000;

	public static bool IsPackage(ReadOnlySpan<byte> content)
	{
		if (content.Length >= 4 && content[0] == 80 && content[1] == 75 && content[2] == 3)
		{
			return content[3] == 4;
		}
		return false;
	}

	public static IReadOnlySet<string> MeshesUsed(ProjectData project)
	{
		return project.Changes.Added.Values.Select((AuthoredPlacement a) => CustomMeshPaths.IdOf(a.Mesh.Path)).OfType<string>().Where(CustomMeshPaths.IsValidId)
			.ToHashSet(StringComparer.OrdinalIgnoreCase);
	}

	public static IReadOnlySet<string> SoundsUsed(ProjectData project)
	{
		return project.Changes.Elements.Values.Select((AuthoredElement e) => e.Properties.Audio?.Sound).OfType<string>().Where(CustomMeshPaths.IsValidId)
			.ToHashSet(StringComparer.OrdinalIgnoreCase);
	}

	public static IReadOnlySet<string> DecalsUsed(ProjectData project)
	{
		return (from e in project.Changes.Elements.Values
			where e.Properties.Kind == ElementKind.Decal
			select CustomDecalPaths.IdOf(e.Properties.Resource)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
	}

	public static (IReadOnlyList<string> Meshes, IReadOnlyList<string> Sounds) Missing(ProjectData project, CustomMeshLibrary meshes, CustomSoundLibrary sounds)
	{
		return (Meshes: (from id in MeshesUsed(project)
			where (object)meshes.Get(id) == null
			select id).ToList(), Sounds: (from id in SoundsUsed(project)
			where (object)sounds.Get(id) == null
			select id).ToList());
	}

	public static IReadOnlyList<string> MissingDecals(ProjectData project, CustomDecalLibrary decals)
	{
		return (from id in DecalsUsed(project)
			where (object)decals.Get(id) == null
			select id).ToList();
	}

	public static byte[] Pack(ProjectData project, CustomMeshLibrary meshes, CustomSoundLibrary sounds, MaterialStore? materials = null, CustomDecalLibrary? decals = null)
	{
		EditorDocument.ValidateProject(project);
		using MemoryStream memoryStream = new MemoryStream();
		using (ZipArchive zipArchive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
		{
			using (Stream utf8Json = zipArchive.CreateEntry("project.ncwe.json", CompressionLevel.Optimal).Open())
			{
				JsonSerializer.Serialize(utf8Json, project, ProjectStorage.JsonOptions);
			}
			foreach (string item in MeshesUsed(project).Order(StringComparer.Ordinal))
			{
				if ((object)meshes.Get(item) == null)
				{
					continue;
				}
				string path = meshes.Folder(item);
				string[] array = new string[3] { "custom.json", "geometry.bin", "thumbnail.png" };
				foreach (string text in array)
				{
					AddFile(zipArchive, Path.Combine(path, text), "meshes/" + item + "/" + text, (!(text == "geometry.bin")) ? CompressionLevel.Fastest : CompressionLevel.Optimal);
				}
				string text2 = meshes.TexturesFolder(item);
				if (!Directory.Exists(text2))
				{
					continue;
				}
				foreach (string item2 in Directory.EnumerateFiles(text2, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
				{
					AddFile(zipArchive, item2, "meshes/" + item + "/textures/" + Path.GetRelativePath(text2, item2).Replace('\\', '/'), CompressionLevel.Fastest);
				}
			}
			foreach (string item3 in SoundsUsed(project).Order(StringComparer.Ordinal))
			{
				CustomSoundInfo customSoundInfo = sounds.Get(item3);
				if ((object)customSoundInfo != null)
				{
					AddFile(zipArchive, Path.Combine(sounds.Folder(item3), "sound.json"), "sounds/" + item3 + "/sound.json", CompressionLevel.Optimal);
					AddFile(zipArchive, sounds.FilePath(customSoundInfo), "sounds/" + item3 + "/" + customSoundInfo.File, CompressionLevel.NoCompression);
				}
			}
			if (decals != null)
			{
				foreach (string item4 in DecalsUsed(project).Order(StringComparer.Ordinal))
				{
					CustomDecalInfo customDecalInfo = decals.Get(item4);
					if ((object)customDecalInfo != null)
					{
						AddFile(zipArchive, Path.Combine(decals.Folder(item4), "decal.json"), "decals/" + item4 + "/decal.json", CompressionLevel.Optimal);
						AddFile(zipArchive, decals.ImagePath(customDecalInfo), "decals/" + item4 + "/" + customDecalInfo.File, CompressionLevel.NoCompression);
						AddFile(zipArchive, decals.ThumbnailPath(item4), "decals/" + item4 + "/thumbnail.png", CompressionLevel.NoCompression);
					}
				}
			}
			if (materials != null)
			{
				ImmutableDictionary<string, ProjectMaterial> materials2 = project.Changes.Materials;
				if (materials2 != null && materials2.Count > 0)
				{
					foreach (string item5 in MaterialStore.TexturesOf(materials2.Values.Select((ProjectMaterial m) => m.Material)).Order(StringComparer.Ordinal))
					{
						string text3 = materials.TexturePath(item5);
						if (text3 != null)
						{
							AddFile(zipArchive, text3, "materials/" + item5, CompressionLevel.Fastest);
						}
					}
				}
			}
		}
		return memoryStream.ToArray();
	}

	private static void AddFile(ZipArchive zip, string path, string name, CompressionLevel level)
	{
		if (File.Exists(path))
		{
			zip.CreateEntryFromFile(path, name, level);
		}
	}

	public static (ProjectData Project, PackageInstall Installed) Unpack(byte[] content, CustomMeshLibrary meshes, CustomSoundLibrary sounds, MaterialStore? materials = null, CustomDecalLibrary? decals = null)
	{
		if (!IsPackage(content))
		{
			return (Project: ReadProject(content), Installed: PackageInstall.None);
		}
		using ZipArchive zipArchive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
		if (zipArchive.Entries.Count > 20000)
		{
			throw new InvalidDataException("This project package holds too many files.");
		}
		long num = 0L;
		foreach (ZipArchiveEntry entry in zipArchive.Entries)
		{
			num += entry.Length;
			if (entry.Length < 0 || num > 2147483648u)
			{
				throw new InvalidDataException("This project package is too large once unpacked.");
			}
		}
		ProjectData item;
		using (Stream stream = (zipArchive.GetEntry("project.ncwe.json") ?? throw new InvalidDataException("This package holds no project.")).Open())
		{
			item = ReadProject(stream);
		}
		IEnumerable<IGrouping<(string Kind, string Id), (ZipArchiveEntry Entry, string[] Parts)>> enumerable = from x in (from e in zipArchive.Entries
				where e.FullName.Length > 0 && !e.FullName.EndsWith('/')
				select (Entry: e, Parts: e.FullName.Split('/'))).Where(((ZipArchiveEntry Entry, string[] Parts) x) =>
			{
				bool flag = x.Parts.Length >= 3;
				if (flag)
				{
					bool flag2;
					switch (x.Parts[0])
					{
					case "meshes":
					case "sounds":
					case "decals":
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				return flag && CustomMeshPaths.IsValidId(x.Parts[1]);
			})
			group x by (Kind: x.Parts[0], Id: x.Parts[1]);
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		foreach (IGrouping<(string, string), (ZipArchiveEntry, string[])> item3 in enumerable)
		{
			Dictionary<string, ZipArchiveEntry> files = item3.ToDictionary(((ZipArchiveEntry Entry, string[] Parts) x) => string.Join('/', x.Parts[2..]), ((ZipArchiveEntry Entry, string[] Parts) x) => x.Entry, StringComparer.Ordinal);
			string item2 = item3.Key.Item1;
			if (!(item2 == "meshes"))
			{
				if (item2 == "sounds")
				{
					if (InstallSound(item3.Key.Item2, files, sounds))
					{
						list2.Add(item3.Key.Item2);
					}
				}
				else if (decals != null && InstallDecal(item3.Key.Item2, files, decals))
				{
					list3.Add(item3.Key.Item2);
				}
			}
			else if (InstallMesh(item3.Key.Item2, files, meshes))
			{
				list.Add(item3.Key.Item2);
			}
		}
		if (list.Count > 0)
		{
			meshes.Reload();
		}
		if (list2.Count > 0)
		{
			sounds.Reload();
		}
		if (list3.Count > 0)
		{
			decals.Reload();
		}
		if (materials != null)
		{
			foreach (ZipArchiveEntry item4 in zipArchive.Entries.Where((ZipArchiveEntry e) => e.FullName.StartsWith("materials/", StringComparison.Ordinal)))
			{
				string name = item4.FullName.Substring("materials/".Length);
				if (MaterialStore.IsTextureName(name) && materials.TexturePath(name) == null)
				{
					using Stream content2 = item4.Open();
					materials.InstallTexture(name, content2);
				}
			}
		}
		return (Project: item, Installed: new PackageInstall(list, list2)
		{
			Decals = list3
		});
	}

	private static ProjectData ReadProject(byte[] content)
	{
		using MemoryStream stream = new MemoryStream(content, writable: false);
		return ReadProject(stream);
	}

	private static ProjectData ReadProject(Stream stream)
	{
		ProjectData projectData;
		try
		{
			projectData = JsonSerializer.Deserialize<ProjectData>(stream, ProjectStorage.JsonOptions) ?? throw new InvalidDataException("Empty project.");
		}
		catch (JsonException ex)
		{
			throw new InvalidDataException("Not an NCWE project: " + ex.Message, ex);
		}
		EditorDocument.ValidateProject(projectData);
		return projectData;
	}

	private static bool InstallMesh(string id, Dictionary<string, ZipArchiveEntry> files, CustomMeshLibrary library)
	{
		if (!files.TryGetValue("custom.json", out ZipArchiveEntry value) || !files.ContainsKey("geometry.bin"))
		{
			return false;
		}
		var (a, num, _) = ReadInfo(value);
		if (!string.Equals(a, id, StringComparison.Ordinal))
		{
			return false;
		}
		CustomMeshInfo customMeshInfo = library.Get(id);
		if ((object)customMeshInfo != null && customMeshInfo.Version >= num)
		{
			return false;
		}
		string folder = library.Folder(id);
		List<KeyValuePair<string, ZipArchiveEntry>> files2 = files.Where((KeyValuePair<string, ZipArchiveEntry> f) =>
		{
			bool flag;
			switch (f.Key)
			{
			case "custom.json":
			case "geometry.bin":
			case "thumbnail.png":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return flag || (f.Key.StartsWith("textures/", StringComparison.Ordinal) && SafeRelative(f.Key));
		}).ToList();
		Extract(folder, files2, "custom.json");
		return true;
	}

	private static bool InstallSound(string id, Dictionary<string, ZipArchiveEntry> files, CustomSoundLibrary library)
	{
		if (!files.TryGetValue("sound.json", out ZipArchiveEntry value))
		{
			return false;
		}
		(string? Id, int Version, string? File) tuple = ReadInfo(value);
		string item = tuple.Id;
		int item2 = tuple.Version;
		string item3 = tuple.File;
		bool flag = !string.Equals(item, id, StringComparison.Ordinal);
		if (!flag)
		{
			bool flag2 = ((item3 == "sound.mp3" || item3 == "sound.wav") ? true : false);
			flag = !flag2;
		}
		if (flag || !files.TryGetValue(item3, out ZipArchiveEntry value2))
		{
			return false;
		}
		CustomSoundInfo customSoundInfo = library.Get(id);
		if ((object)customSoundInfo != null && customSoundInfo.Version >= item2)
		{
			return false;
		}
		Extract(library.Folder(id), new _003C_003Ez__ReadOnlyArray<KeyValuePair<string, ZipArchiveEntry>>(new KeyValuePair<string, ZipArchiveEntry>[2]
		{
			new KeyValuePair<string, ZipArchiveEntry>("sound.json", value),
			new KeyValuePair<string, ZipArchiveEntry>(item3, value2)
		}), "sound.json");
		return true;
	}

	private static bool InstallDecal(string id, Dictionary<string, ZipArchiveEntry> files, CustomDecalLibrary library)
	{
		if (!files.TryGetValue("decal.json", out ZipArchiveEntry value))
		{
			return false;
		}
		var (a, num, text) = ReadInfo(value);
		if (!string.Equals(a, id, StringComparison.Ordinal) || text != "image.png" || !files.TryGetValue(text, out ZipArchiveEntry value2))
		{
			return false;
		}
		if (value2.Length > 100663296)
		{
			return false;
		}
		CustomDecalInfo customDecalInfo = library.Get(id);
		if ((object)customDecalInfo != null && customDecalInfo.Version >= num)
		{
			return false;
		}
		List<KeyValuePair<string, ZipArchiveEntry>> list = new List<KeyValuePair<string, ZipArchiveEntry>>
		{
			new KeyValuePair<string, ZipArchiveEntry>("decal.json", value),
			new KeyValuePair<string, ZipArchiveEntry>(text, value2)
		};
		if (files.TryGetValue("thumbnail.png", out ZipArchiveEntry value3))
		{
			list.Add(new KeyValuePair<string, ZipArchiveEntry>("thumbnail.png", value3));
		}
		string text2 = library.Folder(id);
		try
		{
			if (Directory.Exists(Path.Combine(text2, "cooked")))
			{
				Directory.Delete(Path.Combine(text2, "cooked"), recursive: true);
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		Extract(text2, list, "decal.json");
		return true;
	}

	private static void Extract(string folder, IReadOnlyList<KeyValuePair<string, ZipArchiveEntry>> files, string infoFile)
	{
		string value = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
		foreach (var (text2, source) in files.OrderBy((KeyValuePair<string, ZipArchiveEntry> f) => (f.Key == infoFile) ? 1 : 0))
		{
			string fullPath = Path.GetFullPath(Path.Combine(folder, text2.Replace('/', Path.DirectorySeparatorChar)));
			if (fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
				source.ExtractToFile(fullPath + ".part", overwrite: true);
				File.Move(fullPath + ".part", fullPath, overwrite: true);
			}
		}
	}

	private static bool SafeRelative(string path)
	{
		return path.Split('/').All((string p) =>
		{
			int length = p.Length;
			return length > 0 && length <= 120 && !(p == ".") && !(p == "..") && p.All((char c) =>
			{
				bool flag = char.IsAsciiLetterOrDigit(c);
				if (!flag)
				{
					bool flag2;
					switch (c)
					{
					case ' ':
					case '(':
					case ')':
					case '-':
					case '.':
					case '_':
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				return flag;
			});
		});
	}

	private static (string? Id, int Version, string? File) ReadInfo(ZipArchiveEntry entry)
	{
		if (entry.Length > 4194304)
		{
			return (Id: null, Version: 0, File: null);
		}
		try
		{
			using Stream utf8Json = entry.Open();
			using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
			JsonElement rootElement = jsonDocument.RootElement;
			string? item = ((rootElement.TryGetProperty("Id", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null);
			int item2 = ((!rootElement.TryGetProperty("Version", out var value2) || !value2.TryGetInt32(out var value3)) ? 1 : value3);
			string item3 = ((rootElement.TryGetProperty("File", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
			return (Id: item, Version: item2, File: item3);
		}
		catch (JsonException)
		{
			return (Id: null, Version: 0, File: null);
		}
	}
}
