namespace NCWE.Collab;

public sealed record SessionUpdated(SessionInfo Session) : ServerMessage;
