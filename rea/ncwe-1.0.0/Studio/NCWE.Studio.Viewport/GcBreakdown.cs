namespace NCWE.Studio.Viewport;

public sealed record GcBreakdown(int Ephemeral, double EphemeralMs, double EphemeralMaxMs, int Background, double BackgroundMs, double BackgroundMaxMs, int Blocking, double BlockingMs, double BlockingMaxMs, int Gen0, int Gen1);
