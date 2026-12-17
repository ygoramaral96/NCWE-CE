// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core.Navigation;

public static class NavPatcher
{
	private readonly record struct Corner(Vector3 P, int Origin = -1, int OnA = -1, int OnB = -1)
	{
		public bool IsOn(int a, int b)
		{
			if (Origin != a && Origin != b)
			{
				if (OnA == a)
				{
					return OnB == b;
				}
				return false;
			}
			return true;
		}
	}

	private sealed class Soup(float climb)
	{
		private readonly List<Vector3> _vertices = new List<Vector3>();

		private readonly List<(int Origin, int OnA, int OnB)> _from = new List<(int, int, int)>();

		private readonly List<NavTriangle> _triangles = new List<NavTriangle>();

		private readonly List<byte> _sides = new List<byte>();

		private readonly List<byte> _made = new List<byte>();

		private readonly List<float> _reach = new List<float>();

		private const byte Kept = 1;

		private const byte Made = 2;

		private const byte Whole = 4;

		private readonly Dictionary<(int, int), List<int>> _places = new Dictionary<(int, int), List<int>>();

		private readonly Dictionary<int, float> _settled = new Dictionary<int, float>();

		private int Vertex(Vector3 p, float reach, byte side, int origin = -1, int onA = -1, int onB = -1)
		{
			(int, int) key = ((int)MathF.Round(p.X * 1000f), (int)MathF.Round(p.Y * 1000f));
			if (!_places.TryGetValue(key, out List<int> value))
			{
				value = (_places[key] = new List<int>(1));
			}
			int num = -1;
			float num2 = ((reach > 0f) ? reach : 0.0001f);
			foreach (int item in value)
			{
				if (MathF.Abs(_vertices[item].Z - p.Z) <= num2)
				{
					num = item;
					num2 = MathF.Abs(_vertices[item].Z - p.Z);
				}
			}
			if (num >= 0)
			{
				if (_from[num].Origin < 0 && _from[num].OnA < 0 && (origin >= 0 || onA >= 0))
				{
					_from[num] = (origin, onA, onB);
				}
				if (side == 2 && reach > 0f && (_sides[num] & 2) == 0 && _from[num].Origin < 0)
				{
					_settled[num] = p.Z;
				}
				_sides[num] |= side;
				_reach[num] = MathF.Max(_reach[num], reach);
				return num;
			}
			_vertices.Add(p);
			_from.Add((origin, onA, onB));
			_sides.Add(side);
			_reach.Add(reach);
			value.Add(_vertices.Count - 1);
			return _vertices.Count - 1;
		}

		public void Add(Corner a, Corner b, Corner c, NavArea area, ushort flags, NavPolyKind kind, bool whole = false)
		{
			int num = Vertex(a.P, 0f, 1, a.Origin, a.OnA, a.OnB);
			int num2 = Vertex(b.P, 0f, 1, b.Origin, b.OnA, b.OnB);
			int num3 = Vertex(c.P, 0f, 1, c.Origin, c.OnA, c.OnB);
			if (num != num2 && num2 != num3 && num3 != num)
			{
				_triangles.Add(new NavTriangle(num, num2, num3, area, flags, kind));
				_made.Add((byte)((!whole) ? 1 : 5));
			}
		}

		public void AddMade(Vector3 a, Vector3 b, Vector3 c, NavArea area, float reachA, float reachB, float reachC)
		{
			int num = Vertex(a, reachA, 2);
			int num2 = Vertex(b, reachB, 2);
			int num3 = Vertex(c, reachC, 2);
			if (num != num2 && num2 != num3 && num3 != num)
			{
				_triangles.Add(new NavTriangle(num, num2, num3, area, FlagsOf(area)));
				_made.Add(2);
			}
		}

