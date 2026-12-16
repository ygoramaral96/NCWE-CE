using System;

namespace NCWE.Collab;

public sealed record SessionInfo(string Id, string Name, AccountInfo Owner, DateTimeOffset CreatedAt, bool Locked, int MaxParticipants, string DefaultRole, int Online, int Members, long Seq, SnapshotInfo? Snapshot, string YourRole, string LivePath, Guid? ProjectId = null);
