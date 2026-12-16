using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using NCWE.Core;

namespace NCWE.Studio.UvEditor;

internal sealed class UvRaster
{
	public readonly struct Band(UvRaster raster, int y0, int y1)
	{
		public readonly int Y0 = y0;

		public readonly int Y1 = y1;

		private readonly byte[] _pixels = raster.Pixels;

		private readonly int _width = raster.Width;

		private void Blend(int x, int y, Vector4 c)
		{
			if ((uint)x < (uint)_width && y >= Y0 && y < Y1)
			{
				int num = (y * _width + x) * 4;
				float w = c.W;
				float num2 = 1f - w;
				_pixels[num] = (byte)((float)(int)_pixels[num] * num2 + c.Z * 255f * w);
				_pixels[num + 1] = (byte)((float)(int)_pixels[num + 1] * num2 + c.Y * 255f * w);
				_pixels[num + 2] = (byte)((float)(int)_pixels[num + 2] * num2 + c.X * 255f * w);
			}
		}

		public void Line(Vector2 a, Vector2 b, Vector4 color)
		{
			if (!float.IsFinite(a.X + a.Y + b.X + b.Y) || MathF.Max(a.Y, b.Y) < (float)(Y0 - 1) || MathF.Min(a.Y, b.Y) > (float)(Y1 + 1) || MathF.Max(a.X, b.X) < -1f || MathF.Min(a.X, b.X) > (float)(_width + 1) || !Clip(ref a, ref b))
			{
				return;
			}
			bool flag = MathF.Abs(b.Y - a.Y) > MathF.Abs(b.X - a.X);
			if (flag)
			{
				a = new Vector2(a.Y, a.X);
				b = new Vector2(b.Y, b.X);
			}
			if (a.X > b.X)
			{
				Vector2 vector = b;
				b = a;
				a = vector;
			}
			float num = b.X - a.X;
			float num2 = b.Y - a.Y;
			float num3 = ((num < 1E-06f) ? 1f : (num2 / num));
			int num4 = (int)MathF.Round(a.X);
			int num5 = (int)MathF.Round(b.X);
			if (flag)
			{
				num4 = Math.Max(num4, Y0 - 1);
				num5 = Math.Min(num5, Y1);
			}
			float num6 = a.Y + num3 * ((float)num4 - a.X);
			for (int i = num4; i <= num5; i++)
			{
				int num7 = (int)MathF.Floor(num6);
				float num8 = num6 - (float)num7;
				if (flag)
				{
					int y = i;
					Vector4 c = color;
					c.W = color.W * (1f - num8);
					Blend(num7, y, c);
					int x = num7 + 1;
					int y2 = i;
					c = color;
					c.W = color.W * num8;
					Blend(x, y2, c);
				}
				else
				{
					int x2 = i;
					Vector4 c = color;
					c.W = color.W * (1f - num8);
					Blend(x2, num7, c);
					int x3 = i;
					int y3 = num7 + 1;
					c = color;
					c.W = color.W * num8;
					Blend(x3, y3, c);
				}
				num6 += num3;
			}
		}

		public void ThickLine(Vector2 a, Vector2 b, Vector4 color, float width)
		{
			Vector2 vector = b - a;
			float num = vector.Length();
			if (num < 1E-06f)
			{
				Dot(a, width / 2f, color);
				return;
			}
			Vector2 vector2 = new Vector2(0f - vector.Y, vector.X) / num;
			int num2 = Math.Max(1, (int)MathF.Ceiling(width));
			for (int i = 0; i < num2; i++)
			{
				float num3 = (float)i - (float)(num2 - 1) / 2f;
				Line(a + vector2 * num3, b + vector2 * num3, color);
			}
		}

		private bool Clip(ref Vector2 a, ref Vector2 b)
		{
			float minX = -2f;
			float minY = Y0 - 2;
			float maxX = _width + 2;
			float maxY = Y1 + 2;
			int num = Code(a);
			int num2 = Code(b);
			for (int i = 0; i < 8; i++)
			{
				if ((num | num2) == 0)
				{
					return true;
				}
				if ((num & num2) != 0)
				{
					return false;
				}
				int num3 = ((num != 0) ? num : num2);
				Vector2 vector;
				if ((num3 & 8) != 0)
				{
					vector = new Vector2(a.X + (b.X - a.X) * (maxY - a.Y) / (b.Y - a.Y), maxY);
				}
				else if ((num3 & 4) != 0)
				{
					vector = new Vector2(a.X + (b.X - a.X) * (minY - a.Y) / (b.Y - a.Y), minY);
				}
				else
				{
					vector = (((num3 & 2) == 0) ? new Vector2(minX, a.Y + (b.Y - a.Y) * (minX - a.X) / (b.X - a.X)) : new Vector2(maxX, a.Y + (b.Y - a.Y) * (maxX - a.X) / (b.X - a.X)));
				}
				if (num3 == num)
				{
					a = vector;
					num = Code(a);
				}
				else
				{
					b = vector;
					num2 = Code(b);
				}
			}
			return false;
			int Code(Vector2 p)
			{
				return ((p.X < minX) ? 1 : ((p.X > maxX) ? 2 : 0)) | ((p.Y < minY) ? 4 : ((p.Y > maxY) ? 8 : 0));
			}
		}

		public void Dot(Vector2 p, float radius, Vector4 color)
		{
			int num = (int)MathF.Ceiling(radius);
			int num2 = (int)MathF.Round(p.X);
			int num3 = (int)MathF.Round(p.Y);
			if (num3 + num >= Y0 && num3 - num < Y1 && num2 + num >= 0 && num2 - num < _width)
			{
				(int, int, float)[] array = Stamp(radius);
				for (int i = 0; i < array.Length; i++)
				{
					(int, int, float) tuple = array[i];
					int item = tuple.Item1;
					int item2 = tuple.Item2;
					float item3 = tuple.Item3;
					int x = num2 + item;
					int y = num3 + item2;
					Vector4 c = color;
					c.W = color.W * item3;
					Blend(x, y, c);
				}
			}
		}

		public void Triangle(Vector2 a, Vector2 b, Vector2 c, Vector4 color)
		{
			if (!float.IsFinite(a.X + a.Y + b.X + b.Y + c.X + c.Y))
			{
				return;
			}
			int num = Math.Max(Y0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
			int num2 = Math.Min(Y1 - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
			if (num > num2 || MathF.Max(a.X, MathF.Max(b.X, c.X)) < 0f || MathF.Min(a.X, MathF.Min(b.X, c.X)) > (float)_width)
			{
				return;
			}
			Span<float> list = stackalloc float[3];
			for (int i = num; i <= num2; i++)
			{
				float py = (float)i + 0.5f;
				int count = 0;
				Edge(a, b, py, list, ref count);
				Edge(b, c, py, list, ref count);
				Edge(c, a, py, list, ref count);
				if (count >= 2)
				{
					float num3 = MathF.Min(list[0], list[1]);
					float num4 = MathF.Max(list[0], list[1]);
					for (int j = Math.Max(0, (int)MathF.Ceiling(num3 - 0.5f)); j <= Math.Min(_width - 1, (int)MathF.Floor(num4 - 0.5f)); j++)
					{
						Blend(j, i, color);
					}
				}
			}
			static void Edge(Vector2 p, Vector2 q, float num5, Span<float> span, ref int reference)
			{
				if ((p.Y <= num5 && q.Y > num5) || (q.Y <= num5 && p.Y > num5))
				{
					span[reference++] = p.X + (num5 - p.Y) / (q.Y - p.Y) * (q.X - p.X);
				}
			}
		}

		public void Rectangle(Vector2 a, Vector2 b, Vector4 line, Vector4 fill)
		{
			Vector2 vector = Vector2.Min(a, b);
			Vector2 vector2 = Vector2.Max(a, b);
			for (int i = Math.Max(Y0, (int)vector.Y); i <= Math.Min(Y1 - 1, (int)vector2.Y); i++)
			{
				for (int j = Math.Max(0, (int)vector.X); j <= Math.Min(_width - 1, (int)vector2.X); j++)
				{
					Blend(j, i, fill);
				}
			}
			Line(vector, new Vector2(vector2.X, vector.Y), line);
			Line(new Vector2(vector2.X, vector.Y), vector2, line);
			Line(vector2, new Vector2(vector.X, vector2.Y), line);
			Line(new Vector2(vector.X, vector2.Y), vector, line);
		}
	}

	private static readonly ConcurrentDictionary<int, (int X, int Y, float A)[]> Stamps = new ConcurrentDictionary<int, (int, int, float)[]>();

	public int Width { get; private set; }

	public int Height { get; private set; }

	public byte[] Pixels { get; private set; } = Array.Empty<byte>();

	public Band All => new Band(this, 0, Height);

	public void Resize(int width, int height)
	{
		width = Math.Max(1, width);
		height = Math.Max(1, height);
		if (width != Width || height != Height)
		{
			Width = width;
			Height = height;
			Pixels = new byte[width * height * 4];
		}
	}

	public Band Rows(int y0, int y1)
	{
		return new Band(this, Math.Max(0, y0), Math.Min(Height, y1));
	}

	public void Clear(Vector4 color)
	{
		byte b = B(color.Z);
		byte b2 = B(color.Y);
		byte b3 = B(color.X);
		for (int i = 0; i < Pixels.Length; i += 4)
		{
			Pixels[i] = b;
			Pixels[i + 1] = b2;
			Pixels[i + 2] = b3;
			Pixels[i + 3] = byte.MaxValue;
		}
	}

	private static byte B(float v)
	{
		return (byte)Math.Clamp((int)(v * 255f + 0.5f), 0, 255);
	}

	public void Background(Band band, Vector2 scale, Vector2 offset, SurfaceTexture? texture, bool checker, float dim)
	{
		byte[] pixels = Pixels;
		for (int i = band.Y0; i < band.Y1; i++)
		{
			int num = i * Width * 4;
			float num2 = ((float)i + 0.5f) * scale.Y + offset.Y;
			float num3 = num2 - MathF.Floor(num2);
			bool flag = num2 >= 0f && num2 < 1f;
			float num13;
			bool num6;
			int num14;
			float num11;
			float num10;
			float num9;
			for (int j = 0; j < Width; num13 = (num6 ? 255f : (dim * 255f)), num14 = num + j * 4, pixels[num14] = (byte)(num11 * num13), pixels[num14 + 1] = (byte)(num10 * num13), pixels[num14 + 2] = (byte)(num9 * num13), pixels[num14 + 3] = byte.MaxValue, j++)
			{
				float num4 = ((float)j + 0.5f) * scale.X + offset.X;
				float num5 = num4 - MathF.Floor(num4);
				num6 = flag && num4 >= 0f && num4 < 1f;
				if ((object)texture != null && texture.Width > 0 && texture.Height > 0)
				{
					if (!checker)
					{
						int num7 = Math.Clamp((int)(num5 * (float)texture.Width), 0, texture.Width - 1);
						int num8 = (Math.Clamp((int)(num3 * (float)texture.Height), 0, texture.Height - 1) * texture.Width + num7) * 4;
						num9 = (float)(int)texture.Rgba[num8] / 255f;
						num10 = (float)(int)texture.Rgba[num8 + 1] / 255f;
						num11 = (float)(int)texture.Rgba[num8 + 2] / 255f;
						continue;
					}
				}
				if (checker)
				{
					float num12 = ((((int)MathF.Floor(num5 * 8f) + (int)MathF.Floor(num3 * 8f)) % 2 == 0) ? 0.82f : 0.55f);
					num9 = num12 * (0.75f + 0.25f * num5);
					num10 = num12 * (0.8f + 0.2f * (1f - num3));
					num11 = num12 * (0.75f + 0.25f * (1f - num5));
				}
				else
				{
					num9 = 0.12f;
					num10 = 0.13f;
					num11 = 0.15f;
				}
			}
		}
	}

	private static (int X, int Y, float A)[] Stamp(float radius)
	{
		return Stamps.GetOrAdd((int)MathF.Round(radius * 16f), (int key) =>
		{
			float num = (float)key / 16f;
			int num2 = (int)MathF.Ceiling(num);
			List<(int, int, float)> list = new List<(int, int, float)>();
			for (int i = -num2; i <= num2; i++)
			{
				for (int j = -num2; j <= num2; j++)
				{
					float num3 = MathF.Sqrt(j * j + i * i);
					if (num3 <= num + 0.5f)
					{
						list.Add((j, i, Math.Clamp(num + 0.5f - num3, 0f, 1f)));
					}
				}
			}
			return list.ToArray();
		});
	}
}
