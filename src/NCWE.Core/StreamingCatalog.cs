// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record StreamingCatalog(int SchemaVersion, string ArchiveProfile, StreamingWorldSnapshot World, ImmutableArray<StreamingBlockSnapshot> Blocks, ImmutableArray<string> Diagnostics)
{
	[JsonIgnore]
	public IEnumerable<StreamingDescriptor> Descriptors => Blocks.SelectMany((StreamingBlockSnapshot b) => b.Descriptors);

	public const int CurrentSchema = 1;
}
