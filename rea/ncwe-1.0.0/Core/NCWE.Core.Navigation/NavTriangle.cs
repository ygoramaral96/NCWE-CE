namespace NCWE.Core.Navigation;

public readonly record struct NavTriangle(int A, int B, int C, NavArea Area, ushort Flags = 3, NavPolyKind Kind = NavPolyKind.Ground);
