// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core;

namespace NCWE.Formats;

public sealed record ExportMeshInfo(MeshReference Reference, Bounds3 ViewBounds, string Fingerprint, string SourceArchive);
