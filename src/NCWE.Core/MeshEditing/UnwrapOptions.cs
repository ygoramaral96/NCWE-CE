// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.MeshEditing;

public sealed record UnwrapOptions
{
	public bool CutAtIslands { get; init; } = true;

	public bool Pack { get; init; } = true;

	public float Margin { get; init; } = 0.005f;

	public bool Rotate { get; init; } = true;
}
