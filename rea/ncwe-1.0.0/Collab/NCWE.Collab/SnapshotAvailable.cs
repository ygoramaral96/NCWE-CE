namespace NCWE.Collab;

public sealed record SnapshotAvailable(SnapshotInfo Snapshot) : ServerMessage;
