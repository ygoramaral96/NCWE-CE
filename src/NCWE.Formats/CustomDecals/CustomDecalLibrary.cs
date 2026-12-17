// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using BCnEncoder.Encoder;
using NCWE.Core;
using NCWE.Formats.CustomMeshes;
using SixLabors.ImageSharp;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.CustomDecals;

public sealed class CustomDecalLibrary : ICustomDecalSource
{
	public const int Format = 1;

	public const string PlainTemplate = "base\\materials\\decal.remt";

	public const string EmissiveTemplate = "base\\materials\\decal_emissive_color.mt";

	private const int ThumbnailSide = 256;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	private readonly object _gate = new object();

	private Dictionary<string, CustomDecalInfo>? _items;

	private Dictionary<ulong, string>? _hashes;

	public string Directory { get; }

	public long Revision { get; private set; }

	public event Action? Changed;

	public CustomDecalLibrary(string directory)
	{
		Directory = directory;
		System.IO.Directory.CreateDirectory(directory);
	}

	public string Folder(string id)
	{
		return Path.Combine(Directory, id);
	}

	public string ImagePath(CustomDecalInfo info)
	{
		return Path.Combine(Folder(info.Id), info.File);
	}

	public string ThumbnailPath(string id)
	{
		return Path.Combine(Folder(id), "thumbnail.png");
	}

	private string InfoPath(string id)
	{
		return Path.Combine(Folder(id), "decal.json");
	}

	private string CookedFolder(CustomDecalInfo info)
	{
		return Path.Combine(Folder(info.Id), "cooked", $"v{info.Version}-f{1}");
	}

