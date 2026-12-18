namespace NCWE.Collab;

public sealed record AcquireLocks(string RequestId, string[] Ids) : ClientMessage;
