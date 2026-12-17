// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

public readonly record struct CameraFrame(Vector3 Origin, Matrix4x4 View, Matrix4x4 Projection)
{
	public Matrix4x4 ViewProjection => View * Projection;

	public Matrix4x4 Relative(Matrix4x4 world)
	{
		world.Translation -= Origin;
		return world;
	}

	public Matrix4x4 Absolute(Matrix4x4 relative)
	{
		relative.Translation += Origin;
		return relative;
	}
}
