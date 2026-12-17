// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;
using NCWE.Core;

namespace NCWE.Formats;

public sealed record NativeCrowdProfile(int Index, string Kind, CrowdProfile Profile)
{
	public string Label => $"{Index} · {string.Join(", ", (from c in Profile.Periods.SelectMany((CrowdProfilePeriod p) => p.Characters)
		select c.Record.Replace("Character.", "")).Distinct().Take(3))}";

	public override string ToString()
	{
		return Label;
	}
}
