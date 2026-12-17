// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace NCWE.Core.Terrain;

public sealed record TerrainCellData(byte[] Data)
{
	[JsonIgnore]
	public string Hash => _hash ?? (_hash = Convert.ToHexString(SHA256.HashData(Data)).Substring(0, 16));

	private string? _hash;

	public TerrainCellEdit Read()
	{
		return TerrainCellEdit.Deserialize(Data);
	}

	public bool Equals(TerrainCellData? other)
	{
		if ((object)other != null)
		{
			if (Data != other.Data)
			{
				return ((ReadOnlySpan<byte>)Data.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)other.Data);
			}
			return true;
		}
		return false;
	}

	public override int GetHashCode()
	{
		return Hash.GetHashCode(StringComparison.Ordinal);
	}
}
