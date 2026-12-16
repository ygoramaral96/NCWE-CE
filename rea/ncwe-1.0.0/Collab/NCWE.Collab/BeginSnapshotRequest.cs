namespace NCWE.Collab;

public sealed record BeginSnapshotRequest(long Size, string Sha256, long Seq, string? ContentType = null);
