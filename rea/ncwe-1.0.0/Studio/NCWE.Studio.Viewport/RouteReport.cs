namespace NCWE.Studio.Viewport;

public sealed record RouteReport(FrameStatistics FrameIntervals, FrameStatistics CpuFrame, double DistanceMeters, long PeakPrivateBytes, long PeakManagedBytes, long PeakMeshGpuBytes, long PeakStreamingCpuBytes, int PeakPendingMeshes, int PeakDeferredMeshes, int PeakResidentSectors, long CacheHits, double GcPauseMs, int Gen2Collections, int PeakVisible, string Adapter, int ViewportWidth, int ViewportHeight, GcBreakdown? Gc = null, double AllocatedMegabytes = 0.0, long PeakCommittedBytes = 0L, double PeakMemoryLoadPercent = 0.0, object? Allocations = null);
