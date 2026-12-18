namespace NCWE.Collab;

public sealed record UpdateSessionRequest(string? Name = null, string? Password = null, int? MaxParticipants = null, string? DefaultRole = null, bool? Locked = null);
