// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Navigation;

public readonly record struct NavTriangle(int A, int B, int C, NavArea Area, ushort Flags = 3, NavPolyKind Kind = NavPolyKind.Ground);
