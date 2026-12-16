using System;

namespace NCWE.Collab;

public sealed record ProjectMemberInfo(Guid AccountId, string DisplayName, string Role, DateTimeOffset AddedAt);
