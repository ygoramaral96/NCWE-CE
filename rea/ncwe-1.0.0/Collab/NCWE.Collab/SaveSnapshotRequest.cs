using System;

namespace NCWE.Collab;

public sealed record SaveSnapshotRequest(Guid? ProjectId = null, string? Name = null, string? Note = null);
