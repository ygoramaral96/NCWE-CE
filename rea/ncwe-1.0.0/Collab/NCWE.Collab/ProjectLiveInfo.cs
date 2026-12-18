using System;

namespace NCWE.Collab;

public sealed record ProjectLiveInfo(string Code, AccountInfo StartedBy, DateTimeOffset StartedAt, int Online);
