// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats;

public sealed record PackedWorld(PackedResource[] Resources, AuthoredResourceLocation[] Objects, string[] Diagnostics);
