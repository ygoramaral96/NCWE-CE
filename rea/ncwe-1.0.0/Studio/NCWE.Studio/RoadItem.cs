using NCWE.Core;

namespace NCWE.Studio;

public sealed class RoadItem(RoadDefinition road, string summary)
{
	public string Id { get; } = road.Id;

	public string Name { get; } = road.Name;

	public string Summary { get; } = summary;
}
