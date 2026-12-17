// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Render;

public sealed class RenderGroup(RenderPlacement[] items)
{
	internal object? Prepared;

	public RenderPlacement[] Items { get; } = items;
}
