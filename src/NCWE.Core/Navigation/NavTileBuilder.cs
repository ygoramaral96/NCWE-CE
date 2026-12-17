// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;

namespace NCWE.Core.Navigation;

public static class NavTileBuilder
{
	private struct Item
	{
		public int Poly;

		public ushort MinX;

		public ushort MinUp;

		public ushort MinY;

		public ushort MaxX;

		public ushort MaxUp;

		public ushort MaxY;
	}

	private const float OnBorder = 0.005f;

	public static NavTile Build(int x, int y, NavAgentSettings agent, float minimumUp, float maximumUp, IReadOnlyList<Vector3> vertices, IReadOnlyList<NavTriangle> triangles, IReadOnlyList<NavLinkSource> links, int linkAllowance = -1)
	{
		if (vertices.Count + 2 * links.Count > 65535 || triangles.Count + links.Count >= 32768)
		{
			throw new InvalidOperationException($"Navigation tile ({x}; {y}) is too dense: {triangles.Count} triangles.");
		}
		NavTile tile = new NavTile
		{
			X = x,
			Y = y,
			AgentHeight = agent.Height,
			AgentRadius = agent.Radius,
			AgentClimb = agent.Climb,
			Minimum = new Vector3(NavTile.Edge(x), NavTile.Edge(y), minimumUp),
			Maximum = new Vector3(NavTile.FarEdge(x), NavTile.FarEdge(y), maximumUp),
			FirstLinkPoly = triangles.Count
		};
		tile.Vertices = new Vector3[vertices.Count + 2 * links.Count];
		for (int i = 0; i < vertices.Count; i++)
		{
			tile.Vertices[i] = vertices[i];
		}
		Dictionary<(int, int), int> edges = new Dictionary<(int, int), int>(triangles.Count * 3);
		for (int j = 0; j < triangles.Count; j++)
		{
			NavTriangle navTriangle = triangles[j];
			Own(navTriangle.A, navTriangle.B, j);
			Own(navTriangle.B, navTriangle.C, j);
			Own(navTriangle.C, navTriangle.A, j);
		}
		tile.Polys = new NavPoly[triangles.Count + links.Count];
		int portals = 0;
		for (int k = 0; k < triangles.Count; k++)
		{
			NavTriangle navTriangle2 = triangles[k];
			ushort neighbourA = Across(navTriangle2.A, navTriangle2.B);
			ushort neighbourB = Across(navTriangle2.B, navTriangle2.C);
			ushort neighbourC = Across(navTriangle2.C, navTriangle2.A);
			tile.Polys[k] = new NavPoly((ushort)navTriangle2.A, (ushort)navTriangle2.B, (ushort)navTriangle2.C, neighbourA, neighbourB, neighbourC, navTriangle2.Flags, 3, navTriangle2.Area, navTriangle2.Kind);
		}
		tile.Links = new NavOffMeshLink[links.Count];
		for (int l = 0; l < links.Count; l++)
		{
			int num = vertices.Count + 2 * l;
			int num2 = triangles.Count + l;
			tile.Vertices[num] = links[l].Link.Start;
			tile.Vertices[num + 1] = links[l].Link.End;
			tile.Polys[num2] = new NavPoly((ushort)num, (ushort)(num + 1), 0, 0, 0, 0, links[l].Flags, 2, links[l].Area, NavPolyKind.Link);
			NavOffMeshLink[] links2 = tile.Links;
			int num3 = l;
			NavLinkSource navLinkSource = links[l];
			links2[num3] = navLinkSource.Link with
			{
				Poly = (ushort)num2
			};
		}
		tile.LinkCapacity = 3 * triangles.Count + 2 * portals + Math.Max(linkAllowance, 4 * links.Count);
		tile.Tree = Tree(tile);
		return tile;
		ushort Across(int from, int to)
		{
			if (edges.TryGetValue((to, from), out var value))
			{
				if (value < 0 || edges[(from, to)] < 0)
				{
					return 0;
				}
				return (ushort)(value + 1);
			}
			Vector3 vector = vertices[from];
			Vector3 vector2 = vertices[to];
			int num4;
			if (Near(vector.X, tile.Minimum.X) && Near(vector2.X, tile.Minimum.X))
			{
				num4 = 4;
			}
			else if (Near(vector.Y, tile.Maximum.Y) && Near(vector2.Y, tile.Maximum.Y))
			{
				num4 = 2;
			}
			else if (Near(vector.X, tile.Maximum.X) && Near(vector2.X, tile.Maximum.X))
			{
				num4 = 0;
			}
			else
			{
				if (!Near(vector.Y, tile.Minimum.Y) || !Near(vector2.Y, tile.Minimum.Y))
				{
					return 0;
				}
				num4 = 6;
			}
			portals++;
			return (ushort)(0x8000 | num4);
		}
		void Own(int from, int to, int triangle)
		{
			if (!edges.TryAdd((from, to), triangle))
			{
				edges[(from, to)] = -1;
			}
		}
	}

	private static bool Near(float a, float b)
	{
		return MathF.Abs(a - b) < 0.005f;
	}

