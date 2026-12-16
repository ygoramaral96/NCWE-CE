namespace NCWE.Collab;

public sealed record VersionDownloadResponse(CloudVersionInfo Version, DownloadInstructions Download);
