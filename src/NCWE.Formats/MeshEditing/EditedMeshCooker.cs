// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NCWE.Core;
using NCWE.Core.MeshEditing;
using NCWE.Formats.CustomMeshes;
using SharpGLTF.Schema2;
using WolvenKit.Common;
using WolvenKit.Common.Model.Arguments;
using WolvenKit.Common.Services;
using WolvenKit.Core.Interfaces;
using WolvenKit.Modkit.RED4;
using WolvenKit.Modkit.RED4.GeneralStructs;
using WolvenKit.Modkit.RED4.Tools;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.MeshEditing;

public static class EditedMeshCooker
{
	private sealed class CookLogger : ILoggerService
	{
		public List<string> Errors { get; } = new List<string>();

		public LoggerVerbosity LoggerVerbosity { get; private set; }

		public void SetLoggerVerbosity(LoggerVerbosity verbosity)
		{
			LoggerVerbosity = verbosity;
		}

		public void Info(string s)
		{
		}

		public void Warning(string s)
		{
		}

		public void Error(string s)
		{
			Errors.Add(s);
		}

		public void Error(Exception exception)
		{
			Errors.Add(exception.Message);
		}

		public void Success(string s)
		{
		}

		public void Debug(string s)
		{
		}
	}

	public const int Format = 2;

