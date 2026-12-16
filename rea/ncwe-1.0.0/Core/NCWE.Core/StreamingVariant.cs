namespace NCWE.Core;

public sealed record StreamingVariant(ulong NodeRef, uint Id, uint ParentId, string Name, uint RangeIndex, bool EnabledByDefault);
