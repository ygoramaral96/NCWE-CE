namespace NCWE.Collab;

public sealed record SnapshotRequested(long Seq, int OpsSinceSnapshot, bool Required) : ServerMessage;
