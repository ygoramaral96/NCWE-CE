namespace NCWE.Collab;

public sealed record OpRejected(string ClientOpId, string Code, string Message) : ServerMessage;
