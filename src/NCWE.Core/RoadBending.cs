// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public static class RoadBending
{
	public enum Axis
	{
		X,
		Y
	}

	private static readonly Vector4 AsphaltColor = new Vector4(0.11f, 0.11f, 0.12f, 1f);

	public static Axis AxisOf(string path)
	{
		if (!Path.GetFileName(path).StartsWith("br_", StringComparison.OrdinalIgnoreCase))
		{
			return Axis.X;
		}
		return Axis.Y;
	}

	public static bool IsRoadPiece(string meshPath)
	{
		string fileName = Path.GetFileName(meshPath);
		if (fileName.Contains("rt_sidewalk", StringComparison.OrdinalIgnoreCase) || fileName.Contains("railtrack", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		if (!fileName.StartsWith("br_", StringComparison.OrdinalIgnoreCase))
		{
			return meshPath.Contains("street\\tool\\rt_", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static float Length(MeshAsset template, Axis axis)
	{
		if (axis != Axis.X)
		{
			return template.Bounds.Size.Z;
		}
		return template.Bounds.Size.X;
	}

	public static float HalfWidth(MeshAsset template, Axis axis)
	{
		if (axis != Axis.X)
		{
			return MathF.Max(MathF.Abs(template.Bounds.Min.X), MathF.Abs(template.Bounds.Max.X));
		}
		return MathF.Max(MathF.Abs(template.Bounds.Min.Z), MathF.Abs(template.Bounds.Max.Z));
	}

	public static MeshAsset Deform(MeshAsset template, IReadOnlyList<Matrix4x4> frames, string resourcePath, Axis axis)
	{
		if (axis == Axis.X)
		{
			return Deform(template, frames, resourcePath);
		}
		if (frames.Count == 0)
		{
			throw new ArgumentException("A bended node needs deformation frames.", "frames");
		}
		float num = 0f - template.Bounds.Max.Z;
		float num2 = Math.Max(0.0001f, template.Bounds.Size.Z);
		MeshPart[] array = new MeshPart[template.Parts.Length];
		for (int i = 0; i < array.Length; i++)
		{
			MeshPart meshPart = template.Parts[i];
			MeshVertex[] array2 = GeometryArrays.Allocate<MeshVertex>(meshPart.Vertices.Length);
			for (int j = 0; j < array2.Length; j++)
			{
				MeshVertex meshVertex = meshPart.Vertices[j];
				Vector3 vector = Coordinates.ViewToGame(meshVertex.Position);
				Vector3 vector2 = Coordinates.ViewToGame(meshVertex.Normal);
				Matrix4x4 m = FrameAt(frames, (vector.Y - num) / num2);
				Vector3 p = Row(m, 0) * vector.X + Row(m, 2) * vector.Z + m.Translation;
				Vector3 p2 = Row(m, 0) * vector2.X + Row(m, 1) * vector2.Y + Row(m, 2) * vector2.Z;
				array2[j] = new MeshVertex(Coordinates.GameToView(p), SafeNormalize(Coordinates.GameToView(p2)));
			}
			array[i] = meshPart with
			{
				Vertices = array2
			};
		}
		return new MeshAsset(resourcePath, template.SourceHash + "+bended", array, Bounds3.From(array.SelectMany((MeshPart part) => part.Vertices.Select((MeshVertex v) => v.Position))), template.SourceArchive, 0.0)
		{
			AppearanceColors = Asphalt(template),
			PartTextures = template.PartTextures
		};
	}

	public static MeshAsset Deform(MeshAsset template, IReadOnlyList<Matrix4x4> frames, string resourcePath)
	{
		if (frames.Count == 0)
		{
			throw new ArgumentException("A bended node needs deformation frames.", "frames");
		}
		float x = template.Bounds.Min.X;
		float num = Math.Max(0.0001f, template.Bounds.Max.X - x);
		MeshPart[] array = new MeshPart[template.Parts.Length];
		for (int i = 0; i < array.Length; i++)
		{
			MeshPart meshPart = template.Parts[i];
			MeshVertex[] array2 = GeometryArrays.Allocate<MeshVertex>(meshPart.Vertices.Length);
			for (int j = 0; j < array2.Length; j++)
			{
				MeshVertex meshVertex = meshPart.Vertices[j];
				Matrix4x4 m = FrameAt(frames, (meshVertex.Position.X - x) / num);
				float num2 = 0f - meshVertex.Position.Z;
				float y = meshVertex.Position.Y;
				Vector3 p = Row(m, 0) * (0f - num2) + Row(m, 2) * y + m.Translation;
				Vector3 p2 = Row(m, 1) * meshVertex.Normal.X + Row(m, 0) * meshVertex.Normal.Z + Row(m, 2) * meshVertex.Normal.Y;
				array2[j] = new MeshVertex(Coordinates.GameToView(p), SafeNormalize(Coordinates.GameToView(p2)));
			}
			array[i] = meshPart with
			{
				Vertices = array2
			};
		}
		return new MeshAsset(resourcePath, template.SourceHash + "+bended", array, Bounds3.From(array.SelectMany((MeshPart part) => part.Vertices.Select((MeshVertex v) => v.Position))), template.SourceArchive, 0.0)
		{
			AppearanceColors = Asphalt(template),
			PartTextures = template.PartTextures
		};
	}

	private static IReadOnlyDictionary<string, Vector4[]> Asphalt(MeshAsset template)
	{
		IReadOnlyDictionary<string, Vector4[]> appearanceColors = template.AppearanceColors;
		if (appearanceColors == null || appearanceColors.Count == 0)
		{
			return new Dictionary<string, Vector4[]> { ["default"] = Enumerable.Repeat(AsphaltColor, template.Parts.Length).ToArray() };
		}
		return appearanceColors.ToDictionary((KeyValuePair<string, Vector4[]> e) => e.Key, (KeyValuePair<string, Vector4[]> e) => e.Value.Select((Vector4 c) => (!(c.W > 0f)) ? AsphaltColor : c).ToArray());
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

	public static string? TemplateFileName(string generatedPath)
	{
		string fileName = Path.GetFileName(generatedPath);
		if (fileName.Length <= 12 || !fileName.StartsWith("br_", StringComparison.OrdinalIgnoreCase) || fileName[11] != '_')
		{
			return null;
		}
		return fileName.Substring(12);
	}
}
