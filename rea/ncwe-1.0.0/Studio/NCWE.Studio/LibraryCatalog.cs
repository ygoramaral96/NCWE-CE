using System;
using System.Collections.Generic;
using System.Linq;
using NCWE.Formats;

namespace NCWE.Studio;

internal static class LibraryCatalog
{
	public static readonly (string Name, string Glyph)[] Categories = new (string, string)[13]
	{
		("Decoration", "\ue790"),
		("Furniture", "\ue7b8"),
		("Architecture", "\ueb3c"),
		("Devices", "\ue7f4"),
		("Doors", "\ue8a1"),
		("Vegetation", "\ue8be"),
		("Vehicles", "\ue804"),
		("Characters", "\ue77b"),
		("Weapons and items", "\ueb4e"),
		("Effects", "\uf133"),
		("Environment", "\ue774"),
		("Quests", "\ue7c1"),
		("Other", "\uea86")
	};

	public static string CategoryOf(string path)
	{
		string text = path.ToLowerInvariant();
		if (text.Contains("\\devices\\doors\\") || text.Contains("\\decoration\\doors\\"))
		{
			return "Doors";
		}
		if (text.Contains("\\gameplay\\devices\\") || text.Contains("\\decoration\\electronics\\"))
		{
			return "Devices";
		}
		if (text.Contains("\\furniture\\"))
		{
			return "Furniture";
		}
		if (text.Contains("\\vegetation\\") || text.Contains("\\foliage\\") || text.Contains("\\trees\\"))
		{
			return "Vegetation";
		}
		if (text.Contains("\\environment\\decoration\\"))
		{
			return "Decoration";
		}
		if (text.Contains("\\environment\\architecture\\") || text.Contains("\\buildings\\"))
		{
			return "Architecture";
		}
		if (text.StartsWith("base\\vehicles\\") || text.StartsWith("ep1\\vehicles\\"))
		{
			return "Vehicles";
		}
		if (text.StartsWith("base\\characters\\") || text.StartsWith("ep1\\characters\\"))
		{
			return "Characters";
		}
		if (text.Contains("\\weapons\\") || text.Contains("\\items\\"))
		{
			return "Weapons and items";
		}
		if (text.Contains("\\fx\\"))
		{
			return "Effects";
		}
		if (text.Contains("\\environment\\"))
		{
			return "Environment";
		}
		if (text.StartsWith("base\\quest\\") || text.StartsWith("ep1\\quest\\"))
		{
			return "Quests";
		}
		return "Other";
	}

	private static bool Hidden(string path)
	{
		string text = path.ToLowerInvariant();
		if (!text.Contains("\\_external\\") && !text.Contains("\\road_meshes\\") && !text.Contains("\\_global\\terrain\\") && !text.Contains("\\proxy\\") && !text.EndsWith("_proxy.mesh") && !text.EndsWith("_mproxy.mesh") && !text.Contains("\\collision"))
		{
			return text.Contains("_shadow.mesh");
		}
		return true;
	}

	public static List<LibraryItem> Build(GameArchiveIndex index)
	{
		List<LibraryItem> list = new List<LibraryItem>();
		ArchiveResource[] meshes = index.Meshes;
		foreach (ArchiveResource archiveResource in meshes)
		{
			if (archiveResource.Path.Contains('\\') && !Hidden(archiveResource.Path))
			{
				list.Add(new LibraryItem(archiveResource, entity: false, CategoryOf(archiveResource.Path)));
			}
		}
		foreach (ArchiveResource item in index.ResourcesWithExtension(".ent"))
		{
			if (!Hidden(item.Path))
			{
				list.Add(new LibraryItem(item, entity: true, CategoryOf(item.Path)));
			}
		}
		Dictionary<string, int> order = Categories.Select(((string Name, string Glyph) c, int item) => (Name: c.Name, i: item)).ToDictionary(((string Name, int i) c) => c.Name, ((string Name, int i) c) => c.i);
		list.Sort((LibraryItem a, LibraryItem b) => (order[a.Category] == order[b.Category]) ? ((a.IsGenerated == b.IsGenerated) ? string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) : a.IsGenerated.CompareTo(b.IsGenerated)) : order[a.Category].CompareTo(order[b.Category]));
		return list;
	}

	public static List<LibraryItem> Search(IEnumerable<LibraryItem> source, string query, int limit)
	{
		string[] array = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return source.Take(limit).ToList();
		}
		List<(int, LibraryItem)> list = new List<(int, LibraryItem)>();
		foreach (LibraryItem item in source)
		{
			int num = 0;
			bool flag = true;
			string[] array2 = array;
			foreach (string value in array2)
			{
				if (item.SearchName.StartsWith(value, StringComparison.Ordinal))
				{
					num += 4;
					continue;
				}
				if (item.SearchName.Contains(value, StringComparison.Ordinal))
				{
					num += 3;
					continue;
				}
				if (item.SearchFolder.Contains(value, StringComparison.Ordinal))
				{
					num++;
					continue;
				}
				flag = false;
				break;
			}
			if (flag)
			{
				list.Add((item.IsGenerated ? (num - 3) : num, item));
			}
		}
		return list.OrderByDescending(((int Score, LibraryItem Item) s) => s.Score).ThenBy(((int Score, LibraryItem Item) s) => s.Item.Name.Length).ThenBy(((int Score, LibraryItem Item) s) => s.Item.Name, StringComparer.OrdinalIgnoreCase)
			.Take(limit)
			.Select(((int Score, LibraryItem Item) s) => s.Item)
			.ToList();
	}
}
