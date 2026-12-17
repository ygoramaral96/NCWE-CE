// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Export;

public sealed record WorldBuilderReport(string JsonPath, string GroupName, int ExportedNodes, int SkippedTransforms, int SkippedDeletions, string TargetImporter, string[] Limitations);
