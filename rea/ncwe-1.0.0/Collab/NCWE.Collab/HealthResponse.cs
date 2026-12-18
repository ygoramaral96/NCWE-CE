using System;

namespace NCWE.Collab;

public sealed record HealthResponse(string Status, string Version, int Protocol, string Storage, DateTimeOffset Time);
