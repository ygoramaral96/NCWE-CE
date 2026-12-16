namespace NCWE.Collab;

public sealed record BeginSnapshotResponse(string SnapshotId, UploadInstructions Upload);
