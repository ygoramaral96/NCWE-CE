// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Fx;

public struct FxContext
{
	public Matrix4x4 ToWorld;

	public Vector3 Camera;

	public float Emission;

	public float Alpha;

	public float Size;

	public float Velocity;

	public bool Emit;

	public static FxContext At(Matrix4x4 toWorld, Vector3 camera)
	{
		return new FxContext
		{
			ToWorld = toWorld,
			Camera = camera,
			Emission = 1f,
			Alpha = 1f,
			Size = 1f,
			Velocity = 1f,
			Emit = true
		};
	}
}
