using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record ProjectMembersResponse(IReadOnlyList<ProjectMemberInfo> Members);
