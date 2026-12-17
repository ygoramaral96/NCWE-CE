// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NCWE.Core.Puppets;

namespace NCWE.Core.Animation;

public sealed class RigPoseBinder
{
	private readonly int[] _toPuppet;

	private readonly Vector3[] _p;

	private readonly Quaternion[] _q;

	private Vector3[]? _mixP;

	private Vector3[]? _sampleP;

	private Vector3[]? _accP;

	private Quaternion[]? _mixQ;

	private Quaternion[]? _sampleQ;

	private Quaternion[]? _accQ;

	public CyberpunkRig Rig { get; }

	public PuppetSkeleton Skeleton { get; }

	public RigPoseBinder(PuppetSkeleton skeleton, CyberpunkRig rig)
	{
		Skeleton = skeleton;
		Rig = rig;
		_toPuppet = rig.Bones.Select((RigBone b) => (!skeleton.ByName.TryGetValue(b.Name, out var value)) ? (-1) : value).ToArray();
		_p = new Vector3[rig.Bones.Length];
		_q = new Quaternion[rig.Bones.Length];
	}

	public void Apply(PuppetPose pose, RigAnimation animation, float time, bool rootMotion = false)
	{
		animation.Sample(time, _p, _q);
		Apply(pose, _p, _q, rootMotion);
	}

	public void Apply(PuppetPose pose, IReadOnlyList<(RigAnimation Animation, float Time, float Weight)> mix, bool rootMotion = false)
	{
		int num = Rig.Bones.Length;
		Vector3[] array = _mixP ?? (_mixP = new Vector3[num]);
		Quaternion[] array2 = _mixQ ?? (_mixQ = new Quaternion[num]);
		float num2 = 0f;
		for (int i = 0; i < mix.Count; i++)
		{
			num2 += mix[i].Weight;
		}
		for (int j = 0; j < num; j++)
		{
			array[j] = Rig.Bones[j].Translation;
			array2[j] = Rig.Bones[j].Rotation;
		}
		if (num2 > 1E-06f)
		{
			Vector3[] array3 = _sampleP ?? (_sampleP = new Vector3[num]);
			Quaternion[] array4 = _sampleQ ?? (_sampleQ = new Quaternion[num]);
			Vector3[] array5 = _accP ?? (_accP = new Vector3[num]);
			Quaternion[] array6 = _accQ ?? (_accQ = new Quaternion[num]);
			Array.Clear(array5);
			Array.Clear(array6);
			for (int k = 0; k < mix.Count; k++)
			{
				var (rigAnimation, time, num3) = mix[k];
				rigAnimation.Sample(time, array3, array4);
				for (int l = 0; l < Rig.Bones.Length; l++)
				{
					array5[l] += array3[l] * num3;
					Quaternion quaternion = array4[l];
					if (array6[l] != default(Quaternion) && Quaternion.Dot(array6[l], quaternion) < 0f)
					{
						quaternion = -quaternion;
					}
					array6[l] += quaternion * num3;
				}
			}
			float num4 = Math.Max(0f, 1f - num2);
			float num5 = 1f / Math.Max(1f, num2);
			for (int m = 0; m < Rig.Bones.Length; m++)
			{
				array[m] = array5[m] * num5 + Rig.Bones[m].Translation * num4;
				Quaternion quaternion2 = array6[m] * num5;
				Quaternion quaternion3 = Rig.Bones[m].Rotation;
				if (Quaternion.Dot(quaternion2, quaternion3) < 0f)
				{
					quaternion3 = -quaternion3;
				}
				quaternion2 += quaternion3 * num4;
				array2[m] = ((quaternion2.LengthSquared() > 1E-12f) ? Quaternion.Normalize(quaternion2) : Rig.Bones[m].Rotation);
			}
		}
		Apply(pose, array, array2, rootMotion);
	}

	public void Apply(PuppetPose pose, ReadOnlySpan<Vector3> positions, ReadOnlySpan<Quaternion> rotations, bool rootMotion = false)
	{
		PuppetBone[] bones = Skeleton.Bones;
		for (int i = 0; i < bones.Length; i++)
		{
			pose.Local[i] = bones[i].Rest;
		}
		int rootBone = Rig.RootBone;
		for (int j = 0; j < _toPuppet.Length; j++)
		{
			int num = _toPuppet[j];
			if (num >= 0 && (Rig.IsJoint(j) || j == rootBone) && (rootMotion || j != rootBone))
			{
				pose.Local[num] = new BonePose(positions[j], Quaternion.Normalize(rotations[j]), bones[num].Rest.Scale);
			}
		}
		for (int k = 0; k < bones.Length; k++)
		{
			int parent = bones[k].Parent;
			pose.World[k] = pose.Local[k].Matrix * ((parent < 0) ? Matrix4x4.Identity : pose.World[parent]);
			pose.Skin[k] = Skeleton.InverseBind[k] * pose.World[k];
		}
	}

	public Vector3? JointPosition(PuppetPose pose, int rigNode)
	{
		int num = _toPuppet[rigNode];
		if (num < 0)
		{
			return null;
		}
		return pose.World[num].Translation;
	}

	public int PuppetBone(int rigNode)
	{
		return _toPuppet[rigNode];
	}
}
