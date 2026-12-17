// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Fx;

public static class VfxPaths
{
	public const string Root = "ncwe\\vfx";

	public static string Effect(string id)
	{
		return $"{"ncwe\\vfx"}\\{id}\\{id}.effect";
	}

	public static string Particle(string id)
	{
		return $"{"ncwe\\vfx"}\\{id}\\{id}.particle";
	}

	public static string? IdOf(string? path)
	{
		if (path == null || !path.StartsWith("ncwe\\vfx\\", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string[] array = path.Substring("ncwe\\vfx".Length + 1).ToLowerInvariant().Split('\\');
		if (array.Length != 2 || !CustomMeshPaths.IsValidId(array[0]) || (!(array[1] == array[0] + ".effect") && !(array[1] == array[0] + ".particle")))
		{
			return null;
		}
		return array[0];
	}

	public static bool IsCustom(string? path)
	{
		return IdOf(path) != null;
	}

	public static string Texture(string name)
	{
		return "ncwe\\vfx\\textures\\" + name + ".xbm";
	}

	public static string? TextureName(string? path)
	{
		if (path == null || !path.StartsWith("ncwe\\vfx\\textures\\", StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".xbm", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		int length = "ncwe\\vfx\\textures\\".Length;
		string text = path.Substring(length, path.Length - 4 - length).ToLowerInvariant();
		if (!CustomMeshPaths.IsValidId(text))
		{
			return null;
		}
		return text;
	}
}
