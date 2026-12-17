// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using NCWE.Core;

namespace NCWE.Formats;

public sealed class SnapshotBaselines
{
	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		IncludeFields = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
	};

	private readonly Dictionary<string, string> _byFingerprint = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public int Count => _byFingerprint.Count;

	public SnapshotBaselines(string root)
	{
		if (!Directory.Exists(root))
		{
			return;
		}
		foreach (DirectoryInfo item in new DirectoryInfo(root).EnumerateDirectories("ncwe-snapshot-*"))
		{
			if (item.Name == "ncwe-snapshot-v32-wk9.1.1-cp2.5")
			{
				continue;
			}
			foreach (FileInfo item2 in item.EnumerateFiles("*.json.gz"))
			{
				string text = Fingerprint(item2.FullName);
				if (text != null)
				{
					_byFingerprint.TryAdd(text, item2.FullName);
				}
			}
		}
	}

	public SectorSnapshot? Find(ResourceIdentity sector)
	{
		if (!_byFingerprint.TryGetValue(sector.Fingerprint, out string value))
		{
			return null;
		}
		try
		{
			using GZipStream utf8Json = new GZipStream(File.OpenRead(value), CompressionMode.Decompress);
			using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
			SectorSnapshot sectorSnapshot = jsonDocument.RootElement.GetProperty("Value").Deserialize<SectorSnapshot>(Options);
			if (sectorSnapshot?.Resource.Hash != sector.Hash)
			{
				return null;
			}
			return sectorSnapshot.CollisionActors.Any((CollisionActorRecord a) => a.NodeType == null) ? (sectorSnapshot with
			{
				CollisionActors = ImmutableCollectionsMarshal.AsImmutableArray(sectorSnapshot.CollisionActors.Select((CollisionActorRecord a) => (a.NodeType != null) ? a : (a with
				{
					NodeType = "worldCollisionNode"
				})).ToArray())
			}) : sectorSnapshot;
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is KeyNotFoundException) ? true : false)
		{
			return null;
		}
	}

	private static string? Fingerprint(string path)
	{
		try
		{
			using GZipStream gZipStream = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
			byte[] array = new byte[4096];
			int i;
			int num;
			for (i = 0; i < array.Length; i += num)
			{
				if ((num = gZipStream.Read(array, i, array.Length - i)) <= 0)
				{
					break;
				}
			}
			Utf8JsonReader utf8JsonReader = new Utf8JsonReader(array.AsSpan(0, i), isFinalBlock: false, default);
			bool flag = false;
			while (utf8JsonReader.Read())
			{
				if (utf8JsonReader.TokenType == JsonTokenType.PropertyName)
				{
					if (utf8JsonReader.ValueTextEquals("Resource"))
					{
						flag = true;
					}
					else if (flag && utf8JsonReader.ValueTextEquals("Fingerprint") && utf8JsonReader.Read())
					{
						return utf8JsonReader.GetString();
					}
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is InvalidDataException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		return null;
	}
}
