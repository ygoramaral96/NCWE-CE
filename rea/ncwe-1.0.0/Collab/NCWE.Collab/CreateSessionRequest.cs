using System;

namespace NCWE.Collab;

public sealed record CreateSessionRequest(string Name, string Password, int? MaxParticipants = null, string? DefaultRole = null, Guid? ProjectId = null, int? ProjectVersion = null);
