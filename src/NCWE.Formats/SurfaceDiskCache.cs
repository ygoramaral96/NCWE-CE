// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Formats;

public sealed class SurfaceDiskCache
{
	public const string Conversion = "ncwe-surface-v8";

	private const string VersionPrefix = "ncwe-surface-";

	private const uint Magic = 827540302u;

	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		IncludeFields = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
	};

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

	public SurfaceDiskCache(string directory, long budget)
	{
		_root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
		_budget = Math.Max(budget, 67108864L);
		_directory = Path.Combine(_root, "ncwe-surface-v8");
		System.IO.Directory.CreateDirectory(_directory);
		Task.Run(() =>
		{
			try
			{
				long num = 0L;
				foreach (FileInfo item in new DirectoryInfo(_directory).EnumerateFiles("*.surface"))
				{
					num += item.Length;
				}
				Interlocked.Add(ref _bytes, num);
				foreach (DirectoryInfo item2 in new DirectoryInfo(_root).EnumerateDirectories("ncwe-surface-*"))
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

	public static string Key(ResourceProvenance source, string archiveSet)
	{
		string entrySha = source.EntrySha1;
		if (entrySha == null || entrySha.Length != 40)
		{
			throw new InvalidDataException("A cache key requires an archive-entry fingerprint.");
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{"ncwe-surface-v8"}|{source.Hash:x16}|{source.EntrySha1.ToUpperInvariant()}|{archiveSet}")));
	}

	public MeshSurface? Read(string key, ulong mesh)
	{
		string text = Path.Combine(_directory, key + ".surface");
		if (!File.Exists(text))
		{
			Interlocked.Increment(ref _misses);
			return null;
		}
		byte[] array = null;
		try
		{
			FileInfo fileInfo = new FileInfo(text);
			long length = fileInfo.Length;
			if ((length < 64 || length > int.MaxValue) ? true : false)
			{
				throw new InvalidDataException("Invalid surface cache size.");
			}
			int num = (int)fileInfo.Length;
			array = ArrayPool<byte>.Shared.Rent(num);
			using (FileStream fileStream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
			{
				fileStream.ReadExactly(array, 0, num);
			}
			if (!((ReadOnlySpan<byte>)SHA256.HashData(array.AsSpan(0, num - 32)).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array.AsSpan(num - 32, 32)))
			{
				throw new InvalidDataException("Surface cache checksum mismatch.");
			}
			using MemoryStream memoryStream = new MemoryStream(array, 0, num - 32, writable: false);
			using BinaryReader binaryReader = new BinaryReader(memoryStream, Encoding.UTF8);
			if (binaryReader.ReadUInt32() != 827540302 || binaryReader.ReadString() != key || binaryReader.ReadUInt64() != mesh)
			{
				throw new InvalidDataException("Surface cache key mismatch.");
			}
			int parts = binaryReader.ReadInt32();
			if ((parts < 0 || parts > 65536) ? true : false)
			{
				throw new InvalidDataException("Invalid cached part count.");
			}
			Vector2[][] array2 = new Vector2[parts][];
			int[] array3 = new int[parts];
			for (int i = 0; i < parts; i++)
			{
				array3[i] = binaryReader.ReadInt32();
				int num2 = binaryReader.ReadInt32();
				if (num2 < -1 || (long)num2 * 8L > memoryStream.Length - memoryStream.Position)
				{
					throw new InvalidDataException("Invalid cached UV count.");
				}
				if (num2 >= 0)
				{
					Vector2[] array4 = GC.AllocateUninitializedArray<Vector2>(num2);
					memoryStream.ReadExactly(MemoryMarshal.AsBytes(array4.AsSpan()));
					array2[i] = array4;
				}
			}
			int num3 = binaryReader.ReadInt32();
			if (num3 < 0 || num3 != memoryStream.Length - memoryStream.Position)
			{
				throw new InvalidDataException("Invalid cached material data.");
			}
			Dictionary<string, SurfaceMaterial[]> dictionary = JsonSerializer.Deserialize<Dictionary<string, SurfaceMaterial[]>>(array.AsSpan((int)memoryStream.Position, num3), Options) ?? throw new InvalidDataException("Missing cached materials.");
			if (dictionary.Values.Any((SurfaceMaterial[] m) => m.Length != parts))
			{
				throw new InvalidDataException("Cached materials do not match the parts.");
			}
			Interlocked.Increment(ref _hits);
			if (DateTime.UtcNow - fileInfo.LastWriteTimeUtc > TimeSpan.FromHours(12))
			{
				try
				{
					File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
				}
			}
			return new MeshSurface(mesh, array2, array3, new Dictionary<string, SurfaceMaterial[]>(dictionary, StringComparer.Ordinal));
		}
		catch (UnauthorizedAccessException)
		{
			Interlocked.Increment(ref _misses);
			return null;
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is InvalidDataException || ex3 is JsonException || ex3 is ArgumentException || ex3 is NotSupportedException || ex3 is OverflowException) ? true : false)
		{
			Interlocked.Increment(ref _misses);
			try
			{
				File.Delete(text);
			}
			catch (Exception ex4) when ((ex4 is IOException || ex4 is UnauthorizedAccessException) ? true : false)
			{
			}
			return null;
		}
		finally
		{
			if (array != null)
			{
				ArrayPool<byte>.Shared.Return(array);
			}
		}
	}

	public void Store(string key, MeshSurface surface)
	{
		string text = Path.Combine(_directory, key + ".surface");
		string text2 = text + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
			{
				binaryWriter.Write(827540302u);
				binaryWriter.Write(key);
				binaryWriter.Write(surface.Mesh);
				binaryWriter.Write(surface.Uvs.Length);
				for (int i = 0; i < surface.Uvs.Length; i++)
				{
					binaryWriter.Write((i < surface.VertexCounts.Length) ? surface.VertexCounts[i] : 0);
					Vector2[] array = surface.Uvs[i];
					binaryWriter.Write(array?.Length ?? (-1));
					if (array != null)
					{
						binaryWriter.Flush();
						memoryStream.Write(MemoryMarshal.AsBytes(array.AsSpan()));
					}
				}
				byte[] array2 = JsonSerializer.SerializeToUtf8Bytes(surface.Appearances.ToDictionary((KeyValuePair<string, SurfaceMaterial[]> e) => e.Key, (KeyValuePair<string, SurfaceMaterial[]> e) => e.Value, StringComparer.Ordinal), Options);
				binaryWriter.Write(array2.Length);
				binaryWriter.Write(array2);
			}
			checked
			{
				byte[] array3 = SHA256.HashData(memoryStream.GetBuffer().AsSpan(0, (int)memoryStream.Length));
				memoryStream.Write(array3);
				using (FileStream fileStream = new FileStream(text2, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.None))
				{
					fileStream.Write(memoryStream.GetBuffer(), 0, (int)memoryStream.Length);
				}
				File.Move(text2, text, overwrite: true);
			}
			if (Interlocked.Add(ref _bytes, memoryStream.Length) > _budget || Interlocked.Increment(ref _writes) % 1024 == 0L)
			{
				ScheduleTrim();
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is NotSupportedException) ? true : false)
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
			FileInfo[] source = new DirectoryInfo(_directory).EnumerateFiles("*.surface").ToArray();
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
