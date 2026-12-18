namespace NCWE.Collab;

public sealed record ResyncRequired(SnapshotInfo? Base, long ReplayFrom, string Reason) : ServerMessage;
