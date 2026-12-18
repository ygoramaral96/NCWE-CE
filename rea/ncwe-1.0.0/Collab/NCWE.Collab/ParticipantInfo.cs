using System;

namespace NCWE.Collab;

public sealed record ParticipantInfo(string ParticipantId, Guid AccountId, string DisplayName, string Role, DateTimeOffset ConnectedAt, string? Client);
