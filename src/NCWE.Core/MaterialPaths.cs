// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NCWE.Core;

public static class MaterialPaths
{
	public const string Root = "ncwe\\materials";

	public static string Folder(Guid project)
	{
		return $"{"ncwe\\materials"}\\{project:N}";
	}

	public static string Instance(Guid project, ProjectMaterial material)
	{
		return $"{Folder(project)}\\{material.Key}\\{material.Key}.mi";
	}

	public static string Texture(Guid project, ProjectMaterial material, string channel)
	{
		return $"{Folder(project)}\\{material.Key}\\{Clean(channel)}.xbm";
	}

	public static string Variant(Guid project, MeshReference mesh, IEnumerable<SlotMaterial> slots)
	{
		return Folder(project) + "\\variants\\" + VariantKey(mesh, slots) + ".mesh";
	}

	public static bool IsMaterialPath(string? path)
	{
		return path?.StartsWith("ncwe\\materials\\", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	public static string VariantKey(MeshReference mesh, IEnumerable<SlotMaterial> slots)
	{
		StringBuilder stringBuilder = new StringBuilder(mesh.Path.ToLowerInvariant());
		foreach (SlotMaterial item in slots.OrderBy((SlotMaterial s) => s.Slot, StringComparer.Ordinal))
		{
			stringBuilder.Append('|').Append(item.Slot).Append('=')
				.Append(item.Material);
		}
		string text = new string(new ReadOnlySpan<char>(Path.GetFileNameWithoutExtension(mesh.Path).ToLowerInvariant().Where((char c) =>
		{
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
			case '_':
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
				return true;
			default:
				return false;
			}
		})
			.Take(40)
			.ToArray()));
		return ((text.Length == 0) ? "mesh" : text) + "_" + CustomMeshInfo.Fnv1a64(stringBuilder.ToString()).ToString("x16");
	}

	private static string Clean(string name)
	{
		string text = new string(new ReadOnlySpan<char>(name.ToLowerInvariant().Select((char c) =>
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
			case '_':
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
			return (!flag) ? '_' : c;
		}).ToArray()));
		if (text.Length != 0)
		{
			if (text.Length <= 48)
			{
				return text;
			}
			return text.Substring(0, 48);
		}
		return "texture";
	}
}
