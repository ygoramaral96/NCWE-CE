using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record ProjectDetailsResponse(CloudProjectInfo Project, IReadOnlyList<CloudVersionInfo> Versions, ProjectInviteInfo? Invite = null);
