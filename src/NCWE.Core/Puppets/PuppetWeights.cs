// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Puppets;

public readonly record struct PuppetWeights(Vector4 Joints0, Vector4 Weights0, Vector4 Joints1, Vector4 Weights1);
