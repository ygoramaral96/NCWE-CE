using System;

namespace NCWE.Collab;

public sealed record RoleRequest(Guid AccountId, string Role);
