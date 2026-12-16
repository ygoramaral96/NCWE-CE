using System;

namespace NCWE.Collab;

public sealed record MemberInfo(Guid AccountId, string DisplayName, string Role, bool Online, DateTimeOffset JoinedAt, DateTimeOffset LastSeenAt);
