// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Text;

namespace NCWE.Core;

public static class CustomMeshPaths
{
	public const string Root = "ncwe\\custom";

	public static string Folder(string id)
	{
		return "ncwe\\custom\\" + id;
	}

	public static string Mesh(string id)
	{
		return $"{"ncwe\\custom"}\\{id}\\{id}.mesh";
	}

	public static string Texture(string id, int material, char channel)
	{
		return $"{"ncwe\\custom"}\\{id}\\textures\\m{material:00}_{channel}.xbm";
	}

	public static bool IsCustom(string? path)
	{
		return path?.StartsWith("ncwe\\custom\\", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	public static string? IdOf(string? path)
	{
		if (!IsCustom(path))
		{
			return null;
		}
		return path.Substring("ncwe\\custom".Length + 1).Split('\\')[0];
	}

	public static string NewId(string name, string fallback = "mesh")
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = name.Normalize(NormalizationForm.FormD).ToLowerInvariant();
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
			else
			{
				switch (c)
				{
				case ' ':
				case '-':
				case '.':
				case '_':
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag && stringBuilder.Length > 0)
				{
					if (stringBuilder[stringBuilder.Length - 1] != '_')
					{
						stringBuilder.Append('_');
					}
				}
			}
			if (stringBuilder.Length >= 40)
			{
				break;
			}
		}
		string text2 = stringBuilder.ToString().Trim('_');
		return ((text2.Length == 0) ? fallback : text2) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
	}

	public static bool IsValidId(string id)
	{
		int length = id.Length;
		if (length > 0 && length <= 64)
		{
			return id.All((char c) =>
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
			});
		}
		return false;
	}
}
