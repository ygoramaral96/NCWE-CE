// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed record FoliagePlacement(string SectorPath, int ExpectedNodes, int Placement, PlacementTransform Transform, worldFoliageNode Node, FoliageStance[] Stances, (int Sub, int Count)[] Buckets, ulong Resource);
