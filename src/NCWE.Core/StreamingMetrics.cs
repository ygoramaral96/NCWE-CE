// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record StreamingMetrics(long Revision, long Generation, int DesiredSectors, int ResidentSectors, int PendingSectors, int PendingMeshes, int DeferredMeshes, int ActiveWorkers, long SectorBytes, long MeshBytes, long WorkerReservedBytes, long GpuReservedBytes, int CachedMeshes, long CompletedJobs, long CancelledJobs, long RejectedStaleResults, long EvictedMeshes, int Diagnostics);
