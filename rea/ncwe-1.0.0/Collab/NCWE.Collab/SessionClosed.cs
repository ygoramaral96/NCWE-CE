namespace NCWE.Collab;

public sealed record SessionClosed(string Reason) : ServerMessage;
