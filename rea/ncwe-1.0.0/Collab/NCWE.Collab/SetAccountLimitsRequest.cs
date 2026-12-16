namespace NCWE.Collab;

public sealed record SetAccountLimitsRequest(string? Plan = null, AccountLimitsOverride? Limits = null);