	private Dictionary<string, CustomDecalInfo> Items()
	{
		lock (_gate)
		{
			if (_items != null)
			{
				return _items;
			}
			Dictionary<string, CustomDecalInfo> dictionary = new Dictionary<string, CustomDecalInfo>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in System.IO.Directory.EnumerateDirectories(Directory))
			{
				string fileName = Path.GetFileName(item);
				if (!CustomMeshPaths.IsValidId(fileName) || !File.Exists(InfoPath(fileName)))
				{
					continue;
				}
				try
				{
					CustomDecalInfo customDecalInfo = JsonSerializer.Deserialize<CustomDecalInfo>(File.ReadAllText(InfoPath(fileName)), Json);
					if ((object)customDecalInfo != null && customDecalInfo.Id == fileName && File.Exists(Path.Combine(item, customDecalInfo.File)))
					{
						dictionary[fileName] = customDecalInfo.Validated();
					}
				}
				catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException || ex is InvalidDataException) ? true : false)
				{
				}
			}
			_hashes = null;
			return _items = dictionary;
		}
	}

	private Dictionary<ulong, string> Hashes()
	{
		lock (_gate)
		{
			if (_hashes != null)
			{
				return _hashes;
			}
			Dictionary<ulong, string> dictionary = new Dictionary<ulong, string>();
			foreach (CustomDecalInfo value in Items().Values)
			{
				dictionary[value.Hash] = value.Id;
				dictionary[value.TextureHash] = value.Id;
				dictionary[value.PreviewTextureHash] = value.Id;
			}
			return _hashes = dictionary;
		}
	}

	public IReadOnlyList<CustomDecalInfo> List()
	{
		lock (_gate)
		{
			return Items().Values.OrderByDescending((CustomDecalInfo i) => i.Modified).ThenBy((CustomDecalInfo i) => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
		}
	}

	public CustomDecalInfo? Get(string id)
	{
		lock (_gate)
		{
			return Items().GetValueOrDefault(id);
		}
	}

	public CustomDecalInfo? ByHash(ulong hash)
	{
		lock (_gate)
		{
			string value;
			return Hashes().TryGetValue(hash, out value) ? Items().GetValueOrDefault(value) : null;
		}
	}

	public CustomDecalInfo? ByMaterialPath(string? path)
	{
		string text = CustomDecalPaths.IdOf(path);
		if (text == null)
		{
			return null;
		}
		return Get(text);
	}

	public CustomDecalInfo? Resolve(string idOrName)
	{
		CustomDecalInfo customDecalInfo = Get(idOrName);
		if ((object)customDecalInfo != null)
		{
			return customDecalInfo;
		}
		CustomDecalInfo customDecalInfo2 = ByMaterialPath(idOrName);
		if ((object)customDecalInfo2 != null)
		{
			return customDecalInfo2;
		}
		return List().FirstOrDefault((CustomDecalInfo i) => string.Equals(i.Name, idOrName, StringComparison.CurrentCultureIgnoreCase));
	}

	public void Reload()
	{
		lock (_gate)
		{
			_items = null;
			_hashes = null;
		}
		Touched();
	}

	private void Touched()
	{
		lock (_gate)
		{
			_hashes = null;
		}
		Revision++;
		Changed?.Invoke();
	}

	public static RgbaImage Prepare(RgbaImage image, bool trim, List<string>? notes = null)
	{
		if (image.Width <= 0 || image.Height <= 0)
		{
			throw new InvalidDataException("This picture is empty.");
		}
		if (trim && image.HasAlpha())
		{
			int num = image.Width;
			int num2 = image.Height;
			int num3 = -1;
			int num4 = -1;
			for (int i = 0; i < image.Height; i++)
			{
				for (int j = 0; j < image.Width; j++)
				{
					if (image.Pixels[(i * image.Width + j) * 4 + 3] > 2)
					{
						num = Math.Min(num, j);
						num3 = Math.Max(num3, j);
						num2 = Math.Min(num2, i);
						num4 = Math.Max(num4, i);
					}
				}
			}
			if (num3 < 0)
			{
				throw new InvalidDataException("This picture is fully transparent: there is nothing to paint.");
			}
			num = Math.Max(0, num - 1);
			num2 = Math.Max(0, num2 - 1);
			num3 = Math.Min(image.Width - 1, num3 + 1);
			num4 = Math.Min(image.Height - 1, num4 + 1);
			int num5 = num3 - num + 1;
			int num6 = num4 - num2 + 1;
			if (num5 < image.Width || num6 < image.Height)
			{
				byte[] array = new byte[num5 * num6 * 4];
				for (int k = 0; k < num6; k++)
				{
					image.Pixels.AsSpan(((num2 + k) * image.Width + num) * 4, num5 * 4).CopyTo(array.AsSpan(k * num5 * 4));
				}
				notes?.Add($"Transparent margins removed: {image.Width} × {image.Height} became {num5} × {num6}.");
				image = new RgbaImage(num5, num6, array);
			}
		}
		if (Math.Max(image.Width, image.Height) > 4096)
		{
			RgbaImage rgbaImage = TextureFiles.Shrink(image, 4096);
			notes?.Add($"Scaled down from {image.Width} × {image.Height} to {rgbaImage.Width} × {rgbaImage.Height}.");
			image = rgbaImage;
		}
		return image;
	}

	public CustomDecalInfo Import(string path, string? name = null, float? size = null, bool trim = true, IProgress<string>? progress = null)
	{
		if (!TextureFiles.IsImage(path))
		{
			throw new InvalidDataException(Path.GetFileName(path) + ": import PNG, JPG, TGA, BMP, GIF, TIFF or WebP pictures.");
		}
		progress?.Report("Reading " + Path.GetFileName(path));
		RgbaImage image;
		try
		{
			image = TextureFiles.Load(path);
		}
		catch (Exception ex) when ((ex is UnknownImageFormatException || ex is InvalidImageContentException || ex is NotSupportedException) ? true : false)
		{
			throw new InvalidDataException(Path.GetFileName(path) + " is not a picture this can read (" + ex.Message + ").");
		}
		return Import(image, string.IsNullOrWhiteSpace(name) ? Pretty(Path.GetFileNameWithoutExtension(path)) : name, Path.GetFileName(path), size, trim);
	}

	public CustomDecalInfo Import(RgbaImage image, string name, string sourceFile = "", float? size = null, bool trim = true)
	{
		List<string> list = new List<string>();
		image = Prepare(image, trim, list);
		name = (string.IsNullOrWhiteSpace(name) ? "Decal" : name.Trim());
		string text = CustomMeshPaths.NewId(name, "decal");
		string text2 = Folder(text);
		string text3 = text2 + ".partial";
		System.IO.Directory.CreateDirectory(text3);
		try
		{
			float num = (float)image.Height / (float)image.Width;
			CustomDecalInfo customDecalInfo = new CustomDecalInfo(text, name)
			{
				SourceFile = sourceFile,
				Width = image.Width,
				Height = image.Height,
				HasAlpha = image.HasAlpha(),
				Size = Math.Clamp(size ?? ((num > 1f) ? (1f / num) : 1f), 0.02f, 200f),
				Warnings = ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray())
			}.Validated();
			WritePicture(text3, customDecalInfo, image);
			File.WriteAllText(Path.Combine(text3, "decal.json"), JsonSerializer.Serialize(customDecalInfo, Json));
			System.IO.Directory.Move(text3, text2);
			lock (_gate)
			{
				Items()[text] = customDecalInfo;
			}
			Touched();
			return customDecalInfo;
		}
		catch
		{
			TryDelete(text3);
			throw;
		}
	}

	private static void WritePicture(string folder, CustomDecalInfo info, RgbaImage image)
	{
		TextureFiles.SavePng(image, Path.Combine(folder, info.File));
		TextureFiles.SavePng(TextureFiles.Shrink(image, 256), Path.Combine(folder, "thumbnail.png"));
	}

	public CustomDecalInfo ReplaceImage(string id, string path, bool trim = true)
	{
		CustomDecalInfo customDecalInfo = Get(id) ?? throw new InvalidOperationException("This decal is no longer in your bank.");
		if (!TextureFiles.IsImage(path))
		{
			throw new InvalidDataException(Path.GetFileName(path) + ": import PNG, JPG, TGA, BMP, GIF, TIFF or WebP pictures.");
		}
		List<string> list = new List<string>();
		RgbaImage rgbaImage;
		try
		{
			rgbaImage = Prepare(TextureFiles.Load(path), trim, list);
		}
		catch (Exception ex) when ((ex is UnknownImageFormatException || ex is InvalidImageContentException || ex is NotSupportedException) ? true : false)
		{
			throw new InvalidDataException(Path.GetFileName(path) + " is not a picture this can read (" + ex.Message + ").");
		}
		CustomDecalInfo info = customDecalInfo with
		{
			SourceFile = Path.GetFileName(path),
			Width = rgbaImage.Width,
			Height = rgbaImage.Height,
			HasAlpha = rgbaImage.HasAlpha(),
			Warnings = ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray())
		};
		WritePicture(Folder(id), info, rgbaImage);
		return Save(info);
	}

	public CustomDecalInfo Save(CustomDecalInfo info)
	{
		CustomDecalInfo customDecalInfo = Get(info.Id);
		if ((object)customDecalInfo == null)
		{
			throw new InvalidOperationException("This decal is no longer in your bank.");
		}
		CustomDecalInfo customDecalInfo2 = (info with
		{
			Version = customDecalInfo.Version + 1,
			Modified = DateTimeOffset.UtcNow,
			File = customDecalInfo.File,
			Created = customDecalInfo.Created
		}).Validated();
		string text = InfoPath(info.Id);
		File.WriteAllText(text + ".tmp", JsonSerializer.Serialize(customDecalInfo2, Json));
		File.Move(text + ".tmp", text, overwrite: true);
		lock (_gate)
		{
			Items()[customDecalInfo2.Id] = customDecalInfo2;
		}
		TryDelete(Path.Combine(Folder(info.Id), "cooked"));
		Touched();
		return customDecalInfo2;
	}

	public CustomDecalInfo Rename(string id, string name)
	{
		CustomDecalInfo customDecalInfo = Get(id);
		if ((object)customDecalInfo == null)
		{
			throw new InvalidOperationException("This decal is no longer in your bank.");
		}
		if (string.IsNullOrWhiteSpace(name))
		{
			throw new ArgumentException("A decal needs a name.");
		}
		return Save(customDecalInfo with
		{
			Name = name.Trim()
		});
	}

	public void Delete(string id)
	{
		lock (_gate)
		{
			Items().Remove(id);
		}
		TryDelete(Folder(id));
		Touched();
	}

	private static string Pretty(string name)
	{
		string text = name.Replace('_', ' ').Replace('-', ' ').Trim();
		if (text == null || text.Length <= 0)
		{
			return "Decal";
		}
		return char.ToUpperInvariant(text[0]) + text.Substring(1);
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

	public ArchiveResource? Find(ulong hash)
	{
		CustomDecalInfo customDecalInfo = ByHash(hash);
		if ((object)customDecalInfo == null || customDecalInfo.Hash != hash)
		{
			return null;
		}
		return new ArchiveResource(hash, customDecalInfo.MaterialPath, "custom", (long)customDecalInfo.Width * (long)customDecalInfo.Height);
	}

	public DecalMaterial? Material(ulong hash)
	{
		CustomDecalInfo customDecalInfo = ByHash(hash);
		if ((object)customDecalInfo == null || customDecalInfo.Hash != hash)
		{
			return null;
		}
		return new DecalMaterial($"customdecal:{customDecalInfo.Id}:{customDecalInfo.Version}")
		{
			Diffuse = customDecalInfo.PreviewTextureHash,
			Emissive = (customDecalInfo.Emissive ? GameArchiveIndex.Intensity(customDecalInfo.EmissiveEV) : 0f)
		};
	}

	public RgbaImage TextureImage(CustomDecalInfo info, int maximumSize = 2048)
	{
		return TextureFiles.Bleed(TextureFiles.Fit(TextureFiles.Load(ImagePath(info)), Math.Clamp(maximumSize, 16, 2048)));
	}

	public TextureData? Texture(ulong hash, int maximumSize)
	{
		CustomDecalInfo customDecalInfo = ByHash(hash);
		if ((object)customDecalInfo == null || hash == customDecalInfo.Hash)
		{
			return null;
		}
		try
		{
			return Mips(TextureFiles.FlipRows(TextureImage(customDecalInfo, maximumSize)));
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is ArgumentException || ex is NotSupportedException || ex is UnknownImageFormatException || ex is InvalidImageContentException) ? true : false)
		{
			return null;
		}
	}

	private static TextureData Mips(RgbaImage image)
	{
		List<byte[]> list = new List<byte[]> { image.Pixels };
		List<int> list2 = new List<int> { image.Width * 4 };
		int num = image.Width;
		int num2 = image.Height;
		byte[] array = image.Pixels;
		while (num > 1 || num2 > 1)
		{
			int num3 = Math.Max(1, num / 2);
			int num4 = Math.Max(1, num2 / 2);
			byte[] array2 = new byte[num3 * num4 * 4];
			for (int i = 0; i < num4; i++)
			{
				for (int j = 0; j < num3; j++)
				{
					for (int k = 0; k < 4; k++)
					{
						int num5 = 0;
						for (int l = 0; l < 2; l++)
						{
							for (int m = 0; m < 2; m++)
							{
								num5 += array[(Math.Min(num2 - 1, i * 2 + l) * num + Math.Min(num - 1, j * 2 + m)) * 4 + k];
							}
						}
						array2[(i * num3 + j) * 4 + k] = (byte)((num5 + 2) / 4);
					}
				}
			}
			list.Add(array2);
			list2.Add(num3 * 4);
			num = num3;
			num2 = num4;
			array = array2;
		}
		return new TextureData(image.Width, image.Height, TextureEncoding.Rgba8, Srgb: true, list.ToArray(), list2.ToArray());
	}

	public IReadOnlyList<CookedFile> Cook(string materialPath, CancellationToken cancellation = default(CancellationToken))
	{
		return Cook(ByMaterialPath(materialPath) ?? throw new FileNotFoundException("This decal is no longer in your bank: " + materialPath), cancellation);
	}

	public IReadOnlyList<CookedFile> Cook(CustomDecalInfo info, CancellationToken cancellation = default(CancellationToken))
	{
		string folder = CookedFolder(info);
		string path = Path.Combine(folder, "files.json");
		if (File.Exists(path))
		{
			try
			{
				List<CookedFile> list = (JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? Array.Empty<string>()).Select((string p) => new CookedFile(p, File.ReadAllBytes(Path.Combine(folder, p)))).ToList();
				if (list.Count == 2)
				{
					return list;
				}
			}
			catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		}
		TryDelete(Path.Combine(Folder(info.Id), "cooked"));
		cancellation.ThrowIfCancellationRequested();
		List<CookedFile> list2 = new List<CookedFile>
		{
			new CookedFile(info.MaterialPath, CustomCr2w.Write(Instance(info))),
			new CookedFile(info.TexturePath, CustomCr2w.Write(BuildTexture(info)))
		};
		cancellation.ThrowIfCancellationRequested();
		foreach (CookedFile item in list2)
		{
			string path2 = Path.Combine(folder, item.Path);
			System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllBytes(path2, item.Bytes);
		}
		File.WriteAllText(path, JsonSerializer.Serialize(list2.Select((CookedFile f) => f.Path).ToArray()));
		return list2;
	}

	public CBitmapTexture BuildTexture(CustomDecalInfo info, CompressionQuality quality = CompressionQuality.Balanced)
	{
		return XbmWriter.Build(TextureImage(info), info.HasAlpha ? TextureKind.ColorAlpha : TextureKind.Color, quality);
	}

	public static CMaterialInstance Instance(CustomDecalInfo info)
	{
		CMaterialInstance cMaterialInstance = CustomMeshCooker.Instance(info.Emissive ? "base\\materials\\decal_emissive_color.mt" : "base\\materials\\decal.remt");
		CResourceReference<ITexture> cResourceReference = new CResourceReference<ITexture>(info.TexturePath);
		if (!info.Emissive)
		{
			cMaterialInstance.Values.Add(new CKeyValuePair("DiffuseTexture", cResourceReference));
			return cMaterialInstance;
		}
		cMaterialInstance.Values.Add(new CKeyValuePair("Emissive", cResourceReference));
		cMaterialInstance.Values.Add(new CKeyValuePair("EmissiveColor", new CColor
		{
			Red = byte.MaxValue,
			Green = byte.MaxValue,
			Blue = byte.MaxValue,
			Alpha = byte.MaxValue
		}));
		cMaterialInstance.Values.Add(new CKeyValuePair("EmissiveEV", (CFloat)info.EmissiveEV));
		return cMaterialInstance;
	}
}
