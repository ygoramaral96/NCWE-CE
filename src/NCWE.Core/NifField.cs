// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record NifField(string Key, string Label, string Kind, string Default = "\"\"", double Min = 0.0, double Max = 1000.0, bool Required = false, string? When = null, string[]? Choices = null);
