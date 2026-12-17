// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;

namespace NCWE.Core.Navigation;

public sealed record NavPatchInput(int X, int Y, NavAgentSettings Agent, NavTile? Original, float MinimumUp, float MaximumUp, IReadOnlyList<NavZone> Zones);
