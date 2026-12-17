// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Animation;

public readonly record struct Pose(Vector3 Position, Quaternion Rotation)
{
	public static Pose Identity => new Pose(Vector3.Zero, Quaternion.Identity);

	public Pose Compose(Pose local)
	{
		return new Pose(Position + Vector3.Transform(local.Position, Rotation), Quaternion.Normalize(Rotation * local.Rotation));
	}

	public Vector3 InversePoint(Vector3 point)
	{
		return Vector3.Transform(point - Position, Quaternion.Inverse(Rotation));
	}
}
