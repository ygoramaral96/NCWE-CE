// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;

namespace NCWE.Core.Navigation;

public sealed record NavPatchMesh(List<(float I, float J, int Step)> Vertices, List<(int A, int B, int C, NavArea Area)> Triangles);
