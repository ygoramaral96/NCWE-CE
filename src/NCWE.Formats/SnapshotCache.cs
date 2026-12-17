// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Formats;

public sealed class SnapshotCache
{
	private sealed record Entry<T>(string Key, T Value);

	public const string Conversion = "ncwe-snapshot-v32-wk9.1.1-cp2.5";

	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		IncludeFields = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
	};

	private readonly string _directory;

	private long _hits;

	private long _misses;

	private long _corrupt;

	public const int KeptBaselines = 2;

	public string Directory => _directory;

	public long Hits => Interlocked.Read(in _hits);

	public long Misses => Interlocked.Read(in _misses);

	public long CorruptEntries => Interlocked.Read(in _corrupt);

	public SnapshotCache(string directory)
	{
		string root = Path.GetFullPath(directory);
		_directory = Path.Combine(root, "ncwe-snapshot-v32-wk9.1.1-cp2.5");
		System.IO.Directory.CreateDirectory(_directory);
		Task.Run(() =>
		{
			try
			{
				foreach (DirectoryInfo item in (from d in new DirectoryInfo(root).EnumerateDirectories("ncwe-snapshot-*")
					where !string.Equals(d.FullName, _directory, StringComparison.OrdinalIgnoreCase)
					orderby d.LastWriteTimeUtc descending
					select d).Skip(2))
				{
					try
					{
						item.Delete(recursive: true);
					}
					catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
					{
					}
				}
				foreach (FileInfo item2 in new DirectoryInfo(root).EnumerateFiles("*.json.gz*"))
				{
					try
					{
						item2.Delete();
					}
					catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
					{
					}
				}
			}
			catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
			{
			}
		});
	}

	public static string Key(string kind, params string[] identity)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("ncwe-snapshot-v32-wk9.1.1-cp2.5|vanilla-content-v1|" + kind + "|" + string.Join('|', identity))));
	}

	public static string SectorKey(ResourceProvenance source)
	{
		string entrySha = source.EntrySha1;
		if (entrySha == null || entrySha.Length != 40)
		{
			throw new InvalidDataException("A cache key requires an archive-entry fingerprint.");
		}
		return Key("sector", source.Hash.ToString("x16"), source.EntrySha1.ToUpperInvariant());
	}

	public T? Read<T>(string key) where T : class
	{
		string path = Path.Combine(_directory, key + ".json.gz");
		if (!File.Exists(path))
		{
			Interlocked.Increment(ref _misses);
			return null;
		}
		try
		{
			using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
			using GZipStream utf8Json = new GZipStream(stream, CompressionMode.Decompress);
			Entry<T> entry = JsonSerializer.Deserialize<Entry<T>>(utf8Json, Options);
			if ((object)entry == null || entry.Key != key || entry.Value == null)
			{
				throw new InvalidDataException("Snapshot cache key mismatch.");
			}
			Interlocked.Increment(ref _hits);
			return entry.Value;
		}
		catch (UnauthorizedAccessException)
		{
			Interlocked.Increment(ref _misses);
			return null;
		}
		catch (Exception ex2) when ((ex2 is IOException || ex2 is InvalidDataException || ex2 is JsonException || ex2 is NotSupportedException) ? true : false)
		{
			Interlocked.Increment(ref _corrupt);
			try
			{
				File.Delete(path);
			}
			catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
			{
			}
			return null;
		}
	}

	public void Store<T>(string key, T value) where T : class
	{
		string text = Path.Combine(_directory, key + ".json.gz");
		string text2 = text + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			using (FileStream stream = new FileStream(text2, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
			{
				using GZipStream utf8Json = new GZipStream(stream, CompressionLevel.Fastest);
				JsonSerializer.Serialize(utf8Json, new Entry<T>(key, value), Options);
			}
			File.Move(text2, text, overwrite: true);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is ArgumentException || ex is NotSupportedException) ? true : false)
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
}
