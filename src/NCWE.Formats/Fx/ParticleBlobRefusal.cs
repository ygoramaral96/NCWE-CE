// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Formats.Fx;

internal sealed class ParticleBlobRefusal : Exception
{
	public ParticleBlobRefusal(string reason)
		: base(reason)
	{
	}
}
