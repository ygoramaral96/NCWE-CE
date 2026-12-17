// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Concentus;

namespace NCWE.Formats.GameAudio;

public static class OggOpus
{
	public const int Rate = 48000;

	private const int MaxFrame = 5760;

	public static List<ReadOnlyMemory<byte>> Packets(ReadOnlyMemory<byte> ogg, out long lastGranule)
	{
		List<ReadOnlyMemory<byte>> list = new List<ReadOnlyMemory<byte>>();
		lastGranule = 0L;
		ReadOnlySpan<byte> span = ogg.Span;
		int num = 0;
		byte[] array = null;
		uint num2 = 0u;
		bool flag = true;
		while (num + 27 <= span.Length && span[num] == 79 && span[num + 1] == 103 && span[num + 2] == 103 && span[num + 3] == 83)
		{
			long num3 = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(num + 6));
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num + 14));
			int num5 = span[num + 26];
			int num6 = num + 27;
			int num7 = num6 + num5;
			if (num7 > span.Length)
			{
				break;
			}
			if (flag)
			{
				num2 = num4;
				flag = false;
			}
			int start = num7;
			int num8 = 0;
			for (int i = 0; i < num5; i++)
			{
				int num9 = span[num6 + i];
				if (num7 + num9 > span.Length)
				{
					return list;
				}
				num8 += num9;
				num7 += num9;
				if (num9 == 255)
				{
					continue;
				}
				if (num4 == num2)
				{
					if (array == null)
					{
						list.Add(ogg.Slice(start, num8));
					}
					else
					{
						byte[] array2 = new byte[array.Length + num8];
						array.CopyTo(array2, 0);
						span.Slice(start, num8).CopyTo(array2.AsSpan(array.Length));
						list.Add(array2);
						array = null;
					}
				}
				start = num7;
				num8 = 0;
			}
			if (num8 > 0 && num4 == num2)
			{
				byte[] array3 = span.Slice(start, num8).ToArray();
				if (array == null)
				{
					array = array3;
				}
				else
				{
					byte[] array4 = new byte[array.Length + array3.Length];
					array.CopyTo(array4, 0);
					array3.CopyTo(array4, array.Length);
					array = array4;
				}
			}
			if (num3 >= 0 && num4 == num2)
			{
				lastGranule = num3;
			}
			num = num7;
		}
		return list;
	}

	public static bool IsOpus(ReadOnlySpan<byte> data)
	{
		if (data.Length > 36 && data[0] == 79 && data[1] == 103 && data[2] == 103 && data[3] == 83)
		{
			int num = data.IndexOf("OpusHead"u8);
			if (num >= 0)
			{
				return num < 64;
			}
			return false;
		}
		return false;
	}

	public static GamePcm Decode(ReadOnlyMemory<byte> ogg, double maxSeconds = double.MaxValue)
	{
		List<ReadOnlyMemory<byte>> list = Packets(ogg, out var lastGranule);
		if (list.Count < 2)
		{
			throw new InvalidDataException("Not an Ogg Opus stream.");
		}
		ReadOnlyMemory<byte> readOnlyMemory = list[0];
		ReadOnlySpan<byte> span = readOnlyMemory.Span;
		if (span.Length < 19 || !span.Slice(0, 8).SequenceEqual("OpusHead"u8))
		{
			throw new InvalidDataException("Not an Ogg Opus stream.");
		}
		int num = span[9];
		int num2 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(10));
		byte b = span[18];
		float num3 = MathF.Pow(10f, (float)BinaryPrimitives.ReadInt16LittleEndian(span.Slice(16)) / 256f / 20f);
		if ((num < 1 || num > 8) ? true : false)
		{
			throw new InvalidDataException("Unsupported Opus channel count.");
		}
		long num4 = ((maxSeconds >= 192153584101141.0) ? long.MaxValue : ((long)(maxSeconds * 48000.0) + num2));
		float[] frame = new float[5760 * num];
		List<float> list2 = new List<float>(Math.Min(list.Count * 960 * num, 67108864));
		Func<ReadOnlySpan<byte>, int> func;
		if (b == 0)
		{
			IOpusDecoder decoder = OpusCodecFactory.CreateDecoder(48000, num);
			func = (ReadOnlySpan<byte> packet) => decoder.Decode(packet, frame, 5760);
		}
		else
		{
			if (span.Length < 21 + num)
			{
				throw new InvalidDataException("Truncated Opus head.");
			}
			IOpusMultiStreamDecoder decoder2 = OpusCodecFactory.CreateMultiStreamDecoder(48000, num, span[19], span[20], span.Slice(21, num).ToArray());
			func = (ReadOnlySpan<byte> packet) => decoder2.DecodeMultistream(packet, frame, 5760, decode_fec: false);
		}
		long num5 = 0L;
		for (int num6 = 2; num6 < list.Count; num6++)
		{
			if (num5 >= num4)
			{
				break;
			}
			Func<ReadOnlySpan<byte>, int> func2 = func;
			readOnlyMemory = list[num6];
			int num7 = func2(readOnlyMemory.Span);
			if (num7 > 0)
			{
				list2.AddRange(frame.AsSpan(0, num7 * num));
				num5 += num7;
			}
		}
		long num8 = Math.Min(Math.Min(num5, num4), (lastGranule > 0) ? lastGranule : num5);
		int num9 = (int)Math.Max(0L, num8 - num2) * num;
		float[] array = new float[num9];
		if (num9 > 0)
		{
			list2.CopyTo(num2 * num, array, 0, num9);
		}
		if (num3 != 1f)
		{
			for (int num10 = 0; num10 < array.Length; num10++)
			{
				array[num10] *= num3;
			}
		}
		return new GamePcm(array, num, 48000);
	}
}
