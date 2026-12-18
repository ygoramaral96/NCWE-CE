using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record BanListResponse(IReadOnlyList<BanInfo> Bans);
