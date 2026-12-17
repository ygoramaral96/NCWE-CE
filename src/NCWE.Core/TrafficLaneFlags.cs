// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core;

[Flags]
public enum TrafficLaneFlags : ushort
{
	None = 0,
	FromRoadSpline = 1,
	Bidirectional = 2,
	PatrolRoute = 4,
	Pavement = 8,
	Road = 0x10,
	Intersection = 0x20,
	NeverDeadEnd = 0x40,
	TrafficDisabled = 0x80,
	CrossWalk = 0x100,
	GPSOnly = 0x200,
	ShowDebug = 0x400,
	Blockade = 0x800,
	Yield = 0x1000,
	NoAIDriving = 0x2000,
	Highway = 0x4000,
	NoAutodrive = 0x8000
}
