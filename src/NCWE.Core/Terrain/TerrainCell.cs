// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace NCWE.Core.Terrain;

public readonly record struct TerrainCell(int X, int Y) : IComparable<TerrainCell>
{
	public Vector2 Minimum => new Vector2((float)(X - 16384) * 128f, (float)(Y - 16384) * 128f);

	public Vector2 Centre => Minimum + new Vector2(64f);

	public string MeshPath => $"base\\worlds\\03_night_city\\sectors\\_global\\terrain\\terrain_aaayaai_cell_{X}_{Y}.mesh";

	public const float Size = 128f;

	public const int Origin = 16384;

	public static TerrainCell At(float x, float y)
	{
		return new TerrainCell((int)MathF.Floor(x / 128f) + 16384, (int)MathF.Floor(y / 128f) + 16384);
	}

	public static TerrainCell At(Vector2 position)
	{
		return At(position.X, position.Y);
	}

	public static bool TryParseMeshPath(string? path, out TerrainCell cell)
	{
		cell = default;
		if (path == null)
		{
			return false;
		}
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path.Replace('/', '\\').Split('\\')[^1]);
		int num = fileNameWithoutExtension.IndexOf("_cell_", StringComparison.OrdinalIgnoreCase);
		if (num < 0 || !fileNameWithoutExtension.StartsWith("terrain_", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string[] array = fileNameWithoutExtension.Substring(num + 6).Split('_');
		if (array.Length != 2 || !int.TryParse(array[0], out var result) || !int.TryParse(array[1], out var result2))
		{
			return false;
		}
		cell = new TerrainCell(result, result2);
		return true;
	}

	public static IEnumerable<TerrainCell> Covering(Vector2 centre, float radius)
	{
		TerrainCell a = At(centre - new Vector2(radius));
		TerrainCell b = At(centre + new Vector2(radius));
		for (int y = a.Y; y <= b.Y; y++)
		{
			for (int x = a.X; x <= b.X; x++)
			{
				yield return new TerrainCell(x, y);
			}
		}
	}

	public int CompareTo(TerrainCell other)
	{
		if (Y == other.Y)
		{
			return X.CompareTo(other.X);
		}
		return Y.CompareTo(other.Y);
	}

	public override string ToString()
	{
		return $"{X}_{Y}";
	}

	public static TerrainCell Parse(string text)
	{
		string[] array = text.Split('_');
		return new TerrainCell(int.Parse(array[0], CultureInfo.InvariantCulture), int.Parse(array[1], CultureInfo.InvariantCulture));
	}
}
