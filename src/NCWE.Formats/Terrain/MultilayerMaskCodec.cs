// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using BCnEncoder.Decoder;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Terrain;

public static class MultilayerMaskCodec
{
	private const int AtlasWidth = 512;

	public static MaskLayers Decode(rendRenderMultilayerMaskBlob blob)
	{
		rendRenderMultilayerMaskBlobHeader header = blob.Header;
		int atlasWidth = (int)(uint)header.AtlasWidth;
		int height = (int)(uint)header.AtlasHeight;
		int width = (int)(uint)header.MaskWidth;
		int num = (int)(uint)header.MaskHeight;
		int tile = (int)(uint)header.MaskTileSize;
		int num2 = (int)(uint)header.NumLayers;
		if (tile == 0 || width == 0 || num == 0)
		{
			throw new InvalidDataException("Empty multilayer mask.");
		}
		byte[] atlas = DecodeAtlas(blob.AtlasData.Buffer.GetBytes(), atlasWidth, height);
		uint[] table = MemoryMarshal.Cast<byte, uint>(blob.TilesData.Buffer.GetBytes()).ToArray();
		int tilesX = DivCeil(width, tile);
		int lowOffset = tilesX * DivCeil(num, tile);
		int scale = (((uint)header.MaskWidthLow == 0 || width < (uint)header.MaskWidthLow) ? 1 : (width / (int)(uint)header.MaskWidthLow));
		int lowTilesX = DivCeil(width / scale, tile);
		byte[][] array = new byte[num2][];
		for (int i = 0; i < num2; i++)
		{
			byte[] values = (array[i] = new byte[width * num]);
			int l = i;
			Parallel.For(0, num, (int y) =>
			{
				for (int j = 0; j < width; j++)
				{
					values[y * width + j] = (byte)((Sample(j, y, l, 0, 1, tilesX, out var value) || Sample(j, y, l, lowOffset, scale, lowTilesX, out value)) ? value : 0);
				}
			});
		}
		return new MaskLayers(width, num, array);
		bool Sample(int x, int y, int layer, int offset, int smallScale, int widthInTiles, out byte value)
		{
			value = 0;
			int num3 = widthInTiles * (y / tile / smallScale) + x / tile / smallScale + offset;
			if (num3 * 2 + 1 >= table.Length)
			{
				return false;
			}
			uint num4 = table[num3 * 2];
			uint num5 = table[num3 * 2 + 1];
			if ((num5 & (uint)(1 << layer)) == 0)
			{
				return false;
			}
			uint num6 = (uint)BitOperations.PopCount(num5 & (uint)((1 << layer) - 1));
			if (num4 + num6 >= table.Length)
			{
				return false;
			}
			uint num7 = table[num4 + num6];
			int num8 = (int)(num7 & 0x3FF);
			int num9 = (int)((num7 >> 10) & 0x3FF);
			int num10 = (int)((num7 >> 20) & 0xF);
			int num11 = (int)((num7 >> 24) & 0xF);
			int num12 = tile + 2;
			int num13 = Math.Min((x >> num10) % tile, tile - 1) + 1 + num8 * num12;
			int num14 = Math.Min((y >> num11) % tile, tile - 1) + 1 + num9 * num12;
			int num15 = num13 + num14 * atlasWidth;
			if (num15 >= atlas.Length)
			{
				return false;
			}
			value = atlas[num15];
			return true;
		}
	}

