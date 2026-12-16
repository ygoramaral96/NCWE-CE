namespace NCWE.Render;

public sealed class RenderDecalGroup(RenderDecal[] items)
{
	internal object? Prepared;

	public RenderDecal[] Items { get; } = items;
}
