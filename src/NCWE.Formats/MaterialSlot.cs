// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats;

public sealed record MaterialSlot(int Index, string Name, bool Local, string? Reference, string? BaseMaterial, MaterialValue[] Values);
