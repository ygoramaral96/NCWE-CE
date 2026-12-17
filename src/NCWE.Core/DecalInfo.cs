// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record DecalInfo(ulong Material, bool FlipHorizontal, bool FlipVertical, float HideDistance, int Order, bool Stretch = false)
{
	public float NormalThreshold { get; init; } = 1f;

	public DecalObjects Objects { get; init; }

	public byte ObjectType { get; init; }
}
