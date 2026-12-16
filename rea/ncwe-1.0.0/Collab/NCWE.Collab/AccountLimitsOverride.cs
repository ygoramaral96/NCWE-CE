namespace NCWE.Collab;

public sealed record AccountLimitsOverride(long? QuotaBytes = null, int? MaxProjects = null, int? VersionsKept = null, int? MaxSharedProjects = null, int? MaxCollaborators = null, int? MaxOpenSessions = null);
