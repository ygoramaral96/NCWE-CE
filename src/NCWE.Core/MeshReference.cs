// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record MeshReference(ulong Hash, string Path, string Appearance = "default");
