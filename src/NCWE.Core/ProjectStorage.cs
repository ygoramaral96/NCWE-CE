// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.Json;

namespace NCWE.Core;

public static class ProjectStorage
{
	public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		WriteIndented = true,
		IncludeFields = true
	};

	public static ProjectData Read(string path)
	{
		using FileStream fileStream = File.OpenRead(path);
		if (fileStream.Length > 67108864)
		{
			throw new InvalidDataException("Project exceeds the 64 MiB change-set limit.");
		}
		ProjectData? projectData = JsonSerializer.Deserialize<ProjectData>(fileStream, JsonOptions) ?? throw new InvalidDataException("Empty project.");
		EditorDocument.ValidateProject(projectData);
		return projectData;
	}

	public static void WriteAtomic(string path, ProjectData project)
	{
		EditorDocument.ValidateProject(project);
		path = Path.GetFullPath(path);
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
			{
				JsonSerializer.Serialize(fileStream, project, JsonOptions);
				fileStream.Flush(flushToDisk: true);
			}
			if (File.Exists(path))
			{
				File.Replace(text, path, path + ".bak", ignoreMetadataErrors: true);
			}
			else
			{
				File.Move(text, path);
			}
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}
}
