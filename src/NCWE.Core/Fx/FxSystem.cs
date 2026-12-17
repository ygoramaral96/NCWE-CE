// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;

namespace NCWE.Core.Fx;

public sealed class FxSystem
{
	public string Path { get; init; } = "";

	public FxEmitter[] Emitters { get; init; } = Array.Empty<FxEmitter>();

	public float Prewarm { get; init; }

	public float AutoHideDistance { get; init; } = 50f;

	public Bounds3 Bounds { get; init; }

	public bool OneShot
	{
		get
		{
			if (Emitters.Length != 0)
			{
				return Emitters.All((FxEmitter e) => e.Loops > 0);
			}
			return false;
		}
	}
}
