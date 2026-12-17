// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace NCWE.Core.Navigation;

public sealed record NavTileData(byte[] Data, string Source)
{
	[JsonIgnore]
	public string Hash => _hash ?? (_hash = Convert.ToHexString(SHA256.HashData(Data)).Substring(0, 16));

	private string? _hash;

	public static NavTileData From(NavTile tile, string source)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			deflateStream.Write(tile.Write());
		}
		return new NavTileData(memoryStream.ToArray(), source);
	}

	public NavTile Read()
	{
		return NavTile.Read(Bytes());
	}

	public byte[] Bytes()
	{
		using DeflateStream deflateStream = new DeflateStream(new MemoryStream(Data), CompressionMode.Decompress);
		using MemoryStream memoryStream = new MemoryStream();
		deflateStream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public bool Equals(NavTileData? other)
	{
		if ((object)other != null && Source == other.Source)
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
