// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using NCWE.Core.Navigation;

namespace NCWE.Formats.Navigation;

public sealed record NavBlock(NavAgent Agent, int X, int Y, ImmutableArray<NavBlockPart> Parts)
{
	public IEnumerable<NavBlockTile> Tiles => Parts.SelectMany((NavBlockPart p) => p.Tiles);

	public bool IsEmpty => Parts.IsEmpty;
}
