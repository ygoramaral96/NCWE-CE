// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;

namespace NCWE.Core;

public static class TrafficKeys
{
	public static string Game(int index)
	{
		return "g:" + index.ToString(CultureInfo.InvariantCulture);
	}

	public static string NewLane()
	{
		return "t:" + Guid.NewGuid().ToString("N");
	}

	public static bool IsCreated(string key)
	{
		return key.StartsWith("t:", StringComparison.Ordinal);
	}

	public static int GameIndex(string key)
	{
		if (!key.StartsWith("g:", StringComparison.Ordinal) || !int.TryParse(key.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var result))
		{
			return -1;
		}
		return result;
	}

	public static bool IsValid(string? key)
	{
		if (key != null)
		{
			if (GameIndex(key) < 0)
			{
				if (IsCreated(key))
				{
					int length = key.Length;
					if (length > 2)
					{
						return length <= 40;
					}
					return false;
				}
				return false;
			}
			return true;
		}
		return false;
	}
}
