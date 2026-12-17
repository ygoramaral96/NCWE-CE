// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;
using DotRecast.Core;
using DotRecast.Core.Numerics;
using DotRecast.Recast;
using NCWE.Core.Navigation;

namespace NCWE.Formats.Navigation;

public sealed class RecastMesher : INavMesher
{
	private const int Border = 6;

	private const float Cell = 0.1f;

	private const float Step = 0.3f;

	public float SlopeDegrees { get; init; } = 48f;

	public float OutlineError { get; init; } = 1.3f;

	public int LongestEdge { get; init; } = 120;

	public float HeightError { get; init; } = 0.45f;

	public float SampleDistance { get; init; } = 2.4f;

	private static int HeightCells(NavAgentSettings agent)
	{
		return (int)MathF.Ceiling(agent.Height / 0.3f - 0.001f);
	}

	private static int ClimbCells(NavAgentSettings agent)
	{
		return (int)MathF.Floor(agent.Climb / 0.3f + 0.001f);
	}

	public NavPatchMesh Mesh(NavFloorGrid floors, NavAgentSettings agent)
	{
		NavPatchMesh mesh = new NavPatchMesh(new List<(float, float, int)>(), new List<(int, int, int, NavArea)>());
		int num = floors.Rect.Width + 12;
		int num2 = floors.Rect.Height + 12;
		int num3 = 1;
		if (floors.Rect.IsEmpty)
		{
			return mesh;
		}
		for (int i = 0; i < floors.Rect.Height; i++)
		{
			for (int j = 0; j < floors.Rect.Width; j++)
			{
				foreach (NavFloor item2 in floors.At(j, i))
				{
					num3 = Math.Max(num3, item2.Step);
				}
			}
		}
		RcContext rcContext = new RcContext();
		RcHeightfield heightfield = new RcHeightfield(num, num2, new RcVec3f(0f, 0f, 0f), new RcVec3f((float)num * 0.1f, (float)(num3 + 2) * 0.3f, (float)num2 * 0.1f), 0.1f, 0.3f, 6);
		int num4 = ClimbCells(agent);
		for (int k = 0; k < num2; k++)
		{
			int j2 = Math.Clamp(k - 6, 0, floors.Rect.Height - 1);
			for (int l = 0; l < num; l++)
			{
				foreach (NavFloor item3 in floors.At(Math.Clamp(l - 6, 0, floors.Rect.Width - 1), j2))
				{
					RcRasterizations.AddSpan(heightfield, l, k, item3.Step - 1, item3.Step, (int)item3.Area, num4);
				}
			}
		}
		RcCompactHeightfield rcCompactHeightfield = RcCompacts.BuildCompactHeightfield(rcContext, HeightCells(agent), num4, heightfield);
		if (rcCompactHeightfield.spanCount == 0)
		{
			return mesh;
		}
		RcRegions.BuildDistanceField(rcContext, rcCompactHeightfield);
		RcRegions.BuildRegions(rcContext, rcCompactHeightfield, 2, 400);
		RcContourSet rcContourSet = RcContours.BuildContours(rcContext, rcCompactHeightfield, OutlineError, LongestEdge, 1);
		if (rcContourSet.conts.Count == 0)
		{
			return mesh;
		}
		RcPolyMesh polygons = RcMeshs.BuildPolyMesh(rcContext, rcContourSet, 3);
		if (polygons.npolys == 0)
		{
			return mesh;
		}
		RcPolyMeshDetail detail = RcMeshDetails.BuildPolyMeshDetail(rcContext, polygons, rcCompactHeightfield, SampleDistance, HeightError);
		Dictionary<(int, int, int), int> known = new Dictionary<(int, int, int), int>();
		for (int m = 0; m < detail.nmeshes && m < polygons.npolys; m++)
		{
			if (polygons.areas[m] == 0)
			{
				continue;
			}
			int num5 = detail.meshes[m * 4];
			int num6 = detail.meshes[m * 4 + 2];
			int num7 = detail.meshes[m * 4 + 3];
			for (int n = num6; n < num6 + num7; n++)
			{
				int num8 = Vertex(num5 + detail.tris[n * 4]);
				int num9 = Vertex(num5 + detail.tris[n * 4 + 1]);
				int num10 = Vertex(num5 + detail.tris[n * 4 + 2]);
				if (num8 != num9 && num9 != num10 && num10 != num8)
				{
					mesh.Triangles.Add((num8, num9, num10, (NavArea)polygons.areas[m]));
				}
			}
		}
		return mesh;
		int Vertex(int index)
		{
			float num11 = (detail.verts[index * 3] - polygons.bmin.X) / 0.1f;
			float num12 = (detail.verts[index * 3 + 2] - polygons.bmin.Z) / 0.1f;
			int item = (int)MathF.Round((detail.verts[index * 3 + 1] - polygons.bmin.Y) / 0.3f) - 1;
			if (MathF.Abs(num11 - MathF.Round(num11)) < 0.002f)
			{
				num11 = MathF.Round(num11);
			}
			if (MathF.Abs(num12 - MathF.Round(num12)) < 0.002f)
			{
				num12 = MathF.Round(num12);
			}
			(int, int, int) key = ((int)MathF.Round(num11 * 1000f), (int)MathF.Round(num12 * 1000f), item);
			if (!known.TryGetValue(key, out var value))
			{
				value = (known[key] = mesh.Vertices.Count);
				mesh.Vertices.Add((num11, num12, item));
			}
			return value;
		}
	}

