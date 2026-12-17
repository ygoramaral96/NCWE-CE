// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public readonly record struct PlacementTransform(Vector3 Position, Quaternion Rotation, Vector3 Scale)
{
	public static PlacementTransform Identity => new PlacementTransform(Vector3.Zero, Quaternion.Identity, Vector3.One);

	[JsonIgnore]
	public Matrix4x4 GameMatrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);

	[JsonIgnore]
	public Matrix4x4 ViewMatrix => InverseBasis * GameMatrix * Basis;

	[JsonIgnore]
	public Matrix4x4 BoxViewMatrix => GameMatrix * Basis;

	private static readonly Matrix4x4 Basis = new Matrix4x4(1f, 0f, 0f, 0f, 0f, 0f, -1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f, 1f);

	private static readonly Matrix4x4 InverseBasis = Matrix4x4.Transpose(Basis);

	public PlacementTransform Validated()
	{
		if (!Finite(Position) || !Finite(Scale) || !float.IsFinite(Rotation.LengthSquared()) || Rotation.LengthSquared() < 1E-10f)
		{
			throw new InvalidDataException("Transform contains invalid values.");
		}
		if (Math.Abs(Scale.X) < 1E-05f || Math.Abs(Scale.Y) < 1E-05f || Math.Abs(Scale.Z) < 1E-05f)
		{
			throw new InvalidDataException("Zero scale cannot be edited or exported.");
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

	public static PlacementTransform FromViewMatrix(Matrix4x4 matrix)
	{
		Matrix4x4 matrix2 = Basis * matrix * InverseBasis;
		if (!Matrix4x4.Decompose(matrix2, out var scale, out var rotation, out var translation))
		{
			throw new InvalidDataException("The transform contains shear or cannot be decomposed.");
		}
		PlacementTransform result = new PlacementTransform(translation, rotation, scale).Validated();
		Matrix4x4 gameMatrix = result.GameMatrix;
		float[] first = new float[9] { matrix2.M11, matrix2.M12, matrix2.M13, matrix2.M21, matrix2.M22, matrix2.M23, matrix2.M31, matrix2.M32, matrix2.M33 };
		float[] second = new float[9] { gameMatrix.M11, gameMatrix.M12, gameMatrix.M13, gameMatrix.M21, gameMatrix.M22, gameMatrix.M23, gameMatrix.M31, gameMatrix.M32, gameMatrix.M33 };
		if (first.Zip(second).Any(((float First, float Second) v) => Math.Abs(v.First - v.Second) > 0.001f * Math.Max(1f, Math.Abs(v.First))))
		{
			throw new InvalidDataException("Sheared transforms are not supported.");
		}
		return result;
	}

	public static PlacementTransform FromGameMatrix(Matrix4x4 game)
	{
		return FromViewMatrix(InverseBasis * game * Basis);
	}

	public PlacementTransform Apply(PlacementTransform local)
	{
		return new PlacementTransform(Position + Vector3.Transform(local.Position * Scale, Rotation), Quaternion.Concatenate(local.Rotation, Rotation), Scale * local.Scale);
	}

	public Bounds3 TransformBounds(Bounds3 meshBounds)
	{
		Matrix4x4 matrix = ViewMatrix;
		return Bounds3.From(from i in Enumerable.Range(0, 8)
			select Vector3.Transform(new Vector3(((i & 1) == 0) ? meshBounds.Min.X : meshBounds.Max.X, ((i & 2) == 0) ? meshBounds.Min.Y : meshBounds.Max.Y, ((i & 4) == 0) ? meshBounds.Min.Z : meshBounds.Max.Z), matrix));
	}
}
