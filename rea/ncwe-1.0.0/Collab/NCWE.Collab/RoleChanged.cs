using System;

namespace NCWE.Collab;

public sealed record RoleChanged(Guid AccountId, string Role) : ServerMessage;
