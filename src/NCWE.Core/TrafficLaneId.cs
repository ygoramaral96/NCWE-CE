// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public readonly record struct TrafficLaneId(ulong Node, ushort Lane, ushort Sequence, bool Reversed)
{
	public TrafficLaneId Twin()
	{
		return this with
		{
			Reversed = !Reversed
		};
	}
}
