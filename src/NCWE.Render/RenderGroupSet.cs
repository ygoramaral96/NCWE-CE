// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Render;

public sealed class RenderGroupSet(RenderGroup[] groups)
{
	internal object? Prepared;

	public RenderGroup[] Groups { get; } = groups;
}
