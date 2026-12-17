// SPDX-License-Identifier: GPL-3.0-only
using System.IO;

namespace NCWE.Core.Animation;

public sealed record AnimSettings
{
	public float Fps { get; init; } = 30f;

	public float TrimStart { get; init; }

	public float TrimEnd { get; init; }

	public float Speed { get; init; } = 1f;

	public bool Loop { get; init; } = true;

	public float LoopBlendSeconds { get; init; }

	public bool InPlace { get; init; }

	public bool Mirror { get; init; }

	public bool Ground { get; init; } = true;

	public bool HipTravel { get; init; } = true;

	public float HeadingDegrees { get; init; }

	public AnimSettings Validated()
	{
		bool flag = !float.IsFinite(Fps);
		if (!flag)
		{
			float fps = Fps;
			bool flag2 = ((fps < 1f || fps > 240f) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new InvalidDataException("The frame rate must be 1 to 240.");
		}
		flag = !float.IsFinite(Speed);
		if (!flag)
		{
			float fps = Speed;
			bool flag2 = ((fps < 0.05f || fps > 20f) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new InvalidDataException("The speed must be 0.05 to 20.");
		}
		if (!float.IsFinite(TrimStart + TrimEnd + LoopBlendSeconds + HeadingDegrees) || TrimStart < 0f || TrimEnd < 0f || LoopBlendSeconds < 0f || LoopBlendSeconds > 10f)
		{
			throw new InvalidDataException("Trim, loop blend or heading is not a number in range.");
		}
		return this;
	}
}
