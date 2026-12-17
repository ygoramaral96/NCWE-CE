// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace NCWE.Core.Animation;

public sealed class AnimLibrary
{
	private readonly object _gate = new object();

	private Dictionary<string, AnimAsset>? _items;

	private Dictionary<string, LocomotionStyle>? _styles;

	public string Directory { get; }

	public long Revision { get; private set; }

	private string StylesFolder => Path.Combine(Directory, "_styles");

	public event Action? Changed;

	public AnimLibrary(string directory)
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
		return Path.Combine(Folder(id), "anim.json");
	}

	public string SourcePath(AnimAsset asset)
	{
		return Path.Combine(Folder(asset.Id), asset.SourceFile);
	}

	private Dictionary<string, AnimAsset> Items()
	{
		lock (_gate)
		{
			if (_items != null)
			{
				return _items;
			}
			Dictionary<string, AnimAsset> dictionary = new Dictionary<string, AnimAsset>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in System.IO.Directory.EnumerateDirectories(Directory))
			{
				string fileName = Path.GetFileName(item);
				if (CustomMeshPaths.IsValidId(fileName) && File.Exists(FilePath(fileName)))
				{
					try
					{
						AnimAsset animAsset = AnimAsset.FromJson(File.ReadAllText(FilePath(fileName)));
						animAsset.Id = fileName;
						dictionary[fileName] = animAsset;
					}
					catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException || ex is InvalidDataException) ? true : false)
					{
					}
				}
			}
			return _items = dictionary;
		}
	}

	public IReadOnlyList<AnimAsset> List()
	{
		lock (_gate)
		{
			List<AnimAsset> list = new List<AnimAsset>();
			list.AddRange(from a in Items().Values
				orderby a.Modified descending
				select a.Copy());
			return new _003C_003Ez__ReadOnlyList<AnimAsset>(list);
		}
	}

	public AnimAsset? Get(string id)
	{
		lock (_gate)
		{
			AnimAsset value;
			return Items().TryGetValue(id, out value) ? value.Copy() : null;
		}
	}

	public bool Contains(string id)
	{
		lock (_gate)
		{
			return Items().ContainsKey(id);
		}
	}

	public AnimAsset? Find(string idOrName)
	{
		lock (_gate)
		{
			Dictionary<string, AnimAsset> dictionary = Items();
			if (dictionary.TryGetValue(idOrName, out var value))
			{
				return value.Copy();
			}
			return dictionary.Values.FirstOrDefault((AnimAsset x) => x.Name.Equals(idOrName.Trim(), StringComparison.OrdinalIgnoreCase))?.Copy();
		}
	}

	public AnimAsset Import(string file, string clip, string? name = null)
	{
		if (!File.Exists(file))
		{
			throw new FileNotFoundException("The animation file is missing.", file);
		}
		return Save(new AnimAsset
		{
			Name = (name ?? (Path.GetFileNameWithoutExtension(file) + ((clip.Length > 0) ? (" " + clip) : ""))),
			Kind = AnimSourceKind.File,
			SourceFile = "source" + Path.GetExtension(file).ToLowerInvariant(),
			SourceClip = clip
		}, null, file);
	}

	public AnimAsset Save(AnimAsset asset, byte[]? thumbnailPng = null, string? copyFrom = null)
	{
		AnimAsset animAsset = asset.Copy();
		lock (_gate)
		{
			Dictionary<string, AnimAsset> dictionary = Items();
			if (animAsset.Id.Length == 0 || !CustomMeshPaths.IsValidId(animAsset.Id))
			{
				string text = CustomMeshPaths.NewId(animAsset.Name, "anim");
				int num = 2;
				while (dictionary.ContainsKey(text) || System.IO.Directory.Exists(Folder(text)))
				{
					text = CustomMeshPaths.NewId(animAsset.Name + " " + num, "anim");
					num++;
				}
				animAsset.Id = text;
				animAsset.Created = DateTimeOffset.UtcNow;
			}
			animAsset.Modified = DateTimeOffset.UtcNow;
			animAsset.Validated();
			System.IO.Directory.CreateDirectory(Folder(animAsset.Id));
			if (copyFrom != null)
			{
				File.Copy(copyFrom, SourcePath(animAsset), overwrite: true);
				if (copyFrom.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
				{
					CopyGltfFiles(copyFrom, Folder(animAsset.Id));
				}
			}
			string text2 = FilePath(animAsset.Id);
			File.WriteAllText(text2 + ".tmp", animAsset.ToJson());
			File.Move(text2 + ".tmp", text2, overwrite: true);
			if (thumbnailPng != null && thumbnailPng.Length > 0)
			{
				File.WriteAllBytes(ThumbnailPath(animAsset.Id), thumbnailPng);
			}
			dictionary[animAsset.Id] = animAsset.Copy();
		}
		Touched();
		return animAsset;
	}

	private static void CopyGltfFiles(string gltf, string folder)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(gltf));
			string directoryName = Path.GetDirectoryName(Path.GetFullPath(gltf));
			string[] array = new string[2] { "buffers", "images" };
			foreach (string propertyName in array)
			{
				if (!jsonDocument.RootElement.TryGetProperty(propertyName, out var value))
				{
					continue;
				}
				foreach (JsonElement item in value.EnumerateArray())
				{
					if (!item.TryGetProperty("uri", out var value2))
					{
						continue;
					}
					string text = value2.GetString();
					if (text != null && !text.StartsWith("data:", StringComparison.Ordinal))
					{
						string path = Uri.UnescapeDataString(text);
						string fullPath = Path.GetFullPath(Path.Combine(directoryName, path));
						string fullPath2 = Path.GetFullPath(Path.Combine(folder, path));
						if (fullPath.StartsWith(directoryName, StringComparison.OrdinalIgnoreCase) && fullPath2.StartsWith(Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
						{
							System.IO.Directory.CreateDirectory(Path.GetDirectoryName(fullPath2));
							File.Copy(fullPath, fullPath2, overwrite: true);
						}
					}
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException || ex is UriFormatException) ? true : false)
		{
		}
	}

	public AnimAsset? Rename(string id, string name)
	{
		AnimAsset animAsset = Get(id);
		if ((object)animAsset != null)
		{
			return Save(animAsset with
			{
				Name = name
			});
		}
		return null;
	}

	public AnimAsset? Duplicate(string id)
	{
		lock (_gate)
		{
			AnimAsset animAsset = Get(id);
			if ((object)animAsset == null)
			{
				return null;
			}
			AnimAsset animAsset2 = animAsset with
			{
				Name = animAsset.Name + " copy"
			};
			animAsset2.Id = "";
			return Save(animAsset2, File.Exists(ThumbnailPath(id)) ? File.ReadAllBytes(ThumbnailPath(id)) : null, (animAsset.Kind == AnimSourceKind.File && File.Exists(SourcePath(animAsset))) ? SourcePath(animAsset) : null);
		}
	}

	public bool Delete(string id)
	{
		lock (_gate)
		{
			if (!Items().Remove(id))
			{
				return false;
			}
			try
			{
				System.IO.Directory.Delete(Folder(id), recursive: true);
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
		Touched();
		return true;
	}

	private Dictionary<string, LocomotionStyle> Styles()
	{
		lock (_gate)
		{
			if (_styles != null)
			{
				return _styles;
			}
			Dictionary<string, LocomotionStyle> dictionary = new Dictionary<string, LocomotionStyle>(StringComparer.OrdinalIgnoreCase);
			if (System.IO.Directory.Exists(StylesFolder))
			{
				foreach (string item in System.IO.Directory.EnumerateFiles(StylesFolder, "*.json"))
				{
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item);
					if (CustomMeshPaths.IsValidId(fileNameWithoutExtension))
					{
						try
						{
							LocomotionStyle locomotionStyle = LocomotionStyle.FromJson(File.ReadAllText(item));
							locomotionStyle.Id = fileNameWithoutExtension;
							dictionary[fileNameWithoutExtension] = locomotionStyle;
						}
						catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException || ex is InvalidDataException) ? true : false)
						{
						}
					}
				}
			}
			return _styles = dictionary;
		}
	}

	public IReadOnlyList<LocomotionStyle> ListStyles()
	{
		lock (_gate)
		{
			List<LocomotionStyle> list = new List<LocomotionStyle>();
			list.AddRange(from s in Styles().Values
				orderby s.Modified descending
				select s.Copy());
			return new _003C_003Ez__ReadOnlyList<LocomotionStyle>(list);
		}
	}

	public LocomotionStyle? GetStyle(string id)
	{
		lock (_gate)
		{
			LocomotionStyle value;
			return Styles().TryGetValue(id, out value) ? value.Copy() : Styles().Values.FirstOrDefault((LocomotionStyle x) => x.Name.Equals(id, StringComparison.OrdinalIgnoreCase))?.Copy();
		}
	}

	public LocomotionStyle SaveStyle(LocomotionStyle style)
	{
		LocomotionStyle locomotionStyle = style.Copy();
		lock (_gate)
		{
			Dictionary<string, LocomotionStyle> dictionary = Styles();
			if (locomotionStyle.Id.Length == 0 || !CustomMeshPaths.IsValidId(locomotionStyle.Id))
			{
				string text = CustomMeshPaths.NewId(locomotionStyle.Graph.Name, "style");
				int num = 2;
				while (dictionary.ContainsKey(text))
				{
					text = CustomMeshPaths.NewId(locomotionStyle.Graph.Name + " " + num, "style");
					num++;
				}
				locomotionStyle.Id = text;
			}
			locomotionStyle.Modified = DateTimeOffset.UtcNow;
			System.IO.Directory.CreateDirectory(StylesFolder);
			string text2 = Path.Combine(StylesFolder, locomotionStyle.Id + ".json");
			File.WriteAllText(text2 + ".tmp", locomotionStyle.ToJson());
			File.Move(text2 + ".tmp", text2, overwrite: true);
			dictionary[locomotionStyle.Id] = locomotionStyle.Copy();
		}
		Touched();
		return locomotionStyle;
	}

	public bool DeleteStyle(string id)
	{
		lock (_gate)
		{
			if (!Styles().Remove(id))
			{
				return false;
			}
			try
			{
				File.Delete(Path.Combine(StylesFolder, id + ".json"));
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
		Touched();
		return true;
	}

	private void Touched()
	{
		lock (_gate)
		{
			Revision++;
		}
		Changed?.Invoke();
	}
}
