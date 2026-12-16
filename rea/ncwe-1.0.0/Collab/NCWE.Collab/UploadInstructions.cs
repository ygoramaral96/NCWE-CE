using System;
using System.Collections.Generic;

namespace NCWE.Collab;

public sealed record UploadInstructions(string Method, string Url, IReadOnlyDictionary<string, string> Headers, DateTimeOffset ExpiresAt);
