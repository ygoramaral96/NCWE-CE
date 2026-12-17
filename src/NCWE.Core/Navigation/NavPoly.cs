// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Navigation;

public record struct NavPoly(ushort A, ushort B, ushort C, ushort NeighbourA, ushort NeighbourB, ushort NeighbourC, ushort Flags, byte VertexCount, NavArea Area, NavPolyKind Kind)
{
	public readonly ushort Vertex(int corner)
	{
		return corner switch
		{
			0 => A, 
			1 => B, 
			_ => C, 
		};
	}

	public readonly ushort Neighbour(int corner)
	{
		return corner switch
		{
			0 => NeighbourA, 
			1 => NeighbourB, 
			_ => NeighbourC, 
		};
	}
}
