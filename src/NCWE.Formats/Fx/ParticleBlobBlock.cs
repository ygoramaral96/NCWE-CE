// SPDX-License-Identifier: GPL-3.0-only
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

public sealed record ParticleBlobBlock(int Bit, byte[] Data, IParticleModule Module);
