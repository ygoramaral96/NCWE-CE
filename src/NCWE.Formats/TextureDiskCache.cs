// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Formats;

public sealed class TextureDiskCache
{
	public const string Conversion = "ncwe-texture-v1";

	private const string VersionPrefix = "ncwe-texture-";

	private const uint Magic = 827605838u;

	private const int MaximumMips = 16;

	private const int MaximumLayers = 64;

	private readonly string _root;

	private readonly string _directory;

	private readonly long _budget;

	private long _bytes;

	private long _writes;

	private long _hits;

	private long _misses;

	private int _trimming;

	public long Hits => Interlocked.Read(in _hits);

	public long Misses => Interlocked.Read(in _misses);

	public string Directory => _directory;

	public TextureDiskCache(string directory, long budget)
	{
		_root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
		_budget = Math.Max(budget, 268435456L);
		_directory = Path.Combine(_root, "ncwe-texture-v1");
		System.IO.Directory.CreateDirectory(_directory);
		Task.Run(() =>
		{
			try
			{
				long num = 0L;
				foreach (FileInfo item in new DirectoryInfo(_directory).EnumerateFiles("*.tex"))
				{
					num += item.Length;
				}
				Interlocked.Add(ref _bytes, num);
				foreach (DirectoryInfo item2 in new DirectoryInfo(_root).EnumerateDirectories("ncwe-texture-*"))
				{
					if (!string.Equals(item2.FullName, _directory, StringComparison.OrdinalIgnoreCase))
					{
						try
						{
							item2.Delete(recursive: true);
						}
						catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
						{
						}
					}
				}
				foreach (FileInfo item3 in new DirectoryInfo(_directory).EnumerateFiles("*.tmp-*"))
				{
					if (DateTime.UtcNow - item3.LastWriteTimeUtc > TimeSpan.FromMinutes(10L))
					{
						try
						{
							item3.Delete();
						}
						catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
						{
						}
					}
				}
				if (Interlocked.Read(in _bytes) > _budget)
				{
					Trim();
				}
			}
			catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
			{
			}
		});
	}

