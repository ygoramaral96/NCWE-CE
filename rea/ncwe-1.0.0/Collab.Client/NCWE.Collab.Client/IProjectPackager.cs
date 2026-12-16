using NCWE.Core;

namespace NCWE.Collab.Client;

public interface IProjectPackager
{
	string ContentType { get; }

	byte[] Pack(ProjectData project);

	ProjectData Unpack(byte[] content);
}
