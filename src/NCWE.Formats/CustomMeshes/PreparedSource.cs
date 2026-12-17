// SPDX-License-Identifier: GPL-3.0-only
using System.IO;

namespace NCWE.Formats.CustomMeshes;

public sealed record PreparedSource(string ModelPath, string Folder, bool Unpacked, string? License)
{
	public string? ArchiveName { get; init; }

	public string Name
	{
		get
		{
			string archiveName = ArchiveName;
			return Pretty((archiveName != null && (Unpacked || Generic(ModelPath))) ? archiveName : Path.GetFileNameWithoutExtension(ModelPath));
		}
	}

	private static bool Generic(string path)
	{
		switch (Path.GetFileNameWithoutExtension(path).ToLowerInvariant())
		{
		case "scene":
		case "model":
		case "mesh":
		case "untitled":
			return true;
		default:
			return false;
		}
	}

	private static string Pretty(string name)
	{
		string text = name.Replace('_', ' ').Replace('-', ' ').Trim();
		if (text == null || text.Length <= 0)
		{
			return "Mesh";
		}
		return char.ToUpperInvariant(text[0]) + text.Substring(1);
	}
}
