// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using NCWE.Core;

namespace NCWE.Export;

public static class NifExporter
{
	public static string Write(ProjectData project, string path)
	{
		EditorDocument.ValidateProject(project);
		JsonObject jsonObject = NifProjectFormat.Export(project);
		if (jsonObject["interactions"].AsArray().Count == 0)
		{
			throw new InvalidDataException("Add an NIF interaction before exporting.");
		}
		path = Path.GetFullPath(path);
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			File.WriteAllText(text, jsonObject.ToJsonString(new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			File.Move(text, path, overwrite: true);
			return path;
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	public static string? WritePackage(ProjectData project, string directory)
	{
		if (!project.Changes.Elements.Values.Any((AuthoredElement e) => e.Properties.Kind == ElementKind.NativeInteraction))
		{
			return null;
		}
		return Write(project, Path.Combine(directory, "bin/x64/plugins/cyber_engine_tweaks/mods/nativeInteractions/projects", $"ncwe_{project.Id:N}.json"));
	}
}
