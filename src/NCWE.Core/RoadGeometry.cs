// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class RoadGeometry
{
	private sealed record TurnPath(Vector2 Start, float Heading, float Radius, (int Turn, float Length)[] Steps)
	{
		public float Length => Steps.Sum(((int Turn, float Length) s) => s.Length);

		public float Turning => Steps.Where(((int Turn, float Length) s) => s.Turn != 0).Sum(((int Turn, float Length) s) => s.Length) / Radius;

		public float LongestArc => (from s in Steps
			where s.Turn != 0
			select s.Length / Radius).DefaultIfEmpty(0f).Max();

		public (Vector2 Point, float Heading) End()
		{
			Vector2 start = Start;
			float num = Heading;
			Vector2 vector = start;
			(int, float)[] steps = Steps;
			for (int i = 0; i < steps.Length; i++)
			{
				(int, float) tuple = steps[i];
				int item = tuple.Item1;
				float item2 = tuple.Item2;
				(Vector2, float) tuple2 = Advance(vector, num, item, item2);
				vector = tuple2.Item1;
				num = tuple2.Item2;
			}
			return (Point: vector, Heading: num);
		}

		public TurnPath Lengthened(float before, float after)
		{
			Vector2 start = Start - new Vector2(MathF.Cos(Heading), MathF.Sin(Heading)) * before;
			float heading = Heading;
			float radius = Radius;
			(int, float) tuple = (0, before);
			(int, float)[] steps = Steps;
			int num = 0;
			(int, float)[] array = new (int, float)[2 + steps.Length];
			array[num] = tuple;
			num++;
			ReadOnlySpan<(int, float)> readOnlySpan = new ReadOnlySpan<(int, float)>(steps);
			readOnlySpan.CopyTo(new Span<(int, float)>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array[num] = (0, after);
			return new TurnPath(start, heading, radius, array);
		}

		public List<(Vector2 Point, float At)> Samples(float spacing)
		{
			float length = Length;
			int num = Math.Max(1, (int)MathF.Ceiling(length / spacing - 0.001f));
			float num2 = length / (float)num;
			float num3 = 0f;
			List<(Vector2, float)> list = new List<(Vector2, float)>();
			Vector2 start = Start;
			float h = Heading;
			Vector2 p = start;
			int i = 0;
			for (int j = 1; j < num; j++)
			{
				float num4;
				for (num4 = (float)j * num2; i < Steps.Length - 1 && num3 + Steps[i].Length < num4; i++)
				{
					(Vector2, float) tuple = Advance(p, h, Steps[i].Turn, Steps[i].Length);
					p = tuple.Item1;
					h = tuple.Item2;
					num3 += Steps[i].Length;
				}
				(int Turn, float Length) tuple2 = Steps[i];
				int item = tuple2.Turn;
				float item2 = tuple2.Length;
				float num5 = num4 - num3;
				if (item != 0 || !(num5 > num2 * 1.01f) || !(item2 - num5 > num2 * 1.01f))
				{
					list.Add((Advance(p, h, item, num5).Item1, num4));
				}
			}
			return list;
		}

		private (Vector2, float) Advance(Vector2 p, float h, int turn, float length)
		{
			if (turn == 0)
			{
				return (p + new Vector2(MathF.Cos(h), MathF.Sin(h)) * length, h);
			}
			Vector2 vector = p + Radius * (float)turn * new Vector2(0f - MathF.Sin(h), MathF.Cos(h));
			float num = h + (float)turn * length / Radius;
			return (vector - Radius * (float)turn * new Vector2(0f - MathF.Sin(num), MathF.Cos(num)), num);
		}
	}

	private const float Loop = 3.926991f;

	public static Vector3 SnapAngle(Vector3 anchor, Vector3? direction, Vector3 point, float step = 15f)
	{
		Vector2 vector = new Vector2(point.X - anchor.X, point.Y - anchor.Y);
		float num = vector.Length();
		if (num < 0.001f)
		{
			return point;
		}
		float num2;
		if (direction.HasValue)
		{
			Vector3 valueOrDefault = direction.GetValueOrDefault();
			if (valueOrDefault.X * valueOrDefault.X + valueOrDefault.Y * valueOrDefault.Y > 1E-08f)
			{
				num2 = MathF.Atan2(valueOrDefault.Y, valueOrDefault.X);
				goto IL_007e;
			}
		}
		num2 = (float)Math.PI / 2f;
		goto IL_007e;
		IL_007e:
		float num3 = num2;
		float num4 = step * (float)Math.PI / 180f;
		float x = MathF.Atan2(vector.Y, vector.X) - num3;
		x = MathF.Atan2(MathF.Sin(x), MathF.Cos(x));
		float x2 = num3 + MathF.Round(x / num4) * num4;
		return new Vector3(anchor.X + MathF.Cos(x2) * num, anchor.Y + MathF.Sin(x2) * num, point.Z);
	}

	public static float Grade(Vector3 a, Vector3 b)
	{
		float num = new Vector2(b.X - a.X, b.Y - a.Y).Length();
		if (!(num < 0.001f))
		{
			return (b.Z - a.Z) / num;
		}
		return 0f;
	}

	public static float SteepestGrade(ImmutableArray<Vector3> points, float span = 5f)
	{
		Vector3[] array = RoadSpline.Sample(points, 0.5f);
		float num = 0f;
		int num2 = Math.Max(1, (int)(span / 0.5f));
		for (int i = 0; i + num2 < array.Length; i += Math.Max(1, num2 / 2))
		{
			num = MathF.Max(num, MathF.Abs(Grade(array[i], array[i + num2])));
		}
		return num;
	}

	private static float[] Stations(ImmutableArray<Vector3> points)
	{
		float[] array = new float[points.Length];
		for (int i = 1; i < points.Length; i++)
		{
			array[i] = array[i - 1] + new Vector2(points[i].X - points[i - 1].X, points[i].Y - points[i - 1].Y).Length();
		}
		return array;
	}

	public static ImmutableArray<Vector3> EvenGrade(ImmutableArray<Vector3> points)
	{
		if (points.Length < 3)
		{
			return points;
		}
		float[] at = Stations(points);
		float total = at[^1];
		if (total < 0.001f)
		{
			return points;
		}
		return ImmutableCollectionsMarshal.AsImmutableArray(points.Select((Vector3 p, int i) =>
		{
			Vector3 result = p;
			float z = points[0].Z;
			ref ImmutableArray<Vector3> reference = ref points;
			result.Z = float.Lerp(z, reference[reference.Length - 1].Z, at[i] / total);
			return result;
		}).ToArray());
	}

	public static ImmutableArray<Vector3> SmoothProfile(ImmutableArray<Vector3> points, int passes = 4)
	{
		if (points.Length < 3)
		{
			return points;
		}
		float[] array = Stations(points);
		float[] z = points.Select((Vector3 p) => p.Z).ToArray();
		for (int num = 0; num < passes; num++)
		{
			float[] array2 = (float[])z.Clone();
			for (int num2 = 1; num2 + 1 < z.Length; num2++)
			{
				float num3 = MathF.Max(array[num2] - array[num2 - 1], 0.1f);
				float num4 = MathF.Max(array[num2 + 1] - array[num2], 0.1f);
				float value = float.Lerp(z[num2 - 1], z[num2 + 1], num3 / (num3 + num4));
				array2[num2] = float.Lerp(z[num2], value, 0.6f);
			}
			z = array2;
		}
		return ImmutableCollectionsMarshal.AsImmutableArray(points.Select((Vector3 p, int i) =>
		{
			Vector3 result = p;
			result.Z = z[i];
			return result;
		}).ToArray());
	}

	public static float TurnRadius(float halfWidth)
	{
		return MathF.Max(MathF.Max(halfWidth * 1.25f, halfWidth + 3f), 6f);
	}

	public static Vector3[] Connect(Vector3 from, Vector3? leave, Vector3 to, Vector3? arrive, float radius, Vector3? behind = null)
	{
		Vector2 vector = new Vector2(from.X, from.Y);
		Vector2 vector2 = new Vector2(to.X, to.Y);
		float? num = Heading(leave);
		float? num2 = Heading(arrive);
		float num3 = Vector2.Distance(vector, vector2);
		if (num3 < 1f || !(radius > 0f) || (!num.HasValue && !num2.HasValue))
		{
			return Array.Empty<Vector3>();
		}
		float spacing = Math.Clamp(radius * 0.35f, 2.5f, 5f);
		float num4 = MathF.Min(spacing, num3 / 4f);
		Vector2 vector3;
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			vector3 = vector + Toward(valueOrDefault) * num4;
		}
		else
		{
			vector3 = vector;
		}
		Vector2 a = vector3;
		Vector2 vector4;
		if (num2.HasValue)
		{
			float valueOrDefault2 = num2.GetValueOrDefault();
			vector4 = vector2 - Toward(valueOrDefault2) * num4;
		}
		else
		{
			vector4 = vector2;
		}
		Vector2 vector5 = vector4;
		Vector3 before;
		Vector3 after;
		if (num.HasValue)
		{
			float valueOrDefault3 = num.GetValueOrDefault();
			if (num2.HasValue)
			{
				float valueOrDefault4 = num2.GetValueOrDefault();
				Vector3[] array = Points(TurnThenStraight(vector5, valueOrDefault4 + (float)Math.PI, vector, radius).Lengthened(num4, 0f), backward: true);
				TurnPath turnPath = Dubins(a, valueOrDefault3, vector5, valueOrDefault4, radius);
				if ((object)turnPath == null)
				{
					return array;
				}
				Vector3[] array2 = Points(turnPath.Lengthened(num4, num4), backward: false);
				Vector3? vector6 = behind;
				Vector3 vector8;
				Vector3 value;
				if (!vector6.HasValue)
				{
					Vector3 vector7 = from;
					value = leave.Value;
					value.Z = 0f;
					vector8 = vector7 - Vector3.Normalize(value) * 2f * radius;
				}
				else
				{
					vector8 = vector6.GetValueOrDefault();
				}
				before = vector8;
				Vector3 vector9 = to;
				value = arrive.Value;
				value.Z = 0f;
				after = vector9 + Vector3.Normalize(value) * 2f * radius;
				if (turnPath.LongestArc > 3.926991f)
				{
					return array;
				}
				float num5 = MathF.Min(Turn(array2), radius);
				float num6 = MathF.Min(Turn(array), radius);
				if (!(num6 > num5 * 1.05f) && (!(num6 >= num5 * 0.95f) || !(Run(array) < Run(array2))))
				{
					return array2;
				}
				return array;
			}
		}
		if (num.HasValue)
		{
			float valueOrDefault5 = num.GetValueOrDefault();
			return Points(TurnThenStraight(a, valueOrDefault5, vector2, radius).Lengthened(num4, 0f), backward: false);
		}
		return Points(TurnThenStraight(vector5, num2.Value + (float)Math.PI, vector, radius).Lengthened(num4, 0f), backward: true);
		Vector3[] Points(TurnPath way, bool backward)
		{
			float total = way.Length;
			List<(Vector2, float)> list = way.Samples(spacing);
			if (backward)
			{
				list.Reverse();
			}
			return list.Select(((Vector2 Point, float At) p) => new Vector3(p.Point, float.Lerp(from.Z, to.Z, (total > 0f) ? ((backward ? (total - p.At) : p.At) / total) : 0f))).ToArray();
		}
		float Run(Vector3[] points)
		{
			Vector3 vector10 = from;
			int num7 = 0;
			Vector3[] array3 = new Vector3[2 + points.Length];
			array3[num7] = vector10;
			num7++;
			ReadOnlySpan<Vector3> readOnlySpan = new ReadOnlySpan<Vector3>(points);
			readOnlySpan.CopyTo(new Span<Vector3>(array3).Slice(num7, readOnlySpan.Length));
			num7 += readOnlySpan.Length;
			array3[num7] = to;
			return RoadSpline.Length(new _003C_003Ez__ReadOnlyArray<Vector3>(array3));
		}
		static Vector2 Toward(float heading)
		{
			return new Vector2(MathF.Cos(heading), MathF.Sin(heading));
		}
		float Turn(Vector3[] points)
		{
			Vector3 vector10 = before;
			Vector3 vector11 = from;
			int num7 = 0;
			Vector3[] array3 = new Vector3[4 + points.Length];
			array3[num7] = vector10;
			num7++;
			array3[num7] = vector11;
			num7++;
			ReadOnlySpan<Vector3> readOnlySpan = new ReadOnlySpan<Vector3>(points);
			readOnlySpan.CopyTo(new Span<Vector3>(array3).Slice(num7, readOnlySpan.Length));
			num7 += readOnlySpan.Length;
			array3[num7] = to;
			num7++;
			array3[num7] = after;
			return RoadSpline.TightestRadius(ImmutableCollectionsMarshal.AsImmutableArray(array3));
		}
	}

	private static float? Heading(Vector3? direction)
	{
		if (direction.HasValue)
		{
			Vector3 valueOrDefault = direction.GetValueOrDefault();
			if (valueOrDefault.X * valueOrDefault.X + valueOrDefault.Y * valueOrDefault.Y > 1E-08f)
			{
				return MathF.Atan2(valueOrDefault.Y, valueOrDefault.X);
			}
		}
		return null;
	}

	private static float Mod(float angle)
	{
		return angle - (float)Math.PI * 2f * MathF.Floor(angle / ((float)Math.PI * 2f));
	}

	private static float Arc(float angle)
	{
		if (!(angle > 6.2821856f))
		{
			return angle;
		}
		return 0f;
	}

	private static TurnPath? Dubins(Vector2 a, float h0, Vector2 b, float h1, float radius)
	{
		Vector2 delta = b - a;
		float num = delta.Length() / radius;
		float num2 = num * num;
		float num3 = ((num > 0f) ? Mod(MathF.Atan2(delta.Y, delta.X)) : 0f);
		float num4 = Mod(h0 - num3);
		float num5 = Mod(h1 - num3);
		float num6 = MathF.Sin(num4);
		float num7 = MathF.Sin(num5);
		float num8 = MathF.Cos(num4);
		float num9 = MathF.Cos(num5);
		float num10 = MathF.Cos(num4 - num5);
		TurnPath best = null;
		float num11 = 2f + num2 - 2f * num10 + 2f * num * (num6 - num7);
		if (num11 >= 0f)
		{
			float num12 = MathF.Atan2(num9 - num8, num + num6 - num7);
			Try(1, 0, 1, Mod(num12 - num4), MathF.Sqrt(num11), Mod(num5 - num12));
		}
		num11 = 2f + num2 - 2f * num10 + 2f * num * (num7 - num6);
		if (num11 >= 0f)
		{
			float num13 = MathF.Atan2(num8 - num9, num - num6 + num7);
			Try(-1, 0, -1, Mod(num4 - num13), MathF.Sqrt(num11), Mod(num13 - num5));
		}
		num11 = -2f + num2 + 2f * num10 + 2f * num * (num6 + num7);
		if (num11 >= 0f)
		{
			float num14 = MathF.Sqrt(num11);
			float num15 = MathF.Atan2(0f - num8 - num9, num + num6 + num7) - MathF.Atan2(-2f, num14);
			Try(1, 0, -1, Mod(num15 - num4), num14, Mod(num15 - num5));
		}
		num11 = -2f + num2 + 2f * num10 - 2f * num * (num6 + num7);
		if (num11 >= 0f)
		{
			float num16 = MathF.Sqrt(num11);
			float num17 = MathF.Atan2(num8 + num9, num - num6 - num7) - MathF.Atan2(2f, num16);
			Try(-1, 0, 1, Mod(num4 - num17), num16, Mod(num5 - num17));
		}
		float x = (6f - num2 + 2f * num10 + 2f * num * (num6 - num7)) / 8f;
		if (MathF.Abs(x) <= 1f)
		{
			float num18 = Mod((float)Math.PI * 2f - MathF.Acos(x));
			float num19 = Mod(num4 - MathF.Atan2(num8 - num9, num - num6 + num7) + num18 / 2f);
			Try(-1, 1, -1, num19, num18, Mod(num4 - num5 - num19 + num18));
		}
		x = (6f - num2 + 2f * num10 + 2f * num * (num7 - num6)) / 8f;
		if (MathF.Abs(x) <= 1f)
		{
			float num20 = Mod((float)Math.PI * 2f - MathF.Acos(x));
			float num21 = Mod(0f - num4 - MathF.Atan2(num8 - num9, num + num6 - num7) + num20 / 2f);
			Try(1, -1, 1, num21, num20, Mod(num5 - num4 - num21 + num20));
		}
		return best;
		void Try(int first, int middle, int last, float t, float p, float q)
		{
			TurnPath turnPath = new TurnPath(a, h0, radius, new (int, float)[3]
			{
				(first, Arc(t) * radius),
				(middle, ((middle == 0) ? p : Arc(p)) * radius),
				(last, Arc(q) * radius)
			});
			(Vector2 Point, float Heading) tuple = turnPath.End();
			Vector2 item = tuple.Point;
			float num22 = MathF.Abs(MathF.IEEERemainder(tuple.Heading - h1, (float)Math.PI * 2f));
			if (!(Vector2.Distance(item, b) > 0.01f + 0.001f * delta.Length()) && !(num22 > 0.01f) && ((object)best == null || turnPath.Length < best.Length))
			{
				best = turnPath;
			}
		}
	}

	private static TurnPath TurnThenStraight(Vector2 a, float heading, Vector2 b, float radius)
	{
		TurnPath turnPath = null;
		ReadOnlySpan<int> readOnlySpan = new int[2] { 1, -1 };
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			int num = readOnlySpan[i];
			Vector2 vector = a + radius * (float)num * new Vector2(0f - MathF.Sin(heading), MathF.Cos(heading));
			Vector2 vector2 = b - vector;
			float num2 = vector2.Length();
			if (!(num2 <= radius * 1.0001f))
			{
				float num3 = MathF.Sqrt(num2 * num2 - radius * radius);
				float num4 = MathF.Atan2(vector2.Y, vector2.X) + (float)num * MathF.Atan2(radius, num3);
				float num5 = Arc((num > 0) ? Mod(num4 - heading) : Mod(heading - num4));
				TurnPath turnPath2 = new TurnPath(a, heading, radius, new (int, float)[2]
				{
					(num, num5 * radius),
					(0, num3)
				});
				if ((object)turnPath == null || turnPath2.Length < turnPath.Length)
				{
					turnPath = turnPath2;
				}
			}
		}
		if ((object)turnPath != null && turnPath.LongestArc <= 3.926991f)
		{
			return turnPath;
		}
		Vector2 value = b - a;
		float num6 = Vector2.Dot(value, new Vector2(MathF.Cos(heading), MathF.Sin(heading)));
		float num7 = Vector2.Dot(value, new Vector2(0f - MathF.Sin(heading), MathF.Cos(heading)));
		if (MathF.Abs(num7) < 0.001f)
		{
			return turnPath ?? new TurnPath(a, heading, radius, new (int, float)[1] { (0, value.Length()) });
		}
		float num8 = (num6 * num6 + num7 * num7) / (2f * MathF.Abs(num7));
		TurnPath turnPath3 = new TurnPath(a, heading, num8, new (int, float)[1] { (MathF.Sign(num7), 2f * MathF.Atan2(MathF.Abs(num7), num6) * num8) });
		if ((object)turnPath == null || !(turnPath3.LongestArc > 3.926991f))
		{
			return turnPath3;
		}
		return turnPath;
	}
}
