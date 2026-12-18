namespace NCWE.Formats.GameAudio;

public sealed record GameSoundEvent(string Name, uint Id, float MinDuration, float MaxDuration, float MaxAttenuation, bool Looping, string[] Tags)
{
	public int Variations { get; init; }

	public bool Playable => Variations > 0;
}
