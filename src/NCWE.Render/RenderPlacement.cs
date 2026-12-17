// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Render;

public sealed record RenderPlacement(string Id, ulong MeshHash, Matrix4x4 Transform, bool Selected, bool Placeholder = false, float HideNear = 0f, string? Appearance = null, ulong TypeKey = 0uL, float HideFar = 0f, bool Ground = false, bool Proxy = false);