	public static string Key(ulong texture, string entrySha1, int maximumSize, bool mask)
	{
		if (entrySha1 == null || entrySha1.Length != 40)
		{
			throw new InvalidDataException("A cache key requires an archive-entry fingerprint.");
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{"ncwe-texture-v1"}|{(mask ? "mask" : "texture")}|{texture:x16}|{entrySha1.ToUpperInvariant()}|{maximumSize}")));
	}

	public TextureData? ReadTexture(string key)
	{
		return Read(key, mask: false) as TextureData;
	}

	public MaskData? ReadMask(string key)
	{
		return Read(key, mask: true) as MaskData;
	}

	private object? Read(string key, bool mask)
	{
		string path = Path.Combine(_directory, key + ".tex");
		if (!File.Exists(path))
		{
			Interlocked.Increment(ref _misses);
			return null;
		}
		try
		{
			using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
			long length = fileStream.Length;
			Span<byte> span = stackalloc byte[28];
			fileStream.ReadExactly(span);
			if (MemoryMarshal.Read<uint>(span) != 827605838 || (uint)span[4] != (mask ? 1u : 0u))
			{
				throw new InvalidDataException("Texture cache header mismatch.");
			}
			int num = MemoryMarshal.Read<int>(span.Slice(8));
			int num2 = MemoryMarshal.Read<int>(span.Slice(12));
			int num3 = MemoryMarshal.Read<int>(span.Slice(16));
			int num4 = MemoryMarshal.Read<int>(span.Slice(20));
			bool srgb = span[5] != 0;
			bool flag = ((num < 1 || num > 16384) ? true : false);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3 = ((num2 < 1 || num2 > 16384) ? true : false);
				flag2 = flag3;
			}
			if (flag2)
			{
				throw new InvalidDataException("Invalid cached texture size.");
			}
			ulong num5 = 0uL;
			object result;
			if (mask)
			{
				flag2 = ((num3 < 1 || num3 > 64) ? true : false);
				if (flag2 || (long)num * (long)num2 * num3 != length - 28 - 8)
				{
					throw new InvalidDataException("Invalid cached mask.");
				}
				byte[] array = GC.AllocateUninitializedArray<byte>(num * num2 * num3);
				fileStream.ReadExactly(array);
				num5 = Sum(array, num5);
				result = new MaskData(num, num2, num3, array);
			}
			else
			{
				flag2 = ((num4 < 1 || num4 > 16) ? true : false);
				if (flag2 || !Enum.IsDefined((TextureEncoding)num3))
				{
					throw new InvalidDataException("Invalid cached texture.");
				}
				Span<byte> buffer = stackalloc byte[num4 * 8];
				fileStream.ReadExactly(buffer);
				byte[][] array2 = new byte[num4][];
				int[] array3 = new int[num4];
				long num6 = 0L;
				for (int i = 0; i < num4; i++)
				{
					array3[i] = MemoryMarshal.Read<int>(buffer.Slice(i * 8));
					int num7 = MemoryMarshal.Read<int>(buffer.Slice(i * 8 + 4));
					if (num7 < 1 || array3[i] < 1 || (num6 += num7) > length)
					{
						throw new InvalidDataException("Invalid cached texture level.");
					}
					array2[i] = GC.AllocateUninitializedArray<byte>(num7);
				}
				if (28 + num4 * 8 + num6 + 8 != length)
				{
					throw new InvalidDataException("Invalid cached texture length.");
				}
				byte[][] array4 = array2;
				foreach (byte[] array5 in array4)
				{
					fileStream.ReadExactly(array5);
					num5 = Sum(array5, num5);
				}
				result = new TextureData(num, num2, (TextureEncoding)num3, srgb, array2, array3);
			}
			Span<byte> span2 = stackalloc byte[8];
			fileStream.ReadExactly(span2);
			if (MemoryMarshal.Read<ulong>(span2) != num5)
			{
				throw new InvalidDataException("Texture cache checksum mismatch.");
			}
			Interlocked.Increment(ref _hits);
			if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromHours(12))
			{
				try
				{
					File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
				}
			}
			return result;
		}
		catch (UnauthorizedAccessException)
		{
			Interlocked.Increment(ref _misses);
			return null;
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is InvalidDataException || ex3 is ArgumentException || ex3 is NotSupportedException || ex3 is OverflowException) ? true : false)
		{
			Interlocked.Increment(ref _misses);
			try
			{
				File.Delete(path);
			}
			catch (Exception ex4) when ((ex4 is IOException || ex4 is UnauthorizedAccessException) ? true : false)
			{
			}
			return null;
		}
	}

	public void Store(string key, TextureData data)
	{
		int num = data.Mips.Length;
		bool flag = ((num < 1 || num > 16) ? true : false);
		if (!flag && data.Mips.Length == data.RowPitches.Length)
		{
			Span<byte> span = stackalloc byte[28 + data.Mips.Length * 8];
			Head(span, mask: false, data.Srgb, data.Width, data.Height, (int)data.Encoding, data.Mips.Length);
			for (int i = 0; i < data.Mips.Length; i++)
			{
				MemoryMarshal.Write(span.Slice(28 + i * 8), in data.RowPitches[i]);
				MemoryMarshal.Write<int>(span.Slice(32 + i * 8), data.Mips[i].Length);
			}
			Write(key, span, data.Mips);
		}
	}

	public void Store(string key, MaskData mask)
	{
		int layers = mask.Layers;
		bool flag = ((layers < 1 || layers > 64) ? true : false);
		if (!flag && mask.Pixels.Length == (long)mask.Width * (long)mask.Height * mask.Layers)
		{
			Span<byte> span = stackalloc byte[28];
			Head(span, mask: true, srgb: false, mask.Width, mask.Height, mask.Layers, 0);
			Write(key, span, new byte[1][] { mask.Pixels });
		}
	}

	private static void Head(Span<byte> head, bool mask, bool srgb, int width, int height, int third, int count)
	{
		head.Clear();
		MemoryMarshal.Write<uint>(head, 827605838u);
		head[4] = (mask ? ((byte)1) : ((byte)0));
		head[5] = (srgb ? ((byte)1) : ((byte)0));
		MemoryMarshal.Write(head.Slice(8), in width);
		MemoryMarshal.Write(head.Slice(12), in height);
		MemoryMarshal.Write(head.Slice(16), in third);
		MemoryMarshal.Write(head.Slice(20), in count);
	}

	private void Write(string key, ReadOnlySpan<byte> head, byte[][] parts)
	{
		string text = Path.Combine(_directory, key + ".tex");
		string text2 = text + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			long num = head.Length + 8;
			ulong value = 0uL;
			using (FileStream fileStream = new FileStream(text2, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.None))
			{
				fileStream.Write(head);
				foreach (byte[] array in parts)
				{
					fileStream.Write(array);
					value = Sum(array, value);
					num += array.Length;
				}
				Span<byte> span = stackalloc byte[8];
				MemoryMarshal.Write(span, in value);
				fileStream.Write(span);
			}
			File.Move(text2, text, overwrite: true);
			if (Interlocked.Add(ref _bytes, num) > _budget || Interlocked.Increment(ref _writes) % 2048 == 0L)
			{
				ScheduleTrim();
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException) ? true : false)
		{
		}
		finally
		{
			try
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
			{
			}
		}
	}

	private static ulong Sum(ReadOnlySpan<byte> data, ulong sum)
	{
		ReadOnlySpan<ulong> readOnlySpan = MemoryMarshal.Cast<byte, ulong>(data);
		ReadOnlySpan<ulong> readOnlySpan2 = readOnlySpan;
		for (int i = 0; i < readOnlySpan2.Length; i++)
		{
			ulong num = readOnlySpan2[i];
			sum = ((sum << 1) | (sum >> 63)) ^ num;
		}
		ReadOnlySpan<byte> readOnlySpan3 = data.Slice(readOnlySpan.Length * 8);
		for (int i = 0; i < readOnlySpan3.Length; i++)
		{
			byte b = readOnlySpan3[i];
			sum = ((sum << 1) | (sum >> 63)) ^ b;
		}
		return sum;
	}

	private void ScheduleTrim()
	{
		if (Interlocked.CompareExchange(ref _trimming, 1, 0) != 0)
		{
			return;
		}
		Task.Run(() =>
		{
			try
			{
				Trim();
			}
			finally
			{
				Volatile.Write(ref _trimming, 0);
			}
		});
	}

	private void Trim()
	{
		try
		{
			FileInfo[] source = new DirectoryInfo(_directory).EnumerateFiles("*.tex").ToArray();
			long num = source.Sum((FileInfo f) => f.Length);
			if (num > _budget)
			{
				long num2 = _budget / 100 * 85;
				foreach (FileInfo item in source.OrderBy((FileInfo f) => f.LastWriteTimeUtc))
				{
					if (num > num2)
					{
						long length = item.Length;
						try
						{
							item.Delete();
							num -= length;
						}
						catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
						{
						}
						continue;
					}
					break;
				}
			}
			Interlocked.Exchange(ref _bytes, num);
		}
		catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
		{
		}
	}
}
