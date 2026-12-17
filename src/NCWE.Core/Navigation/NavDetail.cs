// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Navigation;

public record struct NavDetail(uint VertexBase, uint TriangleBase, byte VertexCount, byte TriangleCount, ushort Rest);
