using System;

namespace NCWE.Collab;

public sealed record ProjectInviteInfo(string Code, string Role, DateTimeOffset ExpiresAt);
