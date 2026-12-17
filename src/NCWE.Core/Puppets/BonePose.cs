// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Numerics;

namespace NCWE.Core.Puppets;

public readonly record struct BonePose(Vector3 Translation, Quaternion Rotation, Vector3 Scale)
{
	public static BonePose Identity => new BonePose(Vector3.Zero, Quaternion.Identity, Vector3.One);

	public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Translation);

	public BonePose Validated()
	{
		if (!Finite(Translation) || !Finite(Scale) || !float.IsFinite(Rotation.LengthSquared()) || Rotation.LengthSquared() < 1E-12f)
		{
			throw new InvalidDataException("The puppet contains an invalid bone transform.");
		}
		return this with
		{
			Rotation = Quaternion.Normalize(Rotation)
		};
	}

	internal static bool Finite(Vector3 v)
	{
		if (float.IsFinite(v.X) && float.IsFinite(v.Y))
		{
			return float.IsFinite(v.Z);
		}
		return false;
	}
}
