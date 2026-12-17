// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.CompilerServices;
using System.Text;

namespace NCWE.Formats.Terrain;

public sealed record MaskLayers(int Width, int Height, byte[][] Layers)
{
	public byte this[int layer, int x, int y] => Layers[layer][y * Width + x];

	[CompilerGenerated]
	private bool PrintMembers(StringBuilder builder)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		builder.Append("Width = ");
		builder.Append(Width.ToString());
		builder.Append(", Height = ");
		builder.Append(Height.ToString());
		builder.Append(", Layers = ");
		builder.Append(Layers);
		return true;
	}
}
