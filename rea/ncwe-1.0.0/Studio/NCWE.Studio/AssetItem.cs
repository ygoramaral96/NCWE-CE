using System.IO;
using NCWE.Formats;

namespace NCWE.Studio;

public sealed class AssetItem(ArchiveResource resource)
{
	public ArchiveResource Resource { get; } = resource;

	public string Name { get; } = Path.GetFileName(resource.Path);

	public string Folder { get; } = Path.GetDirectoryName(resource.Path) ?? "";
}
