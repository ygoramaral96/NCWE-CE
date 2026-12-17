// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public static class Open77Audio
{
	public const long MaxFileBytes = 16777216L;

	public const long MaxPcmBytes = 33554432L;

	public const double MaxDuration = 600.0;

	public const float MaxDistance = 1000f;

	public const int HandlesPerResource = 16;

	public const int MinSampleRate = 8000;

	public const int MaxSampleRate = 96000;

	public static long PcmBytes(double seconds, int sampleRate, int channels)
	{
		return (long)Math.Ceiling(seconds * (double)sampleRate) * Math.Max(1, channels) * 2;
	}

	public static (float Left, float Right, float Gain) Spatial(Vector3 source, Vector3 listener, Vector3 listenerRight, float volume, float minDistance, float maxDistance)
	{
		Vector3 vector = source - listener;
		float num = vector.Length();
		float num2 = volume * Math.Clamp((maxDistance - num) / Math.Max(0.001f, maxDistance - minDistance), 0f, 1f);
		float num3 = ((num > 0.001f) ? Math.Clamp(Vector3.Dot(vector, listenerRight) / num, -1f, 1f) : 0f);
		return (Left: num2 * MathF.Sqrt((1f - num3) * 0.5f), Right: num2 * MathF.Sqrt((1f + num3) * 0.5f), Gain: num2);
	}
}
