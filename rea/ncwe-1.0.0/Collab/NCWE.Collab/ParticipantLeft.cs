using System;

namespace NCWE.Collab;

public sealed record ParticipantLeft(string ParticipantId, Guid AccountId, string Reason) : ServerMessage;
