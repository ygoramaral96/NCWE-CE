namespace NCWE.Collab;

public sealed record Kicked(string? Reason, bool Banned) : ServerMessage;
