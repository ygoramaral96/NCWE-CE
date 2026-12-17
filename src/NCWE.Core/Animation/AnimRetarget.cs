// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace NCWE.Core.Animation;

public static class AnimRetarget
{
	public static RigAnimation Convert(SourceSkeleton skeleton, SourceClip clip, CyberpunkRig rig, IReadOnlyDictionary<string, string> mapping, RetargetOptions? options = null, CancellationToken cancel = default(CancellationToken))
	{
		if ((object)options == null)
		{
			options = new RetargetOptions();
		}
		clip.Validate(skeleton);
		string[] array = BoneMapping.Missing(mapping, skeleton);
		if (array.Length != 0)
		{
			throw new InvalidDataException("The mapping has no source bone for: " + string.Join(", ", array) + ".");
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		foreach (var (key, key2) in mapping)
		{
			if (rig.Names.TryGetValue(key, out var value) && rig.IsJoint(value) && skeleton.ByName.TryGetValue(key2, out var value2))
			{
				dictionary[value] = value2;
			}
		}
		Matrix4x4[] array2 = skeleton.RestWorld();
		Matrix4x4 align = Alignment(skeleton, array2, rig, dictionary, options.HeadingDegrees);
		Matrix4x4[] array3 = array2.Select(Aligned).ToArray();
		Quaternion[] array4 = array3.Select(AnimMath.Rotation).ToArray();
		Pose[] target = rig.Rest(Pose.Identity);
		Quaternion[] array5 = Enumerable.Repeat(Quaternion.Identity, rig.Bones.Length).ToArray();
		RigBone[] bones = rig.Bones;
		foreach (RigBone rigBone in bones)
		{
			Quaternion quaternion = ((rigBone.Parent >= 0) ? array5[rigBone.Parent] : Quaternion.Identity);
			if (dictionary.TryGetValue(rigBone.Index, out var value3) && BoneMapping.PrimaryChild.TryGetValue(rigBone.Name, out string value4) && rig.Names.TryGetValue(value4, out var value5) && dictionary.TryGetValue(value5, out var value6))
			{
				Vector3 vector = target[value5].Position - target[rigBone.Index].Position;
				Vector3 to = AnimMath.Position(array3[value6]) - AnimMath.Position(array3[value3]);
				if (vector.LengthSquared() > 1E-12f && to.LengthSquared() > 1E-12f)
				{
					quaternion = AnimMath.Between(vector, to);
				}
			}
			array5[rigBone.Index] = quaternion;
		}
		int hips = rig.Hips;
		int num = dictionary[hips];
		int num2 = rig.Names["LeftFoot"];
		int num3 = rig.Names["RightFoot"];
		float num4 = target[hips].Position.Y - MathF.Min(target[num2].Position.Y, target[num3].Position.Y);
		float num5 = AnimMath.Position(array3[num]).Y - MathF.Min(AnimMath.Position(array3[dictionary[num2]]).Y, AnimMath.Position(array3[dictionary[num3]]).Y);
		float num6 = ((num5 > 1E-05f) ? (num4 / num5) : 1f);
		List<string> list = new List<string>();
		bool flag = !float.IsFinite(num6);
		if (!flag)
		{
			bool flag2 = ((num6 < 0.001f || num6 > 1000f) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new InvalidDataException("The source's legs could not be measured: check the mapping of the hips and feet.");
		}
		if ((num6 < 0.5f || num6 > 2f) ? true : false)
		{
			list.Add($"The source's hips are {1f / num6:0.##} times the game's height: its travel is scaled to the game rig.");
		}
		int frames = clip.Frames;
		Vector3[][] array6 = rig.Bones.Select((RigBone _) => new Vector3[frames]).ToArray();
		Quaternion[][] array7 = rig.Bones.Select((RigBone _) => new Quaternion[frames]).ToArray();
		int[] source = new int[4]
		{
			rig.Names["LeftHeel"],
			rig.Names["RightHeel"],
			rig.Names["LeftToeBase"],
			rig.Names["RightToeBase"]
		};
		float num7 = float.PositiveInfinity;
		Vector3 vector2 = AnimMath.Position(array3[num]);
		for (int num8 = 0; num8 < frames; num8++)
		{
			cancel.ThrowIfCancellationRequested();
			Matrix4x4[] array8 = skeleton.World(clip.Local(skeleton, num8));
			Pose[] worlds = new Pose[rig.Bones.Length];
			bones = rig.Bones;
			foreach (RigBone rigBone2 in bones)
			{
				Pose pose = ((rigBone2.Parent >= 0) ? worlds[rigBone2.Parent] : Pose.Identity);
				Vector3 vector3 = rigBone2.Translation;
				Quaternion quaternion2 = rigBone2.Rotation;
				if (dictionary.TryGetValue(rigBone2.Index, out var value7))
				{
					Matrix4x4 m = Aligned(array8[value7]);
					Quaternion quaternion3 = AnimMath.Rotation(m) * Quaternion.Inverse(array4[value7]);
					quaternion2 = Quaternion.Normalize(Quaternion.Inverse(pose.Rotation) * quaternion3 * array5[rigBone2.Index] * target[rigBone2.Index].Rotation);
					if (rigBone2.Index == hips && options.HipTravel)
					{
						Vector3 vector4 = AnimMath.Position(m) - vector2;
						vector3 = pose.InversePoint(target[hips].Position + vector4 * num6);
					}
				}
				if (num8 > 0 && Quaternion.Dot(array7[rigBone2.Index][num8 - 1], quaternion2) < 0f)
				{
					quaternion2 = -quaternion2;
				}
				array6[rigBone2.Index][num8] = vector3;
				array7[rigBone2.Index][num8] = quaternion2;
				worlds[rigBone2.Index] = pose.Compose(new Pose(vector3, quaternion2));
			}
			num7 = MathF.Min(num7, source.Min((int num12) => worlds[num12].Position.Y));
		}
		float num9 = source.Min((int num12) => target[num12].Position.Y);
		float num10 = ((options.Ground && float.IsFinite(num7)) ? (num7 - num9) : 0f);
		if (num10 != 0f)
		{
			Pose pose2 = ((rig.Bones[hips].Parent >= 0) ? rig.Rest(Pose.Identity)[rig.Bones[hips].Parent] : Pose.Identity);
			Vector3 vector5 = Vector3.Transform(new Vector3(0f, 0f - num10, 0f), Quaternion.Inverse(pose2.Rotation));
			for (int num11 = 0; num11 < frames; num11++)
			{
				array6[hips][num11] += vector5;
			}
		}
		if (dictionary.Count < 30)
		{
			list.Add($"{dictionary.Count} of the game's 71 joints are driven: the others keep their rest pose.");
		}
		return new RigAnimation
		{
			Rig = rig,
			Fps = clip.Fps,
			Positions = array6,
			Rotations = array7,
			HipScale = num6,
			GroundOffset = num10,
			Notes = list.ToArray()
		};
		Matrix4x4 Aligned(Matrix4x4 world)
		{
			return world * align;
		}
	}

	public static Matrix4x4 Alignment(SourceSkeleton skeleton, Matrix4x4[] restWorld, CyberpunkRig rig, IReadOnlyDictionary<int, int> map, float headingDegrees)
	{
		Pose[] target = rig.Rest(Pose.Identity);
		Vector3 v = P("Head") - P("Hips");
		if (v.LengthSquared() < 1E-12f)
		{
			return Matrix4x4.Identity;
		}
		Quaternion quaternion = AnimMath.Between(Snap(v), Vector3.UnitY);
		Vector3 value = Vector3.Transform(Side(P), quaternion);
		value.Y = 0f;
		Vector3 value2 = Side((string j) => target[rig.Names[j]].Position);
		value2.Y = 0f;
		float num = 0f;
		if (value.LengthSquared() > 1E-12f && value2.LengthSquared() > 1E-12f)
		{
			value = Vector3.Normalize(value);
			value2 = Vector3.Normalize(value2);
			num = MathF.Atan2(Vector3.Cross(value, value2).Y, Vector3.Dot(value, value2));
		}
		return Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, num + headingDegrees * (float)Math.PI / 180f) * quaternion));
		Vector3 P(string joint)
		{
			return AnimMath.Position(restWorld[map[rig.Names[joint]]]);
		}
		static Vector3 Side(Func<string, Vector3> at)
		{
			return at("RightUpLeg") - at("LeftUpLeg");
		}
	}

	public static Vector3[][]? SourcePoses(SourceSkeleton skeleton, SourceClip clip, CyberpunkRig rig, IReadOnlyDictionary<string, string> mapping, float headingDegrees, float hipScale, Vector3 offset, bool inPlace = false, CancellationToken cancel = default(CancellationToken))
	{
		if (BoneMapping.Missing(mapping, skeleton).Length != 0)
		{
			return null;
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		foreach (var (key, key2) in mapping)
		{
			if (rig.Names.TryGetValue(key, out var value) && rig.IsJoint(value) && skeleton.ByName.TryGetValue(key2, out var value2))
			{
				dictionary[value] = value2;
			}
		}
		Matrix4x4[] array = skeleton.RestWorld();
		Matrix4x4 matrix4x = Alignment(skeleton, array, rig, dictionary, headingDegrees);
		int num = dictionary[rig.Hips];
		Vector3 vector = AnimMath.Position(array[num] * matrix4x);
		Vector3 vector2 = rig.Rest(Pose.Identity)[rig.Hips].Position + offset;
		Vector3[][] array2 = new Vector3[clip.Frames][];
		for (int i = 0; i < clip.Frames; i++)
		{
			cancel.ThrowIfCancellationRequested();
			Matrix4x4[] array3 = skeleton.World(clip.Local(skeleton, i));
			Vector3[] array4 = (array2[i] = new Vector3[array3.Length]);
			Vector3 vector3 = AnimMath.Position(array3[num] * matrix4x) - vector;
			Vector3 vector4 = (inPlace ? new Vector3(vector3.X, 0f, vector3.Z) : Vector3.Zero);
			for (int j = 0; j < array3.Length; j++)
			{
				array4[j] = vector2 + (AnimMath.Position(array3[j] * matrix4x) - vector - vector4) * hipScale;
			}
		}
		return array2;
	}

	private static Vector3 Snap(Vector3 v)
	{
		Vector3 vector = Vector3.Abs(v);
		if (vector.X >= vector.Y && vector.X >= vector.Z)
		{
			return new Vector3(MathF.Sign(v.X), 0f, 0f);
		}
		if (vector.Y >= vector.Z)
		{
			return new Vector3(0f, MathF.Sign(v.Y), 0f);
		}
		return new Vector3(0f, 0f, MathF.Sign(v.Z));
	}

	public static RigAnimation FromRig(SourceSkeleton skeleton, SourceClip clip, CyberpunkRig rig)
	{
		clip.Validate(skeleton);
		int frames = clip.Frames;
		Vector3[][] array = rig.Bones.Select((RigBone b) => Enumerable.Repeat(b.Translation, frames).ToArray()).ToArray();
		Quaternion[][] array2 = rig.Bones.Select((RigBone b) => Enumerable.Repeat(b.Rotation, frames).ToArray()).ToArray();
		Dictionary<int, SourceTrack> dictionary = clip.Tracks.ToDictionary((SourceTrack t) => t.Bone);
		RigBone[] bones = rig.Bones;
		foreach (RigBone rigBone in bones)
		{
			if (!skeleton.ByName.TryGetValue(rigBone.Name, out var value) || !dictionary.TryGetValue(value, out var value2))
			{
				continue;
			}
			Matrix4x4.Decompose(skeleton.Bones[value].Rest, out var scale, out var rotation, out var translation);
			float num2;
			if (!(translation.Length() > 1E-06f))
			{
				num2 = 1f;
			}
			else
			{
				scale = rigBone.Translation;
				num2 = scale.Length() / translation.Length();
			}
			float num3 = num2;
			for (int num4 = 0; num4 < frames; num4++)
			{
				Vector3[] translation2 = value2.Translation;
				if (translation2 != null)
				{
					array[rigBone.Index][num4] = rigBone.Translation + (translation2[num4] - translation) * num3;
				}
				Quaternion[] rotation2 = value2.Rotation;
				if (rotation2 != null)
				{
					array2[rigBone.Index][num4] = Quaternion.Normalize(rigBone.Rotation * Quaternion.Inverse(rotation) * rotation2[num4]);
				}
			}
		}
		return new RigAnimation
		{
			Rig = rig,
			Fps = clip.Fps,
			Positions = array,
			Rotations = array2
		};
	}

	public static bool IsGameRig(SourceSkeleton skeleton)
	{
		CyberpunkRig rig = CyberpunkRig.Load(AnimBody.Male);
		return rig.Joints.Count((int j) => skeleton.ByName.ContainsKey(rig.Bones[j].Name)) >= 60;
	}
}
