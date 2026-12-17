// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.GameAudio;

public readonly record struct WwiseAction(ushort Type, uint Target)
{
	public bool Plays => Type >> 8 == 4;

	public bool Stops => Type >> 8 == 1;
}
