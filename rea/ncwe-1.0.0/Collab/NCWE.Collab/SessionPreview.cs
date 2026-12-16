namespace NCWE.Collab;

public sealed record SessionPreview(string Id, string Name, string OwnerName, int Online, int MaxParticipants, bool Locked);
