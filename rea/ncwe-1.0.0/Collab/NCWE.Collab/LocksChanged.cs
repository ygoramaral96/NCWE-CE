using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record LocksChanged(IReadOnlyList<LockInfo> Acquired, IReadOnlyList<string> Released) : ServerMessage;
