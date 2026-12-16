using System;
using System.Text.Json;

namespace NCWE.Collab;

public sealed record OpApplied(long Seq, Guid AccountId, string ParticipantId, string ClientOpId, JsonElement Ops, DateTimeOffset At) : ServerMessage;
