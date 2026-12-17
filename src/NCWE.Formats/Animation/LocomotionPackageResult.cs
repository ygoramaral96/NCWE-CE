// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;

namespace NCWE.Formats.Animation;

public sealed record LocomotionPackageResult(string ResourceDirectory, string ResourceName, string Revision, string ArchivePath, string ArchiveSha256, string ZipPath, int Clips, int Assets, IReadOnlyList<string> Variants);
