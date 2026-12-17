// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core;

public static class CustomDecalPaths
{
	public const string Root = "ncwe\\decals";

	public static string Folder(string id)
	{
		return "ncwe\\decals\\" + id;
	}

	public static string Material(string id)
	{
		return $"{"ncwe\\decals"}\\{id}\\{id}.mi";
	}

	public static string Texture(string id)
	{
		return $"{"ncwe\\decals"}\\{id}\\{id}_d.xbm";
	}

	public static string PreviewTexture(string id, int version)
	{
		return $"{"ncwe\\decals"}\\{id}\\v{version}\\d.xbm";
	}

	public static bool IsCustom(string? path)
	{
		return IdOf(path) != null;
	}

	public static string? IdOf(string? path)
	{
		if (path == null || !path.StartsWith("ncwe\\decals\\", StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".mi", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string[] array = path.Substring("ncwe\\decals".Length + 1).ToLowerInvariant().Split('\\');
		if (array.Length != 2 || !CustomMeshPaths.IsValidId(array[0]) || !(array[1] == array[0] + ".mi"))
		{
			return null;
		}
		return array[0];
	}
}