		private void Split(int t, int corner, int v)
		{
			NavTriangle navTriangle = _triangles[t];
			int a = corner switch
			{
				1 => navTriangle.B, 
				0 => navTriangle.A, 
				_ => navTriangle.C, 
			};
			int b = corner switch
			{
				1 => navTriangle.C, 
				0 => navTriangle.B, 
				_ => navTriangle.A, 
			};
			int c = corner switch
			{
				1 => navTriangle.A, 
				0 => navTriangle.C, 
				_ => navTriangle.B, 
			};
			byte b2 = (byte)(_made[t] & 3);
			_triangles[t] = new NavTriangle(a, v, c, navTriangle.Area, navTriangle.Flags, navTriangle.Kind);
			_made[t] = b2;
			_triangles.Add(new NavTriangle(v, b, c, navTriangle.Area, navTriangle.Flags, navTriangle.Kind));
			_made.Add(b2);
			_sides[v] |= b2;
		}

		public void JoinEdges(Vector3[] vertices)
		{
			for (int i = 0; i < _vertices.Count; i++)
			{
				(int Origin, int OnA, int OnB) tuple = _from[i];
				int item = tuple.OnA;
				int item2 = tuple.OnB;
				if (item < 0)
				{
					continue;
				}
				Vector3 vector = vertices[item];
				Vector3 vector2 = vertices[item2] - vector;
				float num = vector2.LengthSquared();
				if (num < 1E-12f)
				{
					continue;
				}
				float num2 = Vector3.Dot(_vertices[i] - vector, vector2) / num;
				for (int j = 0; j < _triangles.Count; j++)
				{
					NavTriangle navTriangle = _triangles[j];
					if (navTriangle.A == i || navTriangle.B == i || navTriangle.C == i)
					{
						continue;
					}
					for (int k = 0; k < 3; k++)
					{
						int num3 = k switch
						{
							1 => navTriangle.B, 
							0 => navTriangle.A, 
							_ => navTriangle.C, 
						};
						int num4 = k switch
						{
							1 => navTriangle.C, 
							0 => navTriangle.B, 
							_ => navTriangle.A, 
						};
						if (OnEdge(num3, item, item2) && OnEdge(num4, item, item2))
						{
							float x = Vector3.Dot(_vertices[num3] - vector, vector2) / num;
							float y = Vector3.Dot(_vertices[num4] - vector, vector2) / num;
							if (!(num2 <= MathF.Min(x, y)) && !(num2 >= MathF.Max(x, y)))
							{
								Split(j, k, i);
								break;
							}
						}
					}
				}
			}
		}

		private bool OnEdge(int vertex, int a, int b)
		{
			if (_from[vertex].Origin != a && _from[vertex].Origin != b)
			{
				if (_from[vertex].OnA == a)
				{
					return _from[vertex].OnB == b;
				}
				return false;
			}
			return true;
		}

