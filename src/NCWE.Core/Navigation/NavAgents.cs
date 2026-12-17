// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Navigation;

[Flags]
public enum NavAgents
{
	None = 0,
	Human = 1,
	Vehicle = 2,
	Both = Human | Vehicle
}
