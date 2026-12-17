// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Core;

public sealed record TextureData(int Width, int Height, TextureEncoding Encoding, bool Srgb, byte[][] Mips, int[] RowPitches)
{
	public long Bytes => ((IEnumerable<byte[]>)Mips).Sum((Func<byte[], long>)((byte[] m) => m.Length));
}
