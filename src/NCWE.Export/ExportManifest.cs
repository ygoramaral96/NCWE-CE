// SPDX-License-Identifier: GPL-3.0-only
using System;
using NCWE.Core;
using NCWE.Formats;

namespace NCWE.Export;

public sealed record ExportManifest(int SchemaVersion, Guid ProjectId, string ProjectName, DateTimeOffset CreatedUtc, string GameFileVersion, string GameProductVersion, string ArchiveProfile, string TargetArchiveXlVersion, string? InstalledArchiveXlVersion, ResourceIdentity[] SourceBaselines, ExportMeshInfo[] MeshDependencies, int Transformed, int Deleted, int Added, PackageFile[] Files, PackedWorld? GeneratedWorld, bool VerifiedInGame, string[] Limitations, int Roads = 0, int RoadSegments = 0, int ReplacedRoadPieces = 0, int Elements = 0, int ReplacedElements = 0, int Junctions = 0);
