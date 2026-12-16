using System.Text.Json;

namespace NCWE.Collab;

public sealed record SendOp(string ClientOpId, JsonElement Ops) : ClientMessage;
