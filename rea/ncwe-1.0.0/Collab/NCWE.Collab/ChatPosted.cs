using System;

namespace NCWE.Collab;

public sealed record ChatPosted(string ParticipantId, Guid AccountId, string DisplayName, string Text, DateTimeOffset At) : ServerMessage;
