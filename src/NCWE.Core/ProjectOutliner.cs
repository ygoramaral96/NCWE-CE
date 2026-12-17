// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;

namespace NCWE.Core;

public sealed record ProjectOutliner(ImmutableDictionary<string, OutlinerFolder> Folders, ImmutableDictionary<string, OutlinerEntry> Entries)
{
	public static ProjectOutliner Empty { get; } = new ProjectOutliner(ImmutableDictionary<string, OutlinerFolder>.Empty, ImmutableDictionary<string, OutlinerEntry>.Empty);

	public static readonly ImmutableArray<(string Name, string Color)> Palette = ImmutableCollectionsMarshal.AsImmutableArray(new (string, string)[8]
	{
		("Red", "#E05D5D"),
		("Orange", "#E8934A"),
		("Yellow", "#D9C24A"),
		("Green", "#6DBA6A"),
		("Teal", "#4FB8B0"),
		("Blue", "#4F8FE0"),
		("Violet", "#9C7BE0"),
		("Pink", "#DE6FB4")
	});

	public static string NewFolderId()
	{
		return "f:" + Guid.NewGuid().ToString("N");
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex ColorPattern()
	{
		return _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__ColorPattern_5.Instance;
	}

	public static bool IsColor(string? color)
	{
		if (color != null)
		{
			return ColorPattern().IsMatch(color);
		}
		return true;
	}

	public OutlinerEntry EntryOf(string id)
	{
		return Entries.GetValueOrDefault(id) ?? new OutlinerEntry();
	}

	public string? FolderOf(string id)
	{
		string text = Entries.GetValueOrDefault(id)?.Folder;
		if (text == null || !Folders.ContainsKey(text))
		{
			return null;
		}
		return text;
	}

	public IEnumerable<OutlinerFolder> ChildFolders(string? parent)
	{
		return (from f in Folders.Values
			where f.Parent == parent
			orderby f.Order
			select f).ThenBy((OutlinerFolder f) => f.Name, StringComparer.OrdinalIgnoreCase);
	}

	public IReadOnlySet<string> Subtree(string folder)
	{
		HashSet<string> hashSet = new HashSet<string> { folder };
		bool flag = true;
		while (flag)
		{
			flag = false;
			foreach (OutlinerFolder value in Folders.Values)
			{
				string parent = value.Parent;
				if (parent != null && hashSet.Contains(parent) && hashSet.Add(value.Id))
				{
					flag = true;
				}
			}
		}
		return hashSet;
	}

	public string PathOf(string? folder)
	{
		List<string> list = new List<string>();
		int num = 0;
		OutlinerFolder value;
		while (folder != null && Folders.TryGetValue(folder, out value) && num < 64)
		{
			list.Insert(0, value.Name);
			folder = value.Parent;
			num++;
		}
		return string.Join(" / ", list);
	}

	public ProjectOutliner AddFolder(string id, string name, string? parent, string? color = null)
	{
		if (!id.StartsWith("f:", StringComparison.Ordinal) || Folders.ContainsKey(id))
		{
			throw new InvalidOperationException("A new folder needs a new f: identity.");
		}
		if (parent != null && !Folders.ContainsKey(parent))
		{
			throw new InvalidOperationException("The parent folder no longer exists.");
		}
		double order = (from f in Folders.Values
			where f.Parent == parent
			select f.Order).DefaultIfEmpty(0.0).Max() + 1.0;
		return this with
		{
			Folders = Folders.Add(id, new OutlinerFolder(id, CleanName(name))
			{
				Parent = parent,
				Color = CheckedColor(color),
				Order = order
			})
		};
	}

	public ProjectOutliner RenameFolder(string id, string name)
	{
		return WithFolder(id, (OutlinerFolder f) => f with
		{
			Name = CleanName(name)
		});
	}

	public ProjectOutliner SetFolderColor(string id, string? color)
	{
		return WithFolder(id, (OutlinerFolder f) => f with
		{
			Color = CheckedColor(color)
		});
	}

	public ProjectOutliner MoveFolders(IEnumerable<string> ids, string? parent)
	{
		ProjectOutliner projectOutliner = this;
		foreach (string id in ids)
		{
			if (Folders.ContainsKey(id))
			{
				if (parent != null && (!Folders.ContainsKey(parent) || Subtree(id).Contains(parent)))
				{
					throw new InvalidOperationException("A folder cannot be moved inside itself.");
				}
				projectOutliner = projectOutliner.WithFolder(id, (OutlinerFolder f) => f with
				{
					Parent = parent
				});
			}
		}
		return projectOutliner;
	}

	public ProjectOutliner DeleteFolder(string id)
	{
		if (!Folders.TryGetValue(id, out OutlinerFolder value))
		{
			return this;
		}
		ImmutableDictionary<string, OutlinerFolder> immutableDictionary = Folders.Remove(id);
		OutlinerFolder[] array = immutableDictionary.Values.Where((OutlinerFolder f) => f.Parent == id).ToArray();
		foreach (OutlinerFolder outlinerFolder in array)
		{
			immutableDictionary = immutableDictionary.SetItem(outlinerFolder.Id, outlinerFolder with
			{
				Parent = value.Parent
			});
		}
		ImmutableDictionary<string, OutlinerEntry> entries = Entries;
		foreach (var (id2, outlinerEntry2) in Entries.Where((KeyValuePair<string, OutlinerEntry> e) => e.Value.Folder == id))
		{
			entries = Set(entries, id2, outlinerEntry2 with
			{
				Folder = value.Parent
			});
		}
		return new ProjectOutliner(immutableDictionary, entries);
	}

	public ProjectOutliner DeleteSubtree(string id)
	{
		if (!Folders.ContainsKey(id))
		{
			return this;
		}
		IReadOnlySet<string> doomed = Subtree(id);
		ImmutableDictionary<string, OutlinerFolder> folders = Folders.RemoveRange(doomed);
		ImmutableDictionary<string, OutlinerEntry> entries = Entries.RemoveRange((from e in Entries.Where((KeyValuePair<string, OutlinerEntry> e) =>
			{
				string folder = e.Value.Folder;
				return folder != null && doomed.Contains(folder);
			})
			select e.Key).ToArray());
		return new ProjectOutliner(folders, entries);
	}

	public ProjectOutliner Update(IEnumerable<string> ids, Func<OutlinerEntry, OutlinerEntry> change)
	{
		ImmutableDictionary<string, OutlinerEntry> immutableDictionary = Entries;
		foreach (string id in ids)
		{
			immutableDictionary = Set(immutableDictionary, id, change(immutableDictionary.GetValueOrDefault(id) ?? new OutlinerEntry()));
		}
		return this with
		{
			Entries = immutableDictionary
		};
	}

	public ProjectOutliner SetHidden(IEnumerable<string> objects, IEnumerable<string> folders, bool hidden)
	{
		ProjectOutliner projectOutliner = Update(objects, (OutlinerEntry e) => e with
		{
			Hidden = hidden
		});
		foreach (string folder in folders)
		{
			if (Folders.ContainsKey(folder))
			{
				projectOutliner = projectOutliner.WithFolder(folder, (OutlinerFolder f) => f with
				{
					Hidden = hidden
				});
			}
		}
		return projectOutliner;
	}

	public ProjectOutliner SetLocked(IEnumerable<string> objects, IEnumerable<string> folders, bool locked)
	{
		ProjectOutliner projectOutliner = Update(objects, (OutlinerEntry e) => e with
		{
			Locked = locked
		});
		foreach (string folder in folders)
		{
			if (Folders.ContainsKey(folder))
			{
				projectOutliner = projectOutliner.WithFolder(folder, (OutlinerFolder f) => f with
				{
					Locked = locked
				});
			}
		}
		return projectOutliner;
	}

	public ProjectOutliner Revealed(bool hidden, bool locked)
	{
		ProjectOutliner projectOutliner = this;
		OutlinerFolder[] array = Folders.Values.Where((OutlinerFolder f) => (hidden && f.Hidden) || (locked && f.Locked)).ToArray();
		foreach (OutlinerFolder outlinerFolder in array)
		{
			projectOutliner = projectOutliner.WithFolder(outlinerFolder.Id, (OutlinerFolder x) => x with
			{
				Hidden = (!hidden && x.Hidden),
				Locked = (!locked && x.Locked)
			});
		}
		string[] ids = (from e in Entries
			where (hidden && e.Value.Hidden) || (locked && e.Value.Locked)
			select e.Key).ToArray();
		return projectOutliner.Update(ids, (OutlinerEntry e) => e with
		{
			Hidden = (!hidden && e.Hidden),
			Locked = (!locked && e.Locked)
		});
	}

	public IReadOnlySet<string> Flagged(bool locked)
	{
		Dictionary<string, bool> folders = new Dictionary<string, bool>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (var (item, outlinerEntry2) in Entries)
		{
			if ((locked ? outlinerEntry2.Locked : outlinerEntry2.Hidden) || FolderFlag(outlinerEntry2.Folder))
			{
				hashSet.Add(item);
			}
		}
		return hashSet;
		bool FolderFlag(string? id)
		{
			if (id == null || !Folders.TryGetValue(id, out OutlinerFolder value))
			{
				return false;
			}
			if (folders.TryGetValue(id, out var value2))
			{
				return value2;
			}
			folders[id] = false;
			return folders[id] = (locked ? value.Locked : value.Hidden) || FolderFlag(value.Parent);
		}
	}

	public bool FolderFlagged(string? id, bool locked)
	{
		int num = 0;
		OutlinerFolder value;
		while (id != null && Folders.TryGetValue(id, out value) && num < 64)
		{
			if (locked ? value.Locked : value.Hidden)
			{
				return true;
			}
			id = value.Parent;
			num++;
		}
		return false;
	}

	public ProjectOutliner MoveObjects(IEnumerable<string> ids, string? folder)
	{
		if (folder != null && !Folders.ContainsKey(folder))
		{
			throw new InvalidOperationException("The folder no longer exists.");
		}
		return Update(ids, (OutlinerEntry e) => e with
		{
			Folder = folder
		});
	}

	public ProjectOutliner Reorder(IReadOnlyList<string> folderIds, IReadOnlyList<string> objectIds)
	{
		ProjectOutliner projectOutliner = this;
		int i;
		for (i = 0; i < folderIds.Count; i++)
		{
			if (Folders.ContainsKey(folderIds[i]))
			{
				projectOutliner = projectOutliner.WithFolder(folderIds[i], (OutlinerFolder f) => f with
				{
					Order = i + 1
				});
			}
		}
		for (int num = 0; num < objectIds.Count; num++)
		{
			int order = num + 1;
			projectOutliner = projectOutliner.Update(new _003C_003Ez__ReadOnlySingleElementList<string>(objectIds[num]), (OutlinerEntry e) => e with
			{
				Order = order
			});
		}
		return projectOutliner;
	}

	public ProjectOutliner Pruned(Func<string, bool> exists)
	{
		string[] array = Entries.Keys.Where((string k) => !exists(k)).ToArray();
		if (array.Length != 0)
		{
			return this with
			{
				Entries = Entries.RemoveRange(array)
			};
		}
		return this;
	}

	public ProjectOutliner Repaired()
	{
		ImmutableDictionary<string, OutlinerFolder> immutableDictionary = Folders;
		foreach (var (text2, outlinerFolder2) in Folders)
		{
			if (outlinerFolder2.Parent == null)
			{
				continue;
			}
			HashSet<string> hashSet = new HashSet<string> { text2 };
			bool flag = false;
			for (string text3 = outlinerFolder2.Parent; text3 != null; text3 = immutableDictionary.GetValueOrDefault(text3)?.Parent)
			{
				if (!immutableDictionary.ContainsKey(text3) || !hashSet.Add(text3))
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				immutableDictionary = immutableDictionary.SetItem(text2, outlinerFolder2 with
				{
					Parent = null
				});
			}
		}
		if (immutableDictionary != Folders)
		{
			return this with
			{
				Folders = immutableDictionary
			};
		}
		return this;
	}

	public ProjectOutliner Validated()
	{
		string key;
		foreach (KeyValuePair<string, OutlinerFolder> folder in Folders)
		{
			folder.Deconstruct(out key, out var value);
			string text = key;
			OutlinerFolder outlinerFolder = value;
			if (text != outlinerFolder.Id || !text.StartsWith("f:", StringComparison.Ordinal))
			{
				throw new InvalidDataException("An outliner folder has an invalid identity.");
			}
			if (string.IsNullOrWhiteSpace(outlinerFolder.Name) || outlinerFolder.Name.Length > 200)
			{
				throw new InvalidDataException("An outliner folder needs a name.");
			}
			if (!IsColor(outlinerFolder.Color))
			{
				throw new InvalidDataException("An outliner colour must be #RRGGBB.");
			}
			if (!double.IsFinite(outlinerFolder.Order))
			{
				throw new InvalidDataException("An outliner order must be finite.");
			}
			HashSet<string> hashSet = new HashSet<string>();
			for (string text2 = outlinerFolder.Parent; text2 != null; text2 = Folders.GetValueOrDefault(text2)?.Parent)
			{
				if (!Folders.ContainsKey(text2) || !hashSet.Add(text2) || text2 == text)
				{
					throw new InvalidDataException("An outliner folder has a missing or circular parent.");
				}
			}
		}
		foreach (KeyValuePair<string, OutlinerEntry> entry in Entries)
		{
			entry.Deconstruct(out key, out var value2);
			string value3 = key;
			OutlinerEntry outlinerEntry = value2;
			if (string.IsNullOrWhiteSpace(value3))
			{
				throw new InvalidDataException("An outliner entry has no object.");
			}
			if (!IsColor(outlinerEntry.Color))
			{
				throw new InvalidDataException("An outliner colour must be #RRGGBB.");
			}
			if (!double.IsFinite(outlinerEntry.Order))
			{
				throw new InvalidDataException("An outliner order must be finite.");
			}
			key = outlinerEntry.Label;
			if (key != null && key.Length > 200)
			{
				throw new InvalidDataException("An outliner name is too long.");
			}
		}
		return this;
	}

	private ProjectOutliner WithFolder(string id, Func<OutlinerFolder, OutlinerFolder> change)
	{
		if (!Folders.TryGetValue(id, out OutlinerFolder value))
		{
			throw new InvalidOperationException("The folder no longer exists.");
		}
		return this with
		{
			Folders = Folders.SetItem(id, change(value))
		};
	}

	private static ImmutableDictionary<string, OutlinerEntry> Set(ImmutableDictionary<string, OutlinerEntry> entries, string id, OutlinerEntry entry)
	{
		if (!entry.IsEmpty)
		{
			return entries.SetItem(id, entry);
		}
		return entries.Remove(id);
	}

	private static string CleanName(string name)
	{
		name = name.Trim();
		if (name.Length == 0)
		{
			throw new InvalidOperationException("A folder needs a name.");
		}
		if (name.Length <= 200)
		{
			return name;
		}
		return name.Substring(0, 200);
	}

	private static string? CheckedColor(string? color)
	{
		if (!IsColor(color))
		{
			throw new InvalidOperationException("A colour must be #RRGGBB.");
		}
		return color;
	}
}
