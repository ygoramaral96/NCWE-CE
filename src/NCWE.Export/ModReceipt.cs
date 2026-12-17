// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Export;

public sealed record ModReceipt(int SchemaVersion, Guid ProjectId, string GameDirectory, string PackageDirectory, DateTimeOffset InstalledUtc, PackageFile[] Files);
