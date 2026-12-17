// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core;

namespace NCWE.Render;

public sealed record RenderDecal(string Id, ulong Material, Matrix4x4 Transform, float Alpha, Vector3 Tint, bool FlipHorizontal = false, bool FlipVertical = false, float HideDistance = 0f, int Order = 0, bool Selected = false, bool Stretch = true)
{
	public float NormalThreshold { get; init; } = 1f;

	public DecalObjects Objects { get; init; }

	public byte ObjectType { get; init; }
}
