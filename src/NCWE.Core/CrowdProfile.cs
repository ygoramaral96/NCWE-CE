// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record CrowdProfile(string Id, string Name)
{
	public int? SourceIndex { get; init; }

	public string SourceFingerprint { get; init; } = "";

	public int TemplateIndex { get; init; }

	public ImmutableArray<CrowdProfilePeriod> Periods { get; init; } = ImmutableCollectionsMarshal.AsImmutableArray(new CrowdProfilePeriod[4]
	{
		new CrowdProfilePeriod(),
		new CrowdProfilePeriod(),
		new CrowdProfilePeriod(),
		new CrowdProfilePeriod()
	});

	public CrowdProfile Validated()
	{
		if (!Id.StartsWith("crowd:", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(Name))
		{
			throw new InvalidDataException("Invalid crowd profile identity.");
		}
		if (SourceIndex < 0 || TemplateIndex < 0)
		{
			throw new InvalidDataException("Invalid native crowd profile index.");
		}
		if (Periods.IsDefault || Periods.Length != 4)
		{
			throw new InvalidDataException("A crowd profile needs four daily periods.");
		}
		foreach (CrowdProfilePeriod period in Periods)
		{
			period.Validated();
		}
		return this;
	}
}
