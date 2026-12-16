namespace NCWE.Studio.Viewport;

public sealed record FrameStatistics(int Frames, double Seconds, double MeanMs, double P50Ms, double P95Ms, double P99Ms, double MaxMs, int Over33Ms, int Over50Ms, int Over100Ms);
