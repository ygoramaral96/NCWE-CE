// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace NCWE.Formats.CustomMeshes;

public static class TextureFiles
{
	public static readonly string[] ImageExtensions = new string[10] { ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".pbm" };

	public static bool IsImage(string path)
	{
		return ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
	}

	public static RgbaImage PreviewAlpha(RgbaImage image, bool cutout, float threshold)
	{
		byte[] array = (byte[])image.Pixels.Clone();
		byte b = (byte)Math.Clamp(MathF.Round(threshold * 255f), 0f, 255f);
		for (int i = 3; i < array.Length; i += 4)
		{
			array[i] = (byte)((!cutout || array[i] >= b) ? byte.MaxValue : 0);
		}
		return image with
		{
			Pixels = array
		};
	}

	public static RgbaImage Load(string path)
	{
		using Image<Rgba32> image = Image.Load<Rgba32>(path);
		return ToRgba(image);
	}

	public static RgbaImage Load(byte[] encoded)
	{
		using Image<Rgba32> image = Image.Load<Rgba32>(encoded);
		return ToRgba(image);
	}

	public static (int Width, int Height)? Size(string path)
	{
		try
		{
			ImageInfo imageInfo = Image.Identify(path);
			return (imageInfo.Width, imageInfo.Height);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnknownImageFormatException || ex is InvalidImageContentException || ex is NotSupportedException) ? true : false)
		{
			return null;
		}
	}

	private static RgbaImage ToRgba(Image<Rgba32> image)
	{
		byte[] array = new byte[image.Width * image.Height * 4];
		image.CopyPixelDataTo(array);
		return new RgbaImage(image.Width, image.Height, array);
	}

	public static RgbaImage Fit(RgbaImage source, int maxSize)
	{
		int w = Pow(source.Width, maxSize);
		int h = Pow(source.Height, maxSize);
		if (w == source.Width && h == source.Height)
		{
			return source;
		}
		using (Image<Rgba32> image = Image.LoadPixelData<Rgba32>(source.Pixels, source.Width, source.Height))
		{
			image.Mutate((IImageProcessingContext x) =>
			{
				x.Resize(new ResizeOptions
				{
					Size = new Size(w, h),
					Mode = ResizeMode.Stretch,
					Sampler = KnownResamplers.Lanczos3
				});
			});
			return ToRgba(image);
		}
		static int Pow(int v, int max)
		{
			int num = 4;
			while ((double)(num * 2) <= Math.Min((double)v * 1.5, max))
			{
				num *= 2;
			}
			return num;
		}
	}

	public static RgbaImage Shrink(RgbaImage source, int maxSide)
	{
		if (Math.Max(source.Width, source.Height) <= maxSide)
		{
			return source;
		}
		float k = (float)maxSide / (float)Math.Max(source.Width, source.Height);
		using Image<Rgba32> image = Image.LoadPixelData<Rgba32>(source.Pixels, source.Width, source.Height);
		image.Mutate((IImageProcessingContext x) =>
		{
			x.Resize(Math.Max(1, (int)((float)source.Width * k)), Math.Max(1, (int)((float)source.Height * k)));
		});
		return ToRgba(image);
	}

	public static RgbaImage Channel(RgbaImage source, int channel, bool invert)
	{
		byte[] array = new byte[source.Pixels.Length];
		for (int i = 0; i < array.Length; i += 4)
		{
			byte b = source.Pixels[i + Math.Clamp(channel, 0, 3)];
			if (invert)
			{
				b = (byte)(255 - b);
			}
			array[i] = (array[i + 1] = (array[i + 2] = b));
			array[i + 3] = byte.MaxValue;
		}
		return source with
		{
			Pixels = array
		};
	}

	public static RgbaImage Tint(RgbaImage source, Vector4 tint)
	{
		if (tint == Vector4.One)
		{
			return source;
		}
		byte[] array = (byte[])source.Pixels.Clone();
		for (int i = 0; i < array.Length; i += 4)
		{
			array[i] = (byte)Math.Clamp((float)(int)array[i] * tint.X, 0f, 255f);
			array[i + 1] = (byte)Math.Clamp((float)(int)array[i + 1] * tint.Y, 0f, 255f);
			array[i + 2] = (byte)Math.Clamp((float)(int)array[i + 2] * tint.Z, 0f, 255f);
			array[i + 3] = (byte)Math.Clamp((float)(int)array[i + 3] * tint.W, 0f, 255f);
		}
		return source with
		{
			Pixels = array
		};
	}

	public static RgbaImage Bleed(RgbaImage source)
	{
		int width = source.Width;
		int height = source.Height;
		int num = width * height;
		byte[] array = (byte[])source.Pixels.Clone();
		bool[] array2 = new bool[num];
		int num2 = 0;
		for (int i = 0; i < num; i++)
		{
			if (array[i * 4 + 3] >= 8)
			{
				array2[i] = true;
				num2++;
			}
		}
		if (num2 == 0 || num2 == num)
		{
			return source;
		}
		List<int> list = new List<int>();
		List<int> list2 = new List<int>();
		bool[] array3 = new bool[num];
		ReadOnlySpan<int> readOnlySpan = new int[8] { -1, 1, 0, 0, -1, 1, -1, 1 };
		ReadOnlySpan<int> readOnlySpan2 = new int[8] { 0, 0, -1, 1, -1, -1, 1, 1 };
		for (int j = 0; j < height; j++)
		{
			for (int k = 0; k < width; k++)
			{
				int num3 = j * width + k;
				if (array2[num3])
				{
					continue;
				}
				for (int l = 0; l < 4; l++)
				{
					int num4 = k + readOnlySpan[l];
					int num5 = j + readOnlySpan2[l];
					if (num4 >= 0 && num5 >= 0 && num4 < width && num5 < height && array2[num5 * width + num4])
					{
						list.Add(num3);
						array3[num3] = true;
						break;
					}
				}
			}
		}
		while (list.Count > 0)
		{
			foreach (int item in list)
			{
				int num6 = item % width;
				int num7 = item / width;
				int num8 = 0;
				int num9 = 0;
				int num10 = 0;
				int num11 = 0;
				for (int m = 0; m < 8; m++)
				{
					int num12 = num6 + readOnlySpan[m];
					int num13 = num7 + readOnlySpan2[m];
					if (num12 >= 0 && num13 >= 0 && num12 < width && num13 < height)
					{
						int num14 = num13 * width + num12;
						if (array2[num14])
						{
							num8 += array[num14 * 4];
							num9 += array[num14 * 4 + 1];
							num10 += array[num14 * 4 + 2];
							num11++;
						}
					}
				}
				if (num11 > 0)
				{
					array[item * 4] = (byte)(num8 / num11);
					array[item * 4 + 1] = (byte)(num9 / num11);
					array[item * 4 + 2] = (byte)(num10 / num11);
				}
			}
			foreach (int item2 in list)
			{
				array2[item2] = true;
			}
			list2.Clear();
			foreach (int item3 in list)
			{
				int num15 = item3 % width;
				int num16 = item3 / width;
				for (int n = 0; n < 4; n++)
				{
					int num17 = num15 + readOnlySpan[n];
					int num18 = num16 + readOnlySpan2[n];
					if (num17 >= 0 && num18 >= 0 && num17 < width && num18 < height)
					{
						int num19 = num18 * width + num17;
						if (!array2[num19] && !array3[num19])
						{
							array3[num19] = true;
							list2.Add(num19);
						}
					}
				}
			}
			List<int> list3 = list2;
			list2 = list;
			list = list3;
		}
		return source with
		{
			Pixels = array
		};
	}

	public static RgbaImage FlipGreen(RgbaImage source)
	{
		byte[] array = (byte[])source.Pixels.Clone();
		for (int i = 1; i < array.Length; i += 4)
		{
			array[i] = (byte)(255 - array[i]);
		}
		return source with
		{
			Pixels = array
		};
	}

	public static RgbaImage FlipRows(RgbaImage source)
	{
		byte[] array = new byte[source.Pixels.Length];
		int num = source.Width * 4;
		for (int i = 0; i < source.Height; i++)
		{
			source.Pixels.AsSpan(i * num, num).CopyTo(array.AsSpan((source.Height - 1 - i) * num));
		}
		return source with
		{
			Pixels = array
		};
	}

	public static void SavePng(RgbaImage source, string path)
	{
		using Image<Rgba32> source2 = Image.LoadPixelData<Rgba32>(source.Pixels, source.Width, source.Height);
		source2.SaveAsPng(path);
	}
}
