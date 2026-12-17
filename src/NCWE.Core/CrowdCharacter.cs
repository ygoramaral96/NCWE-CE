// SPDX-License-Identifier: GPL-3.0-only
using System.IO;

namespace NCWE.Core;

public sealed record CrowdCharacter(string Record, float Weight = 1f)
{
	public CrowdCharacter Validated()
	{
		if (Record.Length > 0)
		{
			PopulationRules.Record(Record);
		}
		if (!float.IsFinite(Weight) || Weight < 0f || Weight > 100000f)
		{
			throw new InvalidDataException("Invalid crowd character weight.");
		}
		return this;
	}
}
