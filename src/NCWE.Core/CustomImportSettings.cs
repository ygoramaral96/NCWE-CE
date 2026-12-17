// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record CustomImportSettings
{
	public float Scale { get; init; } = 1f;

	public CustomUpAxis UpAxis { get; init; }

	public CustomPivot Pivot { get; init; }

	public float Yaw { get; init; }

	public bool ImportMaterials { get; init; } = true;

	public int MaxTextureSize { get; init; } = 2048;
}
