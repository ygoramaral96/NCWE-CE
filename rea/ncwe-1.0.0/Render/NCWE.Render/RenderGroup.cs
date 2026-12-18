namespace NCWE.Render;

public sealed class RenderGroup(RenderPlacement[] items)
{
	internal object? Prepared;

	public RenderPlacement[] Items { get; } = items;
}
