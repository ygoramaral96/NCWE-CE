using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using Microsoft.Win32;

namespace NCWE.Studio.Session;

internal static class GameLocator
{
	public static bool IsInstallation(string? path)
	{
		if (!string.IsNullOrWhiteSpace(path) && File.Exists(Path.Combine(path, "bin", "x64", "Cyberpunk2077.exe")))
		{
			return Directory.Exists(Path.Combine(path, "archive", "pc", "content"));
		}
		return false;
	}

	public static string? Detect()
	{
		foreach (string item in Candidates())
		{
			try
			{
				if (IsInstallation(item))
				{
					return Path.GetFullPath(item);
				}
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) ? true : false)
			{
			}
		}
		return null;
	}

	private static IEnumerable<string> Candidates()
	{
		string environmentVariable = Environment.GetEnvironmentVariable("NCWE_GAME_DIR");
		if (environmentVariable != null && environmentVariable.Length > 0)
		{
			yield return environmentVariable;
		}
		for (DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
		{
			yield return directory.FullName;
		}
		foreach (string item in SteamLibraries())
		{
			yield return Path.Combine(item, "steamapps", "common", "Cyberpunk 2077");
		}
		string[] array = new string[2] { "SOFTWARE\\WOW6432Node\\GOG.com\\Games\\1423049311", "SOFTWARE\\GOG.com\\Games\\1423049311" };
		foreach (string name in array)
		{
			if (Registry.LocalMachine.OpenSubKey(name)?.GetValue("path") is string text)
			{
				yield return text;
			}
		}
		yield return "C:\\Program Files\\Epic Games\\Cyberpunk2077";
	}

	private static IEnumerable<string> SteamLibraries()
	{
		if (!(Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam")?.GetValue("SteamPath") is string steam))
		{
			yield break;
		}
		yield return steam;
		string path = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
		string input;
		try
		{
			input = (File.Exists(path) ? File.ReadAllText(path) : "");
		}
		catch (IOException)
		{
			yield break;
		}
		foreach (Match item in LibraryPath().Matches(input))
		{
			yield return item.Groups[1].Value.Replace("\\\\", "\\");
		}
	}

	[GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex LibraryPath()
	{
		return _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__LibraryPath_3.Instance;
	}
}
