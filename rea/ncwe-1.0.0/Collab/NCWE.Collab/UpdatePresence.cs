using System.Text.Json;

namespace NCWE.Collab;

public sealed record UpdatePresence(JsonElement Data) : ClientMessage;
