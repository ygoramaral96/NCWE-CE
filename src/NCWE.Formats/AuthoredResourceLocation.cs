// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats;

public sealed record AuthoredResourceLocation(string ObjectId, string SectorPath, int PlacementIndex, ulong PlacementId);
