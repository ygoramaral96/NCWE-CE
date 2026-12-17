// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.GameAudio;

public readonly record struct WwiseSource(uint Media, uint Plugin, byte Stream, double PlayAt = 0.0, double TrimStart = 0.0, double TrimEnd = 0.0, double Duration = 0.0, int SubTrack = 0)
{
	public bool IsMedia
	{
		get
		{
			if ((Plugin & 0xF) == 1)
			{
				return Plugin >> 16 != 8;
			}
			return false;
		}
	}
}
