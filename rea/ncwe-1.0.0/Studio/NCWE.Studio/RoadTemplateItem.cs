using System.IO;
using NCWE.Formats;

namespace NCWE.Studio;

public sealed class RoadTemplateItem(ArchiveResource resource, string family, string kind)
{
	public ArchiveResource Resource { get; } = resource;

	public string? DisplayName { get; init; }

	public string Name => DisplayName ?? Path.GetFileNameWithoutExtension(Resource.Path);

	public string Family { get; } = family;

	public string Kind { get; } = kind;

	public string Detail => Family + " · " + Kind;

	public bool Textured { get; init; }

	public int Rank { get; init; }
}
