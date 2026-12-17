// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Animation;

public sealed record SourceBone(string Name, int Parent, Matrix4x4 Rest);
