// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core.Navigation;

namespace NCWE.Formats.Navigation;

public sealed record NavBlockTile(NavTileKey Key, int DataIndex, NavTile Tile, bool HasVariants);
