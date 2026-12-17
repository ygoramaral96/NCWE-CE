// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NCWE.Formats.Fx;

internal sealed class ParticleBlobBytes
{
	private readonly List<byte> _bytes = new List<byte>(64);

	public int Length => _bytes.Count;

	public ParticleBlobBytes U8(bool value)
	{
		_bytes.Add(value ? ((byte)1) : ((byte)0));
		return this;
	}

	public ParticleBlobBytes Byte(int value)
	{
		_bytes.Add((byte)value);
		return this;
	}

	public ParticleBlobBytes U16(int value)
	{
		if ((value < 0 || value > 65535) ? true : false)
		{
			throw new ParticleBlobRefusal("evaluator table too large");
		}
		_bytes.Add((byte)value);
		_bytes.Add((byte)(value >> 8));
		return this;
	}

	public ParticleBlobBytes F32(float value)
	{
		uint num = BitConverter.SingleToUInt32Bits(value);
		_bytes.Add((byte)num);
		_bytes.Add((byte)(num >> 8));
		_bytes.Add((byte)(num >> 16));
		_bytes.Add((byte)(num >> 24));
		return this;
	}

	public ParticleBlobBytes Append(byte[] bytes)
	{
		_bytes.AddRange(bytes);
		return this;
	}

	public byte[] ToArray()
	{
		return _bytes.ToArray();
	}
}
