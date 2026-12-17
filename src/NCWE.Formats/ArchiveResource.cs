// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats;

public sealed record ArchiveResource(ulong Hash, string Path, string Archive, long Bytes);
