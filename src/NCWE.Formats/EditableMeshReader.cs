// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core.MeshEditing;
using WolvenKit.Modkit.RED4.GeneralStructs;
using WolvenKit.Modkit.RED4.Tools;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class EditableMeshReader
{
	public static (EditableMesh Mesh, int Chunks, string[] Appearances, int[] SurfaceParts) Read(CMesh mesh, bool allLods = false, CancellationToken cancellation = default(CancellationToken))
	{
		rendRenderMeshBlob obj = (mesh.RenderResourceBlob?.Chunk as rendRenderMeshBlob) ?? throw new NotSupportedException("This mesh has no static geometry.");
		MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(obj, mesh);
		if (meshesinfo.weightCounts.Any((uint w) => w != 0))
		{
			throw new NotSupportedException("Skinned meshes (characters, clothes, animated props) cannot be edited in place.");
		}
		using MemoryStream gfs = new MemoryStream(obj.RenderBuffer.Buffer.GetBytes());
		List<RawMeshContainer> list = MeshTools.ContainRawMesh(gfs, meshesinfo, lodFilter: false, ulong.MaxValue);
		uint num = (from r in list.Where((RawMeshContainer r) =>
			{
				System.Numerics.Vector3[] positions2 = r.positions;
				if (positions2 != null && positions2.Length > 0)
				{
					uint[] indices2 = r.indices;
					if (indices2 != null)
					{
						return indices2.Length > 0;
					}
					return false;
				}
				return false;
			})
			select r.lod).DefaultIfEmpty(1u).Min();
		EditableMesh editableMesh = new EditableMesh();
		int[] array = new int[list.Count];
		int num2 = 0;
		for (int num3 = 0; num3 < list.Count; num3++)
		{
			cancellation.ThrowIfCancellationRequested();
			RawMeshContainer rawMeshContainer = list[num3];
			array[num3] = -1;
			System.Numerics.Vector3[] positions = rawMeshContainer.positions;
			if (positions == null || positions.Length <= 0)
			{
				continue;
			}
			uint[] indices = rawMeshContainer.indices;
			if (indices == null || indices.Length <= 0)
			{
				continue;
			}
			array[num3] = num2++;
			if (allLods || rawMeshContainer.lod == num)
			{
				int num4 = positions.Length;
				List<EditablePart> parts = editableMesh.Parts;
				EditablePart editablePart = new EditablePart
				{
					Name = (rawMeshContainer.name ?? $"submesh_{num3:00}"),
					Chunk = num3,
					LodMask = ((!allLods) ? 1u : rawMeshContainer.lod),
					Positions = positions.ToList()
				};
				System.Numerics.Vector3[]? normals = rawMeshContainer.normals;
				editablePart.Normals = ((normals != null && normals.Length == num4) ? rawMeshContainer.normals.Select((System.Numerics.Vector3 v) => EditablePart.Unit(v)).ToList() : Recalculate(positions, indices));
				System.Numerics.Vector4[]? tangents = rawMeshContainer.tangents;
				editablePart.Tangents = ((tangents != null && tangents.Length == num4) ? rawMeshContainer.tangents.ToList() : null);
				System.Numerics.Vector2[]? texCoords = rawMeshContainer.texCoords0;
				editablePart.Uv0 = ((texCoords != null && texCoords.Length == num4) ? rawMeshContainer.texCoords0.Select(Editor).ToList() : Enumerable.Repeat(System.Numerics.Vector2.Zero, num4).ToList());
				System.Numerics.Vector2[]? texCoords2 = rawMeshContainer.texCoords1;
				editablePart.Uv1 = ((texCoords2 != null && texCoords2.Length == num4) ? rawMeshContainer.texCoords1.Select(Editor).ToList() : null);
				System.Numerics.Vector4[]? colors = rawMeshContainer.colors0;
				editablePart.Colors = ((colors != null && colors.Length == num4) ? rawMeshContainer.colors0.ToList() : null);
				editablePart.Indices = indices.Select((uint i) => (int)i).ToList();
				parts.Add(editablePart);
			}
		}
		if (editableMesh.Parts.Count == 0)
		{
			throw new NotSupportedException("The mesh has no triangles to edit.");
		}
		string[] item = (from a in mesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>()
			select a.Name.ToString() ?? "default").ToArray();
		return (Mesh: editableMesh, Chunks: list.Count, Appearances: item, SurfaceParts: array);
	}

	private static System.Numerics.Vector2 Editor(System.Numerics.Vector2 raw)
	{
		return new System.Numerics.Vector2(raw.X, 1f - raw.Y);
	}

	private static List<System.Numerics.Vector3> Recalculate(System.Numerics.Vector3[] positions, uint[] indices)
	{
		System.Numerics.Vector3[] array = new System.Numerics.Vector3[positions.Length];
		for (int i = 0; i + 2 < indices.Length; i += 3)
		{
			System.Numerics.Vector3 vector = positions[indices[i]];
			System.Numerics.Vector3 vector2 = System.Numerics.Vector3.Cross(positions[indices[i + 1]] - vector, positions[indices[i + 2]] - vector);
			array[indices[i]] += vector2;
			array[indices[i + 1]] += vector2;
			array[indices[i + 2]] += vector2;
		}
		return array.Select((System.Numerics.Vector3 s) => EditablePart.Unit(s)).ToList();
	}
}
