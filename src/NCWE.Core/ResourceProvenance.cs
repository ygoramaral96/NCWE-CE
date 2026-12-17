// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record ResourceProvenance(ulong Hash, string Path, string? Archive, string? EntrySha1, long SourceBytes)
{
	[JsonIgnore]
	public bool Resolved => Archive != null;
}
