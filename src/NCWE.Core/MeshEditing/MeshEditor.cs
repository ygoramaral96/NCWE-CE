// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public static class MeshEditor
{
	private const float PlaneEpsilon = 1E-05f;

	public static EditableMesh Apply(EditableMesh source, IEnumerable<MeshEditOp> ops)
	{
		EditableMesh editableMesh = source.Clone();
		foreach (MeshEditOp op in ops)
		{
			Apply(editableMesh, op);
		}
		return editableMesh;
	}

	public static void Apply(EditableMesh mesh, MeshEditOp op)
	{
		if (!(op is CutBoxOp op2))
		{
			if (!(op is TransformVerticesOp op3))
			{
				if (!(op is DeleteFacesOp deleteFacesOp))
				{
					if (!(op is ExtrudeFacesOp op4))
					{
						if (!(op is SubdivideFacesOp subdivideFacesOp))
						{
							if (!(op is FlipFacesOp flipFacesOp))
							{
								if (!(op is NormalsOp op5))
								{
									if (!(op is UvProjectOp op6))
									{
										if (!(op is UvTransformOp op7))
										{
											if (!(op is UvMoveOp op8))
											{
												if (!(op is MoveFacesToPartOp op9))
												{
													if (!(op is AddTrianglesOp op10))
													{
														if (!(op is TwoSidedOp op11))
														{
															if (!(op is UvCornersOp op12))
															{
																if (!(op is UvSeamsOp op13))
																{
																	if (op is UvPinsOp op14)
																	{
																		UvPins(mesh, op14);
																	}
																}
																else
																{
																	UvSeams(mesh, op13);
																}
															}
															else
															{
																UvCorners(mesh, op12);
															}
														}
														else
														{
															TwoSided(mesh, op11);
														}
													}
													else
													{
														AddTriangles(mesh, op10);
													}
												}
												else
												{
													MoveFacesToPart(mesh, op9);
												}
											}
											else
											{
												UvMove(mesh, op8);
											}
										}
										else
										{
											UvTransform(mesh, op7);
										}
									}
									else
									{
										UvProject(mesh, op6);
									}
								}
								else
								{
									Normals(mesh, op5);
								}
							}
							else
							{
								Flip(mesh, flipFacesOp.Faces);
							}
						}
						else
						{
							Subdivide(mesh, subdivideFacesOp.Faces);
						}
					}
					else
					{
						Extrude(mesh, op4);
					}
				}
				else
				{
					DeleteFaces(mesh, deleteFacesOp.Faces);
				}
			}
			else
			{
				TransformVertices(mesh, op3);
			}
		}
		else
		{
			CutBox(mesh, op2);
		}
	}

	internal static SortedSet<int> FacesOf(EditableMesh mesh, ImmutableArray<PartIndices> selection, int part)
	{
		SortedSet<int> sortedSet = new SortedSet<int>();
		if (selection.IsDefault || part >= mesh.Parts.Count)
		{
			return sortedSet;
		}
		int triangleCount = mesh.Parts[part].TriangleCount;
		foreach (PartIndices item in selection)
		{
			if (item.Part != part || item.Indices.IsDefault)
			{
				continue;
			}
			foreach (int index in item.Indices)
			{
				if (index >= 0 && index < triangleCount)
				{
					sortedSet.Add(index);
				}
			}
		}
		return sortedSet;
	}

	internal static HashSet<int> VerticesOf(EditableMesh mesh, ImmutableArray<PartIndices> selection, int part)
	{
		HashSet<int> hashSet = new HashSet<int>();
		if (selection.IsDefault || part >= mesh.Parts.Count)
		{
			return hashSet;
		}
		int vertexCount = mesh.Parts[part].VertexCount;
		foreach (PartIndices item in selection)
		{
			if (item.Part != part || item.Indices.IsDefault)
			{
				continue;
			}
			foreach (int index in item.Indices)
			{
				if (index >= 0 && index < vertexCount)
				{
					hashSet.Add(index);
				}
			}
		}
		return hashSet;
	}

	internal static HashSet<int> Isolate(EditablePart part, SortedSet<int> faces)
	{
		HashSet<int> hashSet = new HashSet<int>();
		for (int i = 0; i < part.TriangleCount; i++)
		{
			if (!faces.Contains(i))
			{
				hashSet.Add(part.Indices[i * 3]);
				hashSet.Add(part.Indices[i * 3 + 1]);
				hashSet.Add(part.Indices[i * 3 + 2]);
			}
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		HashSet<int> hashSet2 = new HashSet<int>();
		foreach (int face in faces)
		{
			for (int j = 0; j < 3; j++)
			{
				int num = part.Indices[face * 3 + j];
				if (hashSet.Contains(num))
				{
					if (!dictionary.TryGetValue(num, out var value))
					{
						value = (dictionary[num] = part.AddCopy(num));
					}
					num = (part.Indices[face * 3 + j] = value);
				}
				hashSet2.Add(num);
			}
		}
		return hashSet2;
	}

	internal static (long, long, long) Weld(Vector3 p)
	{
		return ((long)MathF.Round(p.X * 1000f), (long)MathF.Round(p.Y * 1000f), (long)MathF.Round(p.Z * 1000f));
	}

	private static void CutBox(EditableMesh mesh, CutBoxOp op)
	{
		Quaternion quaternion = Quaternion.Normalize((op.Rotation.LengthSquared() > 0f) ? op.Rotation : Quaternion.Identity);
		Quaternion inverse = Quaternion.Conjugate(quaternion);
		Vector3 half = Vector3.Abs(op.HalfSize);
		if (half.X <= 0f || half.Y <= 0f || half.Z <= 0f)
		{
			return;
		}
		double[] array = new double[mesh.Parts.Count];
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			EditablePart part = mesh.Parts[i];
			List<Vector3> local = new List<Vector3>(part.VertexCount);
			foreach (Vector3 position in part.Positions)
			{
				local.Add(Local(position));
			}
			Dictionary<(int, int, int), int> cache = new Dictionary<(int, int, int), int>();
			List<int> list = new List<int>(part.Indices.Count);
			List<int> list2 = new List<int>(8);
			List<int> list3 = new List<int>(8);
			List<int> list4 = new List<int>(8);
			int triangleCount = part.TriangleCount;
			for (int j = 0; j < triangleCount; j++)
			{
				int num = part.Indices[j * 3];
				int num2 = part.Indices[j * 3 + 1];
				int num3 = part.Indices[j * 3 + 2];
				bool flag = false;
				for (int k = 0; k < 6; k++)
				{
					if (flag)
					{
						break;
					}
					flag = Distance(local[num], half, k) <= 1E-05f && Distance(local[num2], half, k) <= 1E-05f && Distance(local[num3], half, k) <= 1E-05f;
				}
				if (flag)
				{
					list.Add(num);
					list.Add(num2);
					list.Add(num3);
					continue;
				}
				list2.Clear();
				list2.Add(num);
				list2.Add(num2);
				list2.Add(num3);
				for (int l = 0; l < 6; l++)
				{
					if (list2.Count < 3)
					{
						break;
					}
					list3.Clear();
					list4.Clear();
					for (int m = 0; m < list2.Count; m++)
					{
						int num4 = list2[m];
						int num5 = list2[(m + 1) % list2.Count];
						float num6 = Distance(local[num4], half, l);
						float num7 = Distance(local[num5], half, l);
						int num8 = ((num6 > 1E-05f) ? 1 : ((num6 < -1E-05f) ? (-1) : 0));
						int num9 = ((num7 > 1E-05f) ? 1 : ((num7 < -1E-05f) ? (-1) : 0));
						if (num8 >= 0)
						{
							list3.Add(num4);
						}
						if (num8 <= 0)
						{
							list4.Add(num4);
						}
						if (num8 * num9 < 0)
						{
							int item = Cross(num4, num5, l);
							list3.Add(item);
							list4.Add(item);
						}
					}
					Fan(part, list4, list);
					List<int> list5 = list3;
					list3 = list2;
					list2 = list5;
				}
				if (list2.Count < 3)
				{
					continue;
				}
				for (int n = 1; n + 1 < list2.Count; n++)
				{
					array[i] += Vector3.Cross(part.Positions[list2[n]] - part.Positions[list2[0]], part.Positions[list2[n + 1]] - part.Positions[list2[0]]).Length() / 2f;
				}
				foreach (int item2 in list2)
				{
					vector = Vector3.Min(vector, local[item2]);
					vector2 = Vector3.Max(vector2, local[item2]);
				}
			}
			part.Indices = list;
			int Cross(int a, int b, int plane)
			{
				int num10 = Math.Min(a, b);
				int num11 = Math.Max(a, b);
				if (cache.TryGetValue((num10, num11, plane), out var value))
				{
					return value;
				}
				float num12 = Distance(local[num10], half, plane);
				float num13 = Distance(local[num11], half, plane);
				float num14 = Math.Clamp(num12 / (num12 - num13), 0f, 1f);
				value = part.AddLerp(num10, num11, num14);
				local.Add(Vector3.Lerp(local[num10], local[num11], num14));
				cache[(num10, num11, plane)] = value;
				return value;
			}
		}
		if (op.Jambs && float.IsFinite(vector.X))
		{
			AddJambs(mesh, op.Center, quaternion, half, array, vector, vector2);
		}
		static float Distance(Vector3 u, Vector3 vector3, int plane)
		{
			return plane switch
			{
				0 => vector3.X - u.X, 
				1 => vector3.X + u.X, 
				2 => vector3.Y - u.Y, 
				3 => vector3.Y + u.Y, 
				4 => vector3.Z - u.Z, 
				_ => vector3.Z + u.Z, 
			};
		}
		Vector3 Local(Vector3 p)
		{
			return Vector3.Transform(p - op.Center, inverse);
		}
	}

	private static void Fan(EditablePart part, List<int> polygon, List<int> indices)
	{
		for (int i = 1; i + 1 < polygon.Count; i++)
		{
			int num = polygon[0];
			int num2 = polygon[i];
			int num3 = polygon[i + 1];
			if (num != num2 && num2 != num3 && num != num3 && !(Vector3.Cross(part.Positions[num2] - part.Positions[num], part.Positions[num3] - part.Positions[num]).LengthSquared() < 1E-14f))
			{
				indices.Add(num);
				indices.Add(num2);
				indices.Add(num3);
			}
		}
	}

	private static void AddJambs(EditableMesh mesh, Vector3 center, Quaternion rotation, Vector3 half, double[] removedArea, Vector3 min, Vector3 max)
	{
		if (max.Z - min.Z < 0.01f)
		{
			return;
		}
		int num = 0;
		for (int i = 1; i < removedArea.Length; i++)
		{
			if (removedArea[i] > removedArea[num])
			{
				num = i;
			}
		}
		EditablePart part;
		int winding;
		float density;
		int[] kept;
		if (!(removedArea[num] <= 0.0))
		{
			part = mesh.Parts[num];
			winding = part.WindingSign();
			density = part.TexelDensity();
			kept = part.Indices.Distinct().ToArray();
			Side(max.X >= half.X - 0.001f, new Vector3(half.X, min.Y, 0f), new Vector3(half.X, max.Y, 0f), -Vector3.UnitX);
			Side(min.X <= 0f - half.X + 0.001f, new Vector3(0f - half.X, max.Y, 0f), new Vector3(0f - half.X, min.Y, 0f), Vector3.UnitX);
			Side(max.Y >= half.Y - 0.001f, new Vector3(max.X, half.Y, 0f), new Vector3(min.X, half.Y, 0f), -Vector3.UnitY);
			Side(min.Y <= 0f - half.Y + 0.001f, new Vector3(min.X, 0f - half.Y, 0f), new Vector3(max.X, 0f - half.Y, 0f), Vector3.UnitY);
		}
		Vector3 Axis(Vector3 v)
		{
			return Vector3.Transform(v, rotation);
		}
		(int Vertex, float Gap) Nearest(Vector3 p)
		{
			int item = -1;
			float num2 = float.MaxValue;
			int[] array = kept;
			foreach (int num3 in array)
			{
				float num4 = Vector3.DistanceSquared(part.Positions[num3], p);
				if (num4 < num2)
				{
					num2 = num4;
					item = num3;
				}
			}
			return (Vertex: item, Gap: MathF.Sqrt(num2));
		}
		void Side(bool present, Vector3 a, Vector3 b, Vector3 normal)
		{
			if (present)
			{
				Vector3 tangent = Axis(Vector3.Normalize(b - a));
				Vector3 normal2 = Axis(normal);
				float num2 = Vector3.Distance(a, b);
				float num3 = max.Z - min.Z;
				Vector3[] array = new Vector3[4]
				{
					World(a.X, a.Y, min.Z),
					World(b.X, b.Y, min.Z),
					World(b.X, b.Y, max.Z),
					World(a.X, a.Y, max.Z)
				};
				(int Vertex, float Gap) tuple = Nearest(array[0]);
				int item = tuple.Vertex;
				float item2 = tuple.Gap;
				(int Vertex, float Gap) tuple2 = Nearest(array[1]);
				int item3 = tuple2.Vertex;
				float item4 = tuple2.Gap;
				(int Vertex, float Gap) tuple3 = Nearest(array[3]);
				int item5 = tuple3.Vertex;
				float item6 = tuple3.Gap;
				(int Vertex, float Gap) tuple4 = Nearest(array[2]);
				int item7 = tuple4.Vertex;
				float item8 = tuple4.Gap;
				bool flag = item2 + item4 <= item6 + item8;
				int num4 = (flag ? item : item5);
				int num5 = (flag ? item3 : item7);
				Vector2 vector = ((num4 >= 0) ? part.Uv0[num4] : Vector2.Zero);
				Vector2 vector2 = ((num5 >= 0) ? part.Uv0[num5] : new Vector2(num2 * density, 0f));
				if (Vector2.DistanceSquared(vector, vector2) < 1E-12f)
				{
					vector2 = vector + new Vector2(num2 * density, 0f);
				}
				Vector2 vector3 = vector2 - vector;
				Vector2 vector4 = Vector2.Normalize(new Vector2(0f - vector3.Y, vector3.X)) * (num3 * density);
				Vector2[] array2 = ((!flag) ? new Vector2[4]
				{
					vector + vector4,
					vector2 + vector4,
					vector2,
					vector
				} : new Vector2[4]
				{
					vector,
					vector2,
					vector2 + vector4,
					vector + vector4
				});
				int[] array3 = new int[4] { num4, num5, num5, num4 };
				int[] array4 = new int[4];
				for (int j = 0; j < 4; j++)
				{
					array4[j] = part.AddVertex(array[j], normal2, tangent, array2[j], array3[j]);
				}
				AddQuad(part, array4, normal2, winding);
			}
		}
		Vector3 World(float x, float y, float z)
		{
			return center + Vector3.Transform(new Vector3(x, y, z), rotation);
		}
	}

	private static void AddQuad(EditablePart part, int[] v, Vector3 normal, int winding)
	{
		if (Vector3.Dot(Vector3.Cross(part.Positions[v[1]] - part.Positions[v[0]], part.Positions[v[2]] - part.Positions[v[0]]), normal) * (float)winding >= 0f)
		{
			part.Indices.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6]
			{
				v[0],
				v[1],
				v[2],
				v[0],
				v[2],
				v[3]
			}));
		}
		else
		{
			part.Indices.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6]
			{
				v[0],
				v[2],
				v[1],
				v[0],
				v[3],
				v[2]
			}));
		}
	}

	private static void TransformVertices(EditableMesh mesh, TransformVerticesOp op)
	{
		Matrix4x4 matrix = op.Matrix;
		Matrix4x4 matrix4x = matrix;
		matrix4x.M41 = 0f;
		matrix4x.M42 = 0f;
		matrix4x.M43 = 0f;
		Matrix4x4 matrix4x2 = matrix4x;
		Matrix4x4 matrix2 = (Matrix4x4.Invert(matrix4x2, out var result) ? Matrix4x4.Transpose(result) : matrix4x2);
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			EditablePart editablePart = mesh.Parts[i];
			foreach (int item in VerticesOf(mesh, op.Vertices, i))
			{
				editablePart.Positions[item] = Vector3.Transform(editablePart.Positions[item], matrix);
				editablePart.Normals[item] = EditablePart.SafeNormalize(Vector3.TransformNormal(editablePart.Normals[item], matrix2), editablePart.Normals[item]);
				List<Vector4> tangents = editablePart.Tangents;
				if (tangents != null)
				{
					Vector4 vector = tangents[item];
					Vector3 value = EditablePart.SafeNormalize(Vector3.TransformNormal(new Vector3(vector.X, vector.Y, vector.Z), matrix4x2), new Vector3(vector.X, vector.Y, vector.Z));
					tangents[item] = new Vector4(value, vector.W);
				}
			}
		}
	}

	private static void DeleteFaces(EditableMesh mesh, ImmutableArray<PartIndices> selection)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			SortedSet<int> sortedSet = FacesOf(mesh, selection, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart editablePart = mesh.Parts[i];
			List<int> list = new List<int>(editablePart.Indices.Count);
			for (int j = 0; j < editablePart.TriangleCount; j++)
			{
				if (!sortedSet.Contains(j))
				{
					list.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[3]
					{
						editablePart.Indices[j * 3],
						editablePart.Indices[j * 3 + 1],
						editablePart.Indices[j * 3 + 2]
					}));
				}
			}
			editablePart.Indices = list;
		}
	}

	private static void Flip(EditableMesh mesh, ImmutableArray<PartIndices> selection)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			SortedSet<int> sortedSet = FacesOf(mesh, selection, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart editablePart = mesh.Parts[i];
			foreach (int item in Isolate(editablePart, sortedSet))
			{
				editablePart.Normals[item] = -editablePart.Normals[item];
				List<Vector4> tangents = editablePart.Tangents;
				if (tangents != null)
				{
					Vector4 value = tangents[item];
					value.W = 0f - tangents[item].W;
					tangents[item] = value;
				}
			}
			foreach (int item2 in sortedSet)
			{
				List<int> indices = editablePart.Indices;
				int index = item2 * 3 + 1;
				List<int> indices2 = editablePart.Indices;
				int index2 = item2 * 3 + 2;
				int value2 = editablePart.Indices[item2 * 3 + 2];
				int value3 = editablePart.Indices[item2 * 3 + 1];
				indices[index] = value2;
				indices2[index2] = value3;
			}
		}
	}

	private static void TwoSided(EditableMesh mesh, TwoSidedOp op)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			EditablePart part = mesh.Parts[i];
			SortedSet<int> sortedSet = (op.All ? new SortedSet<int>(Enumerable.Range(0, part.TriangleCount)) : FacesOf(mesh, op.Faces, i));
			if (sortedSet.Count == 0)
			{
				continue;
			}
			Dictionary<int, int> backs = new Dictionary<int, int>();
			foreach (int item4 in sortedSet)
			{
				int v = part.Indices[item4 * 3];
				int v2 = part.Indices[item4 * 3 + 1];
				int v3 = part.Indices[item4 * 3 + 2];
				int item = Back(v);
				int item2 = Back(v2);
				int item3 = Back(v3);
				part.Indices.Add(item);
				part.Indices.Add(item3);
				part.Indices.Add(item2);
			}
			int Back(int num)
			{
				if (backs.TryGetValue(num, out var value))
				{
					return value;
				}
				value = part.AddCopy(num);
				part.Normals[value] = -part.Normals[value];
				List<Vector4> tangents = part.Tangents;
				if (tangents != null)
				{
					int index = value;
					Vector4 value2 = tangents[value];
					value2.W = 0f - tangents[value].W;
					tangents[index] = value2;
				}
				return backs[num] = value;
			}
		}
	}

	private static void Normals(EditableMesh mesh, NormalsOp op)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			SortedSet<int> sortedSet = FacesOf(mesh, op.Faces, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart editablePart = mesh.Parts[i];
			int num = editablePart.WindingSign();
			if (!op.Smooth)
			{
				foreach (int item in sortedSet)
				{
					Vector3 value = EditablePart.SafeNormalize(editablePart.FaceCross(item) * num, Vector3.UnitY);
					for (int j = 0; j < 3; j++)
					{
						int num2 = editablePart.AddCopy(editablePart.Indices[item * 3 + j]);
						editablePart.Normals[num2] = value;
						editablePart.Indices[item * 3 + j] = num2;
					}
				}
				continue;
			}
			Dictionary<(long, long, long), Vector3> dictionary = new Dictionary<(long, long, long), Vector3>();
			foreach (int item2 in sortedSet)
			{
				Vector3 vector = editablePart.FaceCross(item2) * num;
				for (int k = 0; k < 3; k++)
				{
					(long, long, long) key = Weld(editablePart.Positions[editablePart.Indices[item2 * 3 + k]]);
					dictionary[key] = dictionary.GetValueOrDefault(key) + vector;
				}
			}
			foreach (int item3 in Isolate(editablePart, sortedSet))
			{
				if (dictionary.TryGetValue(Weld(editablePart.Positions[item3]), out var value2))
				{
					editablePart.Normals[item3] = EditablePart.SafeNormalize(value2, editablePart.Normals[item3]);
				}
			}
		}
	}

	private static void Extrude(EditableMesh mesh, ExtrudeFacesOp op)
	{
		if (op.Distance == 0f)
		{
			return;
		}
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			SortedSet<int> sortedSet = FacesOf(mesh, op.Faces, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart editablePart = mesh.Parts[i];
			int num = editablePart.WindingSign();
			float num2 = editablePart.TexelDensity();
			Dictionary<((long, long, long), (long, long, long)), int> dictionary = new Dictionary<((long, long, long), (long, long, long)), int>();
			foreach (int item4 in sortedSet)
			{
				for (int j = 0; j < 3; j++)
				{
					((long, long, long), (long, long, long)) key = Key(Weld(editablePart.Positions[editablePart.Indices[item4 * 3 + j]]), Weld(editablePart.Positions[editablePart.Indices[item4 * 3 + (j + 1) % 3]]));
					dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
				}
			}
			Dictionary<(long, long, long), Vector3> dictionary2 = new Dictionary<(long, long, long), Vector3>();
			foreach (int item5 in sortedSet)
			{
				Vector3 vector = EditablePart.SafeNormalize(editablePart.FaceCross(item5) * num, Vector3.UnitY);
				for (int k = 0; k < 3; k++)
				{
					(long, long, long) key2 = Weld(editablePart.Positions[editablePart.Indices[item5 * 3 + k]]);
					dictionary2[key2] = dictionary2.GetValueOrDefault(key2) + vector;
				}
			}
			Vector3? direction = op.Direction;
			Vector3? vector2;
			if (direction.HasValue)
			{
				Vector3 valueOrDefault = direction.GetValueOrDefault();
				if (valueOrDefault.LengthSquared() > 1E-12f)
				{
					vector2 = Vector3.Normalize(valueOrDefault);
					goto IL_01ce;
				}
			}
			vector2 = null;
			goto IL_01ce;
			IL_01ce:
			Vector3? vector3 = vector2;
			(long, long, long)[] array = dictionary2.Keys.ToArray();
			foreach ((long, long, long) key3 in array)
			{
				dictionary2[key3] = (vector3 ?? EditablePart.SafeNormalize(dictionary2[key3], Vector3.UnitY)) * op.Distance;
			}
			Dictionary<int, int> dictionary3 = new Dictionary<int, int>();
			List<(int, int, int)> list = new List<(int, int, int)>();
			foreach (int item6 in sortedSet)
			{
				for (int m = 0; m < 3; m++)
				{
					int num3 = editablePart.Indices[item6 * 3 + m];
					int num4 = editablePart.Indices[item6 * 3 + (m + 1) % 3];
					if (dictionary[Key(Weld(editablePart.Positions[num3]), Weld(editablePart.Positions[num4]))] == 1)
					{
						list.Add((num3, num4, item6));
					}
				}
			}
			Dictionary<int, Vector3> dictionary4 = sortedSet.ToDictionary((int f) => f, editablePart.FaceCenter);
			foreach (int item7 in sortedSet)
			{
				for (int num5 = 0; num5 < 3; num5++)
				{
					int num6 = editablePart.Indices[item7 * 3 + num5];
					if (!dictionary3.TryGetValue(num6, out var value))
					{
						value = editablePart.AddCopy(num6);
						editablePart.Positions[value] += dictionary2[Weld(editablePart.Positions[num6])];
						dictionary3[num6] = value;
					}
					editablePart.Indices[item7 * 3 + num5] = value;
				}
			}
			foreach (var item8 in list)
			{
				int item = item8.Item1;
				int item2 = item8.Item2;
				int item3 = item8.Item3;
				Vector3 vector4 = editablePart.Positions[item];
				Vector3 vector5 = editablePart.Positions[item2];
				Vector3 vector6 = editablePart.Positions[dictionary3[item]] - vector4;
				Vector3 vector7 = (vector4 + vector5) / 2f - dictionary4[item3];
				Vector3 vector8 = EditablePart.SafeNormalize(editablePart.FaceCross(item3) * num, Vector3.UnitY);
				vector7 -= vector8 * Vector3.Dot(vector7, vector8);
				Vector3 normal = EditablePart.SafeNormalize(vector7, Vector3.UnitX) * MathF.Sign(op.Distance);
				Vector3 tangent = EditablePart.SafeNormalize(vector5 - vector4, Vector3.UnitX);
				float x = Vector3.Distance(vector4, vector5) * num2;
				float y = vector6.Length() * num2;
				Vector2 vector9 = editablePart.Uv0[item];
				Vector2 vector10 = vector9 + new Vector2(x, 0f);
				int[] v = new int[4]
				{
					editablePart.AddVertex(vector4, normal, tangent, vector9, item),
					editablePart.AddVertex(vector5, normal, tangent, vector10, item2),
					editablePart.AddVertex(editablePart.Positions[dictionary3[item2]], normal, tangent, vector10 + new Vector2(0f, y), item2),
					editablePart.AddVertex(editablePart.Positions[dictionary3[item]], normal, tangent, vector9 + new Vector2(0f, y), item)
				};
				AddQuad(editablePart, v, normal, num);
			}
		}
		static ((long, long, long), (long, long, long)) Key((long, long, long) a, (long, long, long) b)
		{
			if (a.CompareTo(b) > 0)
			{
				return (b, a);
			}
			return (a, b);
		}
	}

	private static void Subdivide(EditableMesh mesh, ImmutableArray<PartIndices> selection)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			SortedSet<int> sortedSet = FacesOf(mesh, selection, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart part = mesh.Parts[i];
			HashSet<((long, long, long), (long, long, long))> hashSet = new HashSet<((long, long, long), (long, long, long))>();
			foreach (int item in sortedSet)
			{
				for (int j = 0; j < 3; j++)
				{
					hashSet.Add(Key(Weld(part.Positions[part.Indices[item * 3 + j]]), Weld(part.Positions[part.Indices[item * 3 + (j + 1) % 3]])));
				}
			}
			Dictionary<(int, int), int> middles = new Dictionary<(int, int), int>();
			List<int> list = new List<int>(part.Indices.Count * 2);
			for (int k = 0; k < part.TriangleCount; k++)
			{
				int[] array = new int[3]
				{
					part.Indices[k * 3],
					part.Indices[k * 3 + 1],
					part.Indices[k * 3 + 2]
				};
				int[] array2 = new int[3];
				int num = 0;
				for (int l = 0; l < 3; l++)
				{
					bool flag = hashSet.Contains(Key(Weld(part.Positions[array[l]]), Weld(part.Positions[array[(l + 1) % 3]])));
					array2[l] = (flag ? Middle(array[l], array[(l + 1) % 3]) : (-1));
					if (flag)
					{
						num++;
					}
				}
				switch (num)
				{
				case 0:
					list.AddRange(array);
					continue;
				case 3:
					list.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[12]
					{
						array[0],
						array2[0],
						array2[2],
						array2[0],
						array[1],
						array2[1],
						array2[2],
						array2[1],
						array[2],
						array2[0],
						array2[1],
						array2[2]
					}));
					continue;
				case 1:
				{
					int num2 = Array.FindIndex(array2, (int x) => x >= 0);
					int num3 = array[num2];
					int num4 = array[(num2 + 1) % 3];
					int num5 = array[(num2 + 2) % 3];
					int num6 = array2[num2];
					list.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6] { num3, num6, num5, num6, num4, num5 }));
					continue;
				}
				}
				int num7 = Array.FindIndex(array2, (int x) => x < 0);
				int num8 = array[num7];
				int num9 = array[(num7 + 1) % 3];
				int num10 = array[(num7 + 2) % 3];
				int num11 = array2[(num7 + 1) % 3];
				int num12 = array2[(num7 + 2) % 3];
				list.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[9] { num11, num10, num12, num8, num9, num11, num8, num11, num12 }));
			}
			part.Indices = list;
			int Middle(int a, int b)
			{
				(int, int) key = (Math.Min(a, b), Math.Max(a, b));
				if (!middles.TryGetValue(key, out var value))
				{
					value = (middles[key] = part.AddLerp(key.Item1, key.Item2, 0.5f));
				}
				return value;
			}
		}
		static ((long, long, long), (long, long, long)) Key((long, long, long) a, (long, long, long) b)
		{
			if (a.CompareTo(b) > 0)
			{
				return (b, a);
			}
			return (a, b);
		}
	}

	internal static List<Vector2>? Channel(EditablePart part, int channel)
	{
		if (channel == 0)
		{
			return part.Uv0;
		}
		if (part.Uv1 == null)
		{
			part.Uv1 = part.Uv0.ToList();
		}
		return part.Uv1;
	}

	private static void UvProject(EditableMesh mesh, UvProjectOp op)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			SortedSet<int> sortedSet = FacesOf(mesh, op.Faces, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart editablePart = mesh.Parts[i];
			HashSet<int> hashSet = Isolate(editablePart, sortedSet);
			List<Vector2> list = Channel(editablePart, op.Channel);
			foreach (int item in hashSet)
			{
				Vector3 vector = editablePart.Positions[item] - op.Origin;
				list[item] = new Vector2(Vector3.Dot(vector, op.AxisU) * op.Scale.X, Vector3.Dot(vector, op.AxisV) * op.Scale.Y) + op.Offset;
			}
		}
	}

	private static void UvTransform(EditableMesh mesh, UvTransformOp op)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			SortedSet<int> sortedSet = FacesOf(mesh, op.Faces, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart part = mesh.Parts[i];
			HashSet<int> hashSet = Isolate(part, sortedSet);
			List<Vector2> list = Channel(part, op.Channel);
			foreach (int item in hashSet)
			{
				list[item] = Vector2.Transform(list[item], op.Matrix);
			}
		}
	}

	private static void UvMove(EditableMesh mesh, UvMoveOp op)
	{
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			List<Vector2> list = Channel(mesh.Parts[i], op.Channel);
			foreach (int item in VerticesOf(mesh, op.Vertices, i))
			{
				list[item] += op.Delta;
			}
		}
	}

	private static void MoveFacesToPart(EditableMesh mesh, MoveFacesToPartOp op)
	{
		if (op.Target < 0 || op.Target >= mesh.Parts.Count)
		{
			return;
		}
		EditablePart target = mesh.Parts[op.Target];
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			if (i == op.Target)
			{
				continue;
			}
			SortedSet<int> sortedSet = FacesOf(mesh, op.Faces, i);
			if (sortedSet.Count == 0)
			{
				continue;
			}
			EditablePart part = mesh.Parts[i];
			Dictionary<int, int> copies = new Dictionary<int, int>();
			foreach (int item in sortedSet)
			{
				target.Indices.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[3]
				{
					Copy(part.Indices[item * 3]),
					Copy(part.Indices[item * 3 + 1]),
					Copy(part.Indices[item * 3 + 2])
				}));
			}
			List<int> list = new List<int>(part.Indices.Count);
			for (int j = 0; j < part.TriangleCount; j++)
			{
				if (!sortedSet.Contains(j))
				{
					list.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[3]
					{
						part.Indices[j * 3],
						part.Indices[j * 3 + 1],
						part.Indices[j * 3 + 2]
					}));
				}
			}
			part.Indices = list;
			int Copy(int v)
			{
				if (copies.TryGetValue(v, out var value))
				{
					return value;
				}
				target.Positions.Add(part.Positions[v]);
				target.Normals.Add(part.Normals[v]);
				target.Tangents?.Add(part.Tangents?[v] ?? new Vector4(1f, 0f, 0f, 1f));
				target.Uv0.Add(part.Uv0[v]);
				target.Uv1?.Add(part.Uv1?[v] ?? part.Uv0[v]);
				target.Colors?.Add(part.Colors?[v] ?? Vector4.One);
				return copies[v] = target.Positions.Count - 1;
			}
		}
	}

	private static void AddTriangles(EditableMesh mesh, AddTrianglesOp op)
	{
		if (op.Part < 0 || op.Part >= mesh.Parts.Count || op.Corners.IsDefault)
		{
			return;
		}
		EditablePart editablePart = mesh.Parts[op.Part];
		int num = ((editablePart.Indices.Count <= 0) ? 1 : editablePart.WindingSign());
		float density = ((editablePart.Indices.Count > 0) ? editablePart.TexelDensity() : 1f);
		for (int i = 0; i + 2 < op.Corners.Length; i += 3)
		{
			Vector3 vector = op.Corners[i];
			Vector3 vector2 = op.Corners[i + 1];
			Vector3 vector3 = op.Corners[i + 2];
			Vector3 vector4 = Vector3.Cross(vector2 - vector, vector3 - vector);
			if (vector4.LengthSquared() < 1E-14f)
			{
				continue;
			}
			Vector3? facing = op.Facing;
			Vector3 vector5;
			if (facing.HasValue)
			{
				Vector3 valueOrDefault = facing.GetValueOrDefault();
				if (valueOrDefault.LengthSquared() > 0f)
				{
					vector5 = Vector3.Normalize(valueOrDefault);
					goto IL_0124;
				}
			}
			vector5 = Vector3.Normalize(vector4) * num;
			goto IL_0124;
			IL_0124:
			Vector3 vector6 = vector5;
			Vector3 u = Vector3.Cross(Vector3.UnitY, vector6);
			u = ((u.LengthSquared() < 1E-06f) ? Vector3.UnitX : Vector3.Normalize(u));
			Vector3 v = Vector3.Cross(vector6, u);
			int[] array = new int[3]
			{
				editablePart.AddVertex(vector, vector6, u, Uv(vector)),
				editablePart.AddVertex(vector2, vector6, u, Uv(vector2)),
				editablePart.AddVertex(vector3, vector6, u, Uv(vector3))
			};
			bool flag = Vector3.Dot(vector4, vector6) * (float)num >= 0f;
			editablePart.Indices.AddRange(flag ? array : new int[3]
			{
				array[0],
				array[2],
				array[1]
			});
			Vector2 Uv(Vector3 p)
			{
				return new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v)) * density;
			}
		}
	}

	internal static ((long, long, long), (long, long, long)) SeamKey(Vector3 a, Vector3 b)
	{
		(long, long, long) tuple = Weld(a);
		(long, long, long) tuple2 = Weld(b);
		if (tuple.CompareTo(tuple2) > 0)
		{
			return (tuple2, tuple);
		}
		return (tuple, tuple2);
	}

	private static void UvSeams(EditableMesh mesh, UvSeamsOp op)
	{
		foreach (UvSeam item4 in op.Edges.IsDefault ? ImmutableArray<UvSeam>.Empty : op.Edges)
		{
			((long, long, long), (long, long, long)) item = SeamKey(item4.A, item4.B);
			(long, long, long) item2 = item.Item1;
			(long, long, long) item3 = item.Item2;
			if (item2.Item1 != item3.Item1 || item2.Item2 != item3.Item2 || item2.Item3 != item3.Item3)
			{
				if (op.Clear)
				{
					mesh.Seams.Remove(item);
				}
				else
				{
					mesh.Seams.Add(item);
				}
			}
		}
	}

	private static void UvPins(EditableMesh mesh, UvPinsOp op)
	{
		foreach (Vector3 item in op.Positions.IsDefault ? ImmutableArray<Vector3>.Empty : op.Positions)
		{
			if (op.Clear)
			{
				mesh.Pins.Remove(Weld(item));
			}
			else
			{
				mesh.Pins.Add(Weld(item));
			}
		}
	}

	private static void UvCorners(EditableMesh mesh, UvCornersOp op)
	{
		if (op.Parts.IsDefault)
		{
			return;
		}
		foreach (IGrouping<int, UvFaceCorners> item in from g in op.Parts
			group g by g.Part into g
			orderby g.Key
			select g)
		{
			if (item.Key < 0 || item.Key >= mesh.Parts.Count)
			{
				continue;
			}
			EditablePart editablePart = mesh.Parts[item.Key];
			List<Vector2> list = Channel(editablePart, op.Channel);
			int triangleCount = editablePart.TriangleCount;
			int count = editablePart.Indices.Count;
			int vertexCount = editablePart.VertexCount;
			Vector2[] array = new Vector2[count];
			bool[] array2 = new bool[count];
			int num = 0;
			foreach (UvFaceCorners item2 in item)
			{
				if (item2.Faces.IsDefault || item2.Uvs.IsDefault || item2.Uvs.Length < item2.Faces.Length * 3)
				{
					continue;
				}
				for (int num2 = 0; num2 < item2.Faces.Length; num2++)
				{
					int num3 = item2.Faces[num2];
					if (num3 < 0 || num3 >= triangleCount)
					{
						continue;
					}
					for (int num4 = 0; num4 < 3; num4++)
					{
						if (!array2[num3 * 3 + num4])
						{
							array2[num3 * 3 + num4] = true;
							num++;
						}
						array[num3 * 3 + num4] = item2.Uvs[num2 * 3 + num4];
					}
				}
			}
			if (num == 0)
			{
				continue;
			}
			bool[] array3 = new bool[vertexCount];
			for (int num5 = 0; num5 < count; num5++)
			{
				if (array2[num5])
				{
					array3[editablePart.Indices[num5]] = true;
				}
			}
			int[] array4 = new int[vertexCount + 1];
			for (int num6 = 0; num6 < count; num6++)
			{
				int num7 = editablePart.Indices[num6];
				if (array3[num7])
				{
					array4[num7 + 1]++;
				}
			}
			for (int num8 = 0; num8 < vertexCount; num8++)
			{
				array4[num8 + 1] += array4[num8];
			}
			int[] array5 = new int[array4[vertexCount]];
			int[] array6 = (int[])array4.Clone();
			for (int num9 = 0; num9 < count; num9++)
			{
				int num10 = editablePart.Indices[num9];
				if (array3[num10])
				{
					array5[array6[num10]++] = num9;
				}
			}
			List<Vector2> list2 = new List<Vector2>();
			List<int> list3 = new List<int>();
			for (int num11 = 0; num11 < vertexCount; num11++)
			{
				if (!array3[num11])
				{
					continue;
				}
				Vector2 vector = list[num11];
				int num12 = array4[num11];
				int num13 = array4[num11 + 1];
				Vector2 vector2 = (array2[array5[num12]] ? array[array5[num12]] : vector);
				bool flag = true;
				for (int num14 = num12 + 1; (num14 < num13) & flag; num14++)
				{
					flag = (array2[array5[num14]] ? array[array5[num14]] : vector) == vector2;
				}
				if (flag)
				{
					list[num11] = vector2;
					continue;
				}
				list2.Clear();
				list3.Clear();
				int num15 = -1;
				for (int num16 = num12; num16 < num13; num16++)
				{
					int num17 = array5[num16];
					Vector2 vector3 = (array2[num17] ? array[num17] : vector);
					int num18 = list2.IndexOf(vector3);
					if (num18 < 0)
					{
						num18 = list2.Count;
						list2.Add(vector3);
					}
					list3.Add(num18);
					if (num15 < 0 && !array2[num17] && vector3 == vector)
					{
						num15 = num18;
					}
				}
				if (num15 < 0)
				{
					num15 = 0;
				}
				list[num11] = list2[num15];
				for (int num19 = 0; num19 < list2.Count; num19++)
				{
					if (num19 == num15)
					{
						continue;
					}
					int num20 = editablePart.AddCopy(num11);
					Channel(editablePart, op.Channel)[num20] = list2[num19];
					for (int num21 = num12; num21 < num13; num21++)
					{
						if (list3[num21 - num12] == num19)
						{
							editablePart.Indices[array5[num21]] = num20;
						}
					}
				}
			}
		}
	}
}