	public static byte[] Cook(GameArchiveIndex index, string sourcePath, EditableMesh edited, string workDirectory, string identity)
	{
		List<EditablePart> list = edited.Parts.Where((EditablePart p) => p.TriangleCount > 0).Select(Compact).ToList();
		if (list.Count == 0)
		{
			throw new InvalidDataException("Every face of the mesh was deleted: delete the object instead.");
		}
		using CR2WFile cR2WFile = index.ReadMeshFile(sourcePath) ?? throw new FileNotFoundException("The edited mesh's original is neither in the game's archives nor in the custom mesh library.", sourcePath);
		if (!(cR2WFile.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk } } cMesh))
		{
			throw new InvalidDataException("The edited mesh's original has no render data.");
		}
		_ = chunk.Header.RenderChunkInfos.Count;
		rendChunk[] array = chunk.Header.RenderChunkInfos.ToArray();
		chunk.Header.RenderChunkInfos.Clear();
		foreach (EditablePart item in list)
		{
			rendChunk rendChunk2 = ((item.Chunk >= 0 && item.Chunk < array.Length) ? array[item.Chunk] : null);
			chunk.Header.RenderChunkInfos.Add(new rendChunk
			{
				RenderMask = (rendChunk2?.RenderMask ?? ((CBitField<Enums.EMeshChunkFlags>)(Enums.EMeshChunkFlags.MCF_RenderInScene | Enums.EMeshChunkFlags.MCF_RenderInShadows))),
				LodMask = (byte)1
			});
		}
		foreach (meshMeshAppearance item2 in cMesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>())
		{
			CName[] array2 = item2.ChunkMaterials.ToArray();
			CArray<CName> cArray = new CArray<CName>();
			foreach (EditablePart item3 in list)
			{
				cArray.Add((array2.Length == 0) ? ((CName)"default") : array2[Math.Clamp(item3.Chunk, 0, array2.Length - 1)]);
			}
			item2.ChunkMaterials = cArray;
		}
		cMesh.LodLevelInfo = new CArray<CFloat> { 0f };
		chunk.Header.RenderLODs = new CArray<CFloat> { 0f };
		chunk.Header.Topology.Clear();
		chunk.Header.TopologyData.Clear();
		chunk.Header.TopologyMetadata.Clear();
		chunk.Header.OpacityMicromaps.Clear();
		CHandle<meshMeshParameter>[] array3 = cMesh.Parameters.ToArray();
		foreach (CHandle<meshMeshParameter> cHandle in array3)
		{
			meshMeshParameter chunk2 = cHandle.Chunk;
			if ((chunk2 is meshMeshParamGarmentSupport || chunk2 is meshMeshParamCloth || chunk2 is meshMeshParamCloth_Graphical || chunk2 is meshMeshParamTerrain) ? true : false)
			{
				cMesh.Parameters.Remove(cHandle);
			}
		}
		Directory.CreateDirectory(workDirectory);
		string text = Path.Combine(workDirectory, $"edit-{Guid.NewGuid():N}.glb");
		try
		{
			WriteGlb(list, text);
			using MemoryStream memoryStream = new MemoryStream();
			memoryStream.Write(CustomCr2w.Write(cMesh));
			memoryStream.Position = 0L;
			CookLogger cookLogger = new CookLogger();
			HashService hashService = new HashService(autoLoad: false);
			HookService hookService = new HookService();
			if (!new ModTools(cookLogger, null, hashService, new Red4ParserService(hashService, cookLogger, hookService), null, hookService).ImportMesh(args: new GltfImportArgs
			{
				ImportMaterials = false,
				OverrideMeshNameWithNodeName = true,
				FillEmpty = false,
				ImportGarmentSupport = false
			}, inGltfFile: new FileInfo(text), inMeshStream: memoryStream))
			{
				throw new InvalidDataException("WolvenKit could not write the edited geometry." + ((cookLogger.Errors.Count > 0) ? (" " + string.Join(" ", cookLogger.Errors)) : ""));
			}
			using CR2WFile cR2WFile2 = CustomCr2w.Read(memoryStream.ToArray());
			if (!(cR2WFile2.RootChunk is CMesh cMesh2) || !(cMesh2.RenderResourceBlob.Chunk is rendRenderMeshBlob rendRenderMeshBlob2))
			{
				throw new InvalidDataException("The edited mesh has no render data.");
			}
			if (rendRenderMeshBlob2.Header.RenderChunkInfos.Count != list.Count)
			{
				throw new InvalidDataException($"The edited mesh has {rendRenderMeshBlob2.Header.RenderChunkInfos.Count} chunks for {list.Count} parts.");
			}
			cMesh2.SurfaceAreaPerAxis = SurfaceArea(list);
			cMesh2.GeometryHash = CustomMeshInfo.Fnv1a64($"{sourcePath}|{identity}|{2}");
			byte[] array4 = CustomCr2w.Write(cMesh2);
			Verify(array4, list);
			return array4;
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
	}

	private static EditablePart Compact(EditablePart part)
	{
		int[] remap = new int[part.VertexCount];
		Array.Fill(remap, -1);
		List<int> list = new List<int>();
		foreach (int index in part.Indices)
		{
			if (remap[index] < 0)
			{
				remap[index] = list.Count;
				list.Add(index);
			}
		}
		return new EditablePart
		{
			Name = part.Name,
			Chunk = part.Chunk,
			LodMask = 1u,
			Positions = list.Select((int v) => part.Positions[v]).ToList(),
			Normals = list.Select((int v) => part.Normals[v]).ToList(),
			Tangents = ((part.Tangents == null) ? null : list.Select((int v) => part.Tangents[v]).ToList()),
			Uv0 = list.Select((int v) => part.Uv0[v]).ToList(),
			Uv1 = ((part.Uv1 == null) ? null : list.Select((int v) => part.Uv1[v]).ToList()),
			Colors = ((part.Colors == null) ? null : list.Select((int v) => part.Colors[v]).ToList()),
			Indices = part.Indices.Select((int v) => remap[v]).ToList()
		};
	}

	internal static void WriteGlb(IReadOnlyList<EditablePart> parts, string path)
	{
		ModelRoot modelRoot = ModelRoot.CreateModel();
		Scene scene = modelRoot.UseScene("scene");
		for (int i = 0; i < parts.Count; i++)
		{
			EditablePart editablePart = parts[i];
			string name = $"piece_{i:0000}";
			MeshPrimitive primitive = modelRoot.CreateMesh(name).CreatePrimitive().WithVertexAccessor("POSITION", editablePart.Positions.ToArray())
				.WithVertexAccessor("NORMAL", editablePart.Normals.ToArray())
				.WithVertexAccessor("TANGENT", (editablePart.Tangents ?? Tangents(editablePart)).ToArray())
				.WithVertexAccessor("TEXCOORD_0", editablePart.Uv0.ToArray());
			List<System.Numerics.Vector2> uv = editablePart.Uv1;
			if (uv != null)
			{
				primitive.WithVertexAccessor("TEXCOORD_1", uv.Select((System.Numerics.Vector2 u) => new System.Numerics.Vector2(u.X, 1f - u.Y)).ToArray());
			}
			List<System.Numerics.Vector4> colors = editablePart.Colors;
			if (colors != null)
			{
				primitive.WithVertexAccessor("COLOR_0", colors.Select((System.Numerics.Vector4 c) => System.Numerics.Vector4.Clamp(c, System.Numerics.Vector4.Zero, System.Numerics.Vector4.One)).ToArray());
			}
			int[] array = editablePart.Indices.ToArray();
			for (int num = 0; num + 2 < array.Length; num += 3)
			{
				ref int reference = ref array[num];
				ref int reference2 = ref array[num + 1];
				int num2 = array[num + 1];
				int num3 = array[num];
				reference = num2;
				reference2 = num3;
			}
			primitive.WithIndicesAccessor(PrimitiveType.TRIANGLES, array);
			scene.CreateNode(name).Mesh = modelRoot.LogicalMeshes[i];
		}
		modelRoot.SaveGLB(path);
	}

	private static List<System.Numerics.Vector4> Tangents(EditablePart part)
	{
		System.Numerics.Vector3[] array = new System.Numerics.Vector3[part.VertexCount];
		for (int i = 0; i < part.TriangleCount; i++)
		{
			(int A, int B, int C) tuple = part.Triangle(i);
			int item = tuple.A;
			int item2 = tuple.B;
			int item3 = tuple.C;
			System.Numerics.Vector3 vector = part.Positions[item2] - part.Positions[item];
			System.Numerics.Vector3 vector2 = part.Positions[item3] - part.Positions[item];
			System.Numerics.Vector2 vector3 = part.Uv0[item2] - part.Uv0[item];
			System.Numerics.Vector2 vector4 = part.Uv0[item3] - part.Uv0[item];
			float num = vector3.X * vector4.Y - vector4.X * vector3.Y;
			System.Numerics.Vector3 vector5 = ((MathF.Abs(num) > 1E-12f) ? ((vector * vector4.Y - vector2 * vector3.Y) / num) : vector);
			array[item] += vector5;
			array[item2] += vector5;
			array[item3] += vector5;
		}
		List<System.Numerics.Vector4> list = new List<System.Numerics.Vector4>(part.VertexCount);
		for (int j = 0; j < part.VertexCount; j++)
		{
			System.Numerics.Vector3 vector6 = part.Normals[j];
			System.Numerics.Vector3 value = array[j] - vector6 * System.Numerics.Vector3.Dot(vector6, array[j]);
			if (value.LengthSquared() < 1E-12f)
			{
				value = System.Numerics.Vector3.Cross((MathF.Abs(vector6.Y) < 0.9f) ? System.Numerics.Vector3.UnitY : System.Numerics.Vector3.UnitX, vector6);
			}
			list.Add(new System.Numerics.Vector4(System.Numerics.Vector3.Normalize(value), 1f));
		}
		return list;
	}

	private static WolvenKit.RED4.Types.Vector3 SurfaceArea(IEnumerable<EditablePart> parts)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		foreach (EditablePart part in parts)
		{
			for (int i = 0; i < part.TriangleCount; i++)
			{
				System.Numerics.Vector3 vector = part.FaceCross(i) * 0.5f;
				num += (double)MathF.Abs(vector.X);
				num2 += (double)MathF.Abs(vector.Z);
				num3 += (double)MathF.Abs(vector.Y);
			}
		}
		return new WolvenKit.RED4.Types.Vector3
		{
			X = (float)num,
			Y = (float)num2,
			Z = (float)num3
		};
	}

	private static void Verify(byte[] bytes, IReadOnlyList<EditablePart> parts)
	{
		using CR2WFile cR2WFile = CustomCr2w.Read(bytes);
		if (!(cR2WFile.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk } } cMesh))
		{
			throw new InvalidDataException("The edited mesh cannot be read back.");
		}
		MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(chunk, cMesh);
		using MemoryStream gfs = new MemoryStream(chunk.RenderBuffer.Buffer.GetBytes());
		List<RawMeshContainer> list = MeshTools.ContainRawMesh(gfs, meshesinfo, lodFilter: false, ulong.MaxValue);
		if (list.Count != parts.Count)
		{
			throw new InvalidDataException($"The edited mesh holds {list.Count} chunks instead of {parts.Count}.");
		}
		for (int i = 0; i < list.Count; i++)
		{
			int num = list[i].positions?.Length ?? 0;
			int num2 = list[i].indices?.Length ?? 0;
			if (!PartIntact(num, num2, parts[i].VertexCount, parts[i].Indices.Count))
			{
				throw new InvalidDataException($"Part {i} of the edited mesh lost geometry ({num} vertices and {num2} indices written, {parts[i].VertexCount} and {parts[i].Indices.Count} expected).");
			}
		}
		foreach (meshMeshAppearance item in cMesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>())
		{
			if (item.ChunkMaterials.Count != list.Count)
			{
				throw new InvalidDataException($"The appearance {item.Name} does not cover every chunk of the edited mesh.");
			}
		}
	}

	internal static bool PartIntact(int vertices, int indices, int expectedVertices, int expectedIndices)
	{
		if (vertices != expectedVertices || indices % 3 != 0 || indices > expectedIndices)
		{
			return false;
		}
		double num = (double)(expectedIndices - indices) / 3.0;
		double num2 = (double)expectedIndices / 3.0;
		return num <= Math.Max(num2 * 0.005, Math.Min(4.0, num2 * 0.02));
	}
}
