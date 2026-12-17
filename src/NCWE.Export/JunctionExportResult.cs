// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Export;

public sealed record JunctionExportResult(JunctionPlan Plan, IReadOnlyList<CookedFile> Files, IReadOnlyList<PreparedNode> Nodes, IReadOnlyList<AuthoredCollision> Collisions);
