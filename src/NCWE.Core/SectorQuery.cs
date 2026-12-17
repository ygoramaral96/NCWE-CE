// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record SectorQuery(ImmutableArray<StreamingDescriptor> Candidates, int TotalMatches, int VisitedNodes);
