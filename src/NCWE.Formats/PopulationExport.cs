// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Formats;

public sealed record PopulationExport(ImmutableArray<PreparedNode> Nodes, ImmutableArray<CookedFile> Files, IReadOnlyDictionary<string, uint> CrowdIndices);
