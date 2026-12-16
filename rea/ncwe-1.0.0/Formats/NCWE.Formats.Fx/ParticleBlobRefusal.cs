using System;

namespace NCWE.Formats.Fx;

internal sealed class ParticleBlobRefusal : Exception
{
	public ParticleBlobRefusal(string reason)
		: base(reason)
	{
	}
}
