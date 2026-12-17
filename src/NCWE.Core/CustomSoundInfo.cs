// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record CustomSoundInfo(string Id, string Name)
{
	public int Version { get; init; } = 1;

	public string File { get; init; } = "";

	public string SourceFile { get; init; } = "";

	public DateTimeOffset Created { get; init; } = DateTimeOffset.UtcNow;

	public DateTimeOffset Modified { get; init; } = DateTimeOffset.UtcNow;

	public double Duration { get; init; }

	public int SampleRate { get; init; }

	public int Channels { get; init; }

	public long Bytes { get; init; }

	public bool Converted { get; init; }

	public string Credits { get; init; } = "";

	public ImmutableArray<string> Warnings { get; init; } = ImmutableArray<string>.Empty;

	[JsonIgnore]
	public string Extension => Path.GetExtension(File).ToLowerInvariant();

	[JsonIgnore]
	public string PublishedPath => "sounds/" + Id + Extension;

	[JsonIgnore]
	public string DurationText
	{
		get
		{
			if (Duration >= 60.0)
			{
				return $"{(int)(Duration / 60.0)}:{Duration % 60.0:00}";
			}
			return $"{Duration:0.0} s";
		}
	}
}
