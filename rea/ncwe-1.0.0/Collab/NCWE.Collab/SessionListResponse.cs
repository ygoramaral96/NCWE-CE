using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record SessionListResponse(IReadOnlyList<SessionInfo> Sessions);
