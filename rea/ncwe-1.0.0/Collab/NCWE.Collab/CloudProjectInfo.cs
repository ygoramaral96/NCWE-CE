using System;

namespace NCWE.Collab;

public sealed record CloudProjectInfo(Guid Id, string Name, string? Description, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int LatestVersion, int Versions, long Bytes, AccountInfo? Owner = null, string? YourRole = null, bool Shared = false, int Members = 0, ProjectLiveInfo? Live = null);
