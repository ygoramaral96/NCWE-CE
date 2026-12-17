// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using NCWE.Core.Terrain;

namespace NCWE.Core;

public static class RoadJunctions
{
	private sealed class Line
	{
		public readonly JunctionRoad Road;

		public readonly Vector3[] Points;

		public readonly float[] Arc;

		public readonly List<(int From, int To, Vector2 Min, Vector2 Max)> Chunks = new List<(int, int, Vector2, Vector2)>();

		public float Length
		{
			get
			{
				if (Arc.Length != 0)
				{
					return Arc[^1];
				}
				return 0f;
			}
		}

		public Line(JunctionRoad road)
		{
			Road = road;
			Points = RoadSpline.Sample(road.Points);
			Arc = new float[Points.Length];
			for (int i = 1; i < Points.Length; i++)
			{
				Arc[i] = Arc[i - 1] + Vector3.Distance(Points[i - 1], Points[i]);
			}
			for (int j = 0; j + 1 < Points.Length; j += 16)
			{
				int num = Math.Min(Points.Length - 1, j + 16);
				Vector2 vector = new Vector2(float.MaxValue);
				Vector2 vector2 = new Vector2(float.MinValue);
				for (int k = j; k <= num; k++)
				{
					Vector2 value = Flat(Points[k]);
					vector = Vector2.Min(vector, value);
					vector2 = Vector2.Max(vector2, value);
				}
				Chunks.Add((j, num, vector, vector2));
			}
		}

		public Vector3 At(float s)
		{
			if (Points.Length == 0)
			{
				return default;
			}
			if (s <= 0f)
			{
				return Points[0];
			}
			if (s >= Length)
			{
				return Points[^1];
			}
			int num = Array.BinarySearch(Arc, s);
			if (num >= 0)
			{
				return Points[num];
			}
			num = ~num;
			int num2 = num - 1;
			float num3 = Arc[num] - Arc[num2];
			if (!(num3 <= 1E-06f))
			{
				return Vector3.Lerp(Points[num2], Points[num], (s - Arc[num2]) / num3);
			}
			return Points[num2];
		}

		public Vector2 Tangent(float s)
		{
			Vector2 value = Flat(At(Math.Min(Length, s + 1.5f)) - At(Math.Max(0f, s - 1.5f)));
			if (!(value.LengthSquared() < 1E-08f))
			{
				return Vector2.Normalize(value);
			}
			return Vector2.UnitY;
		}

		public Vector3 Extended(float s)
		{
			if (Points.Length == 0 || (s >= 0f && s <= Length))
			{
				return At(s);
			}
			bool flag = s < 0f;
			Vector2 vector = Tangent(flag ? 0f : Length);
			return (flag ? Points[0] : Points[^1]) + new Vector3(vector * (flag ? s : (s - Length)), 0f);
		}

		public (float Station, float Distance) Nearest(Vector2 p)
		{
			float num = float.MaxValue;
			float item = 0f;
			for (int i = 0; i + 1 < Points.Length; i++)
			{
				Vector2 vector = Flat(Points[i]);
				Vector2 vector2 = Flat(Points[i + 1]) - vector;
				float num2 = ((vector2.LengthSquared() < 1E-10f) ? 0f : Math.Clamp(Vector2.Dot(p - vector, vector2) / vector2.LengthSquared(), 0f, 1f));
				float num3 = Vector2.Distance(p, vector + vector2 * num2);
				if (num3 < num)
				{
					num = num3;
					item = float.Lerp(Arc[i], Arc[i + 1], num2);
				}
			}
			return (Station: item, Distance: num);
		}
	}

	private sealed class Meeting(Vector3 point)
	{
		public Vector3 Point = point;

		public readonly List<(int Line, float Station)> Members = new List<(int, float)>();

		public void Add(int line, float station)
		{
			if (!Members.Any(((int Line, float Station) m) => m.Line == line && MathF.Abs(m.Station - station) < 1f))
			{
				Members.Add((line, station));
			}
		}
	}

	private readonly record struct Corner(bool Straight, float Angle, float LeftOut, float RightOut, Vector2 Center, float OuterLeftOut, float OuterRightOut);

	private readonly record struct CornerPoint(Vector2 Curb, Vector2 Outer, float Z, float OuterZ);

	public sealed class JunctionMesh
	{
		public readonly List<Vector3> Positions = new List<Vector3>();

		public readonly List<Vector3> Normals = new List<Vector3>();

		public readonly List<Vector2> Uv = new List<Vector2>();

		public readonly List<uint> Asphalt = new List<uint>();

		public readonly List<uint> Sidewalk = new List<uint>();

		public readonly List<uint> Curb = new List<uint>();

		public readonly List<CollisionShape> Collision = new List<CollisionShape>();

		public Bounds3 Bounds => Bounds3.From(Positions);

		public uint Add(Vector3 position, Vector3 normal, Vector2 uv)
		{
			Positions.Add(position);
			Normals.Add(normal);
			Uv.Add(uv);
			return (uint)(Positions.Count - 1);
		}
	}

	public const float MaxStep = 2f;

	public const float MinRadius = 3f;

	public const float MaxRadius = 9f;

	private const float Margin = 0.5f;

	private const float MinArmAngle = (float)Math.PI / 9f;

	private const float MaxCut = 60f;

	public const float OverGameRoad = 0.05f;

	private const float ArcStep = (float)Math.PI / 12f;

	private const float EdgeStep = 2f;

	public static readonly ImmutableArray<(string Name, string Setup, string Mask)> Materials = ImmutableCollectionsMarshal.AsImmutableArray(new (string, string, string)[3]
	{
		("asphalt", "base\\environment\\street\\common\\textures\\default\\ml_street_a_asphalt_plane.mlsetup", "base\\environment\\street\\common\\textures\\default\\ml_street_a_asphalt_masksset.mlmask"),
		("sidewalk", "base\\environment\\street\\common\\textures\\sidewalk\\ml_street_a_sidewalk_default.mlsetup", "base\\environment\\street\\common\\textures\\sidewalk\\ml_street_a_sidewalk_default_masksset.mlmask"),
		("curb", "base\\environment\\street\\common\\textures\\misc\\ml_street_a_misc.mlsetup", "base\\environment\\street\\common\\textures\\misc\\ml_street_a_misc_masksset.mlmask")
	});

	public const float SidewalkScale = 8.5f;

	public const float CurbScale = 3.9f;

	private const float LaneU0 = 0.025f;

	private const float LaneU1 = 0.145f;

