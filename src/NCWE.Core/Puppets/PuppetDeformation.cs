// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Numerics;

namespace NCWE.Core.Puppets;

public static class PuppetDeformation
{
	public static Vector3 Position(Vector3 position, PuppetWeights weights, ReadOnlySpan<Matrix4x4> skin)
	{
		Vector3 zero = Vector3.Zero;
		for (int i = 0; i < 4; i++)
		{
			if (weights.Weights0[i] > 0f)
			{
				zero += Vector3.Transform(position, skin[(int)weights.Joints0[i]]) * weights.Weights0[i];
			}
			if (weights.Weights1[i] > 0f)
			{
				zero += Vector3.Transform(position, skin[(int)weights.Joints1[i]]) * weights.Weights1[i];
			}
		}
		return zero;
	}

	public static Bounds3 Bounds(PuppetModel model, PuppetPose pose, Matrix4x4 placement)
	{
		if (model.Skeleton != pose.Skeleton)
		{
			throw new ArgumentException("Pose belongs to another puppet.");
		}
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		PuppetMeshPart[] parts = model.Parts;
		foreach (PuppetMeshPart puppetMeshPart in parts)
		{
			for (int j = 0; j < puppetMeshPart.Geometry.Vertices.Length; j++)
			{
				Vector3 value = Vector3.Transform(Position(puppetMeshPart.Geometry.Vertices[j].Position, puppetMeshPart.Weights[j], pose.Skin), placement);
				vector = Vector3.Min(vector, value);
				vector2 = Vector3.Max(vector2, value);
			}
		}
		if (!BonePose.Finite(vector) || !BonePose.Finite(vector2))
		{
			throw new InvalidDataException("Puppet has invalid deformed bounds.");
		}
		return new Bounds3(vector, vector2);
	}
}
