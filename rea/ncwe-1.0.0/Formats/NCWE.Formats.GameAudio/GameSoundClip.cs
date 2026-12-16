namespace NCWE.Formats.GameAudio;

public sealed record GameSoundClip(uint Media, float Gain, double PlayAt = 0.0, double TrimStart = 0.0, double TrimEnd = 0.0, bool Loop = false);
