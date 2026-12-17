// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public static class CableBending
{
	public const string NodeType = "worldCableMeshNode";

	public static bool IsCable(string meshPath)
	{
		return meshPath.Contains("\\cables\\bended_cables\\", StringComparison.OrdinalIgnoreCase);
	}

	public static float RadiusOf(string meshPath)
	{
		string[] array = Path.GetFileNameWithoutExtension(meshPath).Split('_');
		foreach (string text in array)
		{
			bool flag = text.Length > 1;
			if (flag)
			{
				char c = text[0];
				bool flag2 = ((c == 'R' || c == 'r') ? true : false);
				flag = flag2;
			}
			if (flag && int.TryParse(text.AsSpan(1), out var result))
			{
				return result;
			}
		}
		return 0f;
	}

	public static ImmutableArray<Matrix4x4> Frames(IReadOnlyList<Matrix4x4> along)
	{
		ImmutableArray<Matrix4x4>.Builder builder = ImmutableArray.CreateBuilder<Matrix4x4>(along.Count);
		foreach (Matrix4x4 item in along)
		{
			builder.Add(new Matrix4x4(0f - item.M21, 0f - item.M22, 0f - item.M23, 0f, 0f - item.M31, 0f - item.M32, 0f - item.M33, 0f, 0f - item.M11, 0f - item.M12, 0f - item.M13, 0f, item.M41, item.M42, item.M43, 1f));
		}
		return builder.MoveToImmutable();
	}

	public static MeshAsset Deform(MeshAsset template, IReadOnlyList<Matrix4x4> frames, string resourcePath, float thickness = 1f)
	{
		if (frames.Count == 0)
		{
			throw new ArgumentException("A cable needs deformation frames.", "frames");
		}
		float x = template.Bounds.Max.X;
		float num = Math.Max(0.0001f, template.Bounds.Size.X);
		MeshPart[] array = new MeshPart[template.Parts.Length];
		for (int i = 0; i < array.Length; i++)
		{
			MeshPart meshPart = template.Parts[i];
			MeshVertex[] array2 = GeometryArrays.Allocate<MeshVertex>(meshPart.Vertices.Length);
			for (int j = 0; j < array2.Length; j++)
			{
				MeshVertex meshVertex = meshPart.Vertices[j];
				Matrix4x4 m = FrameAt(frames, (x - meshVertex.Position.X) / num);
				Vector3 vector = Row(m, 0);
				Vector3 vector2 = Row(m, 1);
				Vector3 vector3 = Row(m, 2);
				Vector3 p = m.Translation + (vector2 * meshVertex.Position.Y - vector3 * meshVertex.Position.Z) * thickness;
				Vector3 p2 = vector2 * meshVertex.Normal.Y - vector3 * meshVertex.Normal.Z - vector * meshVertex.Normal.X;
				array2[j] = new MeshVertex(Coordinates.GameToView(p), SafeNormalize(Coordinates.GameToView(p2)));
			}
			array[i] = meshPart with
			{
				Vertices = array2
			};
		}
		return new MeshAsset(resourcePath, template.SourceHash + "+cable", array, Bounds3.From(array.SelectMany((MeshPart part) => part.Vertices.Select((MeshVertex v) => v.Position))), template.SourceArchive, 0.0)
		{
			AppearanceColors = template.AppearanceColors,
			PartTextures = template.PartTextures
		};
	}

	private static Matrix4x4 FrameAt(IReadOnlyList<Matrix4x4> frames, float t)
	{
		if (frames.Count == 1)
		{
			return frames[0];
		}
		float num = Math.Clamp(t, 0f, 1f) * (float)(frames.Count - 1);
		int num2 = Math.Min((int)num, frames.Count - 2);
		return Matrix4x4.Lerp(frames[num2], frames[num2 + 1], num - (float)num2);
	}

	private static Vector3 Row(Matrix4x4 m, int row)
	{
		return row switch
		{
			0 => new Vector3(m.M11, m.M12, m.M13), 
			1 => new Vector3(m.M21, m.M22, m.M23), 
			_ => new Vector3(m.M31, m.M32, m.M33), 
		};
	}

	private static Vector3 SafeNormalize(Vector3 v)
	{
		if (!(v.LengthSquared() > 1E-12f))
		{
			return Vector3.UnitY;
		}
		return Vector3.Normalize(v);
	}
}