	public static void Encode(rendRenderMultilayerMaskBlob blob, MaskLayers mask, int tileSize = 14)
	{
		int width = mask.Width;
		int height = mask.Height;
		int num = mask.Layers.Length;
		int num2 = tileSize + 2;
		if ((num > 32 || num == 0) ? true : false)
		{
			throw new ArgumentException("A multilayer mask holds 1 to 32 layers.");
		}
		int num3 = DivCeil(width, tileSize);
		int num4 = DivCeil(height, tileSize);
		int tilesPerRow = 512 / num2;
		List<byte[]> atlasTiles = new List<byte[]>();
		Dictionary<byte, int> shared = new Dictionary<byte, int>();
		bool[] array = new bool[num];
		for (int i = 0; i < num; i++)
		{
			array[i] = Array.Exists(mask.Layers[i], (byte v) => v != 0);
		}
		if (!array.Any((bool u) => u))
		{
			array[0] = true;
		}
		uint num5 = 0u;
		for (int num6 = 0; num6 < num; num6++)
		{
			if (array[num6])
			{
				num5 |= (uint)(1 << num6);
			}
		}
		int num7;
		for (num7 = 0; tileSize << num7 < Math.Max(width, height); num7++)
		{
		}
		int num8 = 4;
		int num9 = Math.Max(1, width / num8);
		int num10 = DivCeil(width / num9, tileSize);
		int num11 = DivCeil(height / num9, tileSize);
		int num12 = num3 * num4;
		int num13 = num10 * num11;
		List<uint> list = new List<uint>(new uint[(num12 + num13) * 2]);
		BitOperations.PopCount(num5);
		for (int num14 = 0; num14 < num4; num14++)
		{
			for (int num15 = 0; num15 < num3; num15++)
			{
				int num16 = num14 * num3 + num15;
				list[num16 * 2] = (uint)list.Count;
				list[num16 * 2 + 1] = num5;
				for (int num17 = 0; num17 < num; num17++)
				{
					if (array[num17])
					{
						int index = AddTile(Tile(mask.Layers[num17], width, height, num15 * tileSize, num14 * tileSize, tileSize, 0));
						list.Add(Entry(index, 0, 0));
					}
				}
			}
		}
		for (int num18 = 0; num18 < num11; num18++)
		{
			for (int num19 = 0; num19 < num10; num19++)
			{
				int num20 = num12 + num18 * num10 + num19;
				list[num20 * 2] = (uint)list.Count;
				list[num20 * 2 + 1] = num5;
				for (int num21 = 0; num21 < num; num21++)
				{
					if (array[num21])
					{
						int index2 = AddTile(Tile(mask.Layers[num21], width, height, num19 * (tileSize << num7), num18 * (tileSize << num7), tileSize, num7));
						list.Add(Entry(index2, num7, num7));
					}
				}
			}
		}
		int num22 = DivCeil(atlasTiles.Count, tilesPerRow);
		int num23 = Math.Max(4, num22 * num2);
		byte[] array2 = new byte[512 * num23];
		for (int num24 = 0; num24 < atlasTiles.Count; num24++)
		{
			int num25 = num24 % tilesPerRow * num2;
			int num26 = num24 / tilesPerRow * num2;
			for (int num27 = 0; num27 < num2; num27++)
			{
				atlasTiles[num24].AsSpan(num27 * num2, num2).CopyTo(array2.AsSpan((num26 + num27) * 512 + num25));
			}
		}
		rendRenderMultilayerMaskBlobHeader header = blob.Header;
		header.AtlasWidth = 512u;
		header.AtlasHeight = (uint)num23;
		header.NumLayers = (uint)num;
		header.MaskWidth = (uint)width;
		header.MaskHeight = (uint)height;
		header.MaskWidthLow = (uint)Math.Min(num8, width);
		header.MaskHeightLow = (uint)Math.Min(num8, height);
		header.MaskTileSize = (uint)tileSize;
		uint? num28 = blob.AtlasData?.Buffer.Flags;
		int num29;
		if (num28.HasValue)
		{
			uint valueOrDefault = num28.GetValueOrDefault();
			if (valueOrDefault != 0)
			{
				num29 = (int)valueOrDefault;
				goto IL_0459;
			}
		}
		num29 = 131072;
		goto IL_0459;
		IL_04a2:
		int num30;
		uint flags = (uint)num30;
		blob.AtlasData = new SerializationDeferredDataBuffer(EncodeAtlas(array2, 512, num23));
		blob.TilesData = new SerializationDeferredDataBuffer(MemoryMarshal.AsBytes(list.ToArray().AsSpan()).ToArray());
		uint flags2;
		blob.AtlasData.Buffer.Flags = flags2;
		blob.TilesData.Buffer.Flags = flags;
		return;
		IL_0459:
		flags2 = (uint)num29;
		num28 = blob.TilesData?.Buffer.Flags;
		if (num28.HasValue)
		{
			uint valueOrDefault2 = num28.GetValueOrDefault();
			if (valueOrDefault2 != 0)
			{
				num30 = (int)valueOrDefault2;
				goto IL_04a2;
			}
		}
		num30 = 131072;
		goto IL_04a2;
		int AddTile(byte[] pixels)
		{
			byte first = pixels[0];
			bool flag = Array.TrueForAll(pixels, (byte p) => p == first);
			if (flag && shared.TryGetValue(first, out var value))
			{
				return value;
			}
			atlasTiles.Add(pixels);
			if (flag)
			{
				shared[first] = atlasTiles.Count - 1;
			}
			return atlasTiles.Count - 1;
		}
		uint Entry(int num32, int sx, int sy)
		{
			int num31 = num32 % tilesPerRow;
			int num33 = num32 / tilesPerRow;
			if (num33 > 1023)
			{
				throw new InvalidOperationException("The multilayer mask needs more atlas tiles than its table can address.");
			}
			return (uint)(num31 | (num33 << 10) | (sx << 20) | (sy << 24));
		}
	}

