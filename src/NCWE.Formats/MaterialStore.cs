// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using NCWE.Core;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Formats;

public sealed class MaterialStore
{
	public string Root { get; }

	public string BankFolder => Path.Combine(Root, "bank");

	public string TexturesFolder => Path.Combine(Root, "textures");

	public event Action? Changed;

	public MaterialStore(string root)
	{
		Root = Path.GetFullPath(root);
		Directory.CreateDirectory(BankFolder);
		Directory.CreateDirectory(TexturesFolder);
	}

	public string AddTexture(string source)
	{
		if (!TextureFiles.IsImage(source))
		{
			throw new InvalidDataException("Not a supported image: " + Path.GetFileName(source));
		}
		FileInfo fileInfo = new FileInfo(source);
		if (!fileInfo.Exists)
		{
			throw new FileNotFoundException(source);
		}
		if (fileInfo.Length > 268435456)
		{
			throw new InvalidDataException("Images are 256 MiB at most.");
		}
		_ = TextureFiles.Size(source) ?? throw new InvalidDataException("Unreadable image: " + Path.GetFileName(source));
		string text;
		using (FileStream source2 = File.OpenRead(source))
		{
			text = Convert.ToHexString(SHA256.HashData(source2)).ToLowerInvariant();
		}
		string text2 = text + Path.GetExtension(source).ToLowerInvariant();
		string text3 = Path.Combine(TexturesFolder, text2);
		if (!File.Exists(text3))
		{
			string text4 = text3 + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
			File.Copy(source, text4, overwrite: true);
			try
			{
				File.Move(text4, text3, overwrite: false);
			}
			catch (IOException) when (File.Exists(text3))
			{
				File.Delete(text4);
			}
		}
		return text2;
	}

