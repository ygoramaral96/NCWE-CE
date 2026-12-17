// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Animation;

public sealed class RigAnimation
{
	public required CyberpunkRig Rig { get; init; }

	public required float Fps { get; init; }

	public required Vector3[][] Positions { get; init; }

	public required Quaternion[][] Rotations { get; init; }

	public int Frames => Positions[0].Length;

	public float Duration
	{
		get
		{
			if (Frames <= 1)
			{
				return 0f;
			}
			return (float)(Frames - 1) / Fps;
		}
	}

	public float HipScale { get; init; } = 1f;

	public float GroundOffset { get; init; }

	public string[] Notes { get; init; } = Array.Empty<string>();

	public static RigAnimation Rest(CyberpunkRig rig, float fps, int frames)
	{
		return new RigAnimation
		{
			Rig = rig,
			Fps = fps,
			Positions = rig.Bones.Select((RigBone b) => Enumerable.Repeat(b.Translation, frames).ToArray()).ToArray(),
			Rotations = rig.Bones.Select((RigBone b) => Enumerable.Repeat(b.Rotation, frames).ToArray()).ToArray()
		};
	}

	public RigAnimation Clone()
	{
		return new RigAnimation
		{
			Rig = Rig,
			Fps = Fps,
			HipScale = HipScale,
			GroundOffset = GroundOffset,
			Notes = Notes,
			Positions = Positions.Select((Vector3[] p) => (Vector3[])p.Clone()).ToArray(),
			Rotations = Rotations.Select((Quaternion[] r) => (Quaternion[])r.Clone()).ToArray()
		};
	}

	public void Sample(float time, Span<Vector3> positions, Span<Quaternion> rotations)
	{
		float num = ((Frames > 1) ? Math.Clamp(time * Fps, 0f, Frames - 1) : 0f);
		int num2 = (int)MathF.Floor(num);
		int num3 = Math.Min(Frames - 1, num2 + 1);
		float num4 = num - (float)num2;
		for (int i = 0; i < Positions.Length; i++)
		{
			positions[i] = Vector3.Lerp(Positions[i][num2], Positions[i][num3], num4);
			rotations[i] = AnimMath.Nlerp(Rotations[i][num2], Rotations[i][num3], num4);
		}
	}

	public Pose[] World(int frame)
	{
		Pose[] array = new Pose[Rig.Bones.Length];
		RigBone[] bones = Rig.Bones;
		foreach (RigBone rigBone in bones)
		{
			array[rigBone.Index] = ((rigBone.Parent >= 0) ? array[rigBone.Parent] : Pose.Identity).Compose(new Pose(Positions[rigBone.Index][frame], Rotations[rigBone.Index][frame]));
		}
		return array;
	}

	public (float Degrees, float Metres) LoopSeam()
	{
		float num = 0f;
		int[] joints = Rig.Joints;
		foreach (int num2 in joints)
		{
			float x = Math.Clamp(MathF.Abs(Quaternion.Dot(Rotations[num2][0], Rotations[num2][^1])), 0f, 1f);
			num = MathF.Max(num, 2f * MathF.Acos(x) * 180f / (float)Math.PI);
		}
		return (Degrees: num, Metres: Vector3.Distance(Positions[Rig.Hips][0], Positions[Rig.Hips][^1]));
	}
}
