using System;
using System.Text.Json;

namespace NCWE.Collab;

public sealed record PresenceState(string ParticipantId, Guid AccountId, JsonElement Data);
