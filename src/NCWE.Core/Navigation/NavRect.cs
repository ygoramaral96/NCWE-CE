// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Core.Navigation;

public readonly record struct NavRect(int X0, int Y0, int X1, int Y1)
{
	public int Width => X1 - X0;

	public int Height => Y1 - Y0;

	public bool IsEmpty
	{
		get
		{
			if (X1 > X0)
			{
				return Y1 <= Y0;
			}
			return true;
		}
	}

	public bool Near(NavRect other, int gap)
	{
		if (X0 - gap <= other.X1 && other.X0 - gap <= X1 && Y0 - gap <= other.Y1)
		{
			return other.Y0 - gap <= Y1;
		}
		return false;
	}

	public NavRect Union(NavRect other)
	{
		return new NavRect(Math.Min(X0, other.X0), Math.Min(Y0, other.Y0), Math.Max(X1, other.X1), Math.Max(Y1, other.Y1));
	}

	public static List<NavRect> Merge(IEnumerable<NavRect> rects, int gap = 6)
	{
		List<NavRect> list = rects.Where((NavRect r) => !r.IsEmpty).ToList();
		bool flag = true;
		while (flag)
		{
			flag = false;
			for (int num = 0; num < list.Count; num++)
			{
				if (flag)
				{
					break;
				}
				for (int num2 = num + 1; num2 < list.Count; num2++)
				{
					if (list[num].Near(list[num2], gap))
					{
						list[num] = list[num].Union(list[num2]);
						list.RemoveAt(num2);
						flag = true;
						break;
					}
				}
			}
		}
		return list;
	}
}
