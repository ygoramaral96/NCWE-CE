// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Numerics;
using System.Text;
using NCWE.Core.Animation;

namespace NCWE.Formats.Animation;

public static class AnimSourceFile
{
	private const string Magic = "NCWE-ANIMSOURCE-1";

	public static void Write(AnimSource source, Stream stream)
	{
		using BinaryWriter binaryWriter = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
		binaryWriter.Write("NCWE-ANIMSOURCE-1");
		binaryWriter.Write(source.File);
		binaryWriter.Write(source.Format);
		binaryWriter.Write(source.Notes.Length);
		string[] notes = source.Notes;
		foreach (string value in notes)
		{
			binaryWriter.Write(value);
		}
		binaryWriter.Write(source.Skeleton.Bones.Length);
		SourceBone[] bones = source.Skeleton.Bones;
		foreach (SourceBone sourceBone in bones)
		{
			binaryWriter.Write(sourceBone.Name);
			binaryWriter.Write(sourceBone.Parent);
			Matrix(binaryWriter, sourceBone.Rest);
		}
		binaryWriter.Write(source.Clips.Length);
		SourceClip[] clips = source.Clips;
		foreach (SourceClip sourceClip in clips)
		{
			binaryWriter.Write(sourceClip.Name);
			binaryWriter.Write(sourceClip.Fps);
			binaryWriter.Write(sourceClip.Frames);
			binaryWriter.Write(sourceClip.Tracks.Length);
			SourceTrack[] tracks = sourceClip.Tracks;
			foreach (SourceTrack sourceTrack in tracks)
			{
				binaryWriter.Write(sourceTrack.Bone);
				binaryWriter.Write((byte)(((sourceTrack.Translation != null) ? 1u : 0u) | (uint)((sourceTrack.Rotation != null) ? 2 : 0) | (uint)((sourceTrack.Scale != null) ? 4 : 0)));
				Vector3[] translation = sourceTrack.Translation;
				if (translation != null)
				{
					Vector3[] array = translation;
					foreach (Vector3 v in array)
					{
						Vector(binaryWriter, v);
					}
				}
				Quaternion[] rotation = sourceTrack.Rotation;
				if (rotation != null)
				{
					Quaternion[] array2 = rotation;
					for (int k = 0; k < array2.Length; k++)
					{
						Quaternion quaternion = array2[k];
						binaryWriter.Write(quaternion.X);
						binaryWriter.Write(quaternion.Y);
						binaryWriter.Write(quaternion.Z);
						binaryWriter.Write(quaternion.W);
					}
				}
				Vector3[] scale = sourceTrack.Scale;
				if (scale != null)
				{
					Vector3[] array = scale;
					foreach (Vector3 v2 in array)
					{
						Vector(binaryWriter, v2);
					}
				}
			}
		}
	}

	public static AnimSource Read(Stream stream)
	{
		using BinaryReader binaryReader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
		if (binaryReader.ReadString() != "NCWE-ANIMSOURCE-1")
		{
			throw new InvalidDataException("Not an animation source file.");
		}
		string file = binaryReader.ReadString();
		string format = binaryReader.ReadString();
		string[] array = new string[Count(binaryReader, 10000)];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = binaryReader.ReadString();
		}
		SourceBone[] array2 = new SourceBone[Count(binaryReader, 100000)];
		for (int j = 0; j < array2.Length; j++)
		{
			array2[j] = new SourceBone(binaryReader.ReadString(), binaryReader.ReadInt32(), Matrix(binaryReader));
		}
		SourceSkeleton skeleton = new SourceSkeleton(array2);
		SourceClip[] array3 = new SourceClip[Count(binaryReader, 10000)];
		for (int k = 0; k < array3.Length; k++)
		{
			string name = binaryReader.ReadString();
			float fps = binaryReader.ReadSingle();
			int num = binaryReader.ReadInt32();
			if ((num < 0 || num > 10000000) ? true : false)
			{
				throw new InvalidDataException("Bad frame count.");
			}
			SourceTrack[] array4 = new SourceTrack[Count(binaryReader, 100000)];
			for (int l = 0; l < array4.Length; l++)
			{
				int bone = binaryReader.ReadInt32();
				byte b = binaryReader.ReadByte();
				Vector3[] translation = (((b & 1) != 0) ? Vectors(binaryReader, num) : null);
				Quaternion[] array5 = null;
				if ((b & 2) != 0)
				{
					array5 = new Quaternion[num];
					for (int m = 0; m < num; m++)
					{
						array5[m] = new Quaternion(binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle());
					}
				}
				Vector3[] scale = (((b & 4) != 0) ? Vectors(binaryReader, num) : null);
				array4[l] = new SourceTrack(bone, translation, array5, scale);
			}
			array3[k] = new SourceClip(name, fps, num, array4);
		}
		return new AnimSource(file, format, skeleton, array3)
		{
			Notes = array
		};
	}

	private static int Count(BinaryReader r, int max)
	{
		int num = r.ReadInt32();
		if (num < 0 || num > max)
		{
			throw new InvalidDataException("Bad count.");
		}
		return num;
	}

	private static void Vector(BinaryWriter w, Vector3 v)
	{
		w.Write(v.X);
		w.Write(v.Y);
		w.Write(v.Z);
	}

	private static Vector3[] Vectors(BinaryReader r, int n)
	{
		Vector3[] array = new Vector3[n];
		for (int i = 0; i < n; i++)
		{
			array[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
		}
		return array;
	}

	private static void Matrix(BinaryWriter w, Matrix4x4 m)
	{
		for (int i = 0; i < 4; i++)
		{
			for (int j = 0; j < 4; j++)
			{
				w.Write(m[i, j]);
			}
		}
	}

	private static Matrix4x4 Matrix(BinaryReader r)
	{
		Matrix4x4 result = default;
		for (int i = 0; i < 4; i++)
		{
			for (int j = 0; j < 4; j++)
			{
				result[i, j] = r.ReadSingle();
			}
		}
		return result;
	}
}
