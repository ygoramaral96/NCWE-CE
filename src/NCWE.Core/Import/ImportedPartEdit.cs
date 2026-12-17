// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Import;

public sealed record ImportedPartEdit(int Index, bool Deleted)
{
	public int Shape { get; init; } = -1;

	public Vector3? Position { get; init; }

	public Quaternion? Rotation { get; init; }

	public Vector3? Scale { get; init; }
}
