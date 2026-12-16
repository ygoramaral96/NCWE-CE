namespace NCWE.Collab;

public sealed record BeginVersionRequest(long Size, string Sha256, string? Note = null, string? ContentType = null, int? BaseVersion = null);
