// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core;

namespace NCWE.Render;

public readonly record struct DrawnPlacement(string Id, ulong MeshHash, string MeshFingerprint, Matrix4x4 RelativeModel, uint LodMask, InstanceBounds Bounds = default(InstanceBounds));