		public void JoinSeams((int Axis, float Value)[] lines)
		{
			foreach (var (index, z) in _settled)
			{
				List<Vector3> vertices = _vertices;
				Vector3 value = _vertices[index];
				value.Z = z;
				vertices[index] = value;
			}
			_settled.Clear();
			for (int i = 0; i < lines.Length; i++)
			{
				(int, float) tuple = lines[i];
				int axis = tuple.Item1;
				float item = tuple.Item2;
				List<int> list = new List<int>();
				for (int j = 0; j < _vertices.Count; j++)
				{
					if (MathF.Abs(((axis == 0) ? _vertices[j].X : _vertices[j].Y) - item) <= 0.0002f)
					{
						list.Add(j);
					}
				}
				if (list.Count < 3)
				{
					continue;
				}
				HashSet<int> set = new HashSet<int>(list);
				foreach (int item2 in list)
				{
					if ((_sides[item2] & 2) != 0 || _from[item2].Origin >= 0)
					{
						continue;
					}
					List<(int, int, float, float)> list2 = Passing(item2);
					if (list2.Count != 0)
					{
						(int, int, float, float) tuple2 = list2.MinBy(((int Triangle, int Corner, float Apart, float Height) e) => e.Apart);
						List<Vector3> vertices2 = _vertices;
						Vector3 value = _vertices[item2];
						value.Z = tuple2.Item4;
						vertices2[item2] = value;
					}
				}
				foreach (int item3 in list)
				{
					List<(int, int, float, float)> list3 = Passing(item3);
					if (list3.Count == 0)
					{
						continue;
					}
					float num3 = list3.Min(((int Triangle, int Corner, float Apart, float Height) e) => e.Apart);
					foreach (var item4 in list3)
					{
						var (t, corner, _, _) = item4;
						if (item4.Item3 <= MathF.Max(num3 + 0.05f, climb + 0.01f))
						{
							Split(t, corner, item3);
						}
					}
				}
				List<(int Triangle, int Corner, float Apart, float Height)> Passing(int v)
				{
					Vector3 vector = _vertices[v];
					float num4 = ((axis == 0) ? vector.Y : vector.X);
					byte b = _sides[v];
					List<(int, int, float, float)> list4 = new List<(int, int, float, float)>();
					for (int k = 0; k < _triangles.Count; k++)
					{
						NavTriangle navTriangle = _triangles[k];
						if ((b & ~_made[k] & 3) != 0 && navTriangle.A != v && navTriangle.B != v && navTriangle.C != v)
						{
							for (int l = 0; l < 3; l++)
							{
								int num5 = l switch
								{
									1 => navTriangle.B, 
									0 => navTriangle.A, 
									_ => navTriangle.C, 
								};
								int num6 = l switch
								{
									1 => navTriangle.C, 
									0 => navTriangle.B, 
									_ => navTriangle.A, 
								};
								if (set.Contains(num5) && set.Contains(num6))
								{
									Vector3 vector2 = _vertices[num5];
									Vector3 vector3 = _vertices[num6];
									float num7 = ((axis == 0) ? vector2.Y : vector2.X);
									float num8 = ((axis == 0) ? vector3.Y : vector3.X) - num7;
									if (!(MathF.Abs(num8) <= 0.002f))
									{
										float num9 = (num4 - num7) / num8;
										if (!(num9 * MathF.Abs(num8) <= 0.001f) && !((1f - num9) * MathF.Abs(num8) <= 0.001f))
										{
											float num10 = vector2.Z + (vector3.Z - vector2.Z) * num9;
											float num11 = MathF.Abs(vector.Z - num10);
											if (num11 <= MathF.Max(climb + 0.01f, MathF.Max(_reach[v], MathF.Min(_reach[num5], _reach[num6]))))
											{
												list4.Add((k, l, num11, num10));
											}
											break;
										}
									}
								}
							}
						}
					}
					return list4;
				}
			}
		}

		public (Vector3[] Vertices, NavTriangle[] Triangles) Finish()
		{
			Dictionary<int, int> map = new Dictionary<int, int>();
			List<Vector3> vertices = new List<Vector3>();
			List<NavTriangle> list = new List<NavTriangle>(_triangles.Count);
			HashSet<(int, int, int)> hashSet = new HashSet<(int, int, int)>();
			for (int i = 0; i < _triangles.Count; i++)
			{
				NavTriangle navTriangle = _triangles[i];
				if (navTriangle.A == navTriangle.B || navTriangle.B == navTriangle.C || navTriangle.C == navTriangle.A)
				{
					continue;
				}
				Vector3 vector = _vertices[navTriangle.A];
				Vector3 vector2 = _vertices[navTriangle.B];
				Vector3 vector3 = _vertices[navTriangle.C];
				if ((_made[i] & 4) != 0 || !((vector2.X - vector.X) * (vector3.Y - vector.Y) - (vector3.X - vector.X) * (vector2.Y - vector.Y) > -1E-06f))
				{
					int num = Math.Min(navTriangle.A, Math.Min(navTriangle.B, navTriangle.C));
					int num2 = Math.Max(navTriangle.A, Math.Max(navTriangle.B, navTriangle.C));
					if (hashSet.Add((num, navTriangle.A + navTriangle.B + navTriangle.C - num - num2, num2)))
					{
						list.Add(navTriangle with
						{
							A = Map(navTriangle.A),
							B = Map(navTriangle.B),
							C = Map(navTriangle.C)
						});
					}
				}
			}
			return (Vertices: vertices.ToArray(), Triangles: list.ToArray());
			int Map(int v)
			{
				if (!map.TryGetValue(v, out var value))
				{
					value = (map[v] = vertices.Count);
					vertices.Add(_vertices[v]);
				}
				return value;
			}
		}
	}

