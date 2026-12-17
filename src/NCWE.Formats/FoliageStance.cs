// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Formats;

public readonly record struct FoliageStance(Vector3 Position, float Scale, Quaternion Rotation);