	private const float LaneAcross = 30f;

	private const float LaneAlong = 24f;

	private const float CurbFaceTop = 0.343f;

	private const float CurbFaceBottom = 0.349f;

	private const float OuterSideBottom = 0.358f;

	private const float GutterCurb = 0.35f;

	private const float GutterRoad = 0.373f;

	private const float GutterWidth = 0.58f;

	private const float GutterLift = 0.01f;

	private const float Skirt = 0.4f;

	public const string GroundPrefix = "~junction:";

	private const float RayStep = 1f;

	public static float RadiusFor(IEnumerable<RoadProfile> profiles)
	{
		return Math.Clamp(0.6f * profiles.Max((RoadProfile p) => p.Carriage), 3f, 9f);
	}

	private static Vector2 Flat(Vector3 v)
	{
		return new Vector2(v.X, v.Y);
	}

	private static Vector2 Left(Vector2 u)
	{
		return new Vector2(0f - u.Y, u.X);
	}

	public static JunctionPlan Find(IReadOnlyList<JunctionRoad> roads)
	{
		Line[] array = (from r in roads
			where !r.Points.IsDefault && r.Points.Length >= 2
			select new Line(r) into l
			where l.Length > 1f
			select l).ToArray();
		if (array.Length == 0)
		{
			return JunctionPlan.Empty;
		}
		List<Meeting> meetings = new List<Meeting>();
		for (int num = 0; num < array.Length; num++)
		{
			for (int num2 = num; num2 < array.Length; num2++)
			{
				if (!array[num].Road.Trimmed && !array[num2].Road.Trimmed)
				{
					continue;
				}
				foreach (var (num3, num4, point) in Crossings(array[num], array[num2], num == num2))
				{
					if (MathF.Abs(array[num].At(num3).Z - array[num2].At(num4).Z) <= 2f)
					{
						Meet(point, num, num3, num2, num4);
					}
				}
			}
		}
		for (int num5 = 0; num5 < array.Length; num5++)
		{
			ReadOnlySpan<bool> readOnlySpan = new bool[2] { true, false };
			for (int num6 = 0; num6 < readOnlySpan.Length; num6++)
			{
				bool flag = readOnlySpan[num6];
				Line line = array[num5];
				float num7 = (flag ? 0f : line.Length);
				Vector3 v = line.At(num7);
				Vector2 vector = (flag ? (-line.Tangent(0f)) : line.Tangent(line.Length));
				for (int num8 = 0; num8 < array.Length; num8++)
				{
					Line line2 = array[num8];
					if (!line.Road.Trimmed && !line2.Road.Trimmed)
					{
						continue;
					}
					(float Station, float Distance) tuple2 = line2.Nearest(Flat(v));
					float item = tuple2.Station;
					float item2 = tuple2.Distance;
					float num9 = line2.Road.Profile.Outer + 1.5f;
					float num10 = line.Road.Profile.Outer + 2f;
					if (item2 > num9 || item < num10 || item > line2.Length - num10 || (num5 == num8 && MathF.Abs(item - num7) < 3f * (line.Road.Profile.Outer + 2f)))
					{
						continue;
					}
					Vector2 vector2 = line2.Tangent(item);
					if (!(MathF.Abs(Vector2.Dot(vector, vector2)) > MathF.Cos(0.43633232f)))
					{
						Vector3 v2 = line2.At(item);
						if (!(MathF.Abs(v2.Z - v.Z) > 2f))
						{
							Vector2 value = Left(vector2);
							float num11 = Vector2.Dot(vector, value);
							float num12 = ((MathF.Abs(num11) < 0.0001f) ? 0f : (Vector2.Dot(Flat(v2) - Flat(v), value) / num11));
							Vector2 vector3 = Flat(v) + vector * num12;
							float item3 = line2.Nearest(vector3).Station;
							float sa = (flag ? (0f - num12) : (line.Length + num12));
							Meet(new Vector3(vector3, (line2.At(item3).Z + v.Z) / 2f), num5, sa, num8, item3);
						}
					}
				}
			}
		}
		ImmutableArray<Junction>.Builder builder = ImmutableArray.CreateBuilder<Junction>();
		Dictionary<string, List<(float, float)>> gaps = new Dictionary<string, List<(float, float)>>(StringComparer.Ordinal);
		foreach (Meeting item4 in meetings)
		{
			(Junction, List<(string, float, float)>)? tuple3 = Build(item4, array);
			if (!tuple3.HasValue)
			{
				continue;
			}
			var (junction, list) = tuple3.GetValueOrDefault();
			builder.Add(junction);
			foreach (JunctionArm item5 in junction.Arms.Where((JunctionArm a) => a.Trimmed))
			{
				if (item5.Forward)
				{
					Gap(item5.RoadId, item5.Station, item5.Station + item5.Cut);
				}
				else
				{
					Gap(item5.RoadId, item5.Station - item5.Cut, item5.Station);
				}
			}
			foreach (var (road, num13, to) in list)
			{
				Gap(road, num13, to);
			}
		}
		return new JunctionPlan(builder.ToImmutable(), gaps.ToImmutableDictionary((KeyValuePair<string, List<(float, float)>> p) => p.Key, (KeyValuePair<string, List<(float, float)>> p) => Merge(p.Value), StringComparer.Ordinal));
		void Gap(string key, float from, float item4)
		{
			if (!gaps.TryGetValue(key, out List<(float, float)> value2))
			{
				value2 = (gaps[key] = new List<(float, float)>());
			}
			value2.Add((from, item4));
		}
		void Meet(Vector3 vector4, int a, float station, int b, float sb)
		{
			Meeting meeting = meetings.FirstOrDefault((Meeting m) => Vector2.Distance(Flat(m.Point), Flat(vector4)) < 1.5f);
			if (meeting == null)
			{
				meetings.Add(meeting = new Meeting(vector4));
			}
			meeting.Add(a, station);
			meeting.Add(b, sb);
		}
	}

