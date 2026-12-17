// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Core;

public static class PerfSwitches
{
	private static readonly HashSet<string> Off = new HashSet<string>((Environment.GetEnvironmentVariable("NCWE_PERF_OFF") ?? "").Split(new char[3] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);

	private static readonly bool None = Off.Contains("all");

	private static readonly HashSet<string> Tried = new HashSet<string>((Environment.GetEnvironmentVariable("NCWE_PERF_TRY") ?? "").Split(new char[3] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);

	public static string Disabled => string.Join(",", Off.Order(StringComparer.OrdinalIgnoreCase));

	public static bool On(string name)
	{
		if (!None)
		{
			return !Off.Contains(name);
		}
		return false;
	}

	public static bool Try(string name)
	{
		return Tried.Contains(name);
	}
}
