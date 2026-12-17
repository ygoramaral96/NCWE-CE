// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Formats;

public sealed record DeviceEntry(ulong Hash, string ClassName, Vector3 Position, ImmutableArray<ulong> Parents, ImmutableArray<ulong> Children);
