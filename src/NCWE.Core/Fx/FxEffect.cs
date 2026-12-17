// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Fx;

public sealed class FxEffect
{
	public string Path { get; init; } = "";

	public float Length { get; init; } = 1f;

	public (float Start, float End)? Loop { get; init; }

	public FxEffectParticles[] Particles { get; init; } = Array.Empty<FxEffectParticles>();

	public FxEffectSound[] Sounds { get; init; } = Array.Empty<FxEffectSound>();

	public FxEffectLight[] Lights { get; init; } = Array.Empty<FxEffectLight>();

	public string[] Skipped { get; init; } = Array.Empty<string>();
}
