// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Formats.GameAudio;

public sealed class WwiseNode
{
	public uint Id;

	public WwiseKind Kind;

	public uint Parent;

	public float Volume;

	public int Loop = -1;

	public WwiseSource[] Sources = Array.Empty<WwiseSource>();

	public bool Sequence;

	public uint DefaultSwitch;

	public (uint Value, uint[] Nodes)[] Switches = Array.Empty<(uint, uint[])>();

	public uint[] Children = Array.Empty<uint>();
}
