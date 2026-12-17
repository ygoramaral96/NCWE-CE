// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Export;

public sealed record McpServerFiles(string? Bundled, string Stable, bool StableExists, bool UpdateAvailable, DateTime? StableDate, long StableBytes);
