// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Export;

public sealed record PackageFile(string RelativePath, string Sha256, long Bytes);
