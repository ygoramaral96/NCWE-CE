using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace NCWE.Studio.Credits;

internal static class CreditsCatalog
{
	public sealed record Project(string Name, string By, string What, string Url, string Glyph);

	public enum Section
	{
		Main,
		Other,
		System
	}

	public sealed record Component(string Name, string Version, Section Section, string License, string Copyright, string Url, string Purpose, string Detail, string Note, Func<string> Text);

	public const string CommunityUrl = "https://wiki.redmodding.org";

	public const string CdprUrl = "https://www.cdprojektred.com";

	public const string GplUrl = "https://www.gnu.org/licenses/gpl-3.0.html";

	private static IReadOnlyList<Component>? _components;

	private static readonly Dictionary<string, string?> Cache = new Dictionary<string, string>(StringComparer.Ordinal);

	public static IReadOnlyList<Project> Thanks()
	{
		return new _003C_003Ez__ReadOnlyArray<Project>(new Project[6]
		{
			new Project("WolvenKit", Loc.T("by the WolvenKit team and its contributors"), Loc.T("The modding toolkit for Cyberpunk 2077. NCWE reads and writes the game's files with its RED4 parsers, serializers and import pipeline: without it, NCWE would not exist."), "https://github.com/WolvenKit/WolvenKit", "\ue90f"),
			new Project("ArchiveXL", Loc.F("by {0}", "psiberx"), Loc.T("Loads the worlds NCWE exports: new sectors, streaming blocks and resource patches, without replacing a single game file."), "https://github.com/Open2077/archive-xl/releases", "\ue7b8"),
			new Project("World Builder (entSpawner)", Loc.F("by {0}", "justarandomguyintheinternet"), Loc.T("The in-game world builder. NCWE exports for its WolvenKit import script, and that script showed how sectors and streaming blocks are put together."), "https://github.com/justarandomguyintheinternet/CP77_entSpawner", "\ue909"),
			new Project("RED4ext", Loc.F("by {0}", "WopsS"), Loc.T("The plugin loader ArchiveXL runs on. Its SDK documents engine structures NCWE relies on, such as persistent ids."), "https://github.com/WopsS/RED4ext", "\ue943"),
			new Project("Cyber Engine Tweaks", Loc.T("by yamashi and its contributors"), Loc.T("The scripting framework World Builder runs in. NCWE uses the same game coordinates it shows in the game."), "https://github.com/maximegmd/CyberEngineTweaks", "\ue756"),
			new Project("CodeWalker", Loc.F("by {0}", "dexyfex"), Loc.T("The GTA V world editor whose path editing inspired NCWE's traffic tool."), "https://github.com/dexyfex/CodeWalker", "\ue707")
		});
	}

	public static string NcweLicense()
	{
		return Resource("Credits/LICENSE.txt") ?? "";
	}

	public static IReadOnlyList<Component> Components()
	{
		return _components ?? (_components = Load());
	}

	private static List<Component> Load()
	{
		List<Component> list = new List<Component>();
		list.AddRange(Packages());
		list.AddRange(Native());
		list.AddRange(SystemParts());
		return list;
	}

	private static IEnumerable<Component> Packages()
	{
		using JsonDocument lockDoc = JsonDocument.Parse(Resource("Credits/packages.lock.json") ?? "{}");
		using JsonDocument inventoryDoc = JsonDocument.Parse(Resource("Credits/dependencies.json") ?? "[]");
		Dictionary<string, JsonElement> inventory = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
		foreach (JsonElement item2 in inventoryDoc.RootElement.EnumerateArray())
		{
			inventory[item2.GetProperty("id").GetString() + "/" + item2.GetProperty("version").GetString()] = item2.Clone();
		}
		Dictionary<string, (string Version, string[] Needs)> packages = new Dictionary<string, (string, string[])>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> main = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (lockDoc.RootElement.TryGetProperty("dependencies", out var value))
		{
			foreach (JsonProperty item3 in value.EnumerateObject())
			{
				foreach (JsonProperty item4 in item3.Value.EnumerateObject())
				{
					string text = Str(item4.Value, "type");
					string[] array = (item4.Value.TryGetProperty("dependencies", out var value2) ? (from p in value2.EnumerateObject()
						select p.Name).ToArray() : Array.Empty<string>());
					if (text == "Project")
					{
						main.UnionWith(array.Where((string n) => !n.StartsWith("NCWE.", StringComparison.OrdinalIgnoreCase)));
						continue;
					}
					if (text == "Direct")
					{
						main.Add(item4.Name);
					}
					if (!packages.ContainsKey(item4.Name))
					{
						packages[item4.Name] = (Str(item4.Value, "resolved"), array);
					}
				}
			}
		}
		foreach (KeyValuePair<string, (string, string[])> item5 in packages)
		{
			item5.Deconstruct(out var key, out var value3);
			(string, string[]) tuple = value3;
			string text2 = key;
			string item = tuple.Item1;
			inventory.TryGetValue(text2 + "/" + item, out var value4);
			string text3 = LicenseText(text2, value4, out string license, out string note);
			string copyright = Str(value4, "copyright");
			string text4 = (main.Contains(text2) ? "" : Via(text2, main, packages));
			yield return new Component(text2, item, (!main.Contains(text2)) ? Section.Other : Section.Main, license, copyright, Repository(value4, text2, item), Purpose(text2), (text4.Length == 0) ? "" : Loc.F("Comes with {0}", text4), note, () => text3);
		}
	}

