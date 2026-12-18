namespace NCWE.Collab;

public sealed record AccountLimits(long QuotaBytes, int MaxProjects, int VersionsKept, int MaxSharedProjects, int MaxCollaborators, int MaxOpenSessions);
