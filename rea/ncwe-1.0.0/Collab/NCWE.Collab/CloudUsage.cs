namespace NCWE.Collab;

public sealed record CloudUsage(long UsedBytes, long QuotaBytes, int Projects, int MaxProjects, int SharedProjects = 0, int MaxSharedProjects = 0);
