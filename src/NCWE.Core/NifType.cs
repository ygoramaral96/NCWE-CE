// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record NifType(string Id, string Name, bool Workspot, params NifField[] Fields);
