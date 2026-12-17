// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using NCWE.Core;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Formats.Fx;

public static class VfxTextureFiles
{
	public static TextureData Load(string file, int maximumSize)
	{
		RgbaImage rgbaImage = TextureFiles.Load(file);
		if (maximumSize > 0 && Math.Max(rgbaImage.Width, rgbaImage.Height) > maximumSize)
		{
			rgbaImage = TextureFiles.Shrink(rgbaImage, maximumSize);
		}
		rgbaImage = TextureFiles.FlipRows(rgbaImage);
		List<byte[]> list = new List<byte[]> { rgbaImage.Pixels };
		List<int> list2 = new List<int> { rgbaImage.Width * 4 };
		int num = rgbaImage.Width;
		int num2 = rgbaImage.Height;
		byte[] array = rgbaImage.Pixels;
		while (num > 1 || num2 > 1)
		{
			int num3 = Math.Max(1, num / 2);
			int num4 = Math.Max(1, num2 / 2);
			byte[] array2 = new byte[num3 * num4 * 4];
			for (int i = 0; i < num4; i++)
			{
				for (int j = 0; j < num3; j++)
				{
					for (int k = 0; k < 4; k++)
					{
						int num5 = 0;
						int num6 = 0;
						for (int l = 0; l < 2; l++)
						{
							for (int m = 0; m < 2; m++)
							{
								int num7 = Math.Min(num - 1, j * 2 + m);
								int num8 = Math.Min(num2 - 1, i * 2 + l);
								num5 += array[(num8 * num + num7) * 4 + k];
								num6++;
							}
						}
						array2[(i * num3 + j) * 4 + k] = (byte)(num5 / num6);
					}
				}
			}
			list.Add(array2);
			list2.Add(num3 * 4);
			num = num3;
			num2 = num4;
			array = array2;
		}
		return new TextureData(rgbaImage.Width, rgbaImage.Height, TextureEncoding.Rgba8, Srgb: false, list.ToArray(), list2.ToArray());
	}

	public static byte[] ToPng(string file)
	{
		RgbaImage source = TextureFiles.Load(file);
		string path = Path.Combine(Path.GetTempPath(), "ncwe-vfx-" + Guid.NewGuid().ToString("N") + ".png");
		try
		{
			TextureFiles.SavePng(source, path);
			return File.ReadAllBytes(path);
		}
		finally
		{
			try
			{
				File.Delete(path);
			}
			catch (IOException)
			{
			}
		}
	}
}
