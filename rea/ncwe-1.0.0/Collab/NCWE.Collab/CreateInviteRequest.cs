namespace NCWE.Collab;

public sealed record CreateInviteRequest(string? Role = null, int? ExpiresInHours = null);
