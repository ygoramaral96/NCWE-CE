// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

public sealed class ParticleBlobEncoding
{
	public required rendRenderParticleBlob Blob { get; init; }

	public required IReadOnlyList<string> Refusals { get; init; }

	public required IReadOnlyList<ParticleBlobBlock> Initializers { get; init; }

	public required IReadOnlyList<ParticleBlobBlock> Modifiers { get; init; }

	public bool Encodable => Refusals.Count == 0;
}
