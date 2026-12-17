// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

public readonly record struct DebugBox(Vector3 Center, Quaternion Rotation, Vector3 HalfExtents);
