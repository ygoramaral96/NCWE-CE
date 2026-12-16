namespace NCWE.Collab;

public sealed record LiveError(string Code, string Message) : ServerMessage;
