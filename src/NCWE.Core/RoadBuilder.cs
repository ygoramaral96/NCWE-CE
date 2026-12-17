// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public static class RoadBuilder
{
	public const float FrameSpacing = 2.5f;

	public static ImmutableArray<RoadSegment> Build(RoadDefinition road, float templateLength, int frameCount = 0, IReadOnlyList<(float From, float To)>? gaps = null)
	{
		if (!(templateLength > 0.1f))
		{
			throw new ArgumentOutOfRangeException("templateLength");
		}
		Vector3[] line = RoadSpline.Sample(road.Points);
		float[] arc = new float[line.Length];
		for (int i = 1; i < line.Length; i++)
		{
			arc[i] = arc[i - 1] + Vector3.Distance(line[i - 1], line[i]);
		}
		float num = arc[^1];
		if (num < 0.5f)
		{
			return ImmutableArray<RoadSegment>.Empty;
		}
		float bank = (road.IsCable ? 0f : (road.Banking * (float)Math.PI / 180f));
		ImmutableArray<RoadSegment>.Builder builder = ImmutableArray.CreateBuilder<RoadSegment>();
		foreach (var item2 in Spans(num, gaps))
		{
			float item = item2.From;
			float num2 = item2.To - item;
			if (!(num2 < 0.5f))
			{
				int num3 = Math.Max(1, (int)MathF.Round(num2 / templateLength));
				float num4 = num2 / (float)num3;
				int frames = ((frameCount >= 2) ? frameCount : Math.Max(2, (int)MathF.Ceiling(num4 / 2.5f) + 1));
				for (int j = 0; j < num3; j++)
				{
					builder.Add(Segment(builder.Count, item + (float)j * num4, num4, frames));
				}
			}
		}
		return builder.ToImmutable();
		RoadSegment Segment(int index, float from, float length, int num5)
		{
			Vector3 vector = At(line, arc, from);
			ImmutableArray<Matrix4x4>.Builder builder2 = ImmutableArray.CreateBuilder<Matrix4x4>(num5);
			for (int k = 0; k < num5; k++)
			{
				float s = from + length * (float)k / (float)(num5 - 1);
				Vector3 vector2 = At(line, arc, s);
				Vector3 vector3 = Tangent(line, arc, s);
				Vector3 value = Vector3.UnitZ - Vector3.Dot(Vector3.UnitZ, vector3) * vector3;
				value = ((value.LengthSquared() < 1E-06f) ? Vector3.UnitX : Vector3.Normalize(value));
				if (bank != 0f)
				{
					value = Vector3.Normalize(Vector3.Transform(value, Quaternion.CreateFromAxisAngle(vector3, bank)));
				}
				Vector3 vector4 = Vector3.Normalize(Vector3.Cross(vector3, value));
				Vector3 vector5 = vector2 - vector;
				builder2.Add(new Matrix4x4(vector4.X, vector4.Y, vector4.Z, 0f, vector3.X, vector3.Y, vector3.Z, 0f, value.X, value.Y, value.Z, 1f, vector5.X, vector5.Y, vector5.Z, 1f));
			}
			return new RoadSegment(index, vector, builder2.MoveToImmutable(), length);
		}
	}

	private static List<(float From, float To)> Spans(float total, IReadOnlyList<(float From, float To)>? gaps)
	{
		List<(float, float)> list = new List<(float, float)>();
		float num = 0f;
		foreach (var (num2, y) in from g in gaps ?? Array.Empty<(float, float)>()
			where g.To > 0f && g.From < total
			orderby g.From
			select g)
		{
			if (num2 > num)
			{
				list.Add((num, num2));
			}
			num = MathF.Max(num, y);
		}
		if (num < total)
		{
			list.Add((num, total));
		}
		return list;
	}

	private static Vector3 At(Vector3[] line, float[] arc, float s)
	{
		if (s <= 0f)
		{
			return line[0];
		}
		if (s >= arc[^1])
		{
			return line[^1];
		}
		int num = Array.BinarySearch(arc, s);
		if (num >= 0)
		{
			return line[num];
		}
		num = ~num;
		int num2 = num - 1;
		float num3 = arc[num] - arc[num2];
		if (!(num3 <= 1E-06f))
		{
			return Vector3.Lerp(line[num2], line[num], (s - arc[num2]) / num3);
		}
		return line[num2];
	}

	private static Vector3 Tangent(Vector3[] line, float[] arc, float s)
	{
		float num = 0.5f;
		Vector3 value = At(line, arc, Math.Min(arc[^1], s + num)) - At(line, arc, Math.Max(0f, s - num));
		if (!(value.LengthSquared() < 1E-10f))
		{
			return Vector3.Normalize(value);
		}
		return Vector3.UnitY;
	}

	public static ImmutableArray<Vector3> ControlPoints(PlacementTransform node, IReadOnlyList<Matrix4x4> frames, float spacing = 8f)
	{
		Vector3[] array = frames.Select((Matrix4x4 f) => Vector3.Transform(f.Translation, node.GameMatrix)).ToArray();
		List<Vector3> list = new List<Vector3> { array[0] };
		float num = 0f;
		for (int num2 = 1; num2 < array.Length - 1; num2++)
		{
			num += Vector3.Distance(array[num2 - 1], array[num2]);
			if (num >= spacing)
			{
				list.Add(array[num2]);
				num = 0f;
			}
		}
		if (array.Length > 1)
		{
			list.Add(array[^1]);
		}
		return list.ToImmutableArray();
	}

	public static float Banking(PlacementTransform node, IReadOnlyList<Matrix4x4> frames)
	{
		Matrix4x4 gameMatrix = node.GameMatrix;
		gameMatrix.Translation = Vector3.Zero;
		float num = 0f;
		int num2 = 0;
		foreach (Matrix4x4 frame in frames)
		{
			Vector3 value = Vector3.TransformNormal(new Vector3(frame.M21, frame.M22, frame.M23), gameMatrix);
			Vector3 value2 = Vector3.TransformNormal(new Vector3(frame.M31, frame.M32, frame.M33), gameMatrix);
			if (!(value.LengthSquared() < 1E-06f) && !(value2.LengthSquared() < 1E-06f))
			{
				value = Vector3.Normalize(value);
				value2 = Vector3.Normalize(value2);
				Vector3 value3 = Vector3.UnitZ - Vector3.Dot(Vector3.UnitZ, value) * value;
				if (!(value3.LengthSquared() < 1E-06f))
				{
					value3 = Vector3.Normalize(value3);
					float num3 = MathF.Atan2(Vector3.Dot(Vector3.Cross(value3, value2), value), Vector3.Dot(value3, value2));
					num += num3;
					num2++;
				}
			}
		}
		if (num2 != 0)
		{
			return num / (float)num2 * 180f / (float)Math.PI;
		}
		return 0f;
	}
}
