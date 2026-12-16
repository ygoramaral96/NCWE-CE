using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using NCWE.Studio.Session;

namespace NCWE.Studio;

internal sealed class LibraryStore
{
	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public List<string> Folders { get; set; }

	public List<LibraryFavorite> Favorites { get; set; }

	public List<string> Recent { get; set; }

	public int[]? WindowSize { get; set; }

	public string Scope { get; set; }

	public string? ScopeValue { get; set; }

	public string KindFilter { get; set; }

	public bool SmallCards { get; set; }

	private static string FilePath => Path.Combine(StudioSettings.StateDirectory, "library.json");

	public static LibraryStore Load()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				LibraryStore libraryStore = JsonSerializer.Deserialize<LibraryStore>(File.ReadAllText(FilePath), Options);
				if (libraryStore != null)
				{
					if (libraryStore.Folders.Count == 0)
					{
						libraryStore.Folders.Add(Loc.T("Favorites"));
					}
					return libraryStore;
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		return new LibraryStore();
	}

	public void Save()
	{
		try
		{
			Directory.CreateDirectory(StudioSettings.StateDirectory);
			string text = FilePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(this, Options));
			File.Move(text, FilePath, overwrite: true);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	public bool IsFavorite(string path)
	{
		return Favorites.Any((LibraryFavorite f) => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
	}

	public bool IsIn(string path, string folder)
	{
		return Favorites.Any((LibraryFavorite f) => f.Folder == folder && string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
	}

	public void Add(string path, string folder, string appearance = "")
	{
		if (!Folders.Contains(folder))
		{
			Folders.Add(folder);
		}
		int num = Favorites.FindIndex((LibraryFavorite f) => f.Folder == folder && string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
		if (num < 0)
		{
			Favorites.Add(new LibraryFavorite(path, folder, DateTime.UtcNow)
			{
				Appearance = appearance
			});
		}
		else if (appearance.Length > 0)
		{
			Favorites[num] = Favorites[num] with
			{
				Appearance = appearance
			};
		}
		Save();
	}

	public void Remove(string path, string? folder = null)
	{
		Favorites.RemoveAll((LibraryFavorite f) => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase) && (folder == null || f.Folder == folder));
		Save();
	}

	public void Touch(string path)
	{
		Recent.RemoveAll((string p) => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
		Recent.Insert(0, path);
		if (Recent.Count > 60)
		{
			Recent.RemoveRange(60, Recent.Count - 60);
		}
		Save();
	}

	public bool AddFolder(string name)
	{
		name = name.Trim();
		if (name.Length == 0 || Folders.Contains(name, StringComparer.OrdinalIgnoreCase))
		{
			return false;
		}
		Folders.Add(name);
		Save();
		return true;
	}

	public void RenameFolder(string from, string to)
	{
		to = to.Trim();
		if (to.Length == 0 || from == to || Folders.Contains(to, StringComparer.OrdinalIgnoreCase))
		{
			return;
		}
		int num = Folders.IndexOf(from);
		if (num >= 0)
		{
			Folders[num] = to;
			Favorites = Favorites.Select((LibraryFavorite f) => (!(f.Folder == from)) ? f : (f with
			{
				Folder = to
			})).ToList();
			Save();
		}
	}

	public void DeleteFolder(string name)
	{
		Folders.Remove(name);
		Favorites.RemoveAll((LibraryFavorite f) => f.Folder == name);
		if (Folders.Count == 0)
		{
			Folders.Add(Loc.T("Favorites"));
		}
		Save();
	}

	public LibraryStore()
	{
		int num = 1;
		List<string> list = new List<string>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = "Favorites";
		Folders = list;
		Favorites = new List<LibraryFavorite>();
		Recent = new List<string>();
		Scope = "All";
		KindFilter = "All";
		base._002Ector();
	}
}
