using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record ProjectListResponse(IReadOnlyList<CloudProjectInfo> Projects, CloudUsage Usage);
