// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public static class UvUnwrap
{
	public static List<List<int>> Charts(UvMap map, bool cutAtIslands)
	{
		int[] parent = Enumerable.Range(0, map.FaceCount).ToArray();
		foreach (var item3 in JoinedEdges(map, cutAtIslands))
		{
			(int, int) item = item3.A;
			(int Face, int K) item2 = item3.B;
			int num = Find(item.Item1);
			int num2 = Find(item2.Face);
			if (num != num2)
			{
				parent[num] = num2;
			}
		}
		Dictionary<int, List<int>> dictionary = new Dictionary<int, List<int>>();
		for (int i = 0; i < map.FaceCount; i++)
		{
			int key = Find(i);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = new List<int>());
			}
			value.Add(i);
		}
		return dictionary.Values.ToList();
		int Find(int x)
		{
			while (parent[x] != x)
			{
				x = (parent[x] = parent[parent[x]]);
			}
			return x;
		}
	}

	private static IEnumerable<((int Face, int K) A, (int Face, int K) B)> JoinedEdges(UvMap map, bool cutAtIslands)
	{
		Dictionary<(int, int), List<(int, int)>> dictionary = new Dictionary<(int, int), List<(int, int)>>();
		for (int i = 0; i < map.FaceCount; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				int num = i * 3 + j;
				int num2 = i * 3 + (j + 1) % 3;
				(int, int) key = UvMap.EdgeKey(map.PositionVertex[num], map.PositionVertex[num2]);
				if (key.Item1 != key.Item2 && !map.IsSeam(num, num2))
				{
					if (!dictionary.TryGetValue(key, out var value))
					{
						value = (dictionary[key] = new List<(int, int)>());
					}
					value.Add((i, j));
				}
			}
		}
		foreach (List<(int, int)> list2 in dictionary.Values)
		{
			for (int k = 1; k < list2.Count; k++)
			{
				(int, int) item = list2[0];
				(int, int) item2 = list2[k];
				if (cutAtIslands)
				{
					(int, int) tuple = UvMap.EdgeKey(map.UvVertex[item.Item1 * 3 + item.Item2], map.UvVertex[item.Item1 * 3 + (item.Item2 + 1) % 3]);
					(int, int) tuple2 = UvMap.EdgeKey(map.UvVertex[item2.Item1 * 3 + item2.Item2], map.UvVertex[item2.Item1 * 3 + (item2.Item2 + 1) % 3]);
					(int, int) tuple3 = tuple;
					(int, int) tuple4 = tuple2;
					if (tuple3.Item1 != tuple4.Item1 || tuple3.Item2 != tuple4.Item2)
					{
						continue;
					}
				}
				yield return (A: item, B: item2);
			}
		}
	}

	public static Vector2[] Unwrap(UvMap map, UnwrapOptions? options = null)
	{
		if ((object)options == null)
		{
			options = new UnwrapOptions();
		}
		Vector2[] array = (Vector2[])map.Uv.Clone();
		int[] parent = Enumerable.Range(0, map.CornerCount).ToArray();
		foreach (var item3 in JoinedEdges(map, options.CutAtIslands))
		{
			(int, int) item = item3.A;
			(int, int) item2 = item3.B;
			int num = item.Item1 * 3 + item.Item2;
			int a = item.Item1 * 3 + (item.Item2 + 1) % 3;
			int num2 = item2.Item1 * 3 + item2.Item2;
			int b = item2.Item1 * 3 + (item2.Item2 + 1) % 3;
			if (map.PositionVertex[num] == map.PositionVertex[num2])
			{
				Union(num, num2);
				Union(a, b);
			}
			else
			{
				Union(num, b);
				Union(a, num2);
			}
		}
		List<List<int>> list = new List<List<int>>();
		foreach (List<int> item4 in Charts(map, options.CutAtIslands))
		{
			if (!Flatten(map, item4, Find, array))
			{
				list.Add(item4);
			}
		}
		foreach (List<int> item5 in list)
		{
			UvTools.FixOrientation(map, item5, array);
			float num3 = map.Density(item5);
			UvTools.ScaleToDensity(map, item5, array, (num3 > 1E-06f) ? num3 : 1f);
		}
		if (options.Pack && list.Count > 0)
		{
			UvPack.Pack(map, list, array, options.Margin, options.Rotate);
		}
		else
		{
			foreach (List<int> item6 in list)
			{
				UvTools.MoveTo(map, item6, array, UvMap.Bounds(item6.SelectMany((int f) => new Vector2[3]
				{
					map.Uv[f * 3],
					map.Uv[f * 3 + 1],
					map.Uv[f * 3 + 2]
				})).Min);
			}
		}
		return array;
		int Find(int x)
		{
			while (parent[x] != x)
			{
				x = (parent[x] = parent[parent[x]]);
			}
			return x;
		}
		void Union(int num4, int num5)
		{
			num4 = Find(num4);
			num5 = Find(num5);
			if (num4 != num5)
			{
				parent[num4] = num5;
			}
		}
	}

	private static bool Flatten(UvMap map, List<int> chart, Func<int, int> find, Vector2[] uv)
	{
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		Dictionary<int, int> dictionary2 = new Dictionary<int, int>();
		List<int> list = new List<int>();
		foreach (int item in chart)
		{
			for (int i = 0; i < 3; i++)
			{
				int num = item * 3 + i;
				int key = find(num);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = dictionary.Count);
					list.Add(num);
				}
				dictionary2[num] = value;
			}
		}
		int count2 = dictionary.Count;
		double[] array = new double[count2 * 2];
		Dictionary<int, Vector2> dictionary3 = new Dictionary<int, Vector2>();
		for (int j = 0; j < count2; j++)
		{
			if (map.IsPinned(list[j]))
			{
				dictionary3[j] = map.Uv[list[j]];
			}
		}
		bool flag = dictionary3.Count >= 2;
		if (!flag)
		{
			dictionary3.Clear();
			Vector3 vector = new Vector3(float.PositiveInfinity);
			Vector3 vector2 = new Vector3(float.NegativeInfinity);
			for (int k = 0; k < count2; k++)
			{
				vector = Vector3.Min(vector, map.Position[list[k]]);
				vector2 = Vector3.Max(vector2, map.Position[list[k]]);
			}
			Vector3 vector3 = vector2 - vector;
			int axis = ((!(vector3.X >= vector3.Y) || !(vector3.X >= vector3.Z)) ? ((vector3.Y >= vector3.Z) ? 1 : 2) : 0);
			int num2 = 0;
			int num3 = 0;
			for (int l = 1; l < count2; l++)
			{
				float num4 = Axis(map.Position[list[l]], axis);
				if (num4 < Axis(map.Position[list[num2]], axis))
				{
					num2 = l;
				}
				if (num4 > Axis(map.Position[list[num3]], axis))
				{
					num3 = l;
				}
			}
			if (num2 == num3)
			{
				num3 = (num2 + 1) % Math.Max(1, count2);
			}
			float num5 = Vector3.Distance(map.Position[list[num2]], map.Position[list[num3]]);
			dictionary3[num2] = Vector2.Zero;
			dictionary3[num3] = new Vector2((num5 > 1E-06f) ? num5 : 1f, 0f);
		}
		if (count2 >= 3 && dictionary3.Count >= 2 && chart.Count > 0)
		{
			Lscm(map, chart, dictionary2, count2, dictionary3, array);
		}
		else
		{
			for (int m = 0; m < count2; m++)
			{
				array[m * 2] = map.Uv[list[m]].X;
				array[m * 2 + 1] = map.Uv[list[m]].Y;
			}
		}
		foreach (var (num8, num9) in dictionary2)
		{
			Vector2 vector4 = new Vector2((float)array[num9 * 2], (float)array[num9 * 2 + 1]);
			uv[num8] = ((float.IsFinite(vector4.X) && float.IsFinite(vector4.Y)) ? vector4 : map.Uv[num8]);
		}
		return flag;
	}

	private static float Axis(Vector3 p, int axis)
	{
		return axis switch
		{
			1 => p.Y, 
			0 => p.X, 
			_ => p.Z, 
		};
	}

	private static void Lscm(UvMap map, List<int> chart, Dictionary<int, int> cornerVertex, int n, Dictionary<int, Vector2> fixedAt, double[] solved)
	{
		int[] array = new int[n];
		int num = 0;
		for (int i = 0; i < n; i++)
		{
			array[i] = (fixedAt.ContainsKey(i) ? (-1) : num++);
		}
		List<(int[] Cols, double[] Values, double Rhs)> rows = new List<(int[], double[], double)>(chart.Count * 2);
		foreach (int item in chart)
		{
			Vector3 vector = map.Position[item * 3];
			Vector3 vector2 = map.Position[item * 3 + 1];
			Vector3 vector3 = map.Position[item * 3 + 2];
			Vector3 vector4 = vector2 - vector;
			Vector3 vector5 = vector3 - vector;
			double num2 = vector4.Length();
			double num3 = Vector3.Cross(vector4, vector5).Length();
			if (num2 < 1E-09 || num3 < 1E-12)
			{
				continue;
			}
			Vector3 vector6 = Vector3.Normalize(vector4);
			double num4 = 0.0;
			double num5 = 0.0;
			double num6 = num2;
			double num7 = 0.0;
			double num8 = Vector3.Dot(vector5, vector6);
			double num9 = num3 / num2;
			double num10 = 1.0 / Math.Sqrt(num3);
			(double, double)[] array2 = new (double, double)[3]
			{
				((num8 - num6) * num10, (num9 - num7) * num10),
				((num4 - num8) * num10, (num5 - num9) * num10),
				((num6 - num4) * num10, (num7 - num5) * num10)
			};
			int[] array3 = new int[3]
			{
				cornerVertex[item * 3],
				cornerVertex[item * 3 + 1],
				cornerVertex[item * 3 + 2]
			};
			for (int j = 0; j < 2; j++)
			{
				List<int> list = new List<int>(6);
				List<double> list2 = new List<double>(6);
				double num11 = 0.0;
				for (int k = 0; k < 3; k++)
				{
					double num12 = ((j == 0) ? array2[k].Item1 : array2[k].Item2);
					double num13 = ((j == 0) ? (0.0 - array2[k].Item2) : array2[k].Item1);
					if (array[array3[k]] < 0)
					{
						Vector2 vector7 = fixedAt[array3[k]];
						num11 -= num12 * (double)vector7.X + num13 * (double)vector7.Y;
						continue;
					}
					list.Add(array[array3[k]] * 2);
					list2.Add(num12);
					list.Add(array[array3[k]] * 2 + 1);
					list2.Add(num13);
				}
				if (list.Count > 0)
				{
					rows.Add((list.ToArray(), list2.ToArray(), num11));
				}
			}
		}
		int m = num * 2;
		double[] array4 = new double[m];
		double[] scale;
		if (m > 0 && rows.Count > 0)
		{
			double[] array5 = new double[m];
			foreach (var item2 in rows)
			{
				for (int l = 0; l < item2.Cols.Length; l++)
				{
					array5[item2.Cols[l]] += item2.Values[l] * item2.Values[l];
				}
			}
			scale = new double[m];
			for (int num14 = 0; num14 < m; num14++)
			{
				scale[num14] = ((array5[num14] > 1E-30) ? (1.0 / Math.Sqrt(array5[num14])) : 0.0);
			}
			double[] array6 = new double[m];
			double[] array7 = new double[rows.Count];
			for (int num15 = 0; num15 < rows.Count; num15++)
			{
				array7[num15] = rows[num15].Rhs;
			}
			double[] array8 = new double[m];
			ATimes(array7, array8);
			double[] array9 = (double[])array8.Clone();
			double[] array10 = new double[rows.Count];
			double num16 = Dot(array8, array8);
			double val = Math.Sqrt(num16);
			int num17 = Math.Max(200, Math.Min(20000, m * 2));
			for (int num18 = 0; num18 < num17; num18++)
			{
				if (!(num16 > 1E-30))
				{
					break;
				}
				for (int num19 = 0; num19 < rows.Count; num19++)
				{
					(int[], double[], double) tuple = rows[num19];
					double num20 = 0.0;
					for (int num21 = 0; num21 < tuple.Item1.Length; num21++)
					{
						num20 += tuple.Item2[num21] * scale[tuple.Item1[num21]] * array9[tuple.Item1[num21]];
					}
					array10[num19] = num20;
				}
				double num22 = Dot(array10, array10);
				if (num22 < 1E-300)
				{
					break;
				}
				double num23 = num16 / num22;
				for (int num24 = 0; num24 < m; num24++)
				{
					array6[num24] += num23 * array9[num24];
				}
				for (int num25 = 0; num25 < rows.Count; num25++)
				{
					array7[num25] -= num23 * array10[num25];
				}
				ATimes(array7, array8);
				double num26 = Dot(array8, array8);
				if (Math.Sqrt(num26) <= 1E-10 * Math.Max(1.0, val))
				{
					break;
				}
				double num27 = num26 / num16;
				for (int num28 = 0; num28 < m; num28++)
				{
					array9[num28] = array8[num28] + num27 * array9[num28];
				}
				num16 = num26;
			}
			for (int num29 = 0; num29 < m; num29++)
			{
				array4[num29] = array6[num29] * scale[num29];
			}
		}
		for (int num30 = 0; num30 < n; num30++)
		{
			if (array[num30] < 0)
			{
				solved[num30 * 2] = fixedAt[num30].X;
				solved[num30 * 2 + 1] = fixedAt[num30].Y;
			}
			else
			{
				solved[num30 * 2] = array4[array[num30] * 2];
				solved[num30 * 2 + 1] = array4[array[num30] * 2 + 1];
			}
		}
		void ATimes(double[] residual, double[] result)
		{
			Array.Clear(result);
			for (int num31 = 0; num31 < rows.Count; num31++)
			{
				(int[], double[], double) tuple2 = rows[num31];
				double num32 = residual[num31];
				for (int num33 = 0; num33 < tuple2.Item1.Length; num33++)
				{
					result[tuple2.Item1[num33]] += tuple2.Item2[num33] * num32;
				}
			}
			for (int num34 = 0; num34 < m; num34++)
			{
				result[num34] *= scale[num34];
			}
		}
	}

	private static double Dot(double[] a, double[] b)
	{
		double num = 0.0;
		for (int i = 0; i < a.Length; i++)
		{
			num += a[i] * b[i];
		}
		return num;
	}
}
