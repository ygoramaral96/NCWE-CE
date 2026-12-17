// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Numerics;

namespace NCWE.Core;

public sealed record CollisionShape(CollisionShapeKind Kind, Vector3 Position, Quaternion Rotation, Vector3 Size)
{
	public ulong MeshHash { get; init; }

	public string Preset { get; init; } = "World Static";

	public string Material { get; init; } = "concrete.physmat";

	public bool IsMesh
	{
		get
		{
			CollisionShapeKind kind = Kind;
			if ((uint)(kind - 3) <= 1u)
			{
				return true;
			}
			return false;
		}
	}

	public Vector3 HalfExtents => Kind switch
	{
		CollisionShapeKind.Sphere => new Vector3(Size.X), 
		CollisionShapeKind.Capsule => new Vector3(Size.Y + Size.X, Size.X, Size.X), 
		_ => Size, 
	};

	public CollisionShape Validated()
	{
		if (!Finite(Position) || !Finite(Size) || !float.IsFinite(Rotation.LengthSquared()) || Rotation.LengthSquared() < 1E-10f)
		{
			throw new InvalidDataException("Collision shape values must be finite.");
		}
		if (IsMesh && MeshHash == 0L)
		{
			throw new InvalidDataException("A mesh collision shape needs its cooked mesh.");
		}
		if (!IsMesh && (Size.X <= 0f || (Kind == CollisionShapeKind.Box && (Size.Y <= 0f || Size.Z <= 0f)) || (Kind == CollisionShapeKind.Capsule && Size.Y < 0f)))
		{
			throw new InvalidDataException("Collision shape sizes must be positive.");
		}
		if (Size.X > 2000f || Size.Y > 2000f || Size.Z > 2000f)
		{
			throw new InvalidDataException("Collision shapes are limited to 2 km.");
		}
		if (string.IsNullOrWhiteSpace(Preset) && !IsMesh)
		{
			throw new InvalidDataException("A collision shape needs a preset.");
		}
		return this with
		{
			Rotation = Quaternion.Normalize(Rotation)
		};
		static bool Finite(Vector3 v)
		{
			if (float.IsFinite(v.X) && float.IsFinite(v.Y))
			{
				return float.IsFinite(v.Z);
			}
			return false;
		}
	}

	public static CollisionShape Box(Vector3 halfExtents, Vector3 offset = default(Vector3))
	{
		return new CollisionShape(CollisionShapeKind.Box, offset, Quaternion.Identity, halfExtents);
	}
}
