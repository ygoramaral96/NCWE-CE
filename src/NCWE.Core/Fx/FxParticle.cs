// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Fx;

public struct FxParticle
{
	public Vector3 Position;

	public Vector3 BaseVelocity;

	public Vector3 Velocity;

	public float Age;

	public float Life;

	public Vector3 BaseSize;

	public Vector3 Size;

	public float BaseRotation;

	public float Rotation;

	public float BaseRotationRate;

	public float RotationRate;

	public float Spin;

	public Vector3 BaseRotation3D;

	public Vector3 Rotation3D;

	public Vector3 RotationRate3D;

	public Vector3 Spin3D;

	public Vector3 BaseColor;

	public Vector3 Color;

	public float BaseAlpha;

	public float Alpha;

	public float InitialFrame;

	public float Frame;

	public uint Seed;

	public uint Order;

	public Vector3 Turbulence;

	public float TurbulenceLeft;

	public int Mesh;

	public Vector3 Offset;
}
