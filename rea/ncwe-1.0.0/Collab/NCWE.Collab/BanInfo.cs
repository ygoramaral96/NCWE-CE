using System;

namespace NCWE.Collab;

public sealed record BanInfo(Guid AccountId, string DisplayName, Guid BannedBy, string? Reason, DateTimeOffset CreatedAt);
