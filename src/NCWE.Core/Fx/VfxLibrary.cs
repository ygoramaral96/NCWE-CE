// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace NCWE.Core.Fx;

public sealed class VfxLibrary
{
	private readonly object _gate = new object();

	private Dictionary<string, VfxAsset>? _items;

	private Dictionary<ulong, string>? _textureHashes;

	public string Directory { get; }

	public long Revision { get; private set; }

	public string TexturesFolder => Path.Combine(Directory, "_textures");

	public event Action? Changed;

	public VfxLibrary(string directory)
	{
		Directory = directory;
		System.IO.Directory.CreateDirectory(directory);
	}

	public string Folder(string id)
	{
		return Path.Combine(Directory, id);
	}

	public string ThumbnailPath(string id)
	{
		return Path.Combine(Folder(id), "thumbnail.png");
	}

	private string FilePath(string id)
	{
		return Path.Combine(Folder(id), "vfx.json");
	}

	private Dictionary<string, VfxAsset> Items()
	{
		lock (_gate)
		{
			if (_items != null)
			{
				return _items;
			}
			Dictionary<string, VfxAsset> dictionary = new Dictionary<string, VfxAsset>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in System.IO.Directory.EnumerateDirectories(Directory))
			{
				string fileName = Path.GetFileName(item);
				if (CustomMeshPaths.IsValidId(fileName) && File.Exists(FilePath(fileName)))
				{
					try
					{
						VfxAsset vfxAsset = VfxAsset.FromJson(File.ReadAllText(FilePath(fileName)));
						vfxAsset.Id = fileName;
						dictionary[fileName] = vfxAsset;
					}
					catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException || ex is InvalidDataException) ? true : false)
					{
					}
				}
			}
			return _items = dictionary;
		}
	}

	public IReadOnlyList<VfxAsset> List()
	{
		lock (_gate)
		{
			return (from a in Items().Values
				orderby a.Modified descending
				select a.Clone()).ToList();
		}
	}

	public VfxAsset? Get(string id)
	{
		lock (_gate)
		{
			VfxAsset value;
			return Items().TryGetValue(id, out value) ? value.Clone() : null;
		}
	}

	public bool Contains(string id)
	{
		lock (_gate)
		{
			return Items().ContainsKey(id);
		}
	}

	public VfxAsset? Find(string idOrName)
	{
		lock (_gate)
		{
			Dictionary<string, VfxAsset> dictionary = Items();
			if (dictionary.TryGetValue(idOrName, out var value))
			{
				return value.Clone();
			}
			return dictionary.Values.FirstOrDefault((VfxAsset x) => x.Name.Equals(idOrName.Trim(), StringComparison.OrdinalIgnoreCase))?.Clone();
		}
	}

	public VfxAsset Save(VfxAsset asset, byte[]? thumbnailPng = null)
	{
		VfxAsset vfxAsset = asset.Clone();
		lock (_gate)
		{
			Dictionary<string, VfxAsset> dictionary = Items();
			if (vfxAsset.Id.Length == 0 || !CustomMeshPaths.IsValidId(vfxAsset.Id))
			{
				string text = CustomMeshPaths.NewId(vfxAsset.Name, "vfx");
				int num = 2;
				while (dictionary.ContainsKey(text) || System.IO.Directory.Exists(Folder(text)))
				{
					text = CustomMeshPaths.NewId(vfxAsset.Name + " " + num, "vfx");
					num++;
				}
				vfxAsset.Id = text;
				vfxAsset.Created = DateTimeOffset.UtcNow;
			}
			vfxAsset.Modified = DateTimeOffset.UtcNow;
			vfxAsset.Validated();
			System.IO.Directory.CreateDirectory(Folder(vfxAsset.Id));
			string text2 = FilePath(vfxAsset.Id);
			File.WriteAllText(text2 + ".tmp", vfxAsset.ToJson());
			File.Move(text2 + ".tmp", text2, overwrite: true);
			if (thumbnailPng != null && thumbnailPng.Length > 0)
			{
				File.WriteAllBytes(ThumbnailPath(vfxAsset.Id), thumbnailPng);
			}
			dictionary[vfxAsset.Id] = vfxAsset.Clone();
		}
		Touched();
		return vfxAsset;
	}

	public void SaveThumbnail(string id, byte[] png)
	{
		if (Contains(id) && png.Length != 0)
		{
			File.WriteAllBytes(ThumbnailPath(id), png);
			Touched();
		}
	}

	public VfxAsset Rename(string id, string name)
	{
		VfxAsset vfxAsset = Get(id) ?? throw new InvalidOperationException("This effect is no longer in your library.");
		if (string.IsNullOrWhiteSpace(name))
		{
			throw new ArgumentException("An effect needs a name.");
		}
		vfxAsset.Name = name.Trim();
		return Save(vfxAsset);
	}

	public VfxAsset Duplicate(string id)
	{
		VfxAsset vfxAsset = Get(id) ?? throw new InvalidOperationException("This effect is no longer in your library.");
		vfxAsset.Id = "";
		vfxAsset.Name += " copy";
		VfxAsset vfxAsset2 = Save(vfxAsset);
		if (File.Exists(ThumbnailPath(id)))
		{
			File.Copy(ThumbnailPath(id), ThumbnailPath(vfxAsset2.Id), overwrite: true);
		}
		return vfxAsset2;
	}

	public void Delete(string id)
	{
		lock (_gate)
		{
			if (!Items().Remove(id))
			{
				throw new InvalidOperationException("This effect is no longer in your library.");
			}
			try
			{
				System.IO.Directory.Delete(Folder(id), recursive: true);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		}
		Touched();
	}

	private void Touched()
	{
		Revision++;
		Changed?.Invoke();
	}

	public string TextureFile(string name)
	{
		return Path.Combine(TexturesFolder, name + ".png");
	}

	public string? TextureFileByHash(ulong hash)
	{
		lock (_gate)
		{
			if (_textureHashes == null)
			{
				_textureHashes = new Dictionary<ulong, string>();
				if (System.IO.Directory.Exists(TexturesFolder))
				{
					foreach (string item in System.IO.Directory.EnumerateFiles(TexturesFolder, "*.png"))
					{
						_textureHashes[CustomMeshInfo.Fnv1a64(VfxPaths.Texture(Path.GetFileNameWithoutExtension(item).ToLowerInvariant()))] = item;
					}
				}
			}
			return _textureHashes.GetValueOrDefault(hash);
		}
	}

	public IReadOnlyList<string> Textures()
	{
		if (!System.IO.Directory.Exists(TexturesFolder))
		{
			return new List<string>();
		}
		return (from f in System.IO.Directory.EnumerateFiles(TexturesFolder, "*.png")
			select Path.GetFileNameWithoutExtension(f).ToLowerInvariant()).Order().ToList();
	}

	public string SaveTexture(string name, byte[] png)
	{
		string name2 = TextureId(name);
		System.IO.Directory.CreateDirectory(TexturesFolder);
		File.WriteAllBytes(TextureFile(name2), png);
		lock (_gate)
		{
			_textureHashes = null;
		}
		Touched();
		return VfxPaths.Texture(name2);
	}

	public static string TextureId(string name)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = name.ToLowerInvariant();
		foreach (char c in text)
		{
			bool flag;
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
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				stringBuilder.Append(c);
			}
			else if (stringBuilder.Length > 0)
			{
				if (stringBuilder[stringBuilder.Length - 1] != '_')
				{
					stringBuilder.Append('_');
				}
			}
			if (stringBuilder.Length >= 64)
			{
				break;
			}
		}
		string text2 = stringBuilder.ToString().Trim('_');
		if (text2.Length != 0)
		{
			return text2;
		}
		return "texture";
	}

	public IReadOnlyList<VfxAsset> ImportPackage(string path, string? prefix = null)
	{
		string text = (File.Exists(path) ? Path.GetDirectoryName(Path.GetFullPath(path)) : Path.GetFullPath(path));
		string[] array = ((!File.Exists(path)) ? System.IO.Directory.EnumerateFiles(text, "*.vfx.json", SearchOption.AllDirectories).Order().ToArray() : new string[1] { Path.GetFullPath(path) });
		if (array.Length == 0)
		{
			throw new FileNotFoundException("No .vfx.json effect in " + path);
		}
		prefix = TextureId(prefix ?? Path.GetFileName(text.TrimEnd(new char[2] { '\\', '/' })));
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		List<VfxAsset> list = new List<VfxAsset>();
		string[] array2 = array;
		foreach (string path2 in array2)
		{
			VfxAsset vfxAsset = VfxAsset.FromJson(File.ReadAllText(path2));
			vfxAsset.Id = "";
			foreach (VfxEmitter emitter in vfxAsset.Emitters)
			{
				foreach (KeyValuePair<string, string> item in emitter.Renderer.Textures.ToList())
				{
					item.Deconstruct(out var key, out var value);
					string key2 = key;
					string text2 = value;
					if (!text2.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					string fullPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path2), text2.Replace('\\', '/')));
					if (!dictionary.TryGetValue(fullPath, out var value2))
					{
						if (!File.Exists(fullPath))
						{
							emitter.Renderer.Textures.Remove(key2);
							continue;
						}
						value = (dictionary[fullPath] = SaveTexture(prefix + "_" + Path.GetFileNameWithoutExtension(fullPath), File.ReadAllBytes(fullPath)));
						value2 = value;
					}
					emitter.Renderer.Textures[key2] = value2;
				}
			}
			list.Add(Save(vfxAsset));
		}
		return list;
	}
}
