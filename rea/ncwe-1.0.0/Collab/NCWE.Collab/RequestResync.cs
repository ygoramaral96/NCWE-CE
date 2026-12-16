namespace NCWE.Collab;

public sealed record RequestResync(long Since) : ClientMessage;
