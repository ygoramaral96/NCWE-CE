using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace NCWE.Studio.Session;

internal static class PresentLog
{
	private static readonly List<long> Marks = new List<long>(8192);

	public static void Mark()
	{
		long timestamp = Stopwatch.GetTimestamp();
		lock (Marks)
		{
			if (Marks.Count < 1048576)
			{
				Marks.Add(timestamp);
			}
		}
	}

	public static object Report(bool reset)
	{
		long[] array;
		lock (Marks)
		{
			array = Marks.ToArray();
			if (reset)
			{
				Marks.Clear();
			}
		}
		if (array.Length < 2)
		{
			return new
			{
				frames = array.Length
			};
		}
		double[] intervals = new double[array.Length - 1];
		for (int i = 1; i < array.Length; i++)
		{
			intervals[i - 1] = Stopwatch.GetElapsedTime(array[i - 1], array[i]).TotalMilliseconds;
		}
		double[] sorted = (double[])intervals.Clone();
		Array.Sort(sorted);
		double num = 0.0;
		double[] array2 = intervals;
		foreach (double num2 in array2)
		{
			if (num2 > 25.0)
			{
				num += num2 - 25.0;
			}
		}
		return new
		{
			frames = intervals.Length,
			seconds = Math.Round(Stopwatch.GetElapsedTime(array[0], array[^1]).TotalSeconds, 1),
			p50 = At(0.5),
			p95 = At(0.95),
			p99 = At(0.99),
			max = Math.Round(sorted[^1], 1),
			over = new
			{
				ms25 = Over(25.0),
				ms50 = Over(50.0),
				ms100 = Over(100.0),
				ms250 = Over(250.0)
			},
			lostMs = Math.Round(num)
		};
		double At(double q)
		{
			return Math.Round(sorted[Math.Min(sorted.Length - 1, (int)(q * (double)sorted.Length))], 1);
		}
		int Over(double ms)
		{
			int num3 = 0;
			double[] array3 = intervals;
			for (int k = 0; k < array3.Length; k++)
			{
				if (array3[k] > ms)
				{
					num3++;
				}
			}
			return num3;
		}
	}
}
