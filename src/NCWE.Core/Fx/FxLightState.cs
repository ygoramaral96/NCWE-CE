// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Fx;

public readonly record struct FxLightState(Vector3 Offset, Vector3 Color, float Radius, float Intensity);
