// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Navigation;

public sealed class NavFloorGrid
{
	private readonly List<NavFloor>?[] _cells;

	public NavRect Rect { get; }

	public float TileWest { get; }

	public float TileSouth { get; }

	public float TileMinimumUp { get; }

	public int StepOffset { get; }

	public bool Any => Array.Exists(_cells, (List<NavFloor> c) => c != null && c.Count > 0);

	public int Count => _cells.Sum((List<NavFloor> c) => c?.Count ?? 0);

	public NavFloorGrid(NavRect rect, float tileWest, float tileSouth, float tileMinimumUp, int stepOffset)
	{
		Rect = rect;
		TileWest = tileWest;
		TileSouth = tileSouth;
		TileMinimumUp = tileMinimumUp;
		StepOffset = stepOffset;
		_cells = new List<NavFloor>[Math.Max(0, rect.Width) * Math.Max(0, rect.Height)];
	}

	public NavFloorGrid Like()
	{
		return new NavFloorGrid(Rect, TileWest, TileSouth, TileMinimumUp, StepOffset);
	}

	public float CornerX(float i)
	{
		return TileWest + ((float)Rect.X0 + i) * 0.1f;
	}

	public float CornerY(float j)
	{
		return TileSouth + ((float)Rect.Y0 + j) * 0.1f;
	}

	public float CentreX(int i)
	{
		return TileWest + ((float)(Rect.X0 + i) + 0.5f) * 0.1f;
	}

	public float CentreY(int j)
	{
		return TileSouth + ((float)(Rect.Y0 + j) + 0.5f) * 0.1f;
	}

	public float Up(int step)
	{
		return TileMinimumUp + (float)(step - StepOffset) * 0.3f;
	}

	public int Step(float up)
	{
		return (int)MathF.Round((up - TileMinimumUp) / 0.3f) + StepOffset;
	}

	public IReadOnlyList<NavFloor> At(int i, int j)
	{
		IReadOnlyList<NavFloor> readOnlyList = _cells[j * Rect.Width + i];
		return readOnlyList ?? Array.Empty<NavFloor>();
	}

	public void Add(int i, int j, int step, NavArea area)
	{
		if (i < 0 || j < 0 || i >= Rect.Width || j >= Rect.Height || step < 1)
		{
			return;
		}
		List<NavFloor>[] cells = _cells;
		int num = j * Rect.Width + i;
		List<NavFloor> list = cells[num] ?? (cells[num] = new List<NavFloor>(1));
		for (int k = 0; k < list.Count; k++)
		{
			if (Math.Abs(list[k].Step - step) <= 1)
			{
				if (step > list[k].Step)
				{
					list[k] = new NavFloor(step, area);
				}
				return;
			}
		}
		list.Add(new NavFloor(step, area));
	}

	public void Remove(int i, int j, int lowStep, int highStep)
	{
		_cells[j * Rect.Width + i]?.RemoveAll((NavFloor f) => f.Step >= lowStep && f.Step <= highStep);
	}

	public void MoveNearest(int i, int j, int step, int within)
	{
		List<NavFloor> list = _cells[j * Rect.Width + i];
		if (list == null)
		{
			return;
		}
		int num = -1;
		int num2 = within + 1;
		for (int k = 0; k < list.Count; k++)
		{
			if (Math.Abs(list[k].Step - step) < num2)
			{
				num = k;
				num2 = Math.Abs(list[k].Step - step);
			}
		}
		if (num >= 0 && num2 > 0 && !list.Exists((NavFloor f) => f.Step == step))
		{
			list[num] = list[num] with
			{
				Step = step
			};
		}
	}

	public void SetArea(int i, int j, int lowStep, int highStep, NavArea area)
	{
		List<NavFloor> list = _cells[j * Rect.Width + i];
		if (list == null)
		{
			return;
		}
		for (int k = 0; k < list.Count; k++)
		{
			if (list[k].Step >= lowStep && list[k].Step <= highStep)
			{
				list[k] = list[k] with
				{
					Area = area
				};
			}
		}
	}

	public void Rasterize(Vector3 a, Vector3 b, Vector3 c, NavArea area)
	{
		float num = MathF.Min(a.X, MathF.Min(b.X, c.X));
		float num2 = MathF.Max(a.X, MathF.Max(b.X, c.X));
		float num3 = MathF.Min(a.Y, MathF.Min(b.Y, c.Y));
		float num4 = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
		int num5 = Math.Max(0, (int)MathF.Floor((num - CornerX(0f)) / 0.1f) - 1);
		int num6 = Math.Min(Rect.Width - 1, (int)MathF.Ceiling((num2 - CornerX(0f)) / 0.1f));
		int num7 = Math.Max(0, (int)MathF.Floor((num3 - CornerY(0f)) / 0.1f) - 1);
		int num8 = Math.Min(Rect.Height - 1, (int)MathF.Ceiling((num4 - CornerY(0f)) / 0.1f));
		float num9 = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
		if (MathF.Abs(num9) < 1E-09f)
		{
			return;
		}
		for (int i = num7; i <= num8; i++)
		{
			float num10 = CentreY(i);
			for (int j = num5; j <= num6; j++)
			{
				float num11 = CentreX(j);
				float num12 = ((b.Y - c.Y) * (num11 - c.X) + (c.X - b.X) * (num10 - c.Y)) / num9;
				float num13 = ((c.Y - a.Y) * (num11 - c.X) + (a.X - c.X) * (num10 - c.Y)) / num9;
				float num14 = 1f - num12 - num13;
				if (!(num12 < -0.0001f) && !(num13 < -0.0001f) && !(num14 < -0.0001f))
				{
					Add(j, i, Step(a.Z * num12 + b.Z * num13 + c.Z * num14), area);
				}
			}
		}
	}

	public void ForEachIn(NavZone zone, Action<int, int, int, int> cell)
	{
		(Vector2 Minimum, Vector2 Maximum) tuple = zone.FlatBounds();
		Vector2 item = tuple.Minimum;
		Vector2 item2 = tuple.Maximum;
		int num = Math.Max(0, (int)MathF.Floor((item.X - CornerX(0f)) / 0.1f) - 1);
		int num2 = Math.Min(Rect.Width - 1, (int)MathF.Ceiling((item2.X - CornerX(0f)) / 0.1f));
		int num3 = Math.Max(0, (int)MathF.Floor((item.Y - CornerY(0f)) / 0.1f) - 1);
		int num4 = Math.Min(Rect.Height - 1, (int)MathF.Ceiling((item2.Y - CornerY(0f)) / 0.1f));
		int arg = (int)MathF.Ceiling((zone.Bottom - TileMinimumUp) / 0.3f - 0.5f) + StepOffset;
		int arg2 = (int)MathF.Floor((zone.Top - TileMinimumUp) / 0.3f + 0.5f) + StepOffset;
		for (int i = num3; i <= num4; i++)
		{
			for (int j = num; j <= num2; j++)
			{
				if (zone.ContainsFlat(CentreX(j), CentreY(i)))
				{
					cell(j, i, arg, arg2);
				}
			}
		}
	}
}
