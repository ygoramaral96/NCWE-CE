using System;

namespace NCWE.Collab;

public sealed record LockInfo(string Id, Guid AccountId, string ParticipantId);
