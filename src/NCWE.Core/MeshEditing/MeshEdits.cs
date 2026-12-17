// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace NCWE.Core.MeshEditing;

public static class MeshEdits
{
	public const int MaxOps = 4096;

	public const int MaxIndices = 4000000;

	public const string ExportRoot = "ncwe\\meshedit\\";

	public static void Validate(MeshEditDefinition edit, MeshReference mesh)
	{
		if (edit.Source.Hash != mesh.Hash)
		{
			throw new InvalidDataException("A mesh edit belongs to another mesh.");
		}
		ImmutableArray<MeshEditOp> immutableArray = (edit.Ops.IsDefault ? ImmutableArray<MeshEditOp>.Empty : edit.Ops);
		if (immutableArray.Length > 4096)
		{
			throw new InvalidDataException($"A mesh edit holds at most {4096} operations.");
		}
		long num = 0L;
		foreach (MeshEditOp item in immutableArray)
		{
			if ((object)item != null)
			{
				if (!(item is CutBoxOp cutBoxOp))
				{
					if (!(item is TransformVerticesOp transformVerticesOp))
					{
						if (!(item is DeleteFacesOp deleteFacesOp))
						{
							if (!(item is ExtrudeFacesOp extrudeFacesOp))
							{
								if (!(item is SubdivideFacesOp subdivideFacesOp))
								{
									if (!(item is FlipFacesOp flipFacesOp))
									{
										if (!(item is NormalsOp normalsOp))
										{
											bool flag;
											if (!(item is UvProjectOp uvProjectOp))
											{
												if (!(item is UvTransformOp uvTransformOp))
												{
													if (!(item is UvMoveOp uvMoveOp))
													{
														if (!(item is UvCornersOp { Channel: var channel } uvCornersOp))
														{
															if (!(item is UvSeamsOp { Edges: var edges } uvSeamsOp))
															{
																if (!(item is UvPinsOp { Positions: var positions } uvPinsOp))
																{
																	if (!(item is MoveFacesToPartOp moveFacesToPartOp))
																	{
																		if (!(item is TwoSidedOp twoSidedOp))
																		{
																			if (!(item is AddTrianglesOp addTrianglesOp))
																			{
																				continue;
																			}
																			if (addTrianglesOp.Part >= 0 && !addTrianglesOp.Corners.IsDefaultOrEmpty && addTrianglesOp.Corners.Length % 3 == 0)
																			{
																				Vector3? facing = addTrianglesOp.Facing;
																				if (facing.HasValue)
																				{
																					Vector3 valueOrDefault = facing.GetValueOrDefault();
																					if (!Finite(valueOrDefault) || valueOrDefault.LengthSquared() < 1E-12f)
																					{
																						goto IL_0794;
																					}
																				}
																				num += ((!addTrianglesOp.Corners.IsDefault) ? addTrianglesOp.Corners.Length : 0);
																				if (!addTrianglesOp.Corners.IsDefault && addTrianglesOp.Corners.Any((Vector3 c) => !Finite(c)))
																				{
																					throw new InvalidDataException("Added faces need finite corners.");
																				}
																				continue;
																			}
																			goto IL_0794;
																		}
																		num += Count(twoSidedOp.Faces);
																		continue;
																	}
																	num += Count(moveFacesToPartOp.Faces);
																	continue;
																}
																if (positions.IsDefault || uvPinsOp.Positions.Any((Vector3 x) => !Finite(x)))
																{
																	throw new InvalidDataException("Pins need finite positions.");
																}
																num += uvPinsOp.Positions.Length;
																continue;
															}
															if (edges.IsDefault || uvSeamsOp.Edges.Any((UvSeam e) => !Finite(e.A) || !Finite(e.B)))
															{
																throw new InvalidDataException("Seams need finite ends.");
															}
															num += uvSeamsOp.Edges.Length * 2;
															continue;
														}
														flag = ((channel < 0 || channel > 1) ? true : false);
														if (flag || uvCornersOp.Parts.IsDefault)
														{
															throw new InvalidDataException("A UV edit names channel 0 or 1 and its faces.");
														}
														foreach (UvFaceCorners part in uvCornersOp.Parts)
														{
															int num2 = ((!part.Faces.IsDefault) ? part.Faces.Length : 0);
															if (part.Uvs.IsDefault || part.Uvs.Length != num2 * 3)
															{
																throw new InvalidDataException("A UV edit gives three UVs per face.");
															}
															foreach (Vector2 uv in part.Uvs)
															{
																if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y) || MathF.Abs(uv.X) > 1000000f || MathF.Abs(uv.Y) > 1000000f)
																{
																	throw new InvalidDataException("UVs must be finite.");
																}
															}
															num += num2 * 4;
														}
														continue;
													}
													num += Count(uvMoveOp.Vertices);
													flag = !float.IsFinite(uvMoveOp.Delta.X + uvMoveOp.Delta.Y);
													if (!flag)
													{
														int channel2 = uvMoveOp.Channel;
														bool flag2 = ((channel2 < 0 || channel2 > 1) ? true : false);
														flag = flag2;
													}
													if (flag)
													{
														throw new InvalidDataException("A UV move must be finite.");
													}
													continue;
												}
												num += Count(uvTransformOp.Faces);
												flag = !float.IsFinite(uvTransformOp.Matrix.M11 + uvTransformOp.Matrix.M12 + uvTransformOp.Matrix.M21 + uvTransformOp.Matrix.M22 + uvTransformOp.Matrix.M31 + uvTransformOp.Matrix.M32);
												if (!flag)
												{
													int channel2 = uvTransformOp.Channel;
													bool flag2 = ((channel2 < 0 || channel2 > 1) ? true : false);
													flag = flag2;
												}
												if (flag)
												{
													throw new InvalidDataException("A UV transform must be finite.");
												}
												continue;
											}
											num += Count(uvProjectOp.Faces);
											flag = !Finite(uvProjectOp.Origin) || !Finite(uvProjectOp.AxisU) || !Finite(uvProjectOp.AxisV) || !float.IsFinite(uvProjectOp.Scale.X + uvProjectOp.Scale.Y + uvProjectOp.Offset.X + uvProjectOp.Offset.Y);
											if (!flag)
											{
												int channel2 = uvProjectOp.Channel;
												bool flag2 = ((channel2 < 0 || channel2 > 1) ? true : false);
												flag = flag2;
											}
											if (flag)
											{
												throw new InvalidDataException("A UV projection must be finite.");
											}
											continue;
										}
										num += Count(normalsOp.Faces);
										continue;
									}
									num += Count(flipFacesOp.Faces);
									continue;
								}
								num += Count(subdivideFacesOp.Faces);
								continue;
							}
							num += Count(extrudeFacesOp.Faces);
							if (float.IsFinite(extrudeFacesOp.Distance) && !(Math.Abs(extrudeFacesOp.Distance) > 1000f))
							{
								Vector3? facing = extrudeFacesOp.Direction;
								if (!facing.HasValue)
								{
									continue;
								}
								Vector3 valueOrDefault2 = facing.GetValueOrDefault();
								if (Finite(valueOrDefault2))
								{
									continue;
								}
							}
							throw new InvalidDataException("An extrusion needs a finite distance.");
						}
						num += Count(deleteFacesOp.Faces);
						continue;
					}
					num += Count(transformVerticesOp.Vertices);
					if (!Finite(transformVerticesOp.Matrix))
					{
						throw new InvalidDataException("A vertex transform must be finite.");
					}
					continue;
				}
				if (!Finite(cutBoxOp.Center) || !Finite(cutBoxOp.HalfSize) || !float.IsFinite(cutBoxOp.Rotation.X + cutBoxOp.Rotation.Y + cutBoxOp.Rotation.Z + cutBoxOp.Rotation.W) || cutBoxOp.HalfSize.X <= 0f || cutBoxOp.HalfSize.Y <= 0f || cutBoxOp.HalfSize.Z <= 0f || cutBoxOp.HalfSize.Length() > 10000f)
				{
					throw new InvalidDataException("An opening needs a finite box with a size.");
				}
				continue;
			}
			throw new InvalidDataException("A mesh edit has an empty operation.");
			IL_0794:
			throw new InvalidDataException("Added faces need a part and three finite corners per triangle.");
		}
		if (num > 4000000)
		{
			throw new InvalidDataException("A mesh edit names too many vertices and faces.");
		}
	}

	private static long Count(ImmutableArray<PartIndices> selection)
	{
		return MeshSelection.Count(selection);
	}

	private static bool Finite(Vector3 v)
	{
		if (float.IsFinite(v.X) && float.IsFinite(v.Y))
		{
			return float.IsFinite(v.Z);
		}
		return false;
	}

	private static bool Finite(Matrix4x4 m)
	{
		return float.IsFinite(m.M11 + m.M12 + m.M13 + m.M14 + m.M21 + m.M22 + m.M23 + m.M24 + m.M31 + m.M32 + m.M33 + m.M34 + m.M41 + m.M42 + m.M43 + m.M44);
	}

	public static string Signature(MeshEditDefinition edit)
	{
		return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(edit.Ops.IsDefault ? ImmutableArray<MeshEditOp>.Empty : edit.Ops, ProjectStorage.JsonOptions))).Substring(0, 16).ToLowerInvariant();
	}

	public static string ExportPath(Guid project, MeshEditDefinition edit, string sourcePath)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(sourcePath.Replace('\\', '/'));
		fileNameWithoutExtension = new string(fileNameWithoutExtension.ToLowerInvariant().Select((char c) =>
		{
			bool flag;
			switch (c)
			{
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case '_':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			return (!flag) ? '_' : c;
		}).ToArray()).Trim('_');
		if (fileNameWithoutExtension.Length > 48)
		{
			fileNameWithoutExtension = fileNameWithoutExtension.Substring(0, 48);
		}
		return $"{"ncwe\\meshedit\\"}{project:N}\\{((fileNameWithoutExtension.Length > 0) ? fileNameWithoutExtension : "mesh")}_{Signature(edit)}.mesh";
	}

	public static bool IsEditedPath(string? path)
	{
		return path?.StartsWith("ncwe\\meshedit\\", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	public static IReadOnlyList<MeshEditOp> Ops(MeshEditDefinition edit)
	{
		return edit.Ops.IsDefault ? ImmutableArray<MeshEditOp>.Empty : edit.Ops;
	}
}
