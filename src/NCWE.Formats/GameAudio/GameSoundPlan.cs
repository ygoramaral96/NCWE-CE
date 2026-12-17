// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.GameAudio;

public sealed record GameSoundPlan(GameSoundEvent Event, GameSoundClip[] Clips, bool Loop, bool Rerolls);