	public string AddTexture(RgbaImage image)
	{
		string text = Path.Combine(TexturesFolder, "new-" + Guid.NewGuid().ToString("N") + ".png");
		try
		{
			TextureFiles.SavePng(image, text);
			return AddTexture(text);
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	public bool InstallTexture(string name, Stream content)
	{
		if (!IsTextureName(name) || TexturePath(name) != null)
		{
			return false;
		}
		string text = Path.Combine(TexturesFolder, name);
		string text2 = text + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
		try
		{
			string text3;
			using (FileStream fileStream = File.Create(text2))
			{
				content.CopyTo(fileStream);
				fileStream.Position = 0L;
				text3 = Convert.ToHexString(SHA256.HashData(fileStream)).ToLowerInvariant();
			}
			if (text3 != name.Substring(0, 64))
			{
				return false;
			}
			try
			{
				File.Move(text2, text, overwrite: false);
			}
			catch (IOException) when (File.Exists(text))
			{
				return false;
			}
			return true;
		}
		finally
		{
			if (File.Exists(text2))
			{
				File.Delete(text2);
			}
		}
	}

	public static bool IsTextureName(string? name)
	{
		if (name != null)
		{
			int length = name.Length;
			if (length > 64 && length < 80 && name.Substring(0, 64).All(char.IsAsciiHexDigitLower) && name[64] == '.')
			{
				return TextureFiles.ImageExtensions.Contains(name.Substring(64));
			}
		}
		return false;
	}

	public string? TexturePath(string? name)
	{
		if (!IsTextureName(name))
		{
			return null;
		}
		string text = Path.Combine(TexturesFolder, name);
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	private string AssetPath(string id)
	{
		if (!MaterialAsset.IsValidId(id))
		{
			throw new InvalidDataException("Invalid material id: " + id);
		}
		return Path.Combine(BankFolder, id + ".json");
	}

	public string ThumbnailPath(string id)
	{
		return Path.Combine(BankFolder, id + ".png");
	}

	public IReadOnlyList<MaterialAsset> List()
	{
		List<MaterialAsset> list = new List<MaterialAsset>();
		foreach (string item in Directory.EnumerateFiles(BankFolder, "*.json"))
		{
			try
			{
				MaterialAsset materialAsset = Read(item);
				if ((object)materialAsset != null)
				{
					list.Add(materialAsset);
				}
			}
			catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is InvalidDataException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		}
		List<MaterialAsset> list2 = new List<MaterialAsset>();
		list2.AddRange(list.OrderBy((MaterialAsset a) => a.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy((MaterialAsset a) => a.Name, StringComparer.CurrentCultureIgnoreCase));
		return new _003C_003Ez__ReadOnlyList<MaterialAsset>(list2);
	}

	public MaterialAsset? Get(string id)
	{
		if (!MaterialAsset.IsValidId(id))
		{
			return null;
		}
		string path = AssetPath(id);
		if (!File.Exists(path))
		{
			return null;
		}
		return Read(path);
	}

	private static MaterialAsset? Read(string path)
	{
		MaterialAsset materialAsset = JsonSerializer.Deserialize<MaterialAsset>(File.ReadAllText(path), ProjectStorage.JsonOptions);
		if ((object)materialAsset == null || !MaterialAsset.IsValidId(materialAsset.Id) || Path.GetFileNameWithoutExtension(path) != materialAsset.Id)
		{
			return null;
		}
		return materialAsset with
		{
			Material = MaterialDefinitions.Validated(materialAsset.Material),
			Tags = (materialAsset.Tags.IsDefault ? ImmutableArray<string>.Empty : materialAsset.Tags)
		};
	}

	public MaterialAsset Save(MaterialAsset asset)
	{
		if (!MaterialAsset.IsValidId(asset.Id))
		{
			throw new InvalidDataException("Invalid material id: " + asset.Id);
		}
		if (string.IsNullOrWhiteSpace(asset.Name))
		{
			throw new InvalidDataException("A material needs a name.");
		}
		MaterialAsset materialAsset = Get(asset.Id);
		DateTimeOffset utcNow = DateTimeOffset.UtcNow;
		MaterialAsset materialAsset2 = asset with
		{
			Name = ((asset.Name.Trim().Length > 200) ? asset.Name.Trim().Substring(0, 200) : asset.Name.Trim()),
			Category = asset.Category.Trim(),
			Tags = (asset.Tags.IsDefault ? ImmutableArray<string>.Empty : ImmutableCollectionsMarshal.AsImmutableArray((from t in asset.Tags
				select t.Trim() into t
				where t.Length > 0
				select t).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())),
			Material = MaterialDefinitions.Validated(asset.Material),
			Created = (materialAsset?.Created ?? ((asset.Created == default(DateTimeOffset)) ? utcNow : asset.Created)),
			Modified = utcNow,
			Version = (materialAsset?.Version ?? 0) + 1
		};
		string text = AssetPath(materialAsset2.Id);
		string text2 = text + ".tmp";
		File.WriteAllText(text2, JsonSerializer.Serialize(materialAsset2, ProjectStorage.JsonOptions));
		File.Move(text2, text, overwrite: true);
		if (File.Exists(ThumbnailPath(materialAsset2.Id)) && materialAsset?.Material != materialAsset2.Material)
		{
			File.Delete(ThumbnailPath(materialAsset2.Id));
		}
		Changed?.Invoke();
		return materialAsset2;
	}

	public void Delete(string id)
	{
		string path = AssetPath(id);
		if (File.Exists(path))
		{
			File.Delete(path);
		}
		if (File.Exists(ThumbnailPath(id)))
		{
			File.Delete(ThumbnailPath(id));
		}
		Changed?.Invoke();
	}

	public static IEnumerable<string> TexturesOf(IEnumerable<CustomMaterial> materials)
	{
		return materials.SelectMany((CustomMaterial m) => m.TextureFiles()).Where(IsTextureName).Distinct(StringComparer.Ordinal);
	}
}
