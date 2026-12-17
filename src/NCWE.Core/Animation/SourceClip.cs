// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Animation;

public sealed record SourceClip(string Name, float Fps, int Frames, SourceTrack[] Tracks)
{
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

	public void Validate(SourceSkeleton skeleton)
	{
		bool flag = !float.IsFinite(Fps);
		if (!flag)
		{
			float fps = Fps;
			bool flag2 = ((fps < 1f || fps > 240f) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new InvalidDataException("A clip's rate must be 1 to 240 frames per second.");
		}
		int frames = Frames;
		if ((frames < 1 || frames > 360001) ? true : false)
		{
			throw new InvalidDataException("A clip needs 1 to 360,000 frames.");
		}
		HashSet<int> hashSet = new HashSet<int>();
		SourceTrack[] tracks = Tracks;
		foreach (SourceTrack sourceTrack in tracks)
		{
			if (sourceTrack.Bone < 0 || sourceTrack.Bone >= skeleton.Bones.Length || !hashSet.Add(sourceTrack.Bone))
			{
				throw new InvalidDataException("A clip has a track for an unknown or repeated bone.");
			}
			Vector3[] translation = sourceTrack.Translation;
			if (translation != null && (translation.Length != Frames || translation.Any((Vector3 v) => !float.IsFinite(v.X + v.Y + v.Z))))
			{
				throw new InvalidDataException("Bad translation keys on " + skeleton.Bones[sourceTrack.Bone].Name + ".");
			}
			Quaternion[] rotation = sourceTrack.Rotation;
			if (rotation != null && (rotation.Length != Frames || rotation.Any((Quaternion q) => !float.IsFinite(q.X + q.Y + q.Z + q.W) || q.LengthSquared() < 1E-12f)))
			{
				throw new InvalidDataException("Bad rotation keys on " + skeleton.Bones[sourceTrack.Bone].Name + ".");
			}
			Vector3[] scale = sourceTrack.Scale;
			if (scale != null && (scale.Length != Frames || scale.Any((Vector3 v) => !float.IsFinite(v.X + v.Y + v.Z))))
			{
				throw new InvalidDataException("Bad scale keys on " + skeleton.Bones[sourceTrack.Bone].Name + ".");
			}
		}
	}

	public Func<int, Matrix4x4> Local(SourceSkeleton skeleton, int frame)
	{
		SourceTrack?[] tracks = new SourceTrack[skeleton.Bones.Length];
		SourceTrack[] tracks2 = Tracks;
		foreach (SourceTrack sourceTrack in tracks2)
		{
			tracks[sourceTrack.Bone] = sourceTrack;
		}
		frame = Math.Clamp(frame, 0, Frames - 1);
		return (int num) =>
		{
			SourceTrack sourceTrack2 = tracks[num];
			if ((object)sourceTrack2 == null)
			{
				return skeleton.Bones[num].Rest;
			}
			Matrix4x4.Decompose(skeleton.Bones[num].Rest, out var scale, out var rotation, out var translation);
			Vector3[] translation2 = sourceTrack2.Translation;
			if (translation2 != null)
			{
				translation = translation2[frame];
			}
			Quaternion[] rotation2 = sourceTrack2.Rotation;
			if (rotation2 != null)
			{
				rotation = Quaternion.Normalize(rotation2[frame]);
			}
			Vector3[] scale2 = sourceTrack2.Scale;
			if (scale2 != null)
			{
				scale = scale2[frame];
			}
			return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(translation);
		};
	}
}
