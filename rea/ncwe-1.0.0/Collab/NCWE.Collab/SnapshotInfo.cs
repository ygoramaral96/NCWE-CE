using System;

namespace NCWE.Collab;

public sealed record SnapshotInfo(string Id, long Seq, long Size, string Sha256, string ContentType, DateTimeOffset CreatedAt, Guid CreatedBy);