	private static string Via(string id, HashSet<string> main, Dictionary<string, (string Version, string[] Needs)> packages)
	{
		foreach (string item in from r in main.Order(StringComparer.OrdinalIgnoreCase)
			orderby Distance(r, id, packages)
			select r)
		{
			if (Distance(item, id, packages) < int.MaxValue)
			{
				return item;
			}
		}
		return "";
	}

	private static int Distance(string from, string to, Dictionary<string, (string Version, string[] Needs)> packages)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { from };
		List<string> list = new List<string> { from };
		int num = 1;
		while (list.Count > 0)
		{
			List<string> list2 = new List<string>();
			foreach (string item in list)
			{
				string[] array = (packages.TryGetValue(item, out (string, string[]) value) ? value.Item2 : Array.Empty<string>());
				foreach (string text in array)
				{
					if (string.Equals(text, to, StringComparison.OrdinalIgnoreCase))
					{
						return num;
					}
					if (hashSet.Add(text))
					{
						list2.Add(text);
					}
				}
			}
			list = list2;
			num++;
		}
		return int.MaxValue;
	}

	private static string Purpose(string id)
	{
		if (id.StartsWith("WolvenKit.", StringComparison.Ordinal))
		{
			return Loc.T("Reads and writes the game's files: archives, sectors, meshes, textures.");
		}
		if (!id.StartsWith("Vortice.", StringComparison.Ordinal))
		{
			switch (id)
			{
			case "ImGui.NET":
				return Loc.T("The 3D view's overlay (gizmos, labels, measures), from C#.");
			case "AssimpNet":
				return Loc.T("Imports custom meshes (FBX, glTF, OBJ).");
			case "SixLabors.ImageSharp":
				return Loc.T("Reads the textures of custom meshes.");
			case "BCnEncoder.Net":
				return Loc.T("Compresses custom textures to the game's formats.");
			case "NAudio.Wasapi":
			case "NAudio.Core":
				return Loc.T("Custom sounds: reading, re-encoding and playback.");
			case "NAudio.Vorbis":
				return Loc.T("Decodes Ogg Vorbis custom sounds.");
			case "Microsoft.WindowsAppSDK":
				return Loc.T("The Windows interface (WinUI 3).");
			case "Microsoft.Windows.SDK.BuildTools":
				return Loc.T("Builds the Windows interface; not shipped.");
			case "System.Drawing.Common":
				return Loc.T("Screenshots and images.");
			case "DotRecast.Core":
			case "DotRecast.Recast":
				return Loc.T("Rebuilds the navigation mesh from collision (Recast, in C#).");
			default:
				return "";
			}
		}
		return Loc.T("Direct3D 11 rendering of the 3D view.");
	}

	private static string LicenseText(string id, JsonElement info, out string license, out string note)
	{
		note = "";
		string text = Str(info, "licenseType");
		string text2 = Str(info, "license");
		string text3 = Str(info, "copyright");
		string text4 = Str(info, "authors");
		if (id.StartsWith("WolvenKit.", StringComparison.Ordinal))
		{
			license = "MIT · GPL-3.0";
			note = Loc.T("The WolvenKit NuGet packages declare the MIT license. The LICENSE of the WolvenKit repository is the GNU GPL v3, reproduced below.");
			return Resource("Credits/licenses/WolvenKit-repository.txt") ?? "";
		}
		string text5;
		if (!(id == "ImGui.NET"))
		{
			if (id == "K4os.Compression.LZ4")
			{
				text5 = "K4os.Compression.LZ4.txt";
			}
			else if (id.StartsWith("SharpDX", StringComparison.Ordinal))
			{
				text5 = "SharpDX.txt";
			}
			else if (id.StartsWith("DotRecast", StringComparison.Ordinal))
			{
				text5 = "DotRecast.txt";
			}
			else
			{
				string text6 = Str(info, "bundledNotice");
				text5 = ((text6 != null && text6.Length > 0) ? Path.GetFileName(text6) : null);
			}
		}
		else
		{
			text5 = "ImGui.NET.txt";
		}
		string text7 = text5;
		if (text7 != null)
		{
			string text8 = Resource("Credits/licenses/" + text7);
			if (text8 != null)
			{
				license = ((text == "expression") ? text2 : Detect(text8));
				return text8;
			}
		}
		switch (text2)
		{
		case "MIT":
		case "MIT OR Unlicense":
			license = text2;
			note = Loc.T("The package declares this license by its SPDX identifier: here is its standard text with the package's copyright notice.");
			return Mit((text3.Length > 0) ? text3 : text4);
		case "Apache-2.0":
			license = text2;
			note = Loc.T("The package declares this license by its SPDX identifier: here is its standard text.");
			return ((text3.Length > 0) ? (text3 + "\n\n") : "") + Resource("Credits/licenses/Apache-2.0.txt");
		default:
		{
			license = Loc.T("See its page");
			string text9 = Str(info, "licenseUrl");
			if (text9.Length <= 0)
			{
				return Loc.T("The package declares no license.");
			}
			return Loc.F("The package points to its license at this address:\n{0}", text9);
		}
		}
	}

	private static string Detect(string text)
	{
		List<string> list = new List<string>();
		if (text.Contains("Permission is hereby granted, free of charge", StringComparison.Ordinal))
		{
			list.Add("MIT");
		}
		if (text.Contains("Redistribution and use in source and binary forms", StringComparison.Ordinal))
		{
			list.Add("BSD");
		}
		if (text.Contains("Apache License", StringComparison.Ordinal))
		{
			list.Add("Apache-2.0");
		}
		if (text.Contains("Altered source versions must be plainly marked as such", StringComparison.Ordinal))
		{
			list.Add("zlib");
		}
		if (text.Contains("Six Labors Split License", StringComparison.Ordinal))
		{
			list.Add("Six Labors Split License");
		}
		if (text.Contains("MICROSOFT SOFTWARE LICENSE TERMS", StringComparison.OrdinalIgnoreCase))
		{
			list.Add(Loc.T("Microsoft license terms"));
		}
		if (list.Count != 0)
		{
			return string.Join(" + ", list.Distinct());
		}
		return Loc.T("See the text");
	}

	private static string Repository(JsonElement info, string id, string version)
	{
		string text = Str(info, "repository");
		if (text.EndsWith(".git", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 4);
		}
		if (!text.StartsWith("https://", StringComparison.Ordinal))
		{
			return "https://www.nuget.org/packages/" + id + "/" + version;
		}
		return text;
	}

	private static IEnumerable<Component> Native()
	{
		yield return new Component("Dear ImGui (docking)", "947aa9c", Section.Main, "MIT", "Copyright (c) 2014-2024 Omar Cornut", "https://github.com/ocornut/imgui", Loc.T("Draws the 3D view's overlay: gizmos, labels, measures and the agents' tools."), Loc.F("In {0}", "ncwe-gizmo.dll, cimgui.dll"), "", () => Resource("Credits/licenses/Dear-ImGui.txt") ?? "");
		yield return new Component("ImGuizmo", "b10e917", Section.Main, "MIT", "Copyright (c) 2016 Cedric Guillemet", "https://github.com/CedricGuillemet/ImGuizmo", Loc.T("The move, rotate and scale handles."), Loc.F("In {0}", "ncwe-gizmo.dll"), "", () => Resource("Credits/licenses/ImGuizmo.txt") ?? "");
		yield return new Component("cimgui", "970c614", Section.Other, "MIT", "Copyright (c) 2015 Stephan Dilly", "https://github.com/cimgui/cimgui", Loc.T("The C interface of Dear ImGui that ImGui.NET calls."), Loc.F("In {0}", "cimgui.dll"), "", () => Resource("Credits/licenses/cimgui.txt") ?? "");
		yield return new Component("Open Asset Import Library (Assimp)", "5.0", Section.Main, "BSD-3-Clause", "Copyright (c) 2006-2018, Assimp Development Team", "https://github.com/assimp/assimp", Loc.T("Reads FBX, glTF and OBJ files for custom meshes."), Loc.F("In {0}", "assimp.dll") + " · " + Loc.F("Comes with {0}", "AssimpNet"), Loc.T("Its BSD license follows the AssimpNet one in this text."), () => Resource("Credits/licenses/AssimpNet-5.0.0-beta1.txt") ?? "");
		yield return new Component("SQLite", "3", Section.Other, Loc.T("Public domain"), "", "https://sqlite.org/copyright.html", "", Loc.F("In {0}", "e_sqlite3.dll") + " · " + Loc.F("Comes with {0}", "SQLitePCLRaw.lib.e_sqlite3"), "", () => "The author disclaims copyright to this source code.  In place of\na legal notice, here is a blessing:\n\n   May you do good and not evil.\n   May you find forgiveness for yourself and forgive others.\n   May you share freely, never taking more than you give.");
	}

	private static IEnumerable<Component> SystemParts()
	{
		yield return new Component(".NET", "10", Section.System, "MIT", "Copyright (c) .NET Foundation and Contributors", "https://github.com/dotnet/runtime", Loc.T("The runtime NCWE runs on."), Loc.T("Installed separately; not shipped with NCWE."), "", () => Mit("Copyright (c) .NET Foundation and Contributors"));
		yield return new Component("Windows, Direct3D 11, D3DCompiler", "", Section.System, Loc.T("Part of Windows"), "Microsoft Corporation", "https://www.microsoft.com/windows", Loc.T("Windows, the 3D rendering and the shader compiler."), Loc.T("Supplied by Windows; not shipped with NCWE."), "", () => Loc.T("These components come with Windows under its own license. NCWE uses them and does not redistribute them."));
		yield return new Component(Loc.T("Windows fonts"), "", Section.System, Loc.T("Part of Windows"), "Microsoft Corporation", "https://learn.microsoft.com/typography/fonts/windows_11_font_list", "Segoe UI, Segoe Fluent Icons, Cascadia Mono, Yu Gothic", Loc.T("Supplied by Windows; not shipped with NCWE."), "", () => Loc.T("NCWE draws its interface and its 3D overlay with the fonts installed with Windows and never embeds them."));
		yield return new Component("Oodle", "", Section.System, Loc.T("Proprietary"), "Epic Games Tools (RAD Game Tools)", "https://www.radgametools.com/oodle.htm", Loc.T("Decompresses the game's archives."), Loc.T("Loaded from your Cyberpunk 2077 installation."), "", () => Loc.T("Oodle is proprietary. NCWE loads the copy that comes with your Cyberpunk 2077 installation and never copies or redistributes it."));
		yield return new Component("Cyberpunk 2077", "", Section.System, Loc.T("Your game license"), "CD PROJEKT S.A.", "https://www.cyberpunk.net", Loc.T("The game data NCWE shows and edits."), Loc.T("Read from your installation; never redistributed."), "", () => Loc.T("NCWE reads the game's data from your own installation and never redistributes it. Cyberpunk 2077 is a trademark of CD PROJEKT S.A. NCWE is an independent community project, unaffiliated with CD PROJEKT RED."));
	}

	private static string Mit(string copyright)
	{
		return ((copyright.StartsWith("Copyright", StringComparison.OrdinalIgnoreCase) || copyright.StartsWith('©')) ? copyright : ("Copyright (c) " + copyright)) + "\n\nPermission is hereby granted, free of charge, to any person obtaining a copy\nof this software and associated documentation files (the \"Software\"), to deal\nin the Software without restriction, including without limitation the rights\nto use, copy, modify, merge, publish, distribute, sublicense, and/or sell\ncopies of the Software, and to permit persons to whom the Software is\nfurnished to do so, subject to the following conditions:\n\nThe above copyright notice and this permission notice shall be included in all\ncopies or substantial portions of the Software.\n\nTHE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR\nIMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,\nFITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE\nAUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER\nLIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,\nOUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE\nSOFTWARE.";
	}

	private static string Str(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString();
	}

	private static string? Resource(string name)
	{
		lock (Cache)
		{
			if (Cache.TryGetValue(name, out string value))
			{
				return value;
			}
			using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
			string text = ((stream == null) ? null : new StreamReader(stream).ReadToEnd().Replace("\r\n", "\n"));
			Cache[name] = text;
			return text;
		}
	}
}
