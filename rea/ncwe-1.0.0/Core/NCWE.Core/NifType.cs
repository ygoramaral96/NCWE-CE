namespace NCWE.Core;

public sealed record NifType(string Id, string Name, bool Workspot, params NifField[] Fields);
