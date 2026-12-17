// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record RoadSegment(int Index, Vector3 Origin, ImmutableArray<Matrix4x4> Frames, float Length);