	private const int Margin = 2;

	private const float OnLine = 0.0002f;

	private const float NoArea = 1E-06f;

	private const int MostSteps = 15;

	public static ushort FlagsOf(NavArea area)
	{
		return area switch
		{
			NavArea.Crouchable => (ushort)2, 
			NavArea.Drones => (ushort)4, 
			_ => (ushort)3, 
		};
	}

	public static NavRect RectOf(NavZone zone, int tileX, int tileY)
	{
		(Vector2 Minimum, Vector2 Maximum) tuple = zone.FlatBounds();
		Vector2 item = tuple.Minimum;
		Vector2 item2 = tuple.Maximum;
		float num = NavTile.Edge(tileX);
		float num2 = NavTile.Edge(tileY);
		return new NavRect(Math.Clamp((int)MathF.Floor((item.X - num) / 0.1f) - 2, 0, 324), Math.Clamp((int)MathF.Floor((item.Y - num2) / 0.1f) - 2, 0, 324), Math.Clamp((int)MathF.Ceiling((item2.X - num) / 0.1f) + 2, 0, 324), Math.Clamp((int)MathF.Ceiling((item2.Y - num2) / 0.1f) + 2, 0, 324));
	}

	public static NavTile? Patch(NavPatchInput input, INavMesher mesher, Func<Vector3, Vector3, NavGeometry> collision)
	{
		List<NavRect> list = NavRect.Merge(input.Zones.Select((NavZone z) => RectOf(z, input.X, input.Y)));
		if (list.Count == 0)
		{
			return null;
		}
		NavTile original = input.Original;
		float west = NavTile.Edge(input.X);
		float south = NavTile.Edge(input.Y);
		float num = original?.Minimum.Z ?? input.MinimumUp;
		float num2 = original?.Maximum.Z ?? input.MaximumUp;
		float num3 = MathF.Min(num, input.Zones.Min((NavZone z) => z.Bottom)) - 6f;
		int num4 = (int)MathF.Ceiling((num - num3) / 0.3f) + 8;
		Soup soup = new Soup(input.Agent.Climb);
		(NavRect, float, float, float, float)[] array = list.Select((NavRect item5) => (Rect: item5, West: west + (float)item5.X0 * 0.1f, South: south + (float)item5.Y0 * 0.1f, East: west + (float)item5.X1 * 0.1f, North: south + (float)item5.Y1 * 0.1f)).ToArray();
		int num5 = original?.GroundCount ?? 0;
		bool flag = false;
		List<List<Corner>> list2 = new List<List<Corner>>();
		List<List<Corner>> list3 = new List<List<Corner>>();
		(NavRect, float, float, float, float)[] array2;
		for (int num6 = 0; num6 < num5; num6++)
		{
			NavPoly navPoly = original.Polys[num6];
			Corner corner = new Corner(original.Vertices[navPoly.A], navPoly.A);
			Corner corner2 = new Corner(original.Vertices[navPoly.B], navPoly.B);
			Corner corner3 = new Corner(original.Vertices[navPoly.C], navPoly.C);
			list2.Clear();
			List<List<Corner>> list4 = list2;
			int num7 = 3;
			List<Corner> list5 = new List<Corner>(num7);
			CollectionsMarshal.SetCount(list5, num7);
			Span<Corner> span = CollectionsMarshal.AsSpan(list5);
			span[0] = corner;
			span[1] = corner2;
			span[2] = corner3;
			list4.Add(list5);
			bool flag2 = true;
			array2 = array;
			for (num7 = 0; num7 < array2.Length; num7++)
			{
				(NavRect, float, float, float, float) tuple = array2[num7];
				list3.Clear();
				foreach (List<Corner> item5 in list2)
				{
					if (Outside(item5, original.Vertices, tuple.Item2, tuple.Item3, tuple.Item4, tuple.Item5, list3))
					{
						flag2 = false;
					}
				}
				List<List<Corner>> list6 = list3;
				list3 = list2;
				list2 = list6;
			}
			if (flag2)
			{
				soup.Add(corner, corner2, corner3, navPoly.Area, navPoly.Flags, navPoly.Kind, whole: true);
				continue;
			}
			flag = true;
			foreach (List<Corner> item6 in list2)
			{
				for (int num8 = 1; num8 + 1 < item6.Count; num8++)
				{
					soup.Add(item6[0], item6[num8], item6[num8 + 1], navPoly.Area, navPoly.Flags, navPoly.Kind);
				}
			}
		}
		bool flag3 = false;
		array2 = array;
		for (int num7 = 0; num7 < array2.Length; num7++)
		{
			(NavRect Rect, float West, float South, float East, float North) r = array2[num7];
			NavFloorGrid grid = new NavFloorGrid(r.Rect, west, south, num, num4);
			for (int num9 = 0; num9 < num5; num9++)
			{
				NavPoly navPoly2 = original.Polys[num9];
				Vector3 a = original.Vertices[navPoly2.A];
				Vector3 b = original.Vertices[navPoly2.B];
				Vector3 c = original.Vertices[navPoly2.C];
				if (!(MathF.Max(a.X, MathF.Max(b.X, c.X)) < r.West) && !(MathF.Min(a.X, MathF.Min(b.X, c.X)) > r.East) && !(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) < r.South) && !(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) > r.North))
				{
					grid.Rasterize(a, b, c, navPoly2.Area);
				}
			}
			NavZone[] array3 = input.Zones.Where((NavZone z) => !RectOf(z, input.X, input.Y).IsEmpty && RectOf(z, input.X, input.Y).Near(r.Rect, 0)).ToArray();
			NavFloorGrid navFloorGrid = null;
			bool[] rebuiltCells = new bool[r.Rect.Width * r.Rect.Height];
			NavZone[] array4 = array3;
			foreach (NavZone zone in array4)
			{
				switch (zone.Kind)
				{
				case NavZoneKind.Rebuild:
				{
					if (navFloorGrid == null)
					{
						NavZone[] source = array3.Where((NavZone z) => z.Kind == NavZoneKind.Rebuild).ToArray();
						float num11 = source.Min((NavZone z) => z.Bottom);
						float num12 = source.Max((NavZone z) => z.Top);
						float num13 = input.Agent.Radius + 1.5f;
						NavGeometry geometry = collision(new Vector3(r.West - num13, r.South - num13, num11 - input.Agent.Climb - 1f), new Vector3(r.East + num13, r.North + num13, num12 + input.Agent.Height + 1f));
						navFloorGrid = mesher.Generate(grid, geometry, input.Agent, num11, num12);
					}
					NavFloorGrid found = navFloorGrid;
					int climb = (int)MathF.Floor(input.Agent.Climb / 0.3f + 0.001f);
					grid.ForEachIn(zone, (int i, int j, int low, int high) =>
					{
						NavFloor[] array8 = (from f in grid.At(i, j)
							where f.Step >= low && f.Step <= high
							select f).ToArray();
						grid.Remove(i, j, low, high);
						rebuiltCells[j * r.Rect.Width + i] = true;
						foreach (NavFloor item7 in found.At(i + 2, j + 2))
						{
							if (item7.Step >= low && item7.Step <= high)
							{
								NavArea area = item7.Area;
								if (area == NavArea.Regular)
								{
									NavFloor[] array9 = array8;
									for (int num28 = 0; num28 < array9.Length; num28++)
									{
										NavFloor navFloor = array9[num28];
										if (Math.Abs(navFloor.Step - item7.Step) <= climb)
										{
											area = navFloor.Area;
											break;
										}
									}
								}
								grid.Add(i, j, item7.Step, area);
							}
						}
					});
					break;
				}
				case NavZoneKind.Walkable:
				{
					int step = (int)MathF.Ceiling((zone.Bottom - num) / 0.3f - 0.05f) + num4;
					grid.ForEachIn(zone, (int i, int j, int low, int high) =>
					{
						grid.Remove(i, j, low, high);
						grid.Add(i, j, step, zone.Area);
					});
					break;
				}
				case NavZoneKind.Block:
					grid.ForEachIn(zone, (int i, int j, int low, int high) =>
					{
						grid.Remove(i, j, low, high);
					});
					break;
				default:
					grid.ForEachIn(zone, (int i, int j, int low, int high) =>
					{
						grid.SetArea(i, j, low, high, zone.Area);
					});
					break;
				}
			}
			int num14 = (int)MathF.Floor(input.Agent.Climb / 0.3f + 0.001f);
			int num15 = num14;
			if (navFloorGrid != null)
			{
				List<int> list7 = new List<int>();
				for (int num16 = 0; num16 < r.Rect.Height; num16++)
				{
					for (int num17 = 0; num17 < r.Rect.Width; num17++)
					{
						if (rebuiltCells[num16 * r.Rect.Width + num17] || (num17 >= 4 && num16 >= 4 && num17 < r.Rect.Width - 4 && num16 < r.Rect.Height - 4))
						{
							continue;
						}
						foreach (NavFloor item8 in grid.At(num17, num16))
						{
							int num18 = 16;
							foreach (NavFloor item9 in navFloorGrid.At(num17 + 2, num16 + 2))
							{
								num18 = Math.Min(num18, Math.Abs(item9.Step - item8.Step));
							}
							if (num18 <= 15)
							{
								list7.Add(num18);
							}
						}
					}
				}
				list7.Sort();
				int num19 = ((list7.Count != 0) ? list7[(int)((float)(list7.Count - 1) * 0.9f)] : 0);
				if (num19 > 1)
				{
					num15 = Math.Min(15, num19 + 2);
				}
				for (int num20 = 0; num20 < r.Rect.Height; num20++)
				{
					for (int num21 = 0; num21 < r.Rect.Width; num21++)
					{
						if (rebuiltCells[num20 * r.Rect.Width + num21])
						{
							continue;
						}
						foreach (NavFloor item10 in navFloorGrid.At(num21 + 2, num20 + 2))
						{
							grid.MoveNearest(num21, num20, item10.Step, num15);
						}
					}
				}
			}
			if (!grid.Any)
			{
				continue;
			}
			NavPatchMesh navPatchMesh = mesher.Mesh(grid, input.Agent);
			Vector3[] array5 = new Vector3[navPatchMesh.Vertices.Count];
			float[] array6 = new float[navPatchMesh.Vertices.Count];
			for (int num22 = 0; num22 < array5.Length; num22++)
			{
				var (num23, num24, step2) = navPatchMesh.Vertices[num22];
				array5[num22] = new Vector3(grid.CornerX(num23), grid.CornerY(num24), grid.Up(step2));
				bool flag4 = num23 <= 0.001f || num24 <= 0.001f || num23 >= (float)r.Rect.Width - 0.001f || num24 >= (float)r.Rect.Height - 0.001f;
				ref float reference = ref array6[num22];
				float num25;
				if (flag4)
				{
					num25 = ((num15 > num14 && GoesOn(navFloorGrid, r.Rect, num23, num24, step2, num14 + 1)) ? ((float)num15 * 0.3f + 0.01f) : (input.Agent.Climb + 0.01f));
				}
				else
				{
					num25 = 0f;
				}
				reference = num25;
			}
			foreach (var triangle in navPatchMesh.Triangles)
			{
				int item = triangle.A;
				int item2 = triangle.B;
				int item3 = triangle.C;
				NavArea item4 = triangle.Area;
				bool flag5 = Vector3.Cross(array5[item2] - array5[item], array5[item3] - array5[item]).Z > 0f;
				soup.AddMade(array5[item], array5[flag5 ? item3 : item2], array5[flag5 ? item2 : item3], item4, array6[item], array6[flag5 ? item3 : item2], array6[flag5 ? item2 : item3]);
				flag3 = true;
			}
		}
		if (!flag && !flag3)
		{
			return null;
		}
		soup.JoinEdges(original?.Vertices ?? Array.Empty<Vector3>());
		soup.JoinSeams(array.SelectMany(((NavRect Rect, float West, float South, float East, float North) tuple4) => new (int, float)[4]
		{
			(0, tuple4.West),
			(0, tuple4.East),
			(1, tuple4.South),
			(1, tuple4.North)
		}).ToArray());
		var (array7, triangles) = soup.Finish();
		if (array7.Length != 0)
		{
			float num26 = array7.Min((Vector3 v) => v.Z);
			float num27 = array7.Max((Vector3 v) => v.Z);
			if (num26 < num)
			{
				num -= MathF.Ceiling((num - num26) / 0.3f) * 0.3f;
			}
			if (num27 > num2)
			{
				num2 += MathF.Ceiling((num27 - num2) / 0.3f) * 0.3f;
			}
		}
		NavLinkSource[] links = ((original == null) ? Array.Empty<NavLinkSource>() : NavTileBuilder.Sources(original).Links);
		int linkAllowance = ((original == null) ? (-1) : (original.LinkCapacity - 3 * num5 - 2 * original.Polys.Take(num5).Sum((NavPoly p) => (p.NeighbourA >> 15) + (p.NeighbourB >> 15) + (p.NeighbourC >> 15))));
		return NavTileBuilder.Build(input.X, input.Y, input.Agent, num, num2, array7, triangles, links, linkAllowance);
	}

	private static bool GoesOn(NavFloorGrid generated, NavRect rect, float i, float j, int step, int within)
	{
		int ci = (int)MathF.Floor(i);
		int cj = (int)MathF.Floor(j);
		if ((!(i <= 0.001f) || (!Beside(alongJ: true, -1) && !Beside(alongJ: true, -2))) && (!(i >= (float)rect.Width - 0.001f) || (!Beside(alongJ: true, rect.Width) && !Beside(alongJ: true, rect.Width + 1))) && (!(j <= 0.001f) || (!Beside(alongJ: false, -1) && !Beside(alongJ: false, -2))))
		{
			if (j >= (float)rect.Height - 0.001f)
			{
				if (!Beside(alongJ: false, rect.Height))
				{
					return Beside(alongJ: false, rect.Height + 1);
				}
				return true;
			}
			return false;
		}
		return true;
		bool At(int x, int y)
		{
			if (x < -2 || y < -2 || x >= rect.Width + 2 || y >= rect.Height + 2)
			{
				return false;
			}
			foreach (NavFloor item in generated.At(x + 2, y + 2))
			{
				if (Math.Abs(item.Step - step) <= within)
				{
					return true;
				}
			}
			return false;
		}
		bool Beside(bool alongJ, int outside)
		{
			for (int k = -1; k <= 0; k++)
			{
				if (alongJ ? At(outside, cj + k) : At(ci + k, outside))
				{
					return true;
				}
			}
			return false;
		}
	}

	private static bool Outside(List<Corner> polygon, Vector3[] vertices, float west, float south, float east, float north, List<List<Corner>> result)
	{
		if (Area(Half(Half(Half(Half(polygon, vertices, 0, west, below: false), vertices, 0, east, below: true), vertices, 1, south, below: false), vertices, 1, north, below: true)) < 1E-06f)
		{
			result.Add(polygon);
			return false;
		}
		Keep(Half(polygon, vertices, 0, west, below: true));
		List<Corner> polygon2 = Half(polygon, vertices, 0, west, below: false);
		Keep(Half(polygon2, vertices, 0, east, below: false));
		List<Corner> polygon3 = Half(polygon2, vertices, 0, east, below: true);
		Keep(Half(polygon3, vertices, 1, south, below: true));
		Keep(Half(Half(polygon3, vertices, 1, south, below: false), vertices, 1, north, below: false));
		return true;
		void Keep(List<Corner> part)
		{
			if (Area(part) >= 1E-06f)
			{
				result.Add(part);
			}
		}
	}

	private static List<Corner> Half(List<Corner> polygon, Vector3[] vertices, int axis, float value, bool below)
	{
		List<Corner> list = new List<Corner>(polygon.Count + 2);
		for (int i = 0; i < polygon.Count; i++)
		{
			Corner corner = polygon[i];
			Corner to = polygon[(i + 1) % polygon.Count];
			float num = ((axis == 0) ? corner.P.X : corner.P.Y) - value;
			float num2 = ((axis == 0) ? to.P.X : to.P.Y) - value;
			int num3 = ((num < -0.0002f) ? (-1) : ((num > 0.0002f) ? 1 : 0));
			int num4 = ((num2 < -0.0002f) ? (-1) : ((num2 > 0.0002f) ? 1 : 0));
			if (num3 == 0 || num3 < 0 == below)
			{
				list.Add(corner);
			}
			if (num3 * num4 < 0)
			{
				list.Add(Crossing(corner, to, vertices, axis, value));
			}
		}
		return list;
	}

	private static Corner Crossing(Corner from, Corner to, Vector3[] vertices, int axis, float value)
	{
		int num = -1;
		int num2 = -1;
		if (from.Origin >= 0 && to.Origin >= 0)
		{
			int num3 = Math.Min(from.Origin, to.Origin);
			num2 = Math.Max(from.Origin, to.Origin);
			num = num3;
		}
		else if (from.OnA >= 0 && to.IsOn(from.OnA, from.OnB))
		{
			int onA = from.OnA;
			num2 = from.OnB;
			num = onA;
		}
		else if (to.OnA >= 0 && from.IsOn(to.OnA, to.OnB))
		{
			int onA2 = to.OnA;
			num2 = to.OnB;
			num = onA2;
		}
		Vector3 vector = ((num >= 0) ? vertices[num] : from.P);
		Vector3 vector2 = ((num >= 0) ? vertices[num2] : to.P);
		if (vector.X > vector2.X || (vector.X == vector2.X && (vector.Y > vector2.Y || (vector.Y == vector2.Y && vector.Z > vector2.Z))))
		{
			Vector3 vector3 = vector2;
			vector2 = vector;
			vector = vector3;
		}
		float num4 = ((axis == 0) ? vector.X : vector.Y);
		float num5 = ((axis == 0) ? vector2.X : vector2.Y);
		Vector3 p = vector + (vector2 - vector) * ((value - num4) / (num5 - num4));
		if (axis == 0)
		{
			p.X = value;
		}
		else
		{
			p.Y = value;
		}
		return new Corner(p, -1, num, num2);
	}

	private static float Area(List<Corner> polygon)
	{
		float num = 0f;
		for (int i = 1; i + 1 < polygon.Count; i++)
		{
			num += MathF.Abs((polygon[i].P.X - polygon[0].P.X) * (polygon[i + 1].P.Y - polygon[0].P.Y) - (polygon[i + 1].P.X - polygon[0].P.X) * (polygon[i].P.Y - polygon[0].P.Y));
		}
		return num;
	}
}
