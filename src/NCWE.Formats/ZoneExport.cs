// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Formats;

public sealed record ZoneExport(ImmutableArray<PreparedNode> Nodes, ImmutableArray<DeviceEntry> Devices, ImmutableArray<PersistentEntry> States)
{
	public (ulong Old, ulong New)? Replaces { get; init; }
}
