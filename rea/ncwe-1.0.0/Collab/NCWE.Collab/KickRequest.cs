using System;

namespace NCWE.Collab;

public sealed record KickRequest(Guid AccountId, bool Ban = false, string? Reason = null);
