using System.Numerics;

namespace NCWE.Core.Navigation;

public record struct NavOffMeshLink(Vector3 Start, Vector3 End, float Radius, ushort Poly, byte Flags, byte Side, ulong Id);
