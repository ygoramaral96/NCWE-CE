// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;

namespace NCWE.Core.Import;

public sealed class WorldImport(string format, string name)
{
	public string Format { get; } = format;

	public string Name { get; set; } = name;

	public List<ImportedObject> Objects { get; } = new List<ImportedObject>();

	public List<ImportedEdit> Edits { get; } = new List<ImportedEdit>();

	public SortedDictionary<string, int> Skipped { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

	public List<string> Notes { get; } = new List<string>();

	public void Skip(string kind, int count = 1)
	{
		Skipped[kind] = Skipped.GetValueOrDefault(kind) + count;
	}

	public void Note(string text)
	{
		if (!Notes.Contains(text))
		{
			Notes.Add(text);
		}
	}

	public void Add(WorldImport other, string? folder = null)
	{
		foreach (ImportedObject @object in other.Objects)
		{
			Objects.Add((folder == null) ? @object : (@object with
			{
				Folder = @object.Folder.Insert(0, folder)
			}));
		}
		Edits.AddRange(other.Edits);
		foreach (var (kind, count) in other.Skipped)
		{
			Skip(kind, count);
		}
		foreach (string note in other.Notes)
		{
			Note(note);
		}
	}

	public (Vector3 Minimum, Vector3 Maximum)? Bounds()
	{
		if (Objects.Count == 0)
		{
			return null;
		}
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		foreach (ImportedObject @object in Objects)
		{
			vector = Vector3.Min(vector, @object.Transform.Position);
			vector2 = Vector3.Max(vector2, @object.Transform.Position);
		}
		return (vector, vector2);
	}
}
