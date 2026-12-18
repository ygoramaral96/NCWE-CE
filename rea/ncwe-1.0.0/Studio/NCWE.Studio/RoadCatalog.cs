using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NCWE.Formats;

namespace NCWE.Studio;

internal static class RoadCatalog
{
	public static readonly string[] Families = new string[8] { "All types", "With sidewalks", "No sidewalk", "Highway", "Dirt road", "Rail and metro", "Other pieces", "Grey shapes (no textures)" };

	private static readonly Regex RoadLength = new Regex("_(\\d+(?:\\.\\d+)?)m(?=_|$)", RegexOptions.Compiled);

	private static readonly Regex BakedPrefix = new Regex("^br_[0-9a-f]{8}_", RegexOptions.Compiled);

	internal static string RoadFamilyOf(string name)
	{
		string text = name.ToLowerInvariant();
		if (text.Contains("metro") || text.Contains("rail") || text.Contains("train") || text.Contains("tram"))
		{
			return "Rail and metro";
		}
		if (text.Contains("highway"))
		{
			return "Highway";
		}
		if (text.Contains("dirt") || text.Contains("offroad") || text.Contains("gravel") || text.Contains("badlands") || text.Contains("desert"))
		{
			return "Dirt road";
		}
		if (text.Contains("no_sidewalk") || text.Contains("without_sidewalk"))
		{
			return "No sidewalk";
		}
		if (text.Contains("sidewalk"))
		{
			return "With sidewalks";
		}
		if (text.StartsWith("rt_", StringComparison.Ordinal) && (text.Contains("lane") || Regex.IsMatch(text, "rt_\\d+[x+]\\d+")))
		{
			return "No sidewalk";
		}
		return "Other pieces";
	}

	private static int RoadRank(string name)
	{
		Match match = RoadLength.Match(name);
		if (!match.Success)
		{
			return 3;
		}
		string text = name.Substring(match.Index + match.Length);
		if (text.Length == 0)
		{
			return 0;
		}
		bool flag;
		switch (text)
		{
		case "_cracks":
		case "_kab":
		case "_v2":
		case "_shore_v2":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		return flag ? 1 : 2;
	}

	public static List<RoadTemplateItem> Build(GameArchiveIndex index)
	{
		List<RoadTemplateItem> list = new List<RoadTemplateItem>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ArchiveResource[] meshes = index.Meshes;
		foreach (ArchiveResource archiveResource in meshes)
		{
			string path = archiveResource.Path;
			if (path.Contains("\\road_meshes\\bended\\br_", StringComparison.OrdinalIgnoreCase))
			{
				string text = BakedPrefix.Replace(Path.GetFileNameWithoutExtension(path), "");
				if (hashSet.Add(text))
				{
					list.Add(new RoadTemplateItem(archiveResource, RoadFamilyOf(text), Describe(text, textured: true))
					{
						DisplayName = text,
						Textured = true,
						Rank = RoadRank(text) - 1
					});
				}
			}
			else if (path.Contains("\\environment\\street\\tool\\", StringComparison.OrdinalIgnoreCase) && path.Contains("\\base_proxy\\", StringComparison.OrdinalIgnoreCase))
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
				list.Add(new RoadTemplateItem(archiveResource, RoadFamilyOf(fileNameWithoutExtension), Describe(fileNameWithoutExtension, textured: false))
				{
					DisplayName = fileNameWithoutExtension,
					Rank = RoadRank(fileNameWithoutExtension)
				});
			}
		}
		return list.OrderBy((RoadTemplateItem roadTemplateItem) => roadTemplateItem.Rank).ThenBy((RoadTemplateItem roadTemplateItem) => roadTemplateItem.Name, StringComparer.OrdinalIgnoreCase).ToList();
		static string Describe(string name, bool textured)
		{
			Match match = RoadLength.Match(name);
			string text2 = (match.Success ? Loc.F("{0} m piece", match.Groups[1].Value) : Loc.T("piece"));
			if (!textured)
			{
				return Loc.F("street-tool shape · {0}", text2);
			}
			return Loc.F("game textures, bendable · {0}", text2);
		}
	}
}
