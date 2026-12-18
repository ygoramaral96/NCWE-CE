namespace NCWE.Collab.Client;

public sealed record PresenceData(float[]? Camera, float Heading, float Pitch, string[]? Selection, string? Tool);
