// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats;

public sealed record MeshMaterials(string Path, MeshAppearanceInfo[] Appearances, MaterialSlot[] Slots);
