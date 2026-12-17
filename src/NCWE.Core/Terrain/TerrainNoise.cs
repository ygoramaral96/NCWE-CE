// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core.Terrain;

public static class TerrainNoise
{
	private static float Hash(int x, int y, int seed)
	{
		int num = x * 374761393 + y * 668265263 + seed * int.MaxValue;
		int num2 = (num ^ (num >>> 13)) * 1274126177;
		return (float)(uint)(num2 ^ (num2 >>> 16)) / 4.2949673E+09f;
	}

	private static Vector2 Gradient(int x, int y, int seed)
	{
		float x2 = Hash(x, y, seed) * ((float)Math.PI * 2f);
		return new Vector2(MathF.Cos(x2), MathF.Sin(x2));
	}

	public static float Perlin(float x, float y, int seed)
	{
		int num = (int)MathF.Floor(x);
		int num2 = (int)MathF.Floor(y);
		float t = x - (float)num;
		float t2 = y - (float)num2;
		float amount = Fade(t);
		float amount2 = Fade(t2);
		float value = float.Lerp(Dot(num, num2), Dot(num + 1, num2), amount);
		float value2 = float.Lerp(Dot(num, num2 + 1), Dot(num + 1, num2 + 1), amount);
		return float.Lerp(value, value2, amount2);
		float Dot(int ix, int iy)
		{
			return Vector2.Dot(Gradient(ix, iy, seed), new Vector2(x - (float)ix, y - (float)iy));
		}
		static float Fade(float num3)
		{
			return num3 * num3 * num3 * (num3 * (num3 * 6f - 15f) + 10f);
		}
	}

	public static float Fbm(float x, float y, int seed, int octaves = 5)
	{
		float num = 0f;
		float num2 = 0.5f;
		float num3 = 0f;
		for (int i = 0; i < octaves; i++)
		{
			num += num2 * Perlin(x, y, seed + i * 101);
			num3 += num2;
			num2 *= 0.5f;
			x *= 2.03f;
			y *= 2.03f;
		}
		return Math.Clamp(num / num3 / 1.4f + 0.5f, 0f, 1f);
	}

	public static float Ridged(float x, float y, int seed, int octaves = 5)
	{
		float num = 0f;
		float num2 = 0.5f;
		float num3 = 1f;
		float num4 = 0f;
		for (int i = 0; i < octaves; i++)
		{
			float num5 = 1f - MathF.Abs(Perlin(x, y, seed + i * 131) * 1.4f);
			num5 *= num5 * num3;
			num3 = Math.Clamp(num5 * 1.5f, 0f, 1f);
			num += num5 * num2;
			num4 += num2;
			num2 *= 0.5f;
			x *= 2.07f;
			y *= 2.07f;
		}
		return Math.Clamp(num / num4, 0f, 1f);
	}
}
