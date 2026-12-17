// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Render;

public sealed class RenderDecalGroup(RenderDecal[] items)
{
	internal object? Prepared;

	public RenderDecal[] Items { get; } = items;
}
