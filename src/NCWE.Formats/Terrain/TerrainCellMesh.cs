// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Terrain;

public sealed class TerrainCellMesh
{
	public sealed record ChunkGeometry(System.Numerics.Vector3[] Positions, ushort[] Indices);

	public required ChunkGeometry[] Chunks { get; init; }

	public IEnumerable<(System.Numerics.Vector3 A, System.Numerics.Vector3 B, System.Numerics.Vector3 C)> Triangles()
	{
		ChunkGeometry[] chunks = Chunks;
		foreach (ChunkGeometry chunk in chunks)
		{
			for (int t = 0; t + 2 < chunk.Indices.Length; t += 3)
			{
				yield return (A: chunk.Positions[chunk.Indices[t]], B: chunk.Positions[chunk.Indices[t + 1]], C: chunk.Positions[chunk.Indices[t + 2]]);
			}
		}
	}

	public static TerrainCellMesh Read(CMesh mesh)
	{
		rendRenderMeshBlob rendRenderMeshBlob2 = Blob(mesh);
		rendRenderMeshBlobHeader header = rendRenderMeshBlob2.Header;
		byte[] bytes = rendRenderMeshBlob2.RenderBuffer.Buffer.GetBytes();
		System.Numerics.Vector3 vector = new System.Numerics.Vector3(header.QuantizationScale.X, header.QuantizationScale.Y, header.QuantizationScale.Z);
		System.Numerics.Vector3 vector2 = new System.Numerics.Vector3(header.QuantizationOffset.X, header.QuantizationOffset.Y, header.QuantizationOffset.Z);
		ChunkGeometry[] array = new ChunkGeometry[header.RenderChunkInfos.Count];
		for (int i = 0; i < array.Length; i++)
		{
			rendChunk rendChunk2 = header.RenderChunkInfos[i];
			Check(rendChunk2);
			int num = (ushort)rendChunk2.NumVertices;
			int num2 = (int)(uint)rendChunk2.ChunkVertices.ByteOffsets[0];
			System.Numerics.Vector3[] array2 = new System.Numerics.Vector3[num];
			for (int j = 0; j < num; j++)
			{
				Span<byte> span = bytes.AsSpan(num2 + j * 8);
				array2[j] = vector2 + vector * new System.Numerics.Vector3(Unpack(BinaryPrimitives.ReadInt16LittleEndian(span)), Unpack(BinaryPrimitives.ReadInt16LittleEndian(span.Slice(2))), Unpack(BinaryPrimitives.ReadInt16LittleEndian(span.Slice(4))));
			}
			int num3 = (int)((uint)header.IndexBufferOffset + (uint)rendChunk2.ChunkIndices.TeOffset);
			ushort[] array3 = new ushort[(uint)rendChunk2.NumIndices];
			for (int k = 0; k < array3.Length; k++)
			{
				array3[k] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(num3 + k * 2));
			}
			array[i] = new ChunkGeometry(array2, array3);
		}
		return new TerrainCellMesh
		{
			Chunks = array
		};
	}

	public static void Write(CMesh mesh, IReadOnlyList<ChunkGeometry> chunks)
	{
		if (chunks.Count == 0)
		{
			throw new ArgumentException("A terrain cell needs at least one chunk.");
		}
		rendRenderMeshBlob rendRenderMeshBlob2 = Blob(mesh);
		rendRenderMeshBlobHeader header = rendRenderMeshBlob2.Header;
		rendChunk rendChunk2 = header.RenderChunkInfos[0];
		Check(rendChunk2);
		System.Numerics.Vector3 vector = new System.Numerics.Vector3(float.MaxValue);
		System.Numerics.Vector3 vector2 = new System.Numerics.Vector3(float.MinValue);
		foreach (ChunkGeometry chunk in chunks)
		{
			int num = chunk.Positions.Length;
			if ((num > 65535 || num == 0) ? true : false)
			{
				throw new ArgumentException("A terrain chunk holds 1 to 65,535 vertices.");
			}
			System.Numerics.Vector3[] positions = chunk.Positions;
			foreach (System.Numerics.Vector3 value in positions)
			{
				vector = System.Numerics.Vector3.Min(vector, value);
				vector2 = System.Numerics.Vector3.Max(vector2, value);
			}
		}
		System.Numerics.Vector3 vector3 = (vector + vector2) / 2f;
		System.Numerics.Vector3 vector4 = System.Numerics.Vector3.Max((vector2 - vector) / 2f, new System.Numerics.Vector3(0.001f));
		System.Numerics.Vector3 vector5 = vector3;
		vector5.X = 0f;
		vector5.Y = 0f;
		vector3 = vector5;
		vector5 = vector4;
		vector5.X = Math.Max(64f, MathF.Max(MathF.Abs(vector.X), MathF.Abs(vector2.X)));
		vector5.Y = Math.Max(64f, MathF.Max(MathF.Abs(vector.Y), MathF.Abs(vector2.Y)));
		vector4 = vector5;
		int num2 = chunks.Sum((ChunkGeometry c) => c.Positions.Length) * 8;
		int num3 = (num2 + 255) / 256 * 256;
		int num4 = chunks.Sum((ChunkGeometry c) => c.Indices.Length) * 2;
		byte[] array = new byte[num3 + num4];
		int num5 = 0;
		int num6 = 0;
		CArray<rendChunk> cArray = new CArray<rendChunk>();
		List<Box> list = new List<Box>();
		foreach (ChunkGeometry chunk2 in chunks)
		{
			System.Numerics.Vector3 vector6 = new System.Numerics.Vector3(float.MaxValue);
			System.Numerics.Vector3 vector7 = new System.Numerics.Vector3(float.MinValue);
			for (int num7 = 0; num7 < chunk2.Positions.Length; num7++)
			{
				System.Numerics.Vector3 vector8 = chunk2.Positions[num7];
				vector6 = System.Numerics.Vector3.Min(vector6, vector8);
				vector7 = System.Numerics.Vector3.Max(vector7, vector8);
				System.Numerics.Vector3 vector9 = (vector8 - vector3) / vector4;
				Span<byte> destination = array.AsSpan(num5 + num7 * 8);
				BinaryPrimitives.WriteInt16LittleEndian(destination, Pack(vector9.X));
				BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(2), Pack(vector9.Y));
				BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(4), Pack(vector9.Z));
				BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(6), short.MaxValue);
			}
			for (int num8 = 0; num8 < chunk2.Indices.Length; num8++)
			{
				BinaryPrimitives.WriteUInt16LittleEndian(array.AsSpan(num3 + num6 + num8 * 2), chunk2.Indices[num8]);
			}
			rendChunk rendChunk3 = (rendChunk)rendChunk2.DeepCopy();
			rendChunk3.ChunkVertices.ByteOffsets[0] = (uint)num5;
			rendChunk3.ChunkIndices.TeOffset = (uint)num6;
			rendChunk3.NumVertices = (ushort)chunk2.Positions.Length;
			rendChunk3.NumIndices = (uint)chunk2.Indices.Length;
			cArray.Add(rendChunk3);
			list.Add(Box(vector6, vector7));
			num5 += chunk2.Positions.Length * 8;
			num6 += chunk2.Indices.Length * 2;
		}
		uint flags = rendRenderMeshBlob2.RenderBuffer.Buffer.Flags;
		rendRenderMeshBlob2.RenderBuffer = new DataBuffer(array);
		rendRenderMeshBlob2.RenderBuffer.Buffer.Flags = flags;
		header.RenderChunkInfos = cArray;
		CArray<rendTopologyData> cArray2 = new CArray<rendTopologyData>();
		for (int num9 = 0; num9 < chunks.Count; num9++)
		{
			cArray2.Add(new rendTopologyData());
		}
		header.Topology = cArray2;
		header.QuantizationScale = new WolvenKit.RED4.Types.Vector4
		{
			X = vector4.X,
			Y = vector4.Y,
			Z = vector4.Z,
			W = 0f
		};
		header.QuantizationOffset = new WolvenKit.RED4.Types.Vector4
		{
			X = vector3.X,
			Y = vector3.Y,
			Z = vector3.Z,
			W = 1f
		};
		header.VertexBufferSize = (uint)num2;
		header.IndexBufferOffset = (uint)num3;
		header.IndexBufferSize = (uint)num4;
		mesh.BoundingBox = Box(vector, vector2);
		foreach (meshMeshParamTerrain item2 in mesh.Parameters.Select((CHandle<meshMeshParameter> p) => p.Chunk).OfType<meshMeshParamTerrain>())
		{
			CArray<Box> cArray3 = new CArray<Box>();
			foreach (Box item3 in list)
			{
				cArray3.Add(item3);
			}
			item2.ChunkBoundingBoxes = cArray3;
		}
		foreach (meshMeshAppearance item4 in mesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>())
		{
			CName item = ((item4.ChunkMaterials.Count > 0) ? item4.ChunkMaterials[0] : ((CName)"Terrain_material"));
			CArray<CName> cArray4 = new CArray<CName>();
			for (int num10 = 0; num10 < chunks.Count; num10++)
			{
				cArray4.Add(item);
			}
			item4.ChunkMaterials = cArray4;
		}
		System.Numerics.Vector3 vector10 = default;
		foreach (ChunkGeometry chunk3 in chunks)
		{
			for (int num11 = 0; num11 + 2 < chunk3.Indices.Length; num11 += 3)
			{
				System.Numerics.Vector3 vector11 = chunk3.Positions[chunk3.Indices[num11]];
				vector10 += System.Numerics.Vector3.Abs(System.Numerics.Vector3.Cross(chunk3.Positions[chunk3.Indices[num11 + 1]] - vector11, chunk3.Positions[chunk3.Indices[num11 + 2]] - vector11)) / 2f;
			}
		}
		mesh.SurfaceAreaPerAxis = new WolvenKit.RED4.Types.Vector3
		{
			X = vector10.X,
			Y = vector10.Y,
			Z = vector10.Z
		};
	}

	private static Box Box(System.Numerics.Vector3 min, System.Numerics.Vector3 max)
	{
		return new Box
		{
			Min = new WolvenKit.RED4.Types.Vector4
			{
				X = min.X,
				Y = min.Y,
				Z = min.Z,
				W = 1f
			},
			Max = new WolvenKit.RED4.Types.Vector4
			{
				X = max.X,
				Y = max.Y,
				Z = max.Z,
				W = 1f
			}
		};
	}

	private static rendRenderMeshBlob Blob(CMesh mesh)
	{
		return (mesh.RenderResourceBlob?.Chunk as rendRenderMeshBlob) ?? throw new InvalidDataException("The terrain cell has no render blob.");
	}

	private static void Check(rendChunk chunk)
	{
		GpuWrapApiVertexPackingPackingElement gpuWrapApiVertexPackingPackingElement = chunk.ChunkVertices.VertexLayout.Elements[0];
		if ((Enums.GpuWrapApiVertexPackingePackingUsage)gpuWrapApiVertexPackingPackingElement.Usage != Enums.GpuWrapApiVertexPackingePackingUsage.PS_Position || (Enums.GpuWrapApiVertexPackingePackingType)gpuWrapApiVertexPackingPackingElement.Type != Enums.GpuWrapApiVertexPackingePackingType.PT_Short4N)
		{
			throw new NotSupportedException("The terrain cell's positions are not 16-bit normalized.");
		}
		if ((Enums.GpuWrapApieIndexBufferChunkType)chunk.ChunkIndices.Pe != Enums.GpuWrapApieIndexBufferChunkType.IBCT_IndexUShort)
		{
			throw new NotSupportedException("The terrain cell's indices are not 16-bit.");
		}
	}

	private static float Unpack(short value)
	{
		return Math.Max((float)value / 32767f, -1f);
	}

	private static short Pack(float value)
	{
		return (short)Math.Clamp(MathF.Round(value * 32767f), -32767f, 32767f);
	}
}
