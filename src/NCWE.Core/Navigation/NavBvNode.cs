// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Navigation;

public record struct NavBvNode(ushort MinX, ushort MinUp, ushort MinY, ushort MaxX, ushort MaxUp, ushort MaxY, int Index);
