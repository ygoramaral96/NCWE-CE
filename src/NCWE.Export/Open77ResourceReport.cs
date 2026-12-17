// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NCWE.Export;

public sealed record Open77ResourceReport(string ResourceDirectory, string ResourceName, string Version, string RequiredModId, string PackagePath, string PackageSha256, long PackageBytes, IReadOnlyList<string> PackageEntries, bool ManifestCreated, IReadOnlyList<string> Notes)
{
	public int Sounds { get; init; }

	public IReadOnlyList<string> SoundFiles { get; init; } = Array.Empty<string>();
}
