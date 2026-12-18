namespace NCWE.Core.Navigation;

public record struct NavDetail(uint VertexBase, uint TriangleBase, byte VertexCount, byte TriangleCount, ushort Rest);
