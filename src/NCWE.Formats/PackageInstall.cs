// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NCWE.Formats;

public sealed record PackageInstall(IReadOnlyList<string> Meshes, IReadOnlyList<string> Sounds)
{
	public IReadOnlyList<string> Decals { get; init; } = Array.Empty<string>();

	public bool IsEmpty
	{
		get
		{
			if (Meshes.Count == 0 && Sounds.Count == 0)
			{
				return Decals.Count == 0;
			}
			return false;
		}
	}

	public static readonly PackageInstall None = new PackageInstall(Array.Empty<string>(), Array.Empty<string>());
}
