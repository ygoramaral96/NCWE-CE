// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Export;

public sealed record Open77SoundSet(IReadOnlyList<Open77SoundFile> Files, IReadOnlyList<Open77SoundEmitter> Emitters)
{
	public bool IsEmpty => Emitters.Count == 0;

	public int Synced => Enumerable.Count(Emitters, (Open77SoundEmitter e) => e.Settings.Synced);

	public static readonly Open77SoundSet Empty = new Open77SoundSet(Array.Empty<Open77SoundFile>(), Array.Empty<Open77SoundEmitter>());
}
