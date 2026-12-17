// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats;

public sealed record PackedResource(string Path, ulong Hash, string Sha256, long Bytes);
