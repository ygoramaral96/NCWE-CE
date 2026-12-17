// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public readonly record struct InstanceBounds(Vector3 Center, Vector3 Extents)
{
	public static InstanceBounds From(Bounds3 local, Matrix4x4 model)
	{
		Vector3 vector = local.Size * 0.5f;
		return new InstanceBounds(Vector3.Transform(local.Center, model), new Vector3(Math.Abs(model.M11) * vector.X + Math.Abs(model.M21) * vector.Y + Math.Abs(model.M31) * vector.Z, Math.Abs(model.M12) * vector.X + Math.Abs(model.M22) * vector.Y + Math.Abs(model.M32) * vector.Z, Math.Abs(model.M13) * vector.X + Math.Abs(model.M23) * vector.Y + Math.Abs(model.M33) * vector.Z));
	}

	public float ProjectedDiameter(CameraFrame camera, int viewportHeight)
	{
		Vector3 vector = Vector3.Transform(Center - camera.Origin, camera.View);
		float num = Extents.Length();
		if (0f - vector.Z <= num)
		{
			return float.PositiveInfinity;
		}
		return num * (float)viewportHeight * Math.Abs(camera.Projection.M22) / (0f - vector.Z - num);
	}
}
