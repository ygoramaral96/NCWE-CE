namespace NCWE.Render;

public sealed class RenderGroupSet(RenderGroup[] groups)
{
	internal object? Prepared;

	public RenderGroup[] Groups { get; } = groups;
}
