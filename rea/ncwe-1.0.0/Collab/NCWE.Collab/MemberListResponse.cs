using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record MemberListResponse(IReadOnlyList<MemberInfo> Members);