	private static void Fill(RcHeightfield field, float[] vertices, int[] indices, int first, int count, int width, int height, int climb)
	{
		float num = float.MaxValue;
		float num2 = float.MaxValue;
		float num3 = float.MinValue;
		float num4 = float.MinValue;
		for (int i = first; i < first + count; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				int num5 = indices[i * 3 + j] * 3;
				num = MathF.Min(num, vertices[num5]);
				num3 = MathF.Max(num3, vertices[num5]);
				num2 = MathF.Min(num2, vertices[num5 + 2]);
				num4 = MathF.Max(num4, vertices[num5 + 2]);
			}
		}
		int num6 = Math.Max(0, (int)MathF.Floor(num / 0.1f));
		int num7 = Math.Min(width - 1, (int)MathF.Floor(num3 / 0.1f));
		int num8 = Math.Max(0, (int)MathF.Floor(num2 / 0.1f));
		int num9 = Math.Min(height - 1, (int)MathF.Floor(num4 / 0.1f));
		if (num7 < num6 || num9 < num8)
		{
			return;
		}
		int num10 = num7 - num6 + 1;
		int num11 = num9 - num8 + 1;
		float[] array = new float[num10 * num11];
		float[] array2 = new float[num10 * num11];
		Array.Fill(array, float.MaxValue);
		Array.Fill(array2, float.MinValue);
		for (int k = first; k < first + count; k++)
		{
			int num12 = indices[k * 3] * 3;
			int num13 = indices[k * 3 + 1] * 3;
			int num14 = indices[k * 3 + 2] * 3;
			float num15 = vertices[num12];
			float num16 = vertices[num12 + 1];
			float num17 = vertices[num12 + 2];
			float num18 = vertices[num13];
			float num19 = vertices[num13 + 1];
			float num20 = vertices[num13 + 2];
			float num21 = vertices[num14];
			float num22 = vertices[num14 + 1];
			float num23 = vertices[num14 + 2];
			float num24 = (num20 - num23) * (num15 - num21) + (num21 - num18) * (num17 - num23);
			if (MathF.Abs(num24) < 1E-09f)
			{
				continue;
			}
			int num25 = Math.Max(num6, (int)MathF.Floor(MathF.Min(num15, MathF.Min(num18, num21)) / 0.1f));
			int num26 = Math.Min(num7, (int)MathF.Floor(MathF.Max(num15, MathF.Max(num18, num21)) / 0.1f));
			int num27 = Math.Max(num8, (int)MathF.Floor(MathF.Min(num17, MathF.Min(num20, num23)) / 0.1f));
			int num28 = Math.Min(num9, (int)MathF.Floor(MathF.Max(num17, MathF.Max(num20, num23)) / 0.1f));
			for (int l = num27; l <= num28; l++)
			{
				for (int m = num25; m <= num26; m++)
				{
					float num29 = ((float)m + 0.5f) * 0.1f;
					float num30 = ((float)l + 0.5f) * 0.1f;
					float num31 = ((num20 - num23) * (num29 - num21) + (num21 - num18) * (num30 - num23)) / num24;
					float num32 = ((num23 - num17) * (num29 - num21) + (num15 - num21) * (num30 - num23)) / num24;
					float num33 = 1f - num31 - num32;
					if (!(num31 < -0.0001f) && !(num32 < -0.0001f) && !(num33 < -0.0001f))
					{
						float y = num16 * num31 + num19 * num32 + num22 * num33;
						int num34 = (l - num8) * num10 + m - num6;
						array[num34] = MathF.Min(array[num34], y);
						array2[num34] = MathF.Max(array2[num34], y);
					}
				}
			}
		}
		for (int n = 0; n < num11; n++)
		{
			for (int num35 = 0; num35 < num10; num35++)
			{
				int num36 = n * num10 + num35;
				if (!(array2[num36] - array[num36] < 0.3f))
				{
					int num37 = Math.Max(0, (int)MathF.Floor(array[num36] / 0.3f));
					int num38 = Math.Min(1048575, (int)MathF.Ceiling(array2[num36] / 0.3f));
					if (num38 > num37)
					{
						RcRasterizations.AddSpan(field, num6 + num35, num8 + n, num37, num38, 0, climb);
					}
				}
			}
		}
	}

	public NavFloorGrid Generate(NavFloorGrid like, NavGeometry geometry, NavAgentSettings agent, float bottom, float top)
	{
		NavFloorGrid navFloorGrid = new NavFloorGrid(new NavRect(like.Rect.X0 - 2, like.Rect.Y0 - 2, like.Rect.X1 + 2, like.Rect.Y1 + 2), like.TileWest, like.TileSouth, like.TileMinimumUp, like.StepOffset);
		int triangleCount = geometry.TriangleCount;
		if (triangleCount == 0 || like.Rect.IsEmpty)
		{
			return navFloorGrid;
		}
		int num = (int)MathF.Ceiling(agent.Radius / 0.1f - 0.001f);
		int num2 = num + 3;
		int num3 = like.Rect.Width + 2 * num2;
		int num4 = like.Rect.Height + 2 * num2;
		float num5 = like.CornerX(0f) - (float)num2 * 0.1f;
		float num6 = like.CornerY(0f) - (float)num2 * 0.1f;
		float num7 = like.Up(0);
		float[] array = new float[geometry.Vertices.Length * 3];
		for (int i = 0; i < geometry.Vertices.Length; i++)
		{
			Vector3 vector = geometry.Vertices[i];
			array[i * 3] = vector.X - num5;
			array[i * 3 + 1] = vector.Z - num7;
			array[i * 3 + 2] = vector.Y - num6;
		}
		int[] array2 = (int[])geometry.Indices.Clone();
		int[] array3 = new int[triangleCount];
		float num8 = MathF.Cos(SlopeDegrees * (float)Math.PI / 180f);
		for (int j = 0; j < triangleCount; j++)
		{
			int num9 = array2[j * 3] * 3;
			int num10 = array2[j * 3 + 1] * 3;
			int num11 = array2[j * 3 + 2] * 3;
			float num12 = array[num10] - array[num9];
			float num13 = array[num10 + 1] - array[num9 + 1];
			float num14 = array[num10 + 2] - array[num9 + 2];
			float num15 = array[num11] - array[num9];
			float num16 = array[num11 + 1] - array[num9 + 1];
			float num17 = array[num11 + 2] - array[num9 + 2];
			float num18 = num13 * num17 - num14 * num16;
			float num19 = num14 * num15 - num12 * num17;
			float num20 = num12 * num16 - num13 * num15;
			float num21 = MathF.Sqrt(num18 * num18 + num19 * num19 + num20 * num20);
			if (!(num21 < 1E-09f))
			{
				if (num19 < 0f)
				{
					ref int reference = ref array2[j * 3 + 1];
					ref int reference2 = ref array2[j * 3 + 2];
					int num22 = array2[j * 3 + 2];
					int num23 = array2[j * 3 + 1];
					reference = num22;
					reference2 = num23;
					num19 = 0f - num19;
				}
				if (num19 / num21 >= num8)
				{
					array3[j] = (int)geometry.Areas[j];
				}
			}
		}
		RcContext context = new RcContext();
		float y = MathF.Max(top, bottom) + agent.Height + 3f - num7;
		RcHeightfield rcHeightfield = new RcHeightfield(num3, num4, new RcVec3f(0f, 0f, 0f), new RcVec3f((float)num3 * 0.1f, y, (float)num4 * 0.1f), 0.1f, 0.3f, 0);
		int num24 = ClimbCells(agent);
		int walkableHeight = HeightCells(agent);
		RcRasterizations.RasterizeTriangles(context, array, array2, array3, triangleCount, rcHeightfield, num24);
		(int, int)[] solids = geometry.Solids;
		for (int num23 = 0; num23 < solids.Length; num23++)
		{
			var (first, count) = solids[num23];
			Fill(rcHeightfield, array, array2, first, count, num3, num4, num24);
		}
		RcFilters.FilterLowHangingWalkableObstacles(context, num24, rcHeightfield);
		RcFilters.FilterLedgeSpans(context, walkableHeight, num24, rcHeightfield);
		RcFilters.FilterWalkableLowHeightSpans(context, walkableHeight, rcHeightfield);
		RcCompactHeightfield rcCompactHeightfield = RcCompacts.BuildCompactHeightfield(context, walkableHeight, num24, rcHeightfield);
		if (rcCompactHeightfield.spanCount == 0)
		{
			return navFloorGrid;
		}
		RcAreas.ErodeWalkableArea(context, num, rcCompactHeightfield);
		for (int k = -2; k < like.Rect.Height + 2; k++)
		{
			for (int l = -2; l < like.Rect.Width + 2; l++)
			{
				RcCompactCell rcCompactCell = rcCompactHeightfield.cells[l + num2 + (k + num2) * num3];
				for (int m = rcCompactCell.index; m < rcCompactCell.index + rcCompactCell.count; m++)
				{
					if (rcCompactHeightfield.areas[m] != 0)
					{
						navFloorGrid.Add(l + 2, k + 2, rcCompactHeightfield.spans[m].y, (NavArea)rcCompactHeightfield.areas[m]);
					}
				}
			}
		}
		return navFloorGrid;
	}
}
