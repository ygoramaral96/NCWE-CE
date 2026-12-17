// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core;

namespace NCWE.Export;

public sealed record Open77SoundEmitter(string Name, Vector3 Position, string PublishedPath, SoundSettings Settings, float MaxDistance, double Duration);
