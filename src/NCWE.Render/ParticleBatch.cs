// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;
using NCWE.Core.Fx;

namespace NCWE.Render;

public sealed class ParticleBatch
{
	public ParticleInstance[] Instances = Array.Empty<ParticleInstance>();

	public int Count;

	public Vector3 Center;

	public Vector3 PlaneU = Vector3.UnitX;

	public Vector3 PlaneV = Vector3.UnitZ;

	public ulong Mesh;

	internal object? Prepared;

	public required FxEmitter Emitter { get; init; }
}
