using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record Welcome(int Protocol, SessionInfo Session, ParticipantInfo You, IReadOnlyList<ParticipantInfo> Participants, long Seq, SnapshotInfo? Base, long ReplayFrom, IReadOnlyList<PresenceState> Presence, IReadOnlyList<LockInfo> Locks) : ServerMessage;
