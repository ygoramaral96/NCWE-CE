// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;

namespace NCWE.Core;

public sealed record SoundSettings
{
	public string Sound { get; init; } = "";

	public float Volume { get; init; } = 1f;

	public float MinDistance { get; init; } = 1f;

	public SoundPlayback Playback { get; init; }

	public float IntervalMin { get; init; } = 10f;

	public float IntervalMax { get; init; } = 30f;

	public bool Synced { get; init; }

	public SoundSettings Validated(float maxDistance)
	{
		if (!CustomMeshPaths.IsValidId(Sound))
		{
			throw new InvalidDataException("A custom sound needs a sound of the library.");
		}
		if (!float.IsFinite(Volume) || Volume < 0f || Volume > 1f)
		{
			throw new InvalidDataException("Sound volume must be between 0 and 1.");
		}
		if (!float.IsFinite(maxDistance) || maxDistance > 1000f)
		{
			throw new InvalidDataException($"A custom sound is heard up to {1000f:0} m at most.");
		}
		if (!float.IsFinite(MinDistance) || MinDistance < 0f || MinDistance >= maxDistance)
		{
			throw new InvalidDataException("The full-volume distance must be smaller than the reach.");
		}
		if (Playback == SoundPlayback.Interval && (!float.IsFinite(IntervalMin) || !float.IsFinite(IntervalMax) || IntervalMin < 0f || IntervalMax < IntervalMin || IntervalMax > 3600f))
		{
			throw new InvalidDataException("Pauses between plays are 0 to 3,600 seconds, the shortest first.");
		}
		if (!Enum.IsDefined(Playback))
		{
			throw new InvalidDataException("Unknown sound playback.");
		}
		return this with
		{
			Synced = (Synced && Playback == SoundPlayback.Loop)
		};
	}
}
