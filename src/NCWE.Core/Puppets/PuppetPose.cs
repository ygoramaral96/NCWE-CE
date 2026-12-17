// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Puppets;

public sealed class PuppetPose(PuppetSkeleton skeleton)
{
	private PuppetClip? _bound;

	private (int Index, PuppetBoneAnimation Channel)[] _channels = Array.Empty<(int, PuppetBoneAnimation)>();

	public PuppetSkeleton Skeleton { get; } = skeleton;

	public BonePose[] Local { get; } = new BonePose[skeleton.Bones.Length];

	public Matrix4x4[] World { get; } = new Matrix4x4[skeleton.Bones.Length];

	public Matrix4x4[] Skin { get; } = new Matrix4x4[skeleton.Bones.Length];

	public void Sample(PuppetClip? clip, float time, bool rootMotion = true)
	{
		if (!float.IsFinite(time))
		{
			throw new ArgumentOutOfRangeException("time");
		}
		if ((object)_bound != clip)
		{
			(int, PuppetBoneAnimation)[] array = clip?.Channels.Where((PuppetBoneAnimation c) => Skeleton.ByName.ContainsKey(c.Bone)).Select((PuppetBoneAnimation c) => (Skeleton.ByName[c.Bone], c: c)).ToArray() ?? Array.Empty<(int, PuppetBoneAnimation)>();
			if ((object)clip != null && (!float.IsFinite(clip.Duration) || clip.Duration < 0f || array.Length == 0))
			{
				throw new InvalidDataException("Animation is incompatible with the puppet skeleton.");
			}
			_channels = array;
			_bound = clip;
		}
		for (int num = 0; num < Local.Length; num++)
		{
			Local[num] = Skeleton.Bones[num].Rest;
		}
		time = Math.Clamp(time, 0f, clip?.Duration ?? 0f);
		(int, PuppetBoneAnimation)[] channels = _channels;
		for (int num2 = 0; num2 < channels.Length; num2++)
		{
			var (num3, puppetBoneAnimation) = channels[num2];
			if (rootMotion || Skeleton.Bones[num3].Parent >= 0)
			{
				BonePose bonePose = Local[num3];
				BonePose[] local = Local;
				PuppetTrack<Vector3> translation = puppetBoneAnimation.Translation;
				Vector3 translation2 = ((translation != null) ? SampleVector(translation, time) : bonePose.Translation);
				PuppetTrack<Quaternion> rotation = puppetBoneAnimation.Rotation;
				Quaternion rotation2 = ((rotation != null) ? SampleRotation(rotation, time) : bonePose.Rotation);
				PuppetTrack<Vector3> scale = puppetBoneAnimation.Scale;
				local[num3] = new BonePose(translation2, rotation2, (scale != null) ? SampleVector(scale, time) : bonePose.Scale);
			}
		}
		for (int num4 = 0; num4 < Local.Length; num4++)
		{
			int parent = Skeleton.Bones[num4].Parent;
			World[num4] = Local[num4].Matrix * ((parent < 0) ? Matrix4x4.Identity : World[parent]);
			Skin[num4] = Skeleton.InverseBind[num4] * World[num4];
		}
	}

	private static Vector3 SampleVector(PuppetTrack<Vector3> track, float time)
	{
		var (value, value2, amount) = track.Segment(time);
		return Vector3.Lerp(value, value2, amount);
	}

	private static Quaternion SampleRotation(PuppetTrack<Quaternion> track, float time)
	{
		var (value, value2, amount) = track.Segment(time);
		return Quaternion.Normalize(Quaternion.Slerp(Quaternion.Normalize(value), Quaternion.Normalize(value2), amount));
	}
}
