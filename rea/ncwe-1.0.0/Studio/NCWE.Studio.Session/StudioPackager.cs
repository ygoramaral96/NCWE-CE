using System;
using NCWE.Collab.Client;
using NCWE.Core;
using NCWE.Formats;

namespace NCWE.Studio.Session;

internal sealed class StudioPackager(StudioSession session) : IProjectPackager
{
	public string ContentType => "application/vnd.ncwe.project+zip";

	public event Action<PackageInstall>? Installed;

	public byte[] Pack(ProjectData project)
	{
		return ProjectPackage.Pack(project, session.CustomMeshes, session.CustomSounds, session.MaterialBank, session.CustomDecals);
	}

	public ProjectData Unpack(byte[] content)
	{
		var (result, packageInstall) = ProjectPackage.Unpack(content, session.CustomMeshes, session.CustomSounds, session.MaterialBank, session.CustomDecals);
		if (!packageInstall.IsEmpty)
		{
			Installed?.Invoke(packageInstall);
		}
		return result;
	}
}
