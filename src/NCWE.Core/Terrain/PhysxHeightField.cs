// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.IO;

namespace NCWE.Core.Terrain;

public sealed class PhysxHeightField
{
	public const byte HoleMaterial = 127;

	private const int HeaderSize = 86;

	private readonly byte[] _header;

	public int Rows { get; }

	public int Columns { get; }

	public short[] Heights { get; }

	public byte[] Material0 { get; }

	public byte[] Material1 { get; }

	private PhysxHeightField(int rows, int columns, byte[] header, short[] heights, byte[] m0, byte[] m1)
	{
		Rows = rows;
		Columns = columns;
		_header = header;
		Heights = heights;
		Material0 = m0;
		Material1 = m1;
	}

	public PhysxHeightField Clone()
	{
		return new PhysxHeightField(Rows, Columns, (byte[])_header.Clone(), (short[])Heights.Clone(), (byte[])Material0.Clone(), (byte[])Material1.Clone());
	}

	public static PhysxHeightField Parse(ReadOnlySpan<byte> data)
	{
		if (data.Length < 86 || data[0] != 78 || data[1] != 88 || data[2] != 83 || data[4] != 72 || data[5] != 70 || data[6] != 72 || data[7] != 70)
		{
			throw new InvalidDataException("Not a cooked PhysX height field.");
		}
		if (data[3] != 1)
		{
			throw new InvalidDataException("Big-endian height fields are not supported.");
		}
		uint num = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));
		if (num != 1)
		{
			throw new InvalidDataException($"Height field version {num} is not supported.");
		}
		int num2;
		int num3;
		uint num6;
		checked
		{
			num2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(12));
			num3 = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(16));
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(42));
			uint num5 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(70));
			num6 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(74));
			if (num4 != 1 || num5 != 4)
			{
				throw new InvalidDataException($"Height field format {num4}, stride {num5} is not supported.");
			}
		}
		if (num2 < 2 || num3 < 2 || num6 != (uint)(num2 * num3) || data.Length < 86 + num6 * 4)
		{
			throw new InvalidDataException("Height field sample count does not match its size.");
		}
		short[] array = new short[num6];
		byte[] array2 = new byte[num6];
		byte[] array3 = new byte[num6];
		ReadOnlySpan<byte> readOnlySpan = data.Slice(86);
		for (int i = 0; i < num6; i++)
		{
			array[i] = BinaryPrimitives.ReadInt16LittleEndian(readOnlySpan.Slice(i * 4));
			array2[i] = readOnlySpan[i * 4 + 2];
			array3[i] = readOnlySpan[i * 4 + 3];
		}
		return new PhysxHeightField(num2, num3, data.Slice(0, 86).ToArray(), array, array2, array3);
	}

	public int Index(int row, int column)
	{
		return row * Columns + column;
	}

	public bool IsHole(int row, int column)
	{
		return (Material0[Index(row, column)] & 0x7F) == 127;
	}

	public byte[] ToBytes()
	{
		byte[] array = new byte[86 + Heights.Length * 4];
		_header.CopyTo(array, 0);
		short num = short.MaxValue;
		short num2 = short.MinValue;
		short[] heights = Heights;
		foreach (short num3 in heights)
		{
			if (num3 < num)
			{
				num = num3;
			}
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		Span<byte> span = array.AsSpan();
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(46), 0f);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(50), num);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(54), 0f);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(58), Rows - 1);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(62), num2);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(66), Columns - 1);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(78), num);
		BinaryPrimitives.WriteSingleLittleEndian(span.Slice(82), num2);
		for (int j = 0; j < Heights.Length; j++)
		{
			BinaryPrimitives.WriteInt16LittleEndian(span.Slice(86 + j * 4), Heights[j]);
			array[86 + j * 4 + 2] = Material0[j];
			array[86 + j * 4 + 3] = Material1[j];
		}
		return array;
	}

	public float HeaderSingle(int offset)
	{
		return BinaryPrimitives.ReadSingleLittleEndian(_header.AsSpan(offset));
	}
}
