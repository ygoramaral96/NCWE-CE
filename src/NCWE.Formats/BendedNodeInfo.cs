// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Formats;

public sealed record BendedNodeInfo(int NodeIndex, Vector3 Position, Quaternion Rotation, Vector3 Scale, string MeshPath, ulong MeshHash, Matrix4x4[] Deformation, Vector3 BoxMin, Vector3 BoxMax, bool IsRoad);
