// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Formats.Navigation;

public sealed record NavBlockPart(string SectorPath, string ResourcePath, int NodeIndex, Vector3 Centre, float HalfHeight, ImmutableArray<NavBlockTile> Tiles);