	private static byte[] Tile(byte[] layer, int width, int height, int x0, int y0, int tile, int shift)
	{
		int num = tile + 2;
		byte[] array = new byte[num * num];
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num2 = Math.Clamp(x0 + (j - 1 << shift) + (1 << shift >> 1), 0, width - 1);
				int num3 = Math.Clamp(y0 + (i - 1 << shift) + (1 << shift >> 1), 0, height - 1);
				array[i * num + j] = layer[num3 * width + num2];
			}
		}
		return array;
	}

	private static byte[] DecodeAtlas(byte[] data, int width, int height)
	{
		ColorRgba32[] array = new BcDecoder().DecodeRaw(new MemoryStream(data), width, height, CompressionFormat.Bc4);
		byte[] array2 = new byte[width * height];
		for (int i = 0; i < array2.Length && i < array.Length; i++)
		{
			array2[i] = array[i].r;
		}
		return array2;
	}

	private static byte[] EncodeAtlas(byte[] atlas, int width, int height)
	{
		byte[] array = new byte[width * height * 4];
		for (int i = 0; i < atlas.Length; i++)
		{
			array[i * 4] = atlas[i];
			array[i * 4 + 1] = atlas[i];
			array[i * 4 + 2] = atlas[i];
			array[i * 4 + 3] = byte.MaxValue;
		}
		BcEncoder bcEncoder = new BcEncoder(CompressionFormat.Bc4);
		bcEncoder.OutputOptions.GenerateMipMaps = false;
		bcEncoder.OutputOptions.Quality = CompressionQuality.Balanced;
		return bcEncoder.EncodeToRawBytes(array, width, height, PixelFormat.Rgba32)[0];
	}

	public static IEnumerable<string> Describe(rendRenderMultilayerMaskBlob blob)
	{
		rendRenderMultilayerMaskBlobHeader h = blob.Header;
		uint[] table = MemoryMarshal.Cast<byte, uint>(blob.TilesData.Buffer.GetBytes()).ToArray();
		int num = (int)(uint)h.MaskTileSize;
		int tilesX = DivCeil((int)(uint)h.MaskWidth, num);
		int tilesY = DivCeil((int)(uint)h.MaskHeight, num);
		int num2 = (((uint)h.MaskWidthLow == 0) ? 1 : ((int)(uint)h.MaskWidth / (int)(uint)h.MaskWidthLow));
		int lowX = DivCeil((int)(uint)h.MaskWidth / num2, num);
		int lowY = DivCeil((int)(uint)h.MaskHeight / num2, num);
		yield return $"v{h.Version} flags {h.Flags} layers {h.NumLayers} mask {h.MaskWidth}x{h.MaskHeight} low {h.MaskWidthLow}x{h.MaskHeightLow} tile {num} atlas {h.AtlasWidth}x{h.AtlasHeight} high cells {tilesX}x{tilesY} low cells {lowX}x{lowY} table words {table.Length}";
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		int[] layerCounts = new int[32];
		int num3 = tilesX * tilesY;
		for (int i = 0; i < num3 + lowX * lowY && i * 2 + 1 < table.Length; i++)
		{
			uint num4 = table[i * 2];
			uint num5 = table[i * 2 + 1];
			int num6 = BitOperations.PopCount(num5);
			for (int j = 0; j < num6 && num4 + j < table.Length; j++)
			{
				uint num7 = table[num4 + j];
				string key = $"{((i < num3) ? "high" : "low")} shift {(num7 >> 20) & 0xF}/{(num7 >> 24) & 0xF} top {num7 >> 28}";
				dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
			}
			if (i >= num3)
			{
				continue;
			}
			for (int k = 0; k < 32; k++)
			{
				if ((num5 & (uint)(1 << k)) != 0)
				{
					layerCounts[k]++;
				}
			}
		}
		foreach (KeyValuePair<string, int> item in dictionary.OrderBy((KeyValuePair<string, int> s) => s.Key))
		{
			yield return $"  {item.Key}: {item.Value}";
		}
		yield return "  high cells per layer: " + string.Join(" ", layerCounts.Take((int)(uint)h.NumLayers).Select((int c, int value) => $"{value}:{c}"));
	}

	private static int DivCeil(int l, int r)
	{
		return (l + r - 1) / r;
	}
}
