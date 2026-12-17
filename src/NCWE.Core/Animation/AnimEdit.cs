// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Animation;

public static class AnimEdit
{
	public static RigAnimation Trim(RigAnimation a, float start, float end)
	{
		float duration = a.Duration;
		start = Math.Clamp(start, 0f, duration);
		end = ((end <= 0f) ? duration : Math.Clamp(end, start, duration));
		if (start <= 0f && end >= duration)
		{
			return a;
		}
		return Resample(a, a.Fps, start, end, 1f);
	}

	public static RigAnimation Retime(RigAnimation a, float speed, float fps)
	{
		if (MathF.Abs(speed - 1f) < 0.0001f && MathF.Abs(fps - a.Fps) < 0.0001f)
		{
			return a;
		}
		bool flag = !float.IsFinite(speed);
		if (!flag)
		{
			bool flag2 = ((speed < 0.05f || speed > 20f) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentException("Speed must be 0.05 to 20.");
		}
		flag = !float.IsFinite(fps);
		if (!flag)
		{
			bool flag2 = ((fps < 1f || fps > 240f) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentException("The frame rate must be 1 to 240.");
		}
		return Resample(a, fps, 0f, a.Duration, speed);
	}

	private static RigAnimation Resample(RigAnimation a, float fps, float start, float end, float speed)
	{
		float num = (end - start) / speed;
		int num2 = Math.Max(2, (int)MathF.Round(num * fps) + 1);
		RigAnimation rigAnimation = RigAnimation.Rest(a.Rig, fps, num2);
		Span<Vector3> positions = stackalloc Vector3[a.Rig.Bones.Length];
		Span<Quaternion> rotations = stackalloc Quaternion[a.Rig.Bones.Length];
		for (int i = 0; i < num2; i++)
		{
			float time = start + ((num2 > 1) ? ((float)i / (float)(num2 - 1) * num) : 0f) * speed;
			a.Sample(time, positions, rotations);
			for (int j = 0; j < positions.Length; j++)
			{
				rigAnimation.Positions[j][i] = positions[j];
				rigAnimation.Rotations[j][i] = rotations[j];
			}
		}
		Continuity(rigAnimation);
		return new RigAnimation
		{
			Rig = a.Rig,
			Fps = fps,
			Positions = rigAnimation.Positions,
			Rotations = rigAnimation.Rotations,
			HipScale = a.HipScale,
			GroundOffset = a.GroundOffset,
			Notes = a.Notes
		};
	}

	public static RigAnimation InPlace(RigAnimation a)
	{
		RigAnimation rigAnimation = a.Clone();
		int hips = rigAnimation.Rig.Hips;
		Vector3 vector = rigAnimation.Positions[hips][^1] - rigAnimation.Positions[hips][0];
		for (int i = 0; i < rigAnimation.Frames; i++)
		{
			float num = ((rigAnimation.Frames > 1) ? ((float)i / (float)(rigAnimation.Frames - 1)) : 0f);
			rigAnimation.Positions[hips][i] -= new Vector3(vector.X * num, 0f, vector.Z * num);
		}
		int rootBone = rigAnimation.Rig.RootBone;
		for (int j = 0; j < rigAnimation.Frames; j++)
		{
			rigAnimation.Positions[rootBone][j] = rigAnimation.Rig.Bones[rootBone].Translation;
			rigAnimation.Rotations[rootBone][j] = rigAnimation.Rig.Bones[rootBone].Rotation;
		}
		return rigAnimation;
	}

	public static RigAnimation LoopBlend(RigAnimation a, float seconds)
	{
		if (seconds <= 0f || a.Frames < 3)
		{
			return a;
		}
		RigAnimation rigAnimation = a.Clone();
		int num = Math.Clamp((int)MathF.Round(seconds * a.Fps), 1, rigAnimation.Frames - 1);
		int hips = rigAnimation.Rig.Hips;
		for (int i = 0; i <= num; i++)
		{
			int num2 = rigAnimation.Frames - 1 - num + i;
			float num3 = Smooth((float)i / (float)num);
			for (int j = 0; j < rigAnimation.Rig.Bones.Length; j++)
			{
				rigAnimation.Rotations[j][num2] = AnimMath.Nlerp(rigAnimation.Rotations[j][num2], rigAnimation.Rotations[j][0], num3);
				if (j != hips)
				{
					rigAnimation.Positions[j][num2] = Vector3.Lerp(rigAnimation.Positions[j][num2], rigAnimation.Positions[j][0], num3);
				}
				else
				{
					rigAnimation.Positions[j][num2].Y = float.Lerp(rigAnimation.Positions[j][num2].Y, rigAnimation.Positions[j][0].Y, num3);
				}
			}
		}
		Continuity(rigAnimation);
		return rigAnimation;
	}

	private static float Smooth(float t)
	{
		t = Math.Clamp(t, 0f, 1f);
		return t * t * (3f - 2f * t);
	}

	public static RigAnimation Mirror(RigAnimation a)
	{
		CyberpunkRig rig = a.Rig;
		Pose[] array = rig.Rest(Pose.Identity);
		Vector3 value = array[rig.Names["RightUpLeg"]].Position - array[rig.Names["LeftUpLeg"]].Position;
		value.Y = 0f;
		value = ((value.LengthSquared() > 1E-12f) ? Vector3.Normalize(value) : Vector3.UnitX);
		Matrix4x4 reflect = Matrix4x4.CreateReflection(new Plane(value, 0f));
		RigAnimation rigAnimation = RigAnimation.Rest(rig, a.Fps, a.Frames);
		for (int i = 0; i < a.Frames; i++)
		{
			Pose[] array2 = a.World(i);
			Pose[] array3 = new Pose[rig.Bones.Length];
			RigBone[] bones = rig.Bones;
			foreach (RigBone rigBone in bones)
			{
				int num = Opposite(rigBone.Index);
				Quaternion rotation = Quaternion.Normalize(Reflected(array2[num].Rotation * Quaternion.Inverse(array[num].Rotation)) * array[rigBone.Index].Rotation);
				Vector3 position = Vector3.Transform(array2[num].Position, reflect);
				array3[rigBone.Index] = new Pose(position, rotation);
			}
			bones = rig.Bones;
			foreach (RigBone rigBone2 in bones)
			{
				Pose pose = ((rigBone2.Parent >= 0) ? array3[rigBone2.Parent] : Pose.Identity);
				Pose pose2 = new Pose(pose.InversePoint(array3[rigBone2.Index].Position), Quaternion.Normalize(Quaternion.Inverse(pose.Rotation) * array3[rigBone2.Index].Rotation));
				rigAnimation.Positions[rigBone2.Index][i] = ((rigBone2.Index == rig.Hips) ? pose2.Position : a.Positions[rigBone2.Index][i]);
				rigAnimation.Rotations[rigBone2.Index][i] = pose2.Rotation;
			}
		}
		Continuity(rigAnimation);
		return new RigAnimation
		{
			Rig = rig,
			Fps = a.Fps,
			Positions = rigAnimation.Positions,
			Rotations = rigAnimation.Rotations,
			HipScale = a.HipScale,
			GroundOffset = a.GroundOffset,
			Notes = a.Notes
		};
		int Opposite(int bone)
		{
			string name = rig.Bones[bone].Name;
			string key;
			if (name.StartsWith("Left", StringComparison.Ordinal))
			{
				key = "Right" + name.Substring(4);
			}
			else
			{
				key = (name.StartsWith("Right", StringComparison.Ordinal) ? ("Left" + name.Substring(5)) : name);
			}
			if (!rig.Names.TryGetValue(key, out var value2))
			{
				return bone;
			}
			return value2;
		}
		Quaternion Reflected(Quaternion q)
		{
			return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(reflect * Matrix4x4.CreateFromQuaternion(q) * reflect));
		}
	}

	public static RigAnimation ApplyKeys(RigAnimation a, IReadOnlyList<AnimKey> keys)
	{
		if (keys.Count == 0)
		{
			return a;
		}
		RigAnimation rigAnimation = a.Clone();
		foreach (IGrouping<string, AnimKey> item in from k in keys
			group k by k.Bone)
		{
			if (rigAnimation.Rig.Names.TryGetValue(item.Key, out var value))
			{
				AnimKey[] sorted = item.OrderBy((AnimKey k) => k.Time).ToArray();
				for (int num = 0; num < rigAnimation.Frames; num++)
				{
					float time = (float)num / rigAnimation.Fps;
					var (quaternion, vector) = Evaluate(sorted, time);
					rigAnimation.Rotations[value][num] = Quaternion.Normalize(rigAnimation.Rotations[value][num] * quaternion);
					rigAnimation.Positions[value][num] += vector;
				}
			}
		}
		Continuity(rigAnimation);
		return rigAnimation;
	}

	public static (Quaternion Rotation, Vector3 Move) Evaluate(IReadOnlyList<AnimKey> sorted, float time)
	{
		if (sorted.Count == 0)
		{
			return (Rotation: Quaternion.Identity, Move: Vector3.Zero);
		}
		if (time <= sorted[0].Time)
		{
			return (Rotation: AnimMath.FromEuler(sorted[0].Rotation), Move: sorted[0].Move);
		}
		if (time >= sorted[sorted.Count - 1].Time)
		{
			return (Rotation: AnimMath.FromEuler(sorted[sorted.Count - 1].Rotation), Move: sorted[sorted.Count - 1].Move);
		}
		int i;
		for (i = 0; i < sorted.Count - 2 && time >= sorted[i + 1].Time; i++)
		{
		}
		AnimKey animKey = sorted[i];
		AnimKey animKey2 = sorted[i + 1];
		float num = ((animKey2.Time > animKey.Time) ? Smooth((time - animKey.Time) / (animKey2.Time - animKey.Time)) : 1f);
		return (Rotation: AnimMath.Nlerp(AnimMath.FromEuler(animKey.Rotation), AnimMath.FromEuler(animKey2.Rotation), num), Move: Vector3.Lerp(animKey.Move, animKey2.Move, num));
	}

	public static void Continuity(RigAnimation a)
	{
		Quaternion[][] rotations = a.Rotations;
		foreach (Quaternion[] array in rotations)
		{
			for (int j = 1; j < array.Length; j++)
			{
				if (Quaternion.Dot(array[j - 1], array[j]) < 0f)
				{
					array[j] = -array[j];
				}
			}
		}
	}

	public static RigAnimation Apply(RigAnimation a, AnimSettings s, IReadOnlyList<AnimKey> keys)
	{
		RigAnimation a2 = Trim(a, s.TrimStart, s.TrimEnd);
		a2 = Retime(a2, s.Speed, s.Fps);
		if (s.InPlace)
		{
			a2 = InPlace(a2);
		}
		if (s.Loop)
		{
			a2 = LoopBlend(a2, s.LoopBlendSeconds);
		}
		if (s.Mirror)
		{
			a2 = Mirror(a2);
		}
		return ApplyKeys(a2, keys);
	}
}
