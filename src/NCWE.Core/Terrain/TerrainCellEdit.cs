// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace NCWE.Core.Terrain;

public sealed class TerrainCellEdit
{
	private const uint Magic = 1163150158u;

	private const int Version = 1;

	private const int PlantsVersion = 2;

	public required TerrainCell Cell { get; init; }

	public float[]? Height { get; set; }

	public bool[]? Holes { get; set; }

	public TerrainPaintEdit? Paint { get; set; }

	public bool[]? NoPlants { get; set; }

	public bool IsEmpty
	{
		get
		{
			if (Height == null && Holes == null && Paint == null)
			{
				return NoPlants == null;
			}
			return false;
		}
	}

	public TerrainCellEdit Clone()
	{
		return new TerrainCellEdit
		{
			Cell = Cell,
			Height = (float[])Height?.Clone(),
			Holes = (bool[])Holes?.Clone(),
			NoPlants = (bool[])NoPlants?.Clone(),
			Paint = ((Paint == null) ? null : new TerrainPaintEdit
			{
				Width = Paint.Width,
				Height = Paint.Height,
				Span = Paint.Span,
				Layers = Paint.Layers.Select((byte[] l) => (byte[])l?.Clone()).ToArray()
			})
		};
	}

	public void Normalize(TerrainBase? @base)
	{
		float[] height = Height;
		if (height != null && Array.TrueForAll(height, (float v) => MathF.Abs(v) < 0.0005f))
		{
			Height = null;
		}
		bool[] holes = Holes;
		if (holes != null && !Array.Exists(holes, (bool x) => x))
		{
			Holes = null;
		}
		bool[] noPlants = NoPlants;
		if (noPlants != null && !Array.Exists(noPlants, (bool x) => x))
		{
			NoPlants = null;
		}
		TerrainPaintEdit paint = Paint;
		if (paint == null)
		{
			return;
		}
		if (@base != null)
		{
			TerrainPaintLayers terrainPaintLayers = @base.Paint.Resample(paint.Width, paint.Height);
			for (int num = 0; num < paint.Layers.Length; num++)
			{
				byte[] array = paint.Layers[num];
				if (array != null && ((num < terrainPaintLayers.Count) ? ((ReadOnlySpan<byte>)array.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)terrainPaintLayers.Layers[num]) : (!Array.Exists(array, (byte v) => v != 0))))
				{
					paint.Layers[num] = null;
				}
			}
		}
		if (Array.TrueForAll(paint.Layers, (byte[] l) => l == null))
		{
			Paint = null;
		}
	}

	public TerrainCellData ToData()
	{
		return new TerrainCellData(Serialize());
	}

	public byte[] Serialize()
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			binaryWriter.Write(1163150158u);
			binaryWriter.Write((NoPlants == null) ? 1 : 2);
			binaryWriter.Write(Cell.X);
			binaryWriter.Write(Cell.Y);
			binaryWriter.Write((byte)(((Height != null) ? 1u : 0u) | (uint)((Holes != null) ? 2 : 0) | (uint)((Paint != null) ? 4 : 0) | (uint)((NoPlants != null) ? 8 : 0)));
			float[] height = Height;
			if (height != null)
			{
				if (height.Length != 66049)
				{
					throw new InvalidDataException("Terrain height edits hold 257 × 257 samples.");
				}
				float num = Math.Max(((IEnumerable<float>)height).Max((Func<float, float>)MathF.Abs) / 32000f, 0.0001f);
				binaryWriter.Write(num);
				short num2 = 0;
				for (int i = 0; i < height.Length; i++)
				{
					short num3 = (short)Math.Clamp(MathF.Round(height[i] / num), -32767f, 32767f);
					binaryWriter.Write((short)(num3 - num2));
					num2 = num3;
				}
			}
			bool[] holes = Holes;
			if (holes != null)
			{
				if (holes.Length != 16384)
				{
					throw new InvalidDataException("Terrain holes cover 128 × 128 quads.");
				}
				binaryWriter.Write(Bits(holes));
			}
			TerrainPaintEdit paint = Paint;
			if (paint != null)
			{
				binaryWriter.Write(paint.Width);
				binaryWriter.Write(paint.Height);
				binaryWriter.Write(paint.Span);
				binaryWriter.Write(paint.Layers.Length);
				byte[][] layers = paint.Layers;
				foreach (byte[] array in layers)
				{
					binaryWriter.Write(array != null);
					if (array != null)
					{
						if (array.Length != paint.Width * paint.Height)
						{
							throw new InvalidDataException("A paint layer does not match its size.");
						}
						byte[] array2 = new byte[array.Length];
						for (int k = 0; k < array.Length; k++)
						{
							array2[k] = (byte)(array[k] - ((k % paint.Width == 0) ? ((k >= paint.Width) ? array[k - paint.Width] : 0) : array[k - 1]));
						}
						binaryWriter.Write(array2);
					}
				}
			}
			bool[] noPlants = NoPlants;
			if (noPlants != null)
			{
				binaryWriter.Write(Bits(noPlants));
			}
		}
		using MemoryStream memoryStream2 = new MemoryStream();
		using (ZLibStream destination = new ZLibStream(memoryStream2, CompressionLevel.Optimal, leaveOpen: true))
		{
			memoryStream.Position = 0L;
			memoryStream.CopyTo(destination);
		}
		return memoryStream2.ToArray();
	}

	public static TerrainCellEdit Deserialize(byte[] data)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress))
		{
			zLibStream.CopyTo(memoryStream);
		}
		memoryStream.Position = 0L;
		using BinaryReader binaryReader = new BinaryReader(memoryStream);
		if (binaryReader.ReadUInt32() != 1163150158)
		{
			throw new InvalidDataException("Not NCWE terrain data.");
		}
		int num = binaryReader.ReadInt32();
		if ((uint)(num - 1) > 1u)
		{
			throw new InvalidDataException($"Terrain data version {num} is newer than this NCWE Studio.");
		}
		TerrainCellEdit terrainCellEdit = new TerrainCellEdit
		{
			Cell = new TerrainCell(binaryReader.ReadInt32(), binaryReader.ReadInt32())
		};
		byte b = binaryReader.ReadByte();
		if ((b & 1) != 0)
		{
			float num2 = binaryReader.ReadSingle();
			float[] array = new float[66049];
			short num3 = 0;
			for (int i = 0; i < array.Length; i++)
			{
				num3 += binaryReader.ReadInt16();
				array[i] = (float)num3 * num2;
			}
			terrainCellEdit.Height = array;
		}
		if ((b & 2) != 0)
		{
			terrainCellEdit.Holes = Quads(binaryReader);
		}
		if ((b & 4) != 0)
		{
			int num4 = binaryReader.ReadInt32();
			int num5 = binaryReader.ReadInt32();
			float span = binaryReader.ReadSingle();
			int num6 = binaryReader.ReadInt32();
			bool flag = ((num4 < 1 || num4 > 4096) ? true : false);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3 = ((num5 < 1 || num5 > 4096) ? true : false);
				flag2 = flag3;
			}
			bool flag4 = flag2;
			if (!flag4)
			{
				bool flag3 = ((num6 < 1 || num6 > 32) ? true : false);
				flag4 = flag3;
			}
			if (flag4)
			{
				throw new InvalidDataException("Invalid terrain paint size.");
			}
			byte[][] array2 = new byte[num6][];
			for (int j = 0; j < num6; j++)
			{
				if (binaryReader.ReadBoolean())
				{
					byte[] array3 = binaryReader.ReadBytes(num4 * num5);
					byte[] array4 = new byte[array3.Length];
					for (int k = 0; k < array4.Length; k++)
					{
						array4[k] = (byte)(array3[k] + ((k % num4 == 0) ? ((k >= num4) ? array4[k - num4] : 0) : array4[k - 1]));
					}
					array2[j] = array4;
				}
			}
			terrainCellEdit.Paint = new TerrainPaintEdit
			{
				Width = num4,
				Height = num5,
				Span = span,
				Layers = array2
			};
		}
		if ((b & 8) != 0)
		{
			terrainCellEdit.NoPlants = Quads(binaryReader);
		}
		return terrainCellEdit;
	}

	private static byte[] Bits(bool[] quads)
	{
		if (quads.Length != 16384)
		{
			throw new InvalidDataException("Terrain quad masks cover 128 × 128 quads.");
		}
		byte[] array = new byte[quads.Length / 8];
		for (int i = 0; i < quads.Length; i++)
		{
			if (quads[i])
			{
				array[i >> 3] |= (byte)(1 << (i & 7));
			}
		}
		return array;
	}

	private static bool[] Quads(BinaryReader r)
	{
		byte[] array = r.ReadBytes(2048);
		if (array.Length != 2048)
		{
			throw new InvalidDataException("Truncated terrain data.");
		}
		bool[] array2 = new bool[16384];
		for (int i = 0; i < array2.Length; i++)
		{
			array2[i] = (array[i >> 3] & (1 << (i & 7))) != 0;
		}
		return array2;
	}
}
