// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Formats.Navigation;

public sealed record NavigationExport(IReadOnlyList<CookedFile> Files, int Tiles, int Removed, int Added, IReadOnlyList<string> Skipped);