	private static ImmutableArray<(float From, float To)> Merge(List<(float From, float To)> gaps)
	{
		List<(float, float)> list = new List<(float, float)>();
		foreach (var item in gaps.OrderBy(((float From, float To) g) => g.From))
		{
			if (list.Count > 0)
			{
				if (item.From <= list[list.Count - 1].Item2)
				{
					list[list.Count - 1] = (list[list.Count - 1].Item1, MathF.Max(list[list.Count - 1].Item2, item.To));
					continue;
				}
			}
			list.Add(item);
		}
		return ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray());
	}

	private static IEnumerable<(float A, float B, Vector3 Point)> Crossings(Line a, Line b, bool same)
	{
		float apart = 3f * (a.Road.Profile.Outer + 2f);
		foreach (var ca in a.Chunks)
		{
			foreach (var cb in b.Chunks)
			{
				if (ca.Max.X < cb.Min.X || cb.Max.X < ca.Min.X || ca.Max.Y < cb.Min.Y || cb.Max.Y < ca.Min.Y)
				{
					continue;
				}
				var (i, _, _, _) = ca;
				for (; i < ca.To; i++)
				{
					var (j, _, _, _) = cb;
					for (; j < cb.To; j++)
					{
						if (same && (j <= i || MathF.Abs(a.Arc[i] - b.Arc[j]) < apart))
						{
							continue;
						}
						Vector2 vector = Flat(a.Points[i]);
						Vector2 value = Flat(a.Points[i + 1]) - vector;
						Vector2 vector2 = Flat(b.Points[j]);
						Vector2 value2 = Flat(b.Points[j + 1]) - vector2;
						float num = value.X * value2.Y - value.Y * value2.X;
						if (!(MathF.Abs(num) < 1E-09f))
						{
							float num2 = ((vector2.X - vector.X) * value2.Y - (vector2.Y - vector.Y) * value2.X) / num;
							float num3 = ((vector2.X - vector.X) * value.Y - (vector2.Y - vector.Y) * value.X) / num;
							if (!(num2 < 0f) && !(num2 >= 1f) && !(num3 < 0f) && !(num3 >= 1f) && !(MathF.Abs(Vector2.Dot(Vector2.Normalize(value), Vector2.Normalize(value2))) > MathF.Cos((float)Math.PI / 12f)))
							{
								float item = float.Lerp(a.Arc[i], a.Arc[i + 1], num2);
								float item2 = float.Lerp(b.Arc[j], b.Arc[j + 1], num3);
								Vector3 vector3 = Vector3.Lerp(a.Points[i], a.Points[i + 1], num2);
								Vector3 item3 = vector3;
								item3.Z = (vector3.Z + Vector3.Lerp(b.Points[j], b.Points[j + 1], num3).Z) / 2f;
								yield return (A: item, B: item2, Point: item3);
							}
						}
					}
				}
			}
		}
	}

	private static (Junction Junction, List<(string Road, float From, float To)> Ends)? Build(Meeting meeting, Line[] lines)
	{
		List<(Line, bool, float, Vector2, RoadProfile)> list = new List<(Line, bool, float, Vector2, RoadProfile)>();
		List<(string, float, float)> list2 = new List<(string, float, float)>();
		float num = meeting.Members.Max(((int Line, float Station) m) => lines[m.Line].Road.Profile.Outer);
		foreach (var member in meeting.Members)
		{
			int item = member.Line;
			float item2 = member.Station;
			Line line = lines[item];
			Vector2 vector = line.Tangent(Math.Clamp(item2, 0f, line.Length));
			float num2 = 0.6f * num;
			if (line.Length - item2 > num2)
			{
				list.Add((line, true, item2, vector, line.Road.Profile));
			}
			else if (line.Road.Trimmed && item2 < line.Length)
			{
				list2.Add((line.Road.Id, item2, line.Length));
			}
			if (item2 > num2)
			{
				list.Add((line, false, item2, -vector, line.Road.Profile.Mirrored));
			}
			else if (line.Road.Trimmed && item2 > 0f)
			{
				list2.Add((line.Road.Id, 0f, item2));
			}
		}
		if (list.Count < 3)
		{
			return null;
		}
		float radius = RadiusFor(list.Select(((Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) a) => a.Profile));
		Vector2 vector2 = Flat(meeting.Point);
		float[] array = Array.Empty<float>();
		int num3 = 0;
		while (true)
		{
			list.Sort(((Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) x, (Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) y) => MathF.Atan2(x.Direction.Y, x.Direction.X).CompareTo(MathF.Atan2(y.Direction.Y, y.Direction.X)));
			for (int num4 = 0; num4 < list.Count; num4++)
			{
				if (Vector2.Dot(list[num4].Item4, list[(num4 + 1) % list.Count].Item4) > MathF.Cos((float)Math.PI / 9f))
				{
					return null;
				}
			}
			List<(Vector2, RoadProfile)> list3 = new List<(Vector2, RoadProfile)>();
			list3.AddRange(list.Select(((Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) a) => (Direction: a.Direction, Profile: a.Profile)));
			array = Cuts(new _003C_003Ez__ReadOnlyList<(Vector2, RoadProfile)>(list3), radius);
			if (num3 == 2)
			{
				break;
			}
			for (int num5 = 0; num5 < list.Count; num5++)
			{
				(Line, bool, float, Vector2, RoadProfile) tuple = list[num5];
				Line item3 = tuple.Item1;
				bool item4 = tuple.Item2;
				float item5 = tuple.Item3;
				RoadProfile item6 = tuple.Item5;
				Vector2 value = Flat(item3.Extended(item4 ? (item5 + array[num5]) : (item5 - array[num5]))) - vector2;
				if (value.LengthSquared() > 0.0001f)
				{
					list[num5] = (item3, item4, item5, Vector2.Normalize(value), item6);
				}
			}
			num3++;
		}
		ImmutableArray<JunctionArm>.Builder builder = ImmutableArray.CreateBuilder<JunctionArm>(list.Count);
		for (int num6 = 0; num6 < list.Count; num6++)
		{
			(Line, bool, float, Vector2, RoadProfile) tuple2 = list[num6];
			Line line2 = tuple2.Item1;
			bool forward = tuple2.Item2;
			float station = tuple2.Item3;
			Vector2 item7 = tuple2.Item4;
			RoadProfile item8 = tuple2.Item5;
			int count = (int)MathF.Ceiling(array[num6]) + 3;
			ImmutableArray<Vector3> line3 = ImmutableArray.CreateRange(from t in Enumerable.Range(0, count)
				select line2.Extended(forward ? (station + (float)t) : (station - (float)t)));
			builder.Add(new JunctionArm(line2.Road.Id, forward, station, item7, item8, line2.Road.Trimmed, array[num6], line3));
		}
		List<JunctionArm> list4 = builder.Where((JunctionArm a) => !a.Trimmed).ToList();
		Vector3 point = meeting.Point;
		point.Z = ((list4.Count > 0) ? list4 : builder.ToList()).Average((JunctionArm a) => a.HeightAt(0f));
		Vector3 center = point;
		string key = string.Join("+", from m in meeting.Members.OrderBy(((int Line, float Station) m) => lines[m.Line].Road.Id, StringComparer.Ordinal).ThenBy(((int Line, float Station) m) => m.Station)
			select $"{lines[m.Line].Road.Id}@{MathF.Round(m.Station)}");
		ImmutableArray<JunctionBed> beds = (from m in meeting.Members
			select lines[m.Line].Road into r
			where !r.Trimmed
			select r).DistinctBy((JunctionRoad r) => r.Id).Select((JunctionRoad r) =>
		{
			int[] array2 = (from i in Enumerable.Range(0, r.Points.Length)
				where Vector2.Distance(Flat(r.Points[i]), Flat(meeting.Point)) < 80f
				select i).ToArray();
			if (array2.Length < 2)
			{
				return (JunctionBed)null;
			}
			int num7 = Math.Max(0, array2[0] - 1);
			int num8 = Math.Min(r.Points.Length - 1, array2[^1] + 1);
			ImmutableArray<Vector3> points = r.Points;
			int num9 = num7;
			ImmutableArray<Vector3> points2 = points.Slice(num9, num8 + 1 - num9);
			ImmutableArray<Vector3> ups;
			if (r.Ups.Length != r.Points.Length)
			{
				ups = ImmutableArray<Vector3>.Empty;
			}
			else
			{
				ImmutableArray<Vector3> ups2 = r.Ups;
				num9 = num7;
				ups = ups2.Slice(num9, num8 + 1 - num9);
			}
			return new JunctionBed(points2, ups, r.Profile.Outer);
		}).OfType<JunctionBed>()
			.ToImmutableArray();
		JunctionStyle style = list.Where(((Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) a) => a.Line.Road.Trimmed && (object)a.Line.Road.Style != null).OrderByDescending(((Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) a) => a.Profile.CarriageLeft + a.Profile.CarriageRight).ThenBy(((Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) a) => a.Line.Road.Id, StringComparer.Ordinal)
			.Select(((Line Line, bool Forward, float Station, Vector2 Direction, RoadProfile Profile) a) => a.Line.Road.Style)
			.FirstOrDefault() ?? JunctionStyle.Default;
		return (new Junction(key, center, builder.MoveToImmutable(), radius)
		{
			Beds = beds,
			Style = style
		}, list2);
	}

	private static Corner CornerOf(Vector2 ui, RoadProfile pi, Vector2 uj, RoadProfile pj, float radius)
	{
		float num = MathF.Atan2(ui.X * uj.Y - ui.Y * uj.X, Vector2.Dot(ui, uj));
		if (num <= 0f)
		{
			num += (float)Math.PI * 2f;
		}
		if (num >= 2.9415927f)
		{
			return new Corner(Straight: true, num, 0f, 0f, default, 0f, 0f);
		}
		Vector2 ni = Left(ui);
		Vector2 nj = Left(uj);
		float det = ui.X * (0f - uj.Y) - (0f - uj.X) * ui.Y;
		(float T, float S) tuple = Meet(pi.CarriageLeft, pj.CarriageRight);
		float item = tuple.T;
		float item2 = tuple.S;
		(float T, float S) tuple2 = Meet(pi.OuterLeft, pj.OuterRight);
		float item3 = tuple2.T;
		float item4 = tuple2.S;
		float num2 = radius / MathF.Tan(num / 2f);
		float num3 = MathF.Max(0f, item + num2);
		float rightOut = MathF.Max(0f, item2 + num2);
		return new Corner(Straight: false, num, num3, rightOut, ni * (pi.CarriageLeft + radius) + ui * num3, MathF.Max(0f, item3), MathF.Max(0f, item4));
		(float T, float S) Meet(float a, float b)
		{
			Vector2 vector = -nj * b - ni * a;
			return (T: (vector.X * (0f - uj.Y) - (0f - uj.X) * vector.Y) / det, S: (ui.X * vector.Y - vector.X * ui.Y) / det);
		}
	}

	private static bool Sidewalks(RoadProfile left, RoadProfile right)
	{
		if (left.SidewalkLeft)
		{
			return right.SidewalkRight;
		}
		return false;
	}

	private static List<CornerPoint> CornerPath(JunctionArm a, JunctionArm b, Corner corner, float radius)
	{
		List<CornerPoint> path = new List<CornerPoint>();
		float num = a.Profile.OuterLeft - a.Profile.CarriageLeft;
		float num2 = b.Profile.OuterRight - b.Profile.CarriageRight;
		bool sharp = !corner.Straight && radius - (num + num2) / 2f < 0.2f;
		Vector2 outerCorner = (a.Edge(corner.OuterLeftOut, a.Profile.OuterLeft) + b.Edge(corner.OuterRightOut, 0f - b.Profile.OuterRight)) / 2f;
		float outerCornerZ = (a.HeightAt(corner.OuterLeftOut) + b.HeightAt(corner.OuterRightOut)) / 2f;
		float num3 = (corner.Straight ? 0f : MathF.Min(corner.LeftOut, a.Cut));
		float num4 = (corner.Straight ? 0f : MathF.Min(corner.RightOut, b.Cut));
		float num5 = (corner.Straight ? 1f : 0.05f);
		for (float num6 = a.Cut; num6 > num3 + num5; num6 -= 2f)
		{
			Add(a.Edge(num6, a.Profile.CarriageLeft), OuterA(num6), a.HeightAt(num6));
		}
		if (corner.Straight)
		{
			Add((a.Edge(0f, a.Profile.CarriageLeft) + b.Edge(0f, 0f - b.Profile.CarriageRight)) / 2f, (OuterA(0f) + OuterB(0f)) / 2f, (a.HeightAt(0f) + b.HeightAt(0f)) / 2f);
		}
		else
		{
			Add(a.Edge(num3, a.Profile.CarriageLeft), OuterA(num3), a.HeightAt(num3));
			Vector2 vector = a.Edge(num3, a.Profile.CarriageLeft);
			Vector2 vector2 = b.Edge(num4, 0f - b.Profile.CarriageRight);
			Vector2 d = -a.TangentAt(num3);
			Vector2 e = -b.TangentAt(num4);
			Vector2 control = Meet(vector, d, vector2, e) ?? ((vector + vector2) / 2f);
			Vector2 vector3 = OuterA(num3);
			Vector2 vector4 = OuterB(num4);
			Vector2 control2 = (sharp ? outerCorner : (Meet(vector3, d, vector4, e) ?? ((vector3 + vector4) / 2f)));
			float num7 = (float)Math.PI - corner.Angle;
			float weight = MathF.Cos(num7 / 2f);
			int num8 = Math.Max(2, (int)MathF.Ceiling(num7 / ((float)Math.PI / 12f)));
			float value = a.HeightAt(num3);
			float value2 = b.HeightAt(num4);
			for (int i = 1; i < num8; i++)
			{
				float num9 = (float)i / (float)num8;
				Add(Conic(vector, control, vector2, weight, num9), sharp ? outerCorner : Conic(vector3, control2, vector4, weight, num9), float.Lerp(value, value2, num9));
			}
		}
		List<float> list = new List<float>();
		for (float num10 = b.Cut; num10 > num4 + num5; num10 -= 2f)
		{
			list.Add(num10);
		}
		if (!corner.Straight)
		{
			list.Add(num4);
		}
		for (int num11 = list.Count - 1; num11 >= 0; num11--)
		{
			Add(b.Edge(list[num11], 0f - b.Profile.CarriageRight), OuterB(list[num11]), b.HeightAt(list[num11]));
		}
		return path;
		void Add(Vector2 curb, Vector2 outer, float z)
		{
			if (path.Count != 0)
			{
				List<CornerPoint> list2 = path;
				if (!(Vector2.DistanceSquared(list2[list2.Count - 1].Curb, curb) > 0.0001f))
				{
					return;
				}
			}
			path.Add(new CornerPoint(curb, outer, z, (sharp && Vector2.DistanceSquared(outer, outerCorner) < 1E-06f) ? outerCornerZ : z));
		}
		Vector2 OuterA(float t)
		{
			if (!sharp || !(t < corner.OuterLeftOut))
			{
				return a.Edge(t, a.Profile.OuterLeft);
			}
			return outerCorner;
		}
		Vector2 OuterB(float t)
		{
			if (!sharp || !(t < corner.OuterRightOut))
			{
				return b.Edge(t, 0f - b.Profile.OuterRight);
			}
			return outerCorner;
		}
	}

	private static List<CornerPoint>[] CornerPaths(Junction junction)
	{
		ImmutableArray<JunctionArm> arms = junction.Arms;
		return arms.Select((JunctionArm a, int i) =>
		{
			JunctionArm junctionArm = arms[(i + 1) % arms.Length];
			return CornerPath(a, junctionArm, CornerOf(a.Direction, a.Profile, junctionArm.Direction, junctionArm.Profile, junction.Radius), junction.Radius);
		}).ToArray();
	}

	private static List<(Vector2 Point, float Z)> Outline(Junction junction, List<CornerPoint>[] corners)
	{
		List<(Vector2, float)> list = new List<(Vector2, float)>();
		for (int i = 0; i < junction.Arms.Length; i++)
		{
			JunctionArm junctionArm = junction.Arms[i];
			list.Add((junctionArm.Edge(junctionArm.Cut, 0f - junctionArm.Profile.CarriageRight), junctionArm.HeightAt(junctionArm.Cut)));
			for (int j = 0; j + 1 < corners[i].Count; j++)
			{
				list.Add((corners[i][j].Curb, corners[i][j].Z));
			}
		}
		for (int k = 0; k < list.Count; k++)
		{
			float? num = BedHeight(junction, list[k].Item1);
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				list[k] = (list[k].Item1, valueOrDefault);
			}
		}
		return list;
	}

	private static float? BedHeight(Junction junction, Vector2 p)
	{
		float? result = null;
		if (!junction.Beds.IsDefaultOrEmpty)
		{
			foreach (JunctionBed bed in junction.Beds)
			{
				float? num = bed.HeightAt(p);
				if (num.HasValue)
				{
					float valueOrDefault = num.GetValueOrDefault();
					float value;
					if (result.HasValue)
					{
						float valueOrDefault2 = result.GetValueOrDefault();
						value = MathF.Max(valueOrDefault2, valueOrDefault);
					}
					else
					{
						value = valueOrDefault;
					}
					result = value;
				}
			}
		}
		return result;
	}

	private static Vector2 Conic(Vector2 a, Vector2 control, Vector2 b, float weight, float t)
	{
		float num = (1f - t) * (1f - t);
		float num2 = 2f * weight * t * (1f - t);
		float num3 = t * t;
		return (a * num + control * num2 + b * num3) / (num + num2 + num3);
	}

	private static Vector2? Meet(Vector2 p, Vector2 d, Vector2 q, Vector2 e)
	{
		float num = d.X * e.Y - d.Y * e.X;
		if (MathF.Abs(num) < 0.001f)
		{
			return null;
		}
		Vector2 vector = q - p;
		float num2 = (vector.X * e.Y - vector.Y * e.X) / num;
		float num3 = (vector.X * d.Y - vector.Y * d.X) / num;
		if (!(num2 < -0.5f) && !(num3 < -0.5f) && !(num2 > 60f) && !(num3 > 60f))
		{
			return p + d * num2;
		}
		return null;
	}

	public static float[] Cuts(IReadOnlyList<(Vector2 Direction, RoadProfile Profile)> arms, float radius)
	{
		int count = arms.Count;
		float[] array = new float[count];
		for (int i = 0; i < count; i++)
		{
			array[i] = MathF.Max(1f, arms[i].Profile.Carriage);
		}
		for (int j = 0; j < count; j++)
		{
			int num = (j + 1) % count;
			Corner corner = CornerOf(arms[j].Direction, arms[j].Profile, arms[num].Direction, arms[num].Profile, radius);
			if (!corner.Straight)
			{
				array[j] = MathF.Max(array[j], corner.LeftOut);
				array[num] = MathF.Max(array[num], corner.RightOut);
				if (Sidewalks(arms[j].Profile, arms[num].Profile))
				{
					array[j] = MathF.Max(array[j], corner.OuterLeftOut);
					array[num] = MathF.Max(array[num], corner.OuterRightOut);
				}
			}
		}
		for (int k = 0; k < count; k++)
		{
			array[k] = MathF.Min(array[k] + 0.5f, 60f);
		}
		return array;
	}

	public static JunctionMesh Mesh(Junction junction)
	{
		JunctionMesh junctionMesh = new JunctionMesh();
		ImmutableArray<JunctionArm> arms = junction.Arms;
		int length = arms.Length;
		Vector2 P = new Vector2(junction.Center.X, junction.Center.Y);
		JunctionArm junctionArm = arms.MaxBy((JunctionArm a) => a.Profile.CarriageLeft + a.Profile.CarriageRight);
		(JunctionArm, JunctionArm) tuple = (from p in arms.SelectMany((JunctionArm a, int i) => from b in arms.Skip(i + 1)
				where b.RoadId == a.RoadId && Vector2.Dot(a.Direction, b.Direction) < -0.7f
				select (A: a, B: b))
			orderby p.A.Profile.CarriageLeft + p.A.Profile.CarriageRight descending
			select p).FirstOrDefault();
		JunctionArm item = tuple.Item1;
		Vector2 along = (((object)item != null) ? Vector2.Normalize(item.Direction - tuple.Item2.Direction) : junctionArm.Direction);
		Vector2 across = Left(along);
		List<CornerPoint>[] array = CornerPaths(junction);
		List<(Vector2, float)> list = Outline(junction, array);
		float centerZ = BedHeight(P) ?? junction.Center.Z;
		int rings = (junction.Beds.IsDefaultOrEmpty ? 1 : 4);
		Vector3 item2 = new Vector3(P, centerZ);
		Vector3[][] array2 = new Vector3[rings][];
		for (int l = 0; l < rings; l++)
		{
			float f = ((float)l + 1f) / (float)rings;
			array2[l] = list.Select(((Vector2 Point, float Z) p) =>
			{
				Vector2 vector8 = Vector2.Lerp(P, p.Point, f);
				return new Vector3(vector8, (l == rings - 1) ? p.Z : (BedHeight(vector8) ?? float.Lerp(centerZ, p.Z, f)));
			}).ToArray();
		}
		List<(Vector3, Vector3, Vector3)> list2 = new List<(Vector3, Vector3, Vector3)>();
		for (int num = 0; num < list.Count; num++)
		{
			int num2 = (num + 1) % list.Count;
			if (!(Vector2.DistanceSquared(list[num].Item1, list[num2].Item1) < 1E-06f))
			{
				list2.Add((item2, array2[0][num], array2[0][num2]));
				for (int num3 = 0; num3 + 1 < rings; num3++)
				{
					list2.Add((array2[num3][num], array2[num3 + 1][num], array2[num3 + 1][num2]));
					list2.Add((array2[num3][num], array2[num3 + 1][num2], array2[num3][num2]));
				}
			}
		}
		AddAsphalt(junctionMesh, list2, P, along, across);
		for (int num4 = 0; num4 < length; num4++)
		{
			JunctionArm junctionArm2 = arms[num4];
			JunctionArm junctionArm3 = arms[(num4 + 1) % length];
			List<CornerPoint> list3 = array[num4];
			if (!junctionArm2.Profile.SidewalkLeft || !junctionArm3.Profile.SidewalkRight || list3.Count < 2)
			{
				continue;
			}
			float num5 = (junctionArm2.Profile.Curb + junctionArm3.Profile.Curb) / 2f;
			uint num6 = 0u;
			uint num7 = 0u;
			uint num8 = 0u;
			uint num9 = 0u;
			uint num10 = 0u;
			uint num11 = 0u;
			uint num12 = 0u;
			uint num13 = 0u;
			float num14 = 0f;
			float num15 = 0f;
			for (int num16 = 0; num16 < list3.Count; num16++)
			{
				var (vector3, vector4, num19, num20) = list3[num16];
				if (num16 > 0)
				{
					num14 += Vector2.Distance(list3[num16 - 1].Curb, vector3);
					num15 += Vector2.Distance(list3[num16 - 1].Outer, vector4);
				}
				uint num21 = junctionMesh.Add(new Vector3(vector3, num19 + num5), Vector3.UnitZ, SidewalkUv(vector3));
				uint num22 = junctionMesh.Add(new Vector3(vector4, num20 + num5), Vector3.UnitZ, SidewalkUv(vector4));
				Vector2 vector5 = ((num16 + 1 < list3.Count) ? (list3[num16 + 1].Curb - vector3) : (vector3 - list3[num16 - 1].Curb));
				Vector3 vector6 = ((vector5.LengthSquared() < 1E-08f) ? Vector3.UnitZ : new Vector3(Vector2.Normalize(new Vector2(vector5.Y, 0f - vector5.X)) * -1f, 0f));
				uint num23 = junctionMesh.Add(new Vector3(vector3, num19), vector6, new Vector2(num14 / 3.9f, 0.349f));
				uint num24 = junctionMesh.Add(new Vector3(vector3, num19 + num5), vector6, new Vector2(num14 / 3.9f, 0.343f));
				Vector2 vector7 = ((num16 + 1 < list3.Count) ? (list3[num16 + 1].Outer - vector4) : (vector4 - list3[num16 - 1].Outer));
				Vector3 normal = ((vector7.LengthSquared() < 1E-08f) ? (-vector6) : new Vector3(Vector2.Normalize(new Vector2(vector7.Y, 0f - vector7.X)), 0f));
				uint num25 = junctionMesh.Add(new Vector3(vector4, num20 + num5), normal, new Vector2(num15 / 3.9f, 0.343f));
				uint num26 = junctionMesh.Add(new Vector3(vector4, num20 - 0.4f), normal, new Vector2(num15 / 3.9f, 0.358f));
				uint num27 = junctionMesh.Add(new Vector3(vector3, num19 + 0.01f), Vector3.UnitZ, new Vector2(num14 / 3.9f, 0.35f));
				uint num28 = junctionMesh.Add(new Vector3(vector3 + new Vector2(vector6.X, vector6.Y) * 0.58f, num19 + 0.01f), Vector3.UnitZ, new Vector2(num14 / 3.9f, 0.373f));
				if (num16 > 0)
				{
					junctionMesh.Sidewalk.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num6, num7, num22 }));
					junctionMesh.Sidewalk.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num6, num22, num21 }));
					junctionMesh.Curb.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num8, num9, num24 }));
					junctionMesh.Curb.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num8, num24, num23 }));
					junctionMesh.Curb.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num12, num27, num28 }));
					junctionMesh.Curb.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num12, num28, num13 }));
					if (Vector2.DistanceSquared(list3[num16 - 1].Outer, vector4) > 1E-06f)
					{
						junctionMesh.Curb.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num11, num25, num10 }));
						junctionMesh.Curb.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3] { num11, num26, num25 }));
					}
				}
				num13 = num28;
				num12 = num27;
				num11 = num26;
				num10 = num25;
				num9 = num24;
				num8 = num23;
				num7 = num22;
				num6 = num21;
			}
			AddSidewalkCollision(junctionMesh, list3, num5);
		}
		AddAsphaltCollision(junctionMesh, junction, list, along, across);
		if (junction.Arms.Any((JunctionArm a) => !a.Trimmed))
		{
			for (int num29 = 0; num29 < junctionMesh.Positions.Count; num29++)
			{
				junctionMesh.Positions[num29] += new Vector3(0f, 0f, 0.05f);
			}
			for (int num30 = 0; num30 < junctionMesh.Collision.Count; num30++)
			{
				junctionMesh.Collision[num30] = junctionMesh.Collision[num30] with
				{
					Position = junctionMesh.Collision[num30].Position + new Vector3(0f, 0f, 0.05f)
				};
			}
		}
		return junctionMesh;
		float? BedHeight(Vector2 p)
		{
			return RoadJunctions.BedHeight(junction, p);
		}
		Vector2 SidewalkUv(Vector2 p)
		{
			return new Vector2(Vector2.Dot(p - P, across) / 8.5f, Vector2.Dot(p - P, along) / 8.5f);
		}
	}

	private static void AddAsphalt(JunctionMesh mesh, List<(Vector3 A, Vector3 B, Vector3 C)> triangles, Vector2 P, Vector2 along, Vector2 across)
	{
		foreach (var triangle in triangles)
		{
			Vector3 item = triangle.A;
			Vector3 item2 = triangle.B;
			Vector3 item3 = triangle.C;
			float num = MathF.Min(Across(item), MathF.Min(Across(item2), Across(item3)));
			float num2 = MathF.Max(Across(item), MathF.Max(Across(item2), Across(item3)));
			for (long num3 = (long)MathF.Floor(num / 3.6f); (float)num3 * 3.6f < num2; num3++)
			{
				int num4 = 3;
				List<Vector3> list = new List<Vector3>(num4);
				CollectionsMarshal.SetCount(list, num4);
				Span<Vector3> span = CollectionsMarshal.AsSpan(list);
				span[0] = item;
				span[1] = item2;
				span[2] = item3;
				List<Vector3> list2 = Clip(Clip(list, Across, (float)num3 * 3.6f, above: true), Across, (float)(num3 + 1) * 3.6f, above: false);
				if (list2.Count < 3)
				{
					continue;
				}
				uint num5 = mesh.Add(list2[0], Vector3.UnitZ, Uv(list2[0]));
				for (int i = 1; i + 1 < list2.Count; i++)
				{
					if (!(MathF.Abs(Cross(Flat(list2[i] - list2[0]), Flat(list2[i + 1] - list2[0]))) < 1E-06f))
					{
						mesh.Asphalt.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[3]
						{
							num5,
							mesh.Add(list2[i], Vector3.UnitZ, Uv(list2[i])),
							mesh.Add(list2[i + 1], Vector3.UnitZ, Uv(list2[i + 1]))
						}));
					}
				}
			}
		}
		float Across(Vector3 p)
		{
			return Vector2.Dot(Flat(p) - P, across);
		}
		Vector2 Uv(Vector3 p)
		{
			float num6 = Across(p) / 3.6f;
			float num7 = MathF.Floor(num6);
			float num8 = num6 - num7;
			bool flag = ((long)num7 & 1) != 0;
			return new Vector2(float.Lerp(0.025f, 0.145f, flag ? (1f - num8) : num8), Vector2.Dot(Flat(p) - P, along) / 24f);
		}
	}

	private static List<Vector3> Clip(List<Vector3> polygon, Func<Vector3, float> side, float at, bool above)
	{
		List<Vector3> list = new List<Vector3>(polygon.Count + 2);
		for (int i = 0; i < polygon.Count; i++)
		{
			Vector3 vector = polygon[i];
			Vector3 vector2 = polygon[(i + 1) % polygon.Count];
			float num = (side(vector) - at) * (float)(above ? 1 : (-1));
			float num2 = (side(vector2) - at) * (float)(above ? 1 : (-1));
			if (num >= 0f)
			{
				list.Add(vector);
			}
			if (num >= 0f != num2 >= 0f)
			{
				list.Add(Vector3.Lerp(vector, vector2, num / (num - num2)));
			}
		}
		return list;
	}

	private static float Cross(Vector2 a, Vector2 b)
	{
		return a.X * b.Y - a.Y * b.X;
	}

	private static void AddAsphaltCollision(JunctionMesh mesh, Junction junction, List<(Vector2 Point, float Z)> outline, Vector2 along, Vector2 across)
	{
		Vector2 P = Flat(junction.Center);
		(float, float, float)[] array = outline.Select(((Vector2 Point, float Z) p) => (X: Vector2.Dot(p.Point - P, along), Y: Vector2.Dot(p.Point - P, across), Z: p.Z)).ToArray();
		float num = array.Min(((float X, float Y, float Z) p) => p.Y);
		float num2 = array.Max(((float X, float Y, float Z) p) => p.Y);
		for (float num3 = num; num3 < num2 - 0.05f; num3 += 1.5f)
		{
			float num4 = MathF.Min(num2, num3 + 1.5f);
			float num5 = (num3 + num4) / 2f;
			List<(float, float)> list = new List<(float, float)>();
			for (int num6 = 0; num6 < array.Length; num6++)
			{
				(float, float, float) tuple = array[num6];
				(float, float, float) tuple2 = array[(num6 + 1) % array.Length];
				if (tuple.Item2 <= num5 != tuple2.Item2 <= num5)
				{
					float amount = (num5 - tuple.Item2) / (tuple2.Item2 - tuple.Item2);
					list.Add((float.Lerp(tuple.Item1, tuple2.Item1, amount), float.Lerp(tuple.Item3, tuple2.Item3, amount)));
				}
			}
			list.Sort(((float X, float Z) p, (float X, float Z) q) => p.X.CompareTo(q.X));
			for (int num7 = 0; num7 + 1 < list.Count; num7 += 2)
			{
				var (num8, z) = list[num7];
				var (num9, z2) = list[num7 + 1];
				if (!(num9 - num8 < 0.1f))
				{
					Vector3 a = new Vector3(P + along * num8 + across * num5, z);
					Vector3 b = new Vector3(P + along * num9 + across * num5, z2);
					AddBox(mesh, a, b, new Vector3(across, 0f), (num4 - num3) / 2f + 0.05f, 0.5f, "asphalt.physmat");
				}
			}
		}
	}

	private static void AddSidewalkCollision(JunctionMesh mesh, List<CornerPoint> path, float curb)
	{
		for (int i = 0; i + 1 < path.Count; i++)
		{
			path[i].Deconstruct(out var Curb, out var Outer, out var Z, out var OuterZ);
			Vector2 vector = Curb;
			Vector2 vector2 = Outer;
			float num = Z;
			float num2 = OuterZ;
			path[i + 1].Deconstruct(out Outer, out Curb, out OuterZ, out Z);
			Vector2 vector3 = Outer;
			Vector2 vector4 = Curb;
			float num3 = OuterZ;
			float num4 = Z;
			Vector2 vector5 = (vector + vector2) / 2f;
			Vector2 vector6 = (vector3 + vector4) / 2f;
			float num5 = MathF.Max(Vector2.Distance(vector, vector2), Vector2.Distance(vector3, vector4));
			if (!(Vector2.Distance(vector5, vector6) < 0.05f) && !(num5 < 0.1f))
			{
				Curb = vector2 + vector4 - vector - vector3;
				if (!(Curb.LengthSquared() < 1E-06f))
				{
					Vector2 value = Vector2.Normalize(vector2 + vector4 - vector - vector3);
					AddBox(mesh, new Vector3(vector5, (num + num2) / 2f + curb), new Vector3(vector6, (num3 + num4) / 2f + curb), new Vector3(value, 0f), num5 / 2f, 0.5f, "concrete.physmat");
				}
			}
		}
	}

	private static void AddBox(JunctionMesh mesh, Vector3 a, Vector3 b, Vector3 side, float half, float thickness, string material)
	{
		Vector3 vector = b - a;
		float num = vector.Length();
		if (!(num < 0.05f) && !(half < 0.05f))
		{
			vector /= num;
			Vector3 vector2 = Vector3.Normalize(side - vector * Vector3.Dot(side, vector));
			Vector3 vector3 = Vector3.Cross(vector, vector2);
			if (vector3.Z < 0f)
			{
				vector2 = -vector2;
				vector3 = -vector3;
			}
			Quaternion rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(vector.X, vector.Y, vector.Z, 0f, vector2.X, vector2.Y, vector2.Z, 0f, vector3.X, vector3.Y, vector3.Z, 0f, 0f, 0f, 0f, 1f)));
			Vector3 position = (a + b) / 2f - vector3 * (thickness / 2f);
			mesh.Collision.Add(new CollisionShape(CollisionShapeKind.Box, position, rotation, new Vector3(num / 2f + 0.02f, half, thickness / 2f))
			{
				Material = material
			});
		}
	}

	public static IEnumerable<TerrainShape> Ground(Junction junction, RoadGround ground)
	{
		List<CornerPoint>[] corners = CornerPaths(junction);
		List<(Vector2, float)> list = Outline(junction, corners);
		Vector2 vector = Flat(junction.Center);
		Vector3 item = new Vector3(vector, BedHeight(junction, vector) ?? junction.Center.Z);
		float half = 0.55f;
		List<Vector3> list2 = new List<Vector3> { item };
		for (int i = 0; i < list.Count; i++)
		{
			(Vector2, float) tuple = list[i];
			Vector2 item2 = tuple.Item1;
			float item3 = tuple.Item2;
			(Vector2, float) tuple2 = list[(i + 1) % list.Count];
			Vector2 item4 = tuple2.Item1;
			float item5 = tuple2.Item2;
			int num = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(item2, item4) / 1f));
			for (int j = 0; j < num; j++)
			{
				float amount = (float)j / (float)num;
				list2.Add(new Vector3(Vector2.Lerp(item2, item4, amount), float.Lerp(item3, item5, amount)));
				list2.Add(item);
			}
		}
		yield return Shape(junction.Key, list2);
		for (int k = 0; k < corners.Length; k++)
		{
			List<CornerPoint> list3 = corners[k];
			if (!Sidewalks(junction.Arms[k].Profile, junction.Arms[(k + 1) % corners.Length].Profile) || list3.Count < 2)
			{
				continue;
			}
			List<Vector3> rungs = new List<Vector3>();
			for (int l = 0; l + 1 < list3.Count; l++)
			{
				list3[l].Deconstruct(out var Curb, out var Outer, out var Z, out var OuterZ);
				Vector2 value = Curb;
				Vector2 value2 = Outer;
				float value3 = Z;
				float value4 = OuterZ;
				list3[l + 1].Deconstruct(out Outer, out Curb, out OuterZ, out Z);
				Vector2 value5 = Outer;
				Vector2 value6 = Curb;
				float value7 = OuterZ;
				float value8 = Z;
				int num2 = Math.Max(1, (int)MathF.Ceiling(MathF.Max(Vector2.Distance(value, value5), Vector2.Distance(value2, value6)) / 1f));
				for (int m = 0; m < num2; m++)
				{
					float amount2 = (float)m / (float)num2;
					Rung(Vector2.Lerp(value, value5, amount2), float.Lerp(value3, value7, amount2), Vector2.Lerp(value2, value6, amount2), float.Lerp(value4, value8, amount2));
				}
			}
			Rung(list3[list3.Count - 1].Curb, list3[list3.Count - 1].Z, list3[list3.Count - 1].Outer, list3[list3.Count - 1].OuterZ);
			yield return Shape($"{junction.Key}#{k}", rungs);
			void Rung(Vector2 curb, float z, Vector2 outer, float outerZ)
			{
				rungs.Add(new Vector3(curb, BedHeight(junction, curb) ?? z));
				rungs.Add(new Vector3(outer, BedHeight(junction, outer) ?? outerZ));
			}
		}
		TerrainShape Shape(string key, List<Vector3> line)
		{
			return new TerrainShape("~junction:" + key, line.ToArray(), half, ground.Slope, ground.Margin, ground.ClearPlants);
		}
	}

	public static RoadGround? GroundOf(Junction junction, IReadOnlyDictionary<string, RoadDefinition> roads)
	{
		return (from a in junction.Arms
			where a.Trimmed
			select (!roads.TryGetValue(a.RoadId, out RoadDefinition value)) ? null : value.Ground).OfType<RoadGround>().FirstOrDefault();
	}

	public static IEnumerable<TerrainShape> Grounds(JunctionPlan plan, IReadOnlyDictionary<string, RoadDefinition> roads)
	{
		return plan.Junctions.SelectMany((Junction j) =>
		{
			RoadGround roadGround = GroundOf(j, roads);
			return ((object)roadGround == null) ? Array.Empty<TerrainShape>() : Ground(j, roadGround);
		});
	}
}
