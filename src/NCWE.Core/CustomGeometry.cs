// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace NCWE.Core;

public sealed record CustomGeometry(ImmutableArray<CustomSubmesh> Submeshes)
{
	public Bounds3 Bounds => Bounds3.From(Submeshes.SelectMany((CustomSubmesh s) => s.Positions));

	public void Write(Stream stream)
	{
		using BinaryWriter binaryWriter = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
		binaryWriter.Write(1329939278);
		binaryWriter.Write(1);
		binaryWriter.Write(Submeshes.Length);
		foreach (CustomSubmesh submesh in Submeshes)
		{
			binaryWriter.Write(submesh.Material);
			binaryWriter.Write(submesh.Positions.Length);
			binaryWriter.Write(submesh.Indices.Length);
			Vector3[] positions = submesh.Positions;
			for (int i = 0; i < positions.Length; i++)
			{
				Vector3 vector = positions[i];
				binaryWriter.Write(vector.X);
				binaryWriter.Write(vector.Y);
				binaryWriter.Write(vector.Z);
			}
			positions = submesh.Normals;
			for (int i = 0; i < positions.Length; i++)
			{
				Vector3 vector2 = positions[i];
				binaryWriter.Write(vector2.X);
				binaryWriter.Write(vector2.Y);
				binaryWriter.Write(vector2.Z);
			}
			Vector4[] tangents = submesh.Tangents;
			for (int i = 0; i < tangents.Length; i++)
			{
				Vector4 vector3 = tangents[i];
				binaryWriter.Write(vector3.X);
				binaryWriter.Write(vector3.Y);
				binaryWriter.Write(vector3.Z);
				binaryWriter.Write(vector3.W);
			}
			Vector2[] uv = submesh.Uv;
			for (int i = 0; i < uv.Length; i++)
			{
				Vector2 vector4 = uv[i];
				binaryWriter.Write(vector4.X);
				binaryWriter.Write(vector4.Y);
			}
			uint[] indices = submesh.Indices;
			foreach (uint value in indices)
			{
				binaryWriter.Write(value);
			}
		}
	}

	public static CustomGeometry Read(Stream stream)
	{
		using BinaryReader binaryReader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
		if (binaryReader.ReadInt32() != 1329939278 || binaryReader.ReadInt32() != 1)
		{
			throw new InvalidDataException("Not an NCWE custom geometry file.");
		}
		int num = binaryReader.ReadInt32();
		if ((num < 0 || num > 4096) ? true : false)
		{
			throw new InvalidDataException("Invalid submesh count.");
		}
		ImmutableArray<CustomSubmesh>.Builder builder = ImmutableArray.CreateBuilder<CustomSubmesh>(num);
		for (int i = 0; i < num; i++)
		{
			int material = binaryReader.ReadInt32();
			int num2 = binaryReader.ReadInt32();
			int num3 = binaryReader.ReadInt32();
			bool flag = ((num2 < 0 || num2 > 10000000) ? true : false);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3 = ((num3 < 0 || num3 > 60000000) ? true : false);
				flag2 = flag3;
			}
			if (flag2)
			{
				throw new InvalidDataException("Invalid submesh size.");
			}
			Vector3[] array = new Vector3[num2];
			Vector3[] array2 = new Vector3[num2];
			Vector4[] array3 = new Vector4[num2];
			Vector2[] array4 = new Vector2[num2];
			uint[] array5 = new uint[num3];
			for (int j = 0; j < num2; j++)
			{
				array[j] = new Vector3(binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle());
			}
			for (int k = 0; k < num2; k++)
			{
				array2[k] = new Vector3(binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle());
			}
			for (int l = 0; l < num2; l++)
			{
				array3[l] = new Vector4(binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle());
			}
			for (int m = 0; m < num2; m++)
			{
				array4[m] = new Vector2(binaryReader.ReadSingle(), binaryReader.ReadSingle());
			}
			for (int n = 0; n < num3; n++)
			{
				array5[n] = binaryReader.ReadUInt32();
				if (array5[n] >= num2)
				{
					throw new InvalidDataException("Index out of range.");
				}
			}
			builder.Add(new CustomSubmesh(material, array, array2, array3, array4, array5));
		}
		return new CustomGeometry(builder.MoveToImmutable());
	}
}
