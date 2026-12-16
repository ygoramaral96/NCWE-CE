using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record LockResult(string RequestId, IReadOnlyList<string> Granted, IReadOnlyList<LockInfo> Denied) : ServerMessage;
