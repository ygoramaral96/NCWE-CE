// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Numerics;

namespace NCWE.Core;

public sealed record MeshPart(string Name, uint LodMask, MeshVertex[] Vertices, uint[] Indices)
{
	public Vector2[]? Uv { get; init; }

	public bool OneSided { get; init; }

	public long CpuBytes => Vertices.LongLength * 24 + Indices.LongLength * 4 + (Uv?.LongLength ?? 0) * 8;

	public void Validate()
	{
		if (Vertices.Length == 0 || Indices.Length == 0 || Indices.Length % 3 != 0)
		{
			throw new InvalidDataException("Invalid triangle data in " + Name + ".");
		}
		uint num = (uint)Vertices.Length;
		uint[] indices = Indices;
		for (int i = 0; i < indices.Length; i++)
		{
			if (indices[i] >= num)
			{
				throw new InvalidDataException("Index outside vertex buffer in " + Name + ".");
			}
		}
		MeshVertex[] vertices = Vertices;
		for (int i = 0; i < vertices.Length; i++)
		{
			MeshVertex meshVertex = vertices[i];
			if (!float.IsFinite(meshVertex.Normal.X) || !float.IsFinite(meshVertex.Normal.Y) || !float.IsFinite(meshVertex.Normal.Z))
			{
				throw new InvalidDataException("Non-finite normal in " + Name + ".");
			}
			if (!float.IsFinite(meshVertex.Position.X) || !float.IsFinite(meshVertex.Position.Y) || !float.IsFinite(meshVertex.Position.Z))
			{
				throw new InvalidDataException("Non-finite position in " + Name + ".");
			}
		}
	}
}
