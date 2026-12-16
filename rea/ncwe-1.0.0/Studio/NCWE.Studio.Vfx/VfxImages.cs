using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace NCWE.Studio.Vfx;

internal static class VfxImages
{
	public static byte[] Png(byte[] pixels, int width, int height, int maxWidth)
	{
		using Bitmap image = ToBitmap(pixels, width, height);
		float num = Math.Min(1f, (float)maxWidth / (float)width);
		using Bitmap bitmap = new Bitmap(Math.Max(1, (int)((float)width * num)), Math.Max(1, (int)((float)height * num)), PixelFormat.Format24bppRgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.DrawImage(image, 0, 0, bitmap.Width, bitmap.Height);
		}
		using MemoryStream memoryStream = new MemoryStream();
		bitmap.Save(memoryStream, ImageFormat.Png);
		return memoryStream.ToArray();
	}

	private static Bitmap ToBitmap(byte[] pixels, int width, int height)
	{
		Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
		try
		{
			for (int i = 0; i < height; i++)
			{
				Marshal.Copy(pixels, i * width * 4, bitmapData.Scan0 + i * bitmapData.Stride, width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		return bitmap;
	}
}
