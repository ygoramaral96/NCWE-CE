using System.IO;
using System.Text.Json;
using NCWE.Core;

namespace NCWE.Collab.Client;

public sealed class JsonProjectPackager : IProjectPackager
{
	public static readonly JsonProjectPackager Instance = new JsonProjectPackager();

	public string ContentType => "application/json";

	public byte[] Pack(ProjectData project)
	{
		EditorDocument.ValidateProject(project);
		return JsonSerializer.SerializeToUtf8Bytes(project, ProjectStorage.JsonOptions);
	}

	public ProjectData Unpack(byte[] content)
	{
		ProjectData? projectData = JsonSerializer.Deserialize<ProjectData>(content, ProjectStorage.JsonOptions) ?? throw new InvalidDataException("Empty project.");
		EditorDocument.ValidateProject(projectData);
		return projectData;
	}
}
