// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core.Puppets;

namespace NCWE.Core.Animation;

public static class AnimBuild
{
	public static RigAnimation Build(AnimAsset asset, AnimSource? source, AnimBody body, CancellationToken cancel = default(CancellationToken))
	{
		CyberpunkRig rig = CyberpunkRig.Load(body);
		AnimSettings animSettings = asset.Settings.Validated();
		RigAnimation a;
		if (asset.Kind == AnimSourceKind.Empty)
		{
			int frames = Math.Max(2, (int)MathF.Round(asset.EmptyDuration * animSettings.Fps) + 1);
			a = RigAnimation.Rest(rig, animSettings.Fps, frames);
		}
		else
		{
			if ((object)source == null)
			{
				throw new InvalidOperationException("The animation's source is not loaded.");
			}
			SourceClip clip = Clip(source, asset.SourceClip);
			if (AnimRetarget.IsGameRig(source.Skeleton))
			{
				a = AnimRetarget.FromRig(source.Skeleton, clip, rig);
			}
			else
			{
				Dictionary<string, string> mapping = Mapping(asset, source.Skeleton);
				a = AnimRetarget.Convert(source.Skeleton, clip, rig, mapping, new RetargetOptions
				{
					Ground = animSettings.Ground,
					HeadingDegrees = animSettings.HeadingDegrees,
					HipTravel = animSettings.HipTravel
				}, cancel);
			}
		}
		return AnimEdit.Apply(a, animSettings, asset.Keys);
	}

	public static SourceClip Clip(AnimSource source, string name)
	{
		if (source.Clips.Length == 0)
		{
			throw new InvalidDataException("The file holds no animation.");
		}
		object obj = source.Clips.FirstOrDefault((SourceClip c) => c.Name == name);
		if (obj == null)
		{
			if (name.Length != 0)
			{
				throw new InvalidDataException("The file has no clip named " + name + ".");
			}
			obj = source.Clips[0];
		}
		return (SourceClip)obj;
	}

	public static Dictionary<string, string> Mapping(AnimAsset asset, SourceSkeleton skeleton)
	{
		Dictionary<string, string> dictionary = BoneMapping.Auto(skeleton);
		Dictionary<string, string> mapping = asset.Mapping;
		if (mapping != null)
		{
			foreach (var (key, text3) in mapping)
			{
				if (text3.Length == 0)
				{
					dictionary.Remove(key);
				}
				else if (skeleton.ByName.ContainsKey(text3))
				{
					dictionary[key] = text3;
				}
			}
		}
		return dictionary;
	}

	public static PuppetClip ToPuppetClip(RigAnimation a, string name)
	{
		List<PuppetBoneAnimation> list = new List<PuppetBoneAnimation>();
		float step = ((a.Frames > 1) ? (1f / a.Fps) : 0f);
		int[] joints = a.Rig.Joints;
		foreach (int j in joints)
		{
			RigBone rigBone = a.Rig.Bones[j];
			PuppetTrack<Vector3> translation = new PuppetTrack<Vector3>(from f in Enumerable.Range(0, a.Frames)
				select new PuppetKey<Vector3>((float)f * step, a.Positions[j][f]));
			PuppetTrack<Quaternion> rotation = new PuppetTrack<Quaternion>(from f in Enumerable.Range(0, a.Frames)
				select new PuppetKey<Quaternion>((float)f * step, a.Rotations[j][f]));
			list.Add(new PuppetBoneAnimation(rigBone.Name, translation, rotation));
		}
		return new PuppetClip(name, "", a.Rig.DepotPath, a.Duration, list.ToArray());
	}
}
