namespace NCWE.Export;

public sealed record PackageFile(string RelativePath, string Sha256, long Bytes);
