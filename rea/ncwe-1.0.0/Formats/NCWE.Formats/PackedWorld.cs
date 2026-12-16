namespace NCWE.Formats;

public sealed record PackedWorld(PackedResource[] Resources, AuthoredResourceLocation[] Objects, string[] Diagnostics);
