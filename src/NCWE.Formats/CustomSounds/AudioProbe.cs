// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.CustomSounds;

public sealed record AudioProbe(string Extension, double Duration, int SampleRate, int Channels, long Bytes, bool PcmWav);