	private static NavBvNode[] Tree(NavTile tile)
	{
		int groundCount = tile.GroundCount;
		Item[] array = new Item[groundCount];
		float bvQuantFactor = tile.BvQuantFactor;
		for (int i = 0; i < groundCount; i++)
		{
			NavPoly navPoly = tile.Polys[i];
			Vector3 value = tile.Vertices[navPoly.A] - tile.Minimum;
			Vector3 value2 = tile.Vertices[navPoly.B] - tile.Minimum;
			Vector3 value3 = tile.Vertices[navPoly.C] - tile.Minimum;
			Vector3 vector = Vector3.Min(value, Vector3.Min(value2, value3));
			Vector3 vector2 = Vector3.Max(value, Vector3.Max(value2, value3));
			float num = Low(vector.Z / 0.3f);
			float num2 = High(vector2.Z / 0.3f);
			array[i] = new Item
			{
				Poly = i,
				MinX = Cell(Low(vector.X * bvQuantFactor)),
				MinY = Cell(Low(vector.Y * bvQuantFactor)),
				MinUp = Cell(MathF.Floor(num * 0.3f / 0.1f)),
				MaxX = Cell(High(vector2.X * bvQuantFactor)),
				MaxY = Cell(High(vector2.Y * bvQuantFactor)),
				MaxUp = Cell(MathF.Ceiling(num2 * 0.3f / 0.1f))
			};
		}
		NavBvNode[] array2 = new NavBvNode[groundCount * 2];
		int next = 0;
		if (groundCount > 0)
		{
			Subdivide(array, 0, groundCount, array2, ref next);
		}
		return array2;
	}

	private static ushort Cell(float value)
	{
		return (ushort)Math.Clamp((int)value, 0, 65535);
	}

	private static float Low(float value)
	{
		float num = MathF.Round(value);
		if (!(MathF.Abs(value - num) < 0.02f))
		{
			return MathF.Floor(value);
		}
		return num;
	}

	private static float High(float value)
	{
		float num = MathF.Round(value);
		if (!(MathF.Abs(value - num) < 0.02f))
		{
			return MathF.Ceiling(value);
		}
		return num;
	}

	private static void Subdivide(Item[] items, int from, int to, NavBvNode[] nodes, ref int next)
	{
		int num = next++;
		int num2 = to - from;
		if (num2 == 1)
		{
			Item item = items[from];
			nodes[num] = new NavBvNode(item.MinX, item.MinUp, item.MinY, item.MaxX, item.MaxUp, item.MaxY, item.Poly);
			return;
		}
		ushort num3 = ushort.MaxValue;
		ushort num4 = ushort.MaxValue;
		ushort num5 = ushort.MaxValue;
		ushort num6 = 0;
		ushort num7 = 0;
		ushort num8 = 0;
		for (int i = from; i < to; i++)
		{
			ref Item reference = ref items[i];
			num3 = Math.Min(num3, reference.MinX);
			num4 = Math.Min(num4, reference.MinUp);
			num5 = Math.Min(num5, reference.MinY);
			num6 = Math.Max(num6, reference.MaxX);
			num7 = Math.Max(num7, reference.MaxUp);
			num8 = Math.Max(num8, reference.MaxY);
		}
		int num9 = num6 - num3;
		int num10 = num7 - num4;
		int num11 = num8 - num5;
		int num12 = 0;
		int num13 = num9;
		if (num10 > num13)
		{
			num12 = 1;
			num13 = num10;
		}
		if (num11 > num13)
		{
			num12 = 2;
		}
		Span<Item> span = items.AsSpan(from, num2);
		switch (num12)
		{
		case 0:
			span.Sort((Item a, Item b) => (a.MinX == b.MinX) ? a.Poly.CompareTo(b.Poly) : a.MinX.CompareTo(b.MinX));
			break;
		case 1:
			span.Sort((Item a, Item b) => (a.MinUp == b.MinUp) ? a.Poly.CompareTo(b.Poly) : a.MinUp.CompareTo(b.MinUp));
			break;
		default:
			span.Sort((Item a, Item b) => (a.MinY == b.MinY) ? a.Poly.CompareTo(b.Poly) : a.MinY.CompareTo(b.MinY));
			break;
		}
		int num14 = from + num2 / 2;
		Subdivide(items, from, num14, nodes, ref next);
		Subdivide(items, num14, to, nodes, ref next);
		nodes[num] = new NavBvNode(num3, num4, num5, num6, num7, num8, -(next - num));
	}

	public static (NavTriangle[] Triangles, NavLinkSource[] Links) Sources(NavTile tile)
	{
		NavTriangle[] array = new NavTriangle[tile.GroundCount];
		for (int i = 0; i < array.Length; i++)
		{
			NavPoly navPoly = tile.Polys[i];
			array[i] = new NavTriangle(navPoly.A, navPoly.B, navPoly.C, navPoly.Area, navPoly.Flags, navPoly.Kind);
		}
		NavLinkSource[] array2 = new NavLinkSource[tile.Links.Length];
		for (int j = 0; j < array2.Length; j++)
		{
			NavPoly navPoly2 = tile.Polys[tile.FirstLinkPoly + j];
			array2[j] = new NavLinkSource(tile.Links[j], navPoly2.Area, navPoly2.Flags);
		}
		return (Triangles: array, Links: array2);
	}
}
