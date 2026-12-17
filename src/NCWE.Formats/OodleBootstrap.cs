// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Reflection;
using WolvenKit.Core.Compression;

namespace NCWE.Formats;

public static class OodleBootstrap
{
	private static readonly object Gate = new object();

	public static string? LoadedPath { get; private set; }

	public static void LoadFromGame(string gameDirectory)
	{
		string fullPath = Path.GetFullPath(Path.Combine(gameDirectory, "bin", "x64", "oo2ext_7_win64.dll"));
		if (!File.Exists(fullPath))
		{
			throw new FileNotFoundException("Select a Cyberpunk 2077 installation containing bin/x64/oo2ext_7_win64.dll.", fullPath);
		}
		lock (Gate)
		{
			if (!(LoadedPath == fullPath))
			{
				if (LoadedPath != null)
				{
					throw new InvalidOperationException("Restart NCWE before changing the loaded Oodle installation.");
				}
				object obj = (typeof(Oodle).Assembly.GetType("WolvenKit.Core.Compression.OodleLib", throwOnError: true).GetMethod("Load", BindingFlags.Static | BindingFlags.Public) ?? throw new NotSupportedException("The pinned WolvenKit Oodle loader has changed.")).Invoke(null, new object[1] { fullPath });
				if (!(obj is bool) || !(bool)obj)
				{
					throw new InvalidOperationException("Could not load the game's Oodle DLL.");
				}
				CompressionSettings.Get().UseOodle = true;
				LoadedPath = fullPath;
			}
		}
	}
}
