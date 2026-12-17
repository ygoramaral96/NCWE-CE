// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Puppets;

public sealed record PuppetMeshPart(MeshPart Geometry, PuppetWeights[] Weights, Vector4 Color);
