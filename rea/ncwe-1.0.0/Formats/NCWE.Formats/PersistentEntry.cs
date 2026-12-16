using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed record PersistentEntry(ulong Id, IRedType State);
