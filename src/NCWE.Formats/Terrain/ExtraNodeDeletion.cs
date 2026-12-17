// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.Terrain;

public sealed record ExtraNodeDeletion(string SectorPath, int ExpectedNodes, int Placement, string NodeType);
