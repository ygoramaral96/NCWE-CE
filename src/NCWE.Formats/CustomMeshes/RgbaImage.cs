// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.CustomMeshes;

public sealed record RgbaImage(int Width, int Height, byte[] Pixels)
{
	public bool HasAlpha()
	{
		for (int i = 3; i < Pixels.Length; i += 4)
		{
			if (Pixels[i] < 250)
			{
				return true;
			}
		}
		return false;
	}
}
