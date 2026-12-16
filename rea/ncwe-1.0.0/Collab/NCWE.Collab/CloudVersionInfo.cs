using System;

namespace NCWE.Collab;

public sealed record CloudVersionInfo(int Version, long Size, string Sha256, string ContentType, string? Note, Guid AuthorId, DateTimeOffset CreatedAt, string Status, string? AuthorName = null);
