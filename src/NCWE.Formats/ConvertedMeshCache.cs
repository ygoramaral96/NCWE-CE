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
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Formats;

public sealed class ConvertedMeshCache
{
	public const string Conversion = "ncwe-mesh-v14-wk9.1.1-cp2.5-yup-clay-colors-skinned-sides-kind";

	private const string VersionPrefix = "ncwe-mesh-";

	private readonly string _root;

	private readonly string _directory;

	private readonly long _diskBudget;

	private readonly string _mutexName;

	private long _hits;

	private long _misses;

	private long _corrupt;

	private long _bytes;

	private long _writes;

	private int _trimming;

	private readonly Task _initialized;

	public long Hits => Interlocked.Read(in _hits);

	public long Misses => Interlocked.Read(in _misses);

	public long CorruptEntries => Interlocked.Read(in _corrupt);

	public long EstimatedBytes => Interlocked.Read(in _bytes);

	public string Directory => _directory;

	public Task Initialized => _initialized;

	public ConvertedMeshCache(string directory, long diskBudget = 2147483648L)
	{
		if (diskBudget < 1048576)
		{
			throw new ArgumentOutOfRangeException("diskBudget");
		}
		_root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
		_diskBudget = diskBudget;
		_directory = Path.Combine(_root, "ncwe-mesh-v14-wk9.1.1-cp2.5-yup-clay-colors-skinned-sides-kind");
		_mutexName = "Local\\NCWE.MeshCache." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_directory.ToUpperInvariant())));
		System.IO.Directory.CreateDirectory(_directory);
		_initialized = Task.Run((Action)Initialize);
	}

	private void Initialize()
	{
		try
		{
			long num = 0L;
			foreach (FileInfo item in new DirectoryInfo(_directory).EnumerateFiles("*.meshcache"))
			{
				num += item.Length;
			}
			Interlocked.Add(ref _bytes, num);
			if (Interlocked.Read(in _bytes) > _diskBudget)
			{
				Trim();
			}
			foreach (DirectoryInfo item2 in new DirectoryInfo(_root).EnumerateDirectories("ncwe-mesh-*"))
			{
				if (!string.Equals(item2.FullName, _directory, StringComparison.OrdinalIgnoreCase))
				{
					DeleteQuietly(item2);
				}
			}
			foreach (FileInfo item3 in new DirectoryInfo(_root).EnumerateFiles("*.meshcache"))
			{
				DeleteQuietly(item3);
			}
			foreach (FileInfo item4 in new DirectoryInfo(_root).EnumerateFiles("*.meshcache.tmp-*"))
			{
				DeleteQuietly(item4);
			}
			foreach (FileInfo item5 in new DirectoryInfo(_directory).EnumerateFiles("*.meshcache.tmp-*"))
			{
				if (DateTime.UtcNow - item5.LastWriteTimeUtc > TimeSpan.FromMinutes(10L))
				{
					DeleteQuietly(item5);
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	private static void DeleteQuietly(FileSystemInfo item)
	{
		try
		{
			if (item is DirectoryInfo directoryInfo)
			{
				directoryInfo.Delete(recursive: true);
			}
			else
			{
				item.Delete();
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	private static string Key(ResourceProvenance source)
	{
		string entrySha = source.EntrySha1;
		if (entrySha == null || entrySha.Length != 40 || !source.EntrySha1.All(Uri.IsHexDigit))
		{
			throw new InvalidDataException("A cache key requires an archive-entry fingerprint.");
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{"ncwe-mesh-v14-wk9.1.1-cp2.5-yup-clay-colors-skinned-sides-kind"}|vanilla-content-v1|{source.Hash:x16}|{source.EntrySha1.ToUpperInvariant()}")));
	}

	public bool Contains(ResourceProvenance source)
	{
		return File.Exists(Path.Combine(_directory, Key(source) + ".meshcache"));
	}

	public Task<MeshAsset?> ReadAsync(ResourceProvenance source, long maximumBytes, CancellationToken cancellation = default(CancellationToken))
	{
		if (maximumBytes <= 0)
		{
			throw new ArgumentOutOfRangeException("maximumBytes");
		}
		string key = Key(source);
		return Task.Run(() =>
		{
			MeshAsset? meshAsset = TryRead(Path.Combine(_directory, key + ".meshcache"), key, maximumBytes, cancellation);
			if ((object)meshAsset != null)
			{
				Interlocked.Increment(ref _hits);
				return meshAsset;
			}
			Interlocked.Increment(ref _misses);
			return meshAsset;
		}, cancellation);
	}

	public Task StoreAsync(ResourceProvenance source, MeshAsset mesh, CancellationToken cancellation = default(CancellationToken))
	{
		string key = Key(source);
		return Task.Run(() =>
		{
			Write(Path.Combine(_directory, key + ".meshcache"), key, mesh, cancellation);
		}, cancellation);
	}

	private MeshAsset? TryRead(string path, string key, long maximumBytes, CancellationToken cancellation)
	{
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			cancellation.ThrowIfCancellationRequested();
			FileInfo fileInfo = new FileInfo(path);
			if (fileInfo.Length < 64)
			{
				throw new InvalidDataException("Truncated cache file.");
			}
			if (fileInfo.Length - 4194304 > maximumBytes)
			{
				return null;
			}
			if (fileInfo.Length > int.MaxValue)
			{
				throw new InvalidDataException("Cache file too large.");
			}
			int num = (int)fileInfo.Length;
			byte[] array = ArrayPool<byte>.Shared.Rent(num);
			try
			{
				using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
				{
					fileStream.ReadExactly(array, 0, num);
				}
				if (!((ReadOnlySpan<byte>)SHA256.HashData(array.AsSpan(0, num - 32)).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)array.AsSpan(num - 32, 32)))
				{
					throw new InvalidDataException("Cache checksum mismatch.");
				}
				using MemoryStream memoryStream = new MemoryStream(array, 0, num - 32, writable: false);
				using BinaryReader binaryReader = new BinaryReader(memoryStream, Encoding.UTF8);
				if (binaryReader.ReadUInt32() != 827147086 || ReadString(binaryReader) != key)
				{
					throw new InvalidDataException("Cache version/key mismatch.");
				}
				string resourcePath = ReadString(binaryReader);
				string sourceHash = ReadString(binaryReader);
				string sourceArchive = ReadString(binaryReader);
				Vector3 min = ReadVector(binaryReader);
				Vector3 max = ReadVector(binaryReader);
				byte objectType = binaryReader.ReadByte();
				int num2 = binaryReader.ReadInt32();
				if ((num2 < 1 || num2 > 65536) ? true : false)
				{
					throw new InvalidDataException("Invalid cached part count.");
				}
				MeshPart[] array2 = new MeshPart[num2];
				long num3 = 0L;
				for (int i = 0; i < num2; i++)
				{
					cancellation.ThrowIfCancellationRequested();
					string name = ReadString(binaryReader);
					uint lodMask = binaryReader.ReadUInt32();
					bool oneSided = binaryReader.ReadBoolean();
					int num4 = binaryReader.ReadInt32();
					int num5 = binaryReader.ReadInt32();
					if (num4 <= 0 || num5 <= 0 || num5 % 3 != 0)
					{
						throw new InvalidDataException("Invalid cached mesh counts.");
					}
					long num6;
					checked
					{
						num6 = unchecked((long)num4) * 24L + unchecked((long)num5) * 4L;
						num3 += num6;
					}
					if (num6 > memoryStream.Length - memoryStream.Position)
					{
						throw new InvalidDataException("Cached geometry exceeds file length.");
					}
					if (num3 > maximumBytes)
					{
						return null;
					}
					MeshVertex[] array3 = GeometryArrays.Allocate<MeshVertex>(num4);
					uint[] array4 = GeometryArrays.Allocate<uint>(num5);
					memoryStream.ReadExactly(MemoryMarshal.AsBytes(array3.AsSpan()));
					memoryStream.ReadExactly(MemoryMarshal.AsBytes(array4.AsSpan()));
					array2[i] = new MeshPart(name, lodMask, array3, array4)
					{
						OneSided = oneSided
					};
					array2[i].Validate();
				}
				int num7 = binaryReader.ReadInt32();
				if ((num7 < 0 || num7 > 4096) ? true : false)
				{
					throw new InvalidDataException("Invalid cached appearance count.");
				}
				Dictionary<string, Vector4[]> dictionary = ((num7 == 0) ? null : new Dictionary<string, Vector4[]>(StringComparer.Ordinal));
				for (int j = 0; j < num7; j++)
				{
					string key2 = ReadString(binaryReader);
					int num8 = binaryReader.ReadInt32();
					if (num8 != num2)
					{
						throw new InvalidDataException("Cached appearance colors do not match the parts.");
					}
					Vector4[] array5 = new Vector4[num8];
					for (int k = 0; k < num8; k++)
					{
						array5[k] = new Vector4(binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle());
					}
					dictionary[key2] = array5;
				}
				if (memoryStream.Position != memoryStream.Length || !SpatialBounds.IsValid(new Bounds3(min, max)))
				{
					throw new InvalidDataException("Invalid cached bounds or trailing data.");
				}
				Bounds3 bounds = BoundsOf(array2);
				if (bounds != new Bounds3(min, max))
				{
					throw new InvalidDataException("Cached bounds differ from geometry.");
				}
				if (DateTime.UtcNow - fileInfo.LastWriteTimeUtc > TimeSpan.FromHours(12))
				{
					try
					{
						File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
					}
					catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
					{
					}
				}
				return new MeshAsset(resourcePath, sourceHash, array2, bounds, sourceArchive, 0.0)
				{
					AppearanceColors = dictionary,
					ObjectType = objectType
				};
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(array);
			}
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is InvalidDataException || ex3 is OverflowException || ex3 is ArgumentException) ? true : false)
		{
			Interlocked.Increment(ref _corrupt);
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

	private void Write(string path, string key, MeshAsset mesh, CancellationToken cancellation)
	{
		if (mesh.CpuBytes > _diskBudget)
		{
			return;
		}
		string text = path + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			using MemoryStream memoryStream = new MemoryStream(checked((int)Math.Min(2147483647L, mesh.CpuBytes + 4096)));
			using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
			{
				binaryWriter.Write(827147086u);
				WriteString(binaryWriter, key);
				WriteString(binaryWriter, mesh.ResourcePath);
				WriteString(binaryWriter, mesh.SourceHash);
				WriteString(binaryWriter, mesh.SourceArchive);
				WriteVector(binaryWriter, mesh.Bounds.Min);
				WriteVector(binaryWriter, mesh.Bounds.Max);
				binaryWriter.Write(mesh.ObjectType);
				binaryWriter.Write(mesh.Parts.Length);
				MeshPart[] parts = mesh.Parts;
				foreach (MeshPart meshPart in parts)
				{
					cancellation.ThrowIfCancellationRequested();
					WriteString(binaryWriter, meshPart.Name);
					binaryWriter.Write(meshPart.LodMask);
					binaryWriter.Write(meshPart.OneSided);
					binaryWriter.Write(meshPart.Vertices.Length);
					binaryWriter.Write(meshPart.Indices.Length);
					binaryWriter.Flush();
					memoryStream.Write(MemoryMarshal.AsBytes(meshPart.Vertices.AsSpan()));
					memoryStream.Write(MemoryMarshal.AsBytes(meshPart.Indices.AsSpan()));
				}
				IReadOnlyDictionary<string, Vector4[]> readOnlyDictionary = mesh.AppearanceColors ?? new Dictionary<string, Vector4[]>();
				binaryWriter.Write(readOnlyDictionary.Count);
				foreach (KeyValuePair<string, Vector4[]> item in readOnlyDictionary)
				{
					item.Deconstruct(out var key2, out var value);
					string s = key2;
					Vector4[] array = value;
					WriteString(binaryWriter, s);
					binaryWriter.Write(array.Length);
					value = array;
					for (int i = 0; i < value.Length; i++)
					{
						Vector4 vector = value[i];
						binaryWriter.Write(vector.X);
						binaryWriter.Write(vector.Y);
						binaryWriter.Write(vector.Z);
						binaryWriter.Write(vector.W);
					}
				}
			}
			byte[] array2 = SHA256.HashData(memoryStream.GetBuffer().AsSpan(0, checked((int)memoryStream.Length)));
			memoryStream.Write(array2);
			cancellation.ThrowIfCancellationRequested();
			if (memoryStream.Length <= _diskBudget)
			{
				using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.None))
				{
					fileStream.Write(memoryStream.GetBuffer(), 0, checked((int)memoryStream.Length));
				}
				File.Move(text, path, overwrite: true);
				if (Interlocked.Add(ref _bytes, memoryStream.Length) > _diskBudget || Interlocked.Increment(ref _writes) % 1024 == 0L)
				{
					ScheduleTrim();
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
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

	public void Trim()
	{
		using Mutex mutex = new Mutex(initiallyOwned: false, _mutexName);
		bool flag;
		try
		{
			flag = mutex.WaitOne(TimeSpan.FromSeconds(5L));
		}
		catch (AbandonedMutexException)
		{
			flag = true;
		}
		if (!flag)
		{
			return;
		}
		try
		{
			FileInfo[] source = new DirectoryInfo(_directory).EnumerateFiles("*.meshcache").ToArray();
			long num = source.Sum((FileInfo f) => f.Length);
			if (num > _diskBudget)
			{
				long num2 = _diskBudget / 100 * 85;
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
						catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
						{
						}
						continue;
					}
					break;
				}
			}
			Interlocked.Exchange(ref _bytes, num);
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
		{
		}
		finally
		{
			mutex.ReleaseMutex();
		}
	}

	private static Bounds3 BoundsOf(MeshPart[] parts)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		for (int i = 0; i < parts.Length; i++)
		{
			MeshVertex[] vertices = parts[i].Vertices;
			for (int j = 0; j < vertices.Length; j++)
			{
				MeshVertex meshVertex = vertices[j];
				vector = Vector3.Min(vector, meshVertex.Position);
				vector2 = Vector3.Max(vector2, meshVertex.Position);
			}
		}
		return new Bounds3(vector, vector2);
	}

	private static Vector3 ReadVector(BinaryReader r)
	{
		return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
	}

	private static void WriteVector(BinaryWriter w, Vector3 v)
	{
		w.Write(v.X);
		w.Write(v.Y);
		w.Write(v.Z);
	}

	private static string ReadString(BinaryReader r)
	{
		int num = r.ReadInt32();
		if ((num < 0 || num > 65536) ? true : false)
		{
			throw new InvalidDataException("Invalid cache string length.");
		}
		byte[] array = r.ReadBytes(num);
		if (array.Length != num)
		{
			throw new EndOfStreamException();
		}
		return Encoding.UTF8.GetString(array);
	}

	private static void WriteString(BinaryWriter w, string s)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		w.Write(bytes.Length);
		w.Write(bytes);
	}
}
