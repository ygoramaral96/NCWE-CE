namespace NCWE.Collab;

public sealed record MeResponse(AccountInfo Account, string? PlatformRole, CloudUsage Cloud, int OpenSessions, int MaxOpenSessions, string? Plan = null, AccountLimits? Limits = null);
