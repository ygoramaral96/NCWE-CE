// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Formats.Terrain;

public sealed record TerrainExport(IReadOnlyList<CookedFile> Files, IReadOnlyList<PreparedNode> Nodes, IReadOnlyList<ExtraNodeDeletion> Deletions, TerrainExportSummary Summary);
