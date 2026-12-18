using System;

namespace NCWE.Collab;

public sealed record DownloadInstructions(string Url, DateTimeOffset ExpiresAt, long Size, string Sha256);
