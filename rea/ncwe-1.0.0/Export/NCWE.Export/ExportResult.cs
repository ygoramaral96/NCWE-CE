namespace NCWE.Export;

public sealed record ExportResult(string Directory, string ManifestPath, ExportManifest Manifest);
