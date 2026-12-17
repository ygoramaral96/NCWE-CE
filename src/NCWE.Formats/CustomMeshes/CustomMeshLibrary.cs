// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using NCWE.Core;
using SixLabors.ImageSharp;

namespace NCWE.Formats.CustomMeshes;

public sealed class CustomMeshLibrary : ICustomMeshSource
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		IncludeFields = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	private readonly object _gate = new object();

	private Dictionary<string, CustomMeshInfo>? _items;

	private readonly ConcurrentDictionary<string, (int Version, CustomGeometry Geometry)> _geometry = new ConcurrentDictionary<string, (int, CustomGeometry)>();

	public string Directory { get; }

	public long Revision { get; private set; }

	public event Action? Changed;

	public CustomMeshLibrary(string directory)
	{
		Directory = directory;
		System.IO.Directory.CreateDirectory(directory);
	}

	public string Folder(string id)
	{
		return Path.Combine(Directory, id);
	}

	public string TexturesFolder(string id)
	{
		return Path.Combine(Folder(id), "textures");
	}

	public string SourceFolder(string id)
	{
		return Path.Combine(Folder(id), "source");
	}

	public string ThumbnailPath(string id)
	{
		return Path.Combine(Folder(id), "thumbnail.png");
	}

	private string InfoPath(string id)
	{
		return Path.Combine(Folder(id), "custom.json");
	}

	private string GeometryPath(string id)
	{
		return Path.Combine(Folder(id), "geometry.bin");
	}

	private string CookedFolder(CustomMeshInfo info)
	{
		return Path.Combine(Folder(info.Id), "cooked", $"v{info.Version}-f{3}");
	}

	private Dictionary<string, CustomMeshInfo> Items()
	{
		lock (_gate)
		{
			if (_items != null)
			{
				return _items;
			}
			Dictionary<string, CustomMeshInfo> dictionary = new Dictionary<string, CustomMeshInfo>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in System.IO.Directory.EnumerateDirectories(Directory))
			{
				string fileName = Path.GetFileName(item);
				if (!CustomMeshPaths.IsValidId(fileName) || !File.Exists(InfoPath(fileName)))
				{
					continue;
				}
				try
				{
					CustomMeshInfo customMeshInfo = JsonSerializer.Deserialize<CustomMeshInfo>(File.ReadAllText(InfoPath(fileName)), Json);
					if ((object)customMeshInfo != null && customMeshInfo.Id == fileName)
					{
						dictionary[fileName] = customMeshInfo;
					}
				}
				catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
				{
				}
			}
			return _items = dictionary;
		}
	}

	public IReadOnlyList<CustomMeshInfo> List()
	{
		return Items().Values.OrderByDescending((CustomMeshInfo i) => i.Modified).ToList();
	}

	public CustomMeshInfo? Get(string id)
	{
		return Items().GetValueOrDefault(id);
	}

	public CustomMeshInfo? ByHash(ulong hash)
	{
		return Items().Values.FirstOrDefault((CustomMeshInfo i) => i.Hash == hash);
	}

	public void Reload()
	{
		lock (_gate)
		{
			_items = null;
		}
		Touched();
	}

	private void Touched()
	{
		Revision++;
		Changed?.Invoke();
	}

	public PreparedSource Prepare(string path)
	{
		if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
		{
			string text = Path.Combine(Directory, "_incoming", Guid.NewGuid().ToString("N").Substring(0, 10));
			System.IO.Directory.CreateDirectory(text);
			ZipFile.ExtractToDirectory(path, text, overwriteFiles: true);
			return new PreparedSource(FindModel(text) ?? throw new InvalidDataException("This zip holds no 3D model (FBX, glTF, GLB, OBJ, DAE...)."), text, Unpacked: true, ReadLicense(text))
			{
				ArchiveName = Path.GetFileNameWithoutExtension(path)
			};
		}
		if (!ModelImporter.Extensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
		{
			throw new InvalidDataException("Not a supported 3D model: " + Path.GetFileName(path));
		}
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(path));
		return new PreparedSource(Path.GetFullPath(path), directoryName, Unpacked: false, ReadLicense(directoryName));
	}

	private static string? FindModel(string folder)
	{
		return (from f in System.IO.Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
			where ModelImporter.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())
			select f).ToList().OrderBy(Rank).ThenBy((string f) => f.Count((char c) => c == Path.DirectorySeparatorChar))
			.FirstOrDefault();
		static int Rank(string f)
		{
			return Path.GetExtension(f).ToLowerInvariant() switch
			{
				".glb" => 0, 
				".gltf" => 0, 
				".fbx" => 1, 
				".obj" => 2, 
				_ => 3, 
			};
		}
	}

	private static string? ReadLicense(string folder)
	{
		string[] array = new string[5] { "license.txt", "LICENSE.txt", "license.md", "readme.txt", "credits.txt" };
		foreach (string path in array)
		{
			string path2 = Path.Combine(folder, path);
			if (File.Exists(path2))
			{
				try
				{
					string text = File.ReadAllText(path2).Trim();
					return (text.Length > 4000) ? text.Substring(0, 4000) : text;
				}
				catch (IOException)
				{
				}
			}
		}
		return null;
	}

	public ModelAnalysis Analyze(PreparedSource source)
	{
		return ModelImporter.Analyze(source.ModelPath, new _003C_003Ez__ReadOnlySingleElementList<string>(source.Folder));
	}

	public CustomMeshInfo Import(PreparedSource source, string name, CustomImportSettings settings, IProgress<string>? progress = null)
	{
		name = (string.IsNullOrWhiteSpace(name) ? source.Name : name.Trim());
		string text = CustomMeshPaths.NewId(name);
		string path = Folder(text);
		ImportedModel imported;
		string textures;
		Dictionary<string, string?> copied;
		HashSet<string> used;
		try
		{
			System.IO.Directory.CreateDirectory(path);
			progress?.Report("Copying the source…");
			string text2 = SourceFolder(text);
			string path2;
			if (source.Unpacked)
			{
				System.IO.Directory.Move(source.Folder, text2);
				path2 = Path.Combine(text2, Path.GetRelativePath(source.Folder, source.ModelPath));
			}
			else
			{
				System.IO.Directory.CreateDirectory(text2);
				path2 = CopyWithCompanions(source.ModelPath, text2);
			}
			progress?.Report("Reading the model…");
			string[] textureRoots = ((!source.Unpacked) ? new string[2] { text2, source.Folder } : new string[1] { text2 });
			imported = ModelImporter.Import(path2, settings, textureRoots);
			progress?.Report("Copying the textures…");
			textures = TexturesFolder(text);
			System.IO.Directory.CreateDirectory(textures);
			copied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			ImmutableArray<CustomMaterial> materials = imported.Materials.Select((CustomMaterial m) => (!settings.ImportMaterials) ? new CustomMaterial(m.Name) : (m with
			{
				BaseColorTexture = Copy(m.BaseColorTexture),
				RoughnessTexture = Copy(m.RoughnessTexture),
				MetalnessTexture = Copy(m.MetalnessTexture),
				NormalTexture = Copy(m.NormalTexture),
				EmissiveTexture = Copy(m.EmissiveTexture)
			})).ToImmutableArray();
			using (FileStream stream = File.Create(GeometryPath(text)))
			{
				imported.Geometry.Write(stream);
			}
			DateTimeOffset now = DateTimeOffset.Now;
			CustomMeshInfo customMeshInfo = new CustomMeshInfo(text, name)
			{
				SourceFile = Path.GetFileName(source.ModelPath),
				SourceModel = Path.GetRelativePath(text2, path2),
				Created = now,
				Modified = now,
				Import = settings,
				Materials = materials,
				Bounds = imported.Geometry.Bounds,
				Vertices = imported.Geometry.Submeshes.Sum((CustomSubmesh s) => s.Positions.Length),
				Triangles = imported.Geometry.Submeshes.Sum((CustomSubmesh s) => s.TriangleCount),
				Submeshes = imported.Geometry.Submeshes.Length,
				Warnings = imported.Warnings,
				Credits = (source.License ?? "")
			};
			WriteInfo(customMeshInfo);
			lock (_gate)
			{
				Items()[text] = customMeshInfo;
			}
			Touched();
			return customMeshInfo;
		}
		catch
		{
			try
			{
				if (System.IO.Directory.Exists(path))
				{
					System.IO.Directory.Delete(path, recursive: true);
				}
			}
			catch (IOException)
			{
			}
			throw;
		}
		string? Copy(string? reference)
		{
			if (reference == null || !settings.ImportMaterials)
			{
				return null;
			}
			if (copied.TryGetValue(reference, out string value))
			{
				return value;
			}
			string text3 = null;
			if (imported.Embedded.TryGetValue(reference, out byte[] value2))
			{
				string text4 = Unique(used, "embedded_" + copied.Count + ((value2.Length > 3 && value2[0] == byte.MaxValue && value2[1] == 216) ? ".jpg" : ".png"));
				File.WriteAllBytes(Path.Combine(textures, text4), value2);
				text3 = text4;
			}
			else
			{
				string valueOrDefault = imported.Analysis.Textures.GetValueOrDefault(reference);
				if (valueOrDefault != null && File.Exists(valueOrDefault))
				{
					string text5 = Unique(used, Path.GetFileName(valueOrDefault));
					File.Copy(valueOrDefault, Path.Combine(textures, text5), overwrite: true);
					text3 = text5;
				}
			}
			return copied[reference] = text3;
		}
	}

	private static string Unique(HashSet<string> used, string file)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(file);
		string extension = Path.GetExtension(file);
		string text = file;
		int num = 2;
		while (!used.Add(text))
		{
			text = $"{fileNameWithoutExtension}_{num}{extension}";
			num++;
		}
		return text;
	}

	private static string CopyWithCompanions(string model, string target)
	{
		string directoryName = Path.GetDirectoryName(model);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { model };
		try
		{
			string text = Path.GetExtension(model).ToLowerInvariant();
			if (!(text == ".gltf"))
			{
				if (text == ".obj")
				{
					foreach (string item in File.ReadLines(model).Take(5000))
					{
						if (item.StartsWith("mtllib ", StringComparison.Ordinal))
						{
							hashSet.Add(Path.GetFullPath(Path.Combine(directoryName, item.Substring(7).Trim())));
						}
					}
				}
			}
			else
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(model));
				string[] array = new string[2] { "buffers", "images" };
				foreach (string propertyName in array)
				{
					if (!jsonDocument.RootElement.TryGetProperty(propertyName, out var value))
					{
						continue;
					}
					foreach (JsonElement item2 in value.EnumerateArray())
					{
						if (item2.TryGetProperty("uri", out var value2))
						{
							string text2 = value2.GetString();
							if (text2 != null && !text2.StartsWith("data:", StringComparison.Ordinal))
							{
								hashSet.Add(Path.GetFullPath(Path.Combine(directoryName, Uri.UnescapeDataString(text2))));
							}
						}
					}
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is ArgumentException) ? true : false)
		{
		}
		foreach (string item3 in hashSet.Where(File.Exists))
		{
			string text3 = Path.GetRelativePath(directoryName, item3);
			if (text3.StartsWith("..", StringComparison.Ordinal))
			{
				text3 = Path.GetFileName(item3);
			}
			string text4 = Path.Combine(target, text3);
			System.IO.Directory.CreateDirectory(Path.GetDirectoryName(text4));
			File.Copy(item3, text4, overwrite: true);
		}
		return Path.Combine(target, Path.GetFileName(model));
	}

	public CustomMeshInfo Reimport(string id, CustomImportSettings settings, IProgress<string>? progress = null)
	{
		CustomMeshInfo customMeshInfo = Get(id) ?? throw new InvalidOperationException("This custom mesh is no longer in the library.");
		string text = Path.Combine(SourceFolder(id), (customMeshInfo.SourceModel.Length > 0) ? customMeshInfo.SourceModel : customMeshInfo.SourceFile);
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("The source of this custom mesh is missing: " + text);
		}
		progress?.Report("Reading the model…");
		ImportedModel importedModel = ModelImporter.Import(text, settings, new _003C_003Ez__ReadOnlySingleElementList<string>(SourceFolder(id)));
		ImmutableArray<CustomMaterial> materials = customMeshInfo.Materials;
		string textures;
		if (materials.Length != importedModel.Materials.Length)
		{
			textures = TexturesFolder(id);
			materials = importedModel.Materials.Select((CustomMaterial m) => m with
			{
				BaseColorTexture = Known(m.BaseColorTexture),
				RoughnessTexture = Known(m.RoughnessTexture),
				MetalnessTexture = Known(m.MetalnessTexture),
				NormalTexture = Known(m.NormalTexture),
				EmissiveTexture = Known(m.EmissiveTexture)
			}).ToImmutableArray();
		}
		using (FileStream stream = File.Create(GeometryPath(id)))
		{
			importedModel.Geometry.Write(stream);
		}
		_geometry.TryRemove(id, out (int, CustomGeometry) _);
		return Save(customMeshInfo with
		{
			Import = settings,
			Materials = materials,
			Bounds = importedModel.Geometry.Bounds,
			Vertices = importedModel.Geometry.Submeshes.Sum((CustomSubmesh s) => s.Positions.Length),
			Triangles = importedModel.Geometry.Submeshes.Sum((CustomSubmesh s) => s.TriangleCount),
			Submeshes = importedModel.Geometry.Submeshes.Length,
			Warnings = importedModel.Warnings
		});
		string? Known(string? reference)
		{
			if (reference != null)
			{
				string fileName = Path.GetFileName(reference.Replace('\\', '/'));
				if (!File.Exists(Path.Combine(textures, fileName)))
				{
					return null;
				}
				return fileName;
			}
			return null;
		}
	}

	public ModelAnalysis AnalyzeSource(string id)
	{
		CustomMeshInfo customMeshInfo = Get(id) ?? throw new InvalidOperationException("This custom mesh is no longer in the library.");
		return ModelImporter.Analyze(Path.Combine(SourceFolder(id), (customMeshInfo.SourceModel.Length > 0) ? customMeshInfo.SourceModel : customMeshInfo.SourceFile), new _003C_003Ez__ReadOnlySingleElementList<string>(SourceFolder(id)));
	}

	public CustomMeshInfo Save(CustomMeshInfo info)
	{
		CustomMeshInfo customMeshInfo = Get(info.Id);
		if ((object)customMeshInfo == null)
		{
			throw new InvalidOperationException("This custom mesh is no longer in the library.");
		}
		CustomMeshInfo customMeshInfo2 = info with
		{
			Version = customMeshInfo.Version + 1,
			Modified = DateTimeOffset.Now
		};
		WriteInfo(customMeshInfo2);
		lock (_gate)
		{
			Items()[customMeshInfo2.Id] = customMeshInfo2;
		}
		TryDelete(Path.Combine(Folder(info.Id), "cooked"));
		Touched();
		return customMeshInfo2;
	}

	public string AddTexture(string id, string file)
	{
		string text = TexturesFolder(id);
		System.IO.Directory.CreateDirectory(text);
		string fileName = Path.GetFileName(file);
		string text2 = Path.Combine(text, fileName);
		if (File.Exists(text2) && !string.Equals(Path.GetFullPath(file), text2, StringComparison.OrdinalIgnoreCase))
		{
			int num = 2;
			while (File.Exists(text2))
			{
				text2 = Path.Combine(text, $"{Path.GetFileNameWithoutExtension(fileName)}_{num}{Path.GetExtension(fileName)}");
				num++;
			}
		}
		if (!string.Equals(Path.GetFullPath(file), text2, StringComparison.OrdinalIgnoreCase))
		{
			File.Copy(file, text2, overwrite: true);
		}
		return Path.GetFileName(text2);
	}

	public void Delete(string id)
	{
		lock (_gate)
		{
			Items().Remove(id);
		}
		TryDelete(Folder(id));
		_geometry.TryRemove(id, out (int, CustomGeometry) _);
		Touched();
	}

	private void WriteInfo(CustomMeshInfo info)
	{
		string text = InfoPath(info.Id);
		File.WriteAllText(text + ".tmp", JsonSerializer.Serialize(info, Json));
		File.Move(text + ".tmp", text, overwrite: true);
	}

	private static void TryDelete(string folder)
	{
		try
		{
			if (System.IO.Directory.Exists(folder))
			{
				System.IO.Directory.Delete(folder, recursive: true);
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	public CustomGeometry Geometry(CustomMeshInfo info)
	{
		if (_geometry.TryGetValue(info.Id, out (int, CustomGeometry) value))
		{
			return value.Item2;
		}
		using FileStream stream = File.OpenRead(GeometryPath(info.Id));
		CustomGeometry customGeometry = CustomGeometry.Read(stream);
		_geometry[info.Id] = (info.Version, customGeometry);
		return customGeometry;
	}

	public bool Has(ulong hash)
	{
		return (object)ByHash(hash) != null;
	}

	public ArchiveResource? Find(ulong hash)
	{
		CustomMeshInfo customMeshInfo = ByHash(hash);
		if ((object)customMeshInfo == null)
		{
			return null;
		}
		return new ArchiveResource(hash, customMeshInfo.MeshPath, "custom", (long)customMeshInfo.Vertices * 48L + (long)customMeshInfo.Triangles * 12L);
	}

	public MeshAsset LoadMesh(ulong hash, int surfaces, CancellationToken cancellation, Func<CustomMaterial, bool>? oneSided = null)
	{
		CustomMeshInfo customMeshInfo = ByHash(hash) ?? throw new FileNotFoundException($"Unknown custom mesh {hash}.");
		CustomGeometry customGeometry = Geometry(customMeshInfo);
		MeshPart[] array = new MeshPart[customGeometry.Submeshes.Length];
		Vector4[] array2 = new Vector4[array.Length];
		SurfaceTexture[] array3 = new SurfaceTexture[array.Length];
		Dictionary<string, SurfaceTexture> dictionary = new Dictionary<string, SurfaceTexture>(StringComparer.OrdinalIgnoreCase);
		int num = ((surfaces > 0) ? Math.Clamp(surfaces, 64, 1024) : 512);
		for (int i = 0; i < array.Length; i++)
		{
			cancellation.ThrowIfCancellationRequested();
			CustomSubmesh customSubmesh = customGeometry.Submeshes[i];
			MeshVertex[] array4 = new MeshVertex[customSubmesh.Positions.Length];
			for (int j = 0; j < array4.Length; j++)
			{
				array4[j] = new MeshVertex(customSubmesh.Positions[j], customSubmesh.Normals[j]);
			}
			uint[] array5 = new uint[customSubmesh.Indices.Length];
			for (int k = 0; k + 2 < array5.Length; k += 3)
			{
				array5[k] = customSubmesh.Indices[k + 1];
				array5[k + 1] = customSubmesh.Indices[k];
				array5[k + 2] = customSubmesh.Indices[k + 2];
			}
			CustomMaterial customMaterial = customMeshInfo.Materials.ElementAtOrDefault(customSubmesh.Material) ?? new CustomMaterial("Default");
			array[i] = new MeshPart($"piece {i}", 1u, array4, array5)
			{
				Uv = (Vector2[])customSubmesh.Uv.Clone(),
				OneSided = (oneSided?.Invoke(customMaterial) ?? false)
			};
			int num2 = i;
			Vector4 vector;
			if (customMaterial.Kind != CustomMaterialKind.Glass)
			{
				Vector4 baseColor = customMaterial.BaseColor;
				baseColor.W = 1f;
				vector = baseColor;
			}
			else
			{
				vector = new Vector4(customMaterial.BaseColor.X, customMaterial.BaseColor.Y, customMaterial.BaseColor.Z, 1f);
			}
			array2[num2] = vector;
			if (customMaterial.Kind == CustomMaterialKind.Game)
			{
				continue;
			}
			string baseColorTexture = customMaterial.BaseColorTexture;
			if (baseColorTexture == null)
			{
				continue;
			}
			string key = $"{baseColorTexture}|{customMaterial.BaseColor}|{customMaterial.AlphaCutout}|{customMaterial.AlphaThreshold}";
			if (!dictionary.TryGetValue(key, out var value))
			{
				try
				{
					RgbaImage rgbaImage = TextureFiles.Fit(TextureFiles.Load(Path.Combine(TexturesFolder(customMeshInfo.Id), baseColorTexture)), num);
					RgbaImage source = rgbaImage;
					Vector4 baseColor = customMaterial.BaseColor;
					baseColor.W = 1f;
					rgbaImage = TextureFiles.Tint(source, baseColor);
					rgbaImage = TextureFiles.PreviewAlpha(rgbaImage, customMaterial.AlphaCutout, customMaterial.AlphaThreshold);
					string value2 = (customMaterial.AlphaCutout ? $":cut{customMaterial.AlphaThreshold:0.###}" : "");
					value = new SurfaceTexture($"custom:{customMeshInfo.Id}:{customMeshInfo.Version}:{baseColorTexture}:{num}{value2}", rgbaImage.Width, rgbaImage.Height, rgbaImage.Pixels);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnknownImageFormatException || ex is InvalidImageContentException || ex is NotSupportedException) ? true : false)
				{
					value = null;
				}
				dictionary[key] = value;
			}
			array3[i] = value;
		}
		return new MeshAsset(customMeshInfo.MeshPath, $"custom:{customMeshInfo.Id}:{customMeshInfo.Version}", array, customGeometry.Bounds, "custom", 0.0)
		{
			AppearanceColors = new Dictionary<string, Vector4[]> { ["default"] = array2 },
			PartTextures = (array3.Any((SurfaceTexture t) => (object)t != null) ? array3 : null)
		};
	}

	public MeshSurface? OwnSurface(ulong hash, Func<CustomMeshInfo, CustomMaterial, SurfaceMaterial?> surface)
	{
		CustomMeshInfo customMeshInfo = ByHash(hash);
		if ((object)customMeshInfo == null)
		{
			return null;
		}
		CustomGeometry customGeometry = Geometry(customMeshInfo);
		SurfaceMaterial[] array = new SurfaceMaterial[customGeometry.Submeshes.Length];
		for (int i = 0; i < array.Length; i++)
		{
			CustomMaterial customMaterial = customMeshInfo.Materials.ElementAtOrDefault(customGeometry.Submeshes[i].Material);
			if ((object)customMaterial != null)
			{
				array[i] = surface(customMeshInfo, customMaterial);
			}
		}
		if (array.All((SurfaceMaterial m) => (object)m == null))
		{
			return null;
		}
		return new MeshSurface(hash, customGeometry.Submeshes.Select((CustomSubmesh s) =>
		{
			Vector2[] uv = s.Uv;
			return (uv == null || uv.Length <= 0) ? null : ((Vector2[])uv.Clone());
		}).ToArray(), customGeometry.Submeshes.Select((CustomSubmesh s) => s.Positions.Length).ToArray(), new Dictionary<string, SurfaceMaterial[]> { ["default"] = array });
	}

	public IReadOnlyList<CookedFile> Cook(ulong hash, GameArchiveIndex index, IProgress<string>? progress, CancellationToken cancellation)
	{
		return Cook(ByHash(hash) ?? throw new FileNotFoundException($"Custom mesh {hash} is not in the library."), index, progress, cancellation);
	}

	public IReadOnlyList<CookedFile> Cook(CustomMeshInfo info, GameArchiveIndex index, IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken))
	{
		string folder = CookedFolder(info);
		string path = Path.Combine(folder, "files.json");
		if (File.Exists(path))
		{
			try
			{
				List<CookedFile> list = (JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? Array.Empty<string>()).Select((string p) => new CookedFile(p, File.ReadAllBytes(Path.Combine(folder, p)))).ToList();
				if (list.Count > 0)
				{
					return list;
				}
			}
			catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		}
		string[] array = (System.IO.Directory.Exists(Path.GetDirectoryName(folder)) ? System.IO.Directory.GetDirectories(Path.GetDirectoryName(folder)) : Array.Empty<string>());
		foreach (string text in array)
		{
			if (!string.Equals(text, folder, StringComparison.OrdinalIgnoreCase))
			{
				TryDelete(text);
			}
		}
		IReadOnlyList<CookedFile> readOnlyList = CustomMeshCooker.Cook(info, Geometry(info), TexturesFolder(info.Id), index, Path.Combine(folder, "work"), progress, cancellation);
		foreach (CookedFile item in readOnlyList)
		{
			string path2 = Path.Combine(folder, item.Path);
			System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllBytes(path2, item.Bytes);
		}
		File.WriteAllText(path, JsonSerializer.Serialize(readOnlyList.Select((CookedFile f) => f.Path).ToArray()));
		TryDelete(Path.Combine(folder, "work"));
		return readOnlyList;
	}
}
