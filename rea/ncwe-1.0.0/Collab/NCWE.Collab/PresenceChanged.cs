using System;
using System.Text.Json;

namespace NCWE.Collab;

public sealed record PresenceChanged(string ParticipantId, Guid AccountId, JsonElement Data) : ServerMessage;
