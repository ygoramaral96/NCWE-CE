// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public sealed class EditableMesh
{
	public List<EditablePart> Parts = new List<EditablePart>();

	public byte ObjectType;

	public HashSet<((long, long, long), (long, long, long))> Seams = new HashSet<((long, long, long), (long, long, long))>();

	public HashSet<(long, long, long)> Pins = new HashSet<(long, long, long)>();

	public int VertexCount => Parts.Sum((EditablePart p) => p.VertexCount);

	public int TriangleCount => Parts.Sum((EditablePart p) => p.TriangleCount);

	public Bounds3 Bounds
	{
		get
		{
			Vector3 vector = new Vector3(float.PositiveInfinity);
			Vector3 vector2 = new Vector3(float.NegativeInfinity);
			foreach (EditablePart part in Parts)
			{
				foreach (int index in part.Indices)
				{
					vector = Vector3.Min(vector, part.Positions[index]);
					vector2 = Vector3.Max(vector2, part.Positions[index]);
				}
			}
			if (!float.IsFinite(vector.X))
			{
				return new Bounds3(Vector3.Zero, Vector3.Zero);
			}
			return new Bounds3(vector, vector2);
		}
	}

	public EditableMesh Clone()
	{
		EditableMesh editableMesh = new EditableMesh();
		editableMesh.Parts = Parts.Select((EditablePart p) => p.Clone()).ToList();
		editableMesh.ObjectType = ObjectType;
		EditableMesh editableMesh2 = editableMesh;
		HashSet<((long, long, long), (long, long, long))> hashSet = new HashSet<((long, long, long), (long, long, long))>();
		foreach (var seam in Seams)
		{
			hashSet.Add(seam);
		}
		editableMesh2.Seams = hashSet;
		EditableMesh editableMesh3 = editableMesh;
		HashSet<(long, long, long)> hashSet2 = new HashSet<(long, long, long)>();
		foreach (var pin in Pins)
		{
			hashSet2.Add(pin);
		}
		editableMesh3.Pins = hashSet2;
		return editableMesh;
	}

	public MeshAsset ToAsset(string resourcePath, string sourceHash)
	{
		List<MeshPart> list = new List<MeshPart>();
		foreach (EditablePart part in Parts)
		{
			if (part.TriangleCount == 0)
			{
				continue;
			}
			int[] array = new int[part.VertexCount];
			Array.Fill(array, -1);
			List<MeshVertex> list2 = new List<MeshVertex>();
			List<Vector2> list3 = new List<Vector2>();
			uint[] array2 = new uint[part.Indices.Count];
			for (int i = 0; i < array2.Length; i++)
			{
				int num = part.Indices[i];
				if (array[num] < 0)
				{
					array[num] = list2.Count;
					list2.Add(new MeshVertex(part.Positions[num], part.Normals[num]));
					list3.Add(part.Uv0[num]);
				}
				array2[i] = (uint)array[num];
			}
			list.Add(new MeshPart(part.Name, part.LodMask, list2.ToArray(), array2)
			{
				Uv = list3.ToArray(),
				OneSided = part.OneSided
			});
		}
		if (list.Count == 0)
		{
			list.Add(new MeshPart("empty", 1u, new MeshVertex[3]
			{
				new MeshVertex(Vector3.Zero, Vector3.UnitY),
				new MeshVertex(Vector3.Zero, Vector3.UnitY),
				new MeshVertex(Vector3.Zero, Vector3.UnitY)
			}, new uint[3] { 0u, 1u, 2u }));
		}
		Bounds3 bounds = Bounds;
		if (bounds.Min == bounds.Max)
		{
			bounds = new Bounds3(bounds.Min - new Vector3(0.01f), bounds.Max + new Vector3(0.01f));
		}
		return new MeshAsset(resourcePath, sourceHash, list.ToArray(), bounds, "NCWE mesh edit", 0.0)
		{
			ObjectType = ObjectType
		};
	}
}
