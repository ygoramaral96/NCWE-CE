// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Export;

public sealed record ExportResult(string Directory, string ManifestPath, ExportManifest Manifest);
