// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

public sealed record MaterialLayer(ulong Color, ulong Normal, ulong Roughness, ulong Metalness, Vector3 ColorScale, float Tile, Vector2 Offset, float Opacity, float NormalStrength, Vector4 RoughLevels, Vector4 MetalLevels);
