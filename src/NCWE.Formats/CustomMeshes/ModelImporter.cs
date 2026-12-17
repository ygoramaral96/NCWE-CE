// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Assimp;
using Assimp.Configs;
using NCWE.Core;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace NCWE.Formats.CustomMeshes;

public static class ModelImporter
{
	private sealed record Posed(string Name, int Material, Vector3[] Positions, Vector3[] Normals, Vector4[] Tangents, Vector2[] Uv, uint[] Indices);

	public static readonly string[] Extensions = new string[13]
	{
		".fbx", ".gltf", ".glb", ".obj", ".dae", ".3ds", ".ply", ".stl", ".blend", ".x",
		".lwo", ".ms3d", ".off"
	};

	public const int MaxChunkVertices = 65000;

	private const PostProcessSteps Steps = PostProcessSteps.CalculateTangentSpace | PostProcessSteps.JoinIdenticalVertices | PostProcessSteps.Triangulate | PostProcessSteps.GenerateSmoothNormals | PostProcessSteps.LimitBoneWeights | PostProcessSteps.ImproveCacheLocality | PostProcessSteps.SortByPrimitiveType | PostProcessSteps.FindDegenerates | PostProcessSteps.FindInvalidData | PostProcessSteps.FlipUVs;

	private static Scene Load(string path)
	{
		AssimpContext context = new AssimpContext();
		try
		{
			context.SetConfig(new FBXPreservePivotsConfig(preservePivots: false));
			context.SetConfig(new SortByPrimitiveTypeConfig(PrimitiveType.Point | PrimitiveType.Line));
			try
			{
				return AssimpGuard.Run(() => context.ImportFile(path, PostProcessSteps.CalculateTangentSpace | PostProcessSteps.JoinIdenticalVertices | PostProcessSteps.Triangulate | PostProcessSteps.GenerateSmoothNormals | PostProcessSteps.LimitBoneWeights | PostProcessSteps.ImproveCacheLocality | PostProcessSteps.SortByPrimitiveType | PostProcessSteps.FindDegenerates | PostProcessSteps.FindInvalidData | PostProcessSteps.FlipUVs));
			}
			catch (AssimpException ex)
			{
				throw new InvalidDataException("The model could not be read: " + ex.Message, ex);
			}
		}
		finally
		{
			if (context != null)
			{
				((IDisposable)context).Dispose();
			}
		}
	}

	public static ModelAnalysis Analyze(string path, IReadOnlyList<string> textureRoots)
	{
		Scene scene = Load(path);
		List<string> list = new List<string>();
		CustomImportSettings detected = Detect(path, scene);
		ImmutableArray<CustomMaterial> materials = ReadMaterials(scene, path, textureRoots, list, out ImmutableDictionary<string, string> textures);
		(List<Posed> Parts, bool Skinned) tuple = Pose(scene, list);
		List<Posed> item = tuple.Parts;
		bool item2 = tuple.Skinned;
		int vertices = item.Sum((Posed p) => p.Positions.Length);
		int triangles = item.Sum((Posed p) => p.Indices.Length / 3);
		Bounds3 sourceBounds = ((item.Count == 0) ? default(Bounds3) : Bounds3.From(item.SelectMany((Posed p) => p.Positions)));
		if (item.Count == 0)
		{
			list.Add("The file contains no triangle mesh.");
		}
		ImmutableArray<CustomMaterial> immutableArray = (from m in (from p in item
				select p.Material into m
				where m >= 0 && m < materials.Length
				select m).Distinct().Order()
			select materials[m]).ToImmutableArray();
		if (immutableArray.Length > 0)
		{
			materials = immutableArray;
		}
		return new ModelAnalysis(path, detected, materials, list.ToImmutableArray(), vertices, triangles, item.Count, item2, sourceBounds)
		{
			Textures = textures
		};
	}

	public static ImportedModel Import(string path, CustomImportSettings settings, IReadOnlyList<string> textureRoots)
	{
		Scene scene = Load(path);
		List<string> list = new List<string>();
		CustomImportSettings detected = Detect(path, scene);
		ImmutableArray<CustomMaterial> materials = ReadMaterials(scene, path, textureRoots, list, out ImmutableDictionary<string, string> textures);
		var (list2, skinned) = Pose(scene, list);
		if (list2.Count == 0)
		{
			throw new InvalidDataException("The file contains no triangle mesh.");
		}
		ModelAnalysis analysis = new ModelAnalysis(path, detected, materials, list.ToImmutableArray(), list2.Sum((Posed p) => p.Positions.Length), list2.Sum((Posed p) => p.Indices.Length / 3), list2.Count, skinned, Bounds3.From(list2.SelectMany((Posed p) => p.Positions)))
		{
			Textures = textures
		};
		System.Numerics.Matrix4x4 toView = ((settings.UpAxis == CustomUpAxis.Z) ? new System.Numerics.Matrix4x4(1f, 0f, 0f, 0f, 0f, 0f, -1f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f, 1f) : System.Numerics.Matrix4x4.Identity);
		toView *= System.Numerics.Matrix4x4.CreateScale(settings.Scale) * System.Numerics.Matrix4x4.CreateRotationY(settings.Yaw * (float)Math.PI / 180f);
		List<Posed> list3 = list2.Select((Posed p) => Transform(p, toView)).ToList();
		Bounds3 bounds = Bounds3.From(list3.SelectMany((Posed p) => p.Positions));
		Vector3 offset = settings.Pivot switch
		{
			CustomPivot.BottomCenter => new Vector3(0f - bounds.Center.X, 0f - bounds.Min.Y, 0f - bounds.Center.Z), 
			CustomPivot.Center => -bounds.Center, 
			_ => Vector3.Zero, 
		};
		ImmutableArray<CustomSubmesh>.Builder builder = ImmutableArray.CreateBuilder<CustomSubmesh>();
		foreach (Posed item in list3)
		{
			foreach (CustomSubmesh item2 in Split(item with
			{
				Positions = item.Positions.Select((Vector3 p) => p + offset).ToArray()
			}))
			{
				builder.Add(item2);
			}
		}
		if (builder.Any((CustomSubmesh s) => s.Material < 0 || s.Material >= materials.Length))
		{
			throw new InvalidDataException("A mesh refers to a missing material.");
		}
		int[] source = builder.Select((CustomSubmesh s) => s.Material).Distinct().Order()
			.ToArray();
		Dictionary<int, int> dictionary = source.Select((int m, int i) => (m: m, i: i)).ToDictionary(((int m, int i) x) => x.m, ((int m, int i) x) => x.i);
		for (int num = 0; num < builder.Count; num++)
		{
			builder[num] = builder[num] with
			{
				Material = dictionary[builder[num].Material]
			};
		}
		materials = source.Select((int m) => materials[m]).ToImmutableArray();
		ImmutableDictionary<string, byte[]>.Builder builder2 = ImmutableDictionary.CreateBuilder<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var (text3, text4) in textures)
		{
			if (text4 != null && text4.StartsWith("embedded:", StringComparison.Ordinal))
			{
				byte[] array = EmbeddedBytes(scene, text3);
				if (array != null)
				{
					builder2[text3] = array;
				}
			}
		}
		return new ImportedModel(analysis, new CustomGeometry(builder.ToImmutable()), materials, list.ToImmutableArray())
		{
			Embedded = builder2.ToImmutable()
		};
	}

	private static byte[]? EmbeddedBytes(Scene scene, string reference)
	{
		EmbeddedTexture embeddedTexture = scene.GetEmbeddedTexture(reference);
		if (embeddedTexture == null && reference.StartsWith('*') && int.TryParse(reference.AsSpan(1), out var result) && result >= 0 && result < scene.TextureCount)
		{
			embeddedTexture = scene.Textures[result];
		}
		if (embeddedTexture == null)
		{
			return null;
		}
		if (embeddedTexture.HasCompressedData)
		{
			return embeddedTexture.CompressedData;
		}
		if (!embeddedTexture.HasNonCompressedData)
		{
			return null;
		}
		byte[] array = new byte[embeddedTexture.Width * embeddedTexture.Height * 4];
		for (int i = 0; i < embeddedTexture.NonCompressedData.Length && i * 4 + 3 < array.Length; i++)
		{
			Texel texel = embeddedTexture.NonCompressedData[i];
			array[i * 4] = texel.R;
			array[i * 4 + 1] = texel.G;
			array[i * 4 + 2] = texel.B;
			array[i * 4 + 3] = texel.A;
		}
		using Image<Rgba32> source = Image.LoadPixelData<Rgba32>(array, embeddedTexture.Width, embeddedTexture.Height);
		using MemoryStream memoryStream = new MemoryStream();
		source.SaveAsPng(memoryStream);
		return memoryStream.ToArray();
	}

	private static CustomImportSettings Detect(string path, Scene scene)
	{
		string text = Path.GetExtension(path).ToLowerInvariant();
		float scale = 1f;
		CustomUpAxis upAxis = CustomUpAxis.Y;
		bool flag;
		Metadata.Entry value;
		switch (text)
		{
		case ".fbx":
		{
			if (scene.Metadata.TryGetValue("UnitScaleFactor", out var value2))
			{
				float? num = ToFloat(value2.Data);
				if (num.HasValue)
				{
					float valueOrDefault = num.GetValueOrDefault();
					if (valueOrDefault > 0f)
					{
						scale = valueOrDefault / 100f;
						goto IL_0072;
					}
				}
			}
			scale = 0.01f;
			goto IL_0072;
		}
		case ".3ds":
		case ".blend":
		case ".stl":
			flag = true;
			goto IL_00e0;
		default:
			{
				flag = false;
				goto IL_00e0;
			}
			IL_00e0:
			if (flag)
			{
				upAxis = CustomUpAxis.Z;
			}
			break;
			IL_0072:
			if (scene.Metadata.TryGetValue("UpAxis", out value) && ToFloat(value.Data) == 2f)
			{
				upAxis = CustomUpAxis.Z;
			}
			break;
		}
		return new CustomImportSettings
		{
			Scale = scale,
			UpAxis = upAxis
		};
	}

	private static float? ToFloat(object? value)
	{
		if (!(value is float value2))
		{
			if (!(value is double num))
			{
				if (!(value is int num2))
				{
					if (!(value is long num3))
					{
						if (value is uint num4)
						{
							return num4;
						}
						return null;
					}
					return num3;
				}
				return num2;
			}
			return (float)num;
		}
		return value2;
	}

	private static System.Numerics.Matrix4x4 ToNumerics(Assimp.Matrix4x4 m)
	{
		return new System.Numerics.Matrix4x4(m.A1, m.B1, m.C1, m.D1, m.A2, m.B2, m.C2, m.D2, m.A3, m.B3, m.C3, m.D3, m.A4, m.B4, m.C4, m.D4);
	}

	private static (List<Posed> Parts, bool Skinned) Pose(Scene scene, List<string> warnings)
	{
		Dictionary<string, System.Numerics.Matrix4x4> global = new Dictionary<string, System.Numerics.Matrix4x4>(StringComparer.Ordinal);
		List<(int Mesh, System.Numerics.Matrix4x4 World)> instances = new List<(int, System.Numerics.Matrix4x4)>();
		Walk(scene.RootNode, System.Numerics.Matrix4x4.Identity);
		List<Posed> list = new List<Posed>();
		bool item = false;
		int num = 0;
		foreach (var item4 in instances)
		{
			int item2 = item4.Mesh;
			System.Numerics.Matrix4x4 item3 = item4.World;
			Mesh mesh = scene.Meshes[item2];
			if (!mesh.HasFaces || mesh.VertexCount == 0 || mesh.PrimitiveType != PrimitiveType.Triangle)
			{
				continue;
			}
			int vertexCount = mesh.VertexCount;
			List<Vector3D> vertices = mesh.Vertices;
			List<Vector3D> list2 = (mesh.HasNormals ? mesh.Normals : null);
			List<Vector3D> list3 = (mesh.HasTangentBasis ? mesh.Tangents : null);
			List<Vector3D> list4 = (mesh.HasTangentBasis ? mesh.BiTangents : null);
			Vector3[] array = new Vector3[vertexCount];
			Vector3[] array2 = new Vector3[vertexCount];
			Vector4[] array3 = new Vector4[vertexCount];
			System.Numerics.Matrix4x4[] array4 = null;
			if (mesh.HasBones)
			{
				item = true;
				System.Numerics.Matrix4x4[] array5 = new System.Numerics.Matrix4x4[vertexCount];
				float[] array6 = new float[vertexCount];
				foreach (Bone bone in mesh.Bones)
				{
					if (!global.TryGetValue(bone.Name ?? "", out var value))
					{
						num++;
						continue;
					}
					System.Numerics.Matrix4x4 matrix4x = ToNumerics(bone.OffsetMatrix) * value;
					foreach (VertexWeight vertexWeight in bone.VertexWeights)
					{
						if (vertexWeight.VertexID >= 0 && vertexWeight.VertexID < vertexCount && !(vertexWeight.Weight <= 0f))
						{
							array5[vertexWeight.VertexID] += matrix4x * vertexWeight.Weight;
							array6[vertexWeight.VertexID] += vertexWeight.Weight;
						}
					}
				}
				array4 = new System.Numerics.Matrix4x4[vertexCount];
				for (int i = 0; i < vertexCount; i++)
				{
					array4[i] = ((array6[i] > 0.0001f) ? (array5[i] * (1f / array6[i])) : item3);
				}
			}
			for (int j = 0; j < vertexCount; j++)
			{
				System.Numerics.Matrix4x4 matrix = ((array4 != null) ? array4[j] : item3);
				Vector3D vector3D = vertices[j];
				array[j] = Vector3.Transform(new Vector3(vector3D.X, vector3D.Y, vector3D.Z), matrix);
				Vector3 v = ((list2 == null) ? Vector3.UnitY : Vector3.TransformNormal(new Vector3(list2[j].X, list2[j].Y, list2[j].Z), matrix));
				array2[j] = SafeNormalize(v, Vector3.UnitY);
				if (list3 != null && list4 != null)
				{
					Vector3 vector = SafeNormalize(Vector3.TransformNormal(new Vector3(list3[j].X, list3[j].Y, list3[j].Z), matrix), Vector3.UnitX);
					Vector3 vector2 = Vector3.TransformNormal(new Vector3(list4[j].X, list4[j].Y, list4[j].Z), matrix);
					array3[j] = new Vector4(vector, (!(Vector3.Dot(Vector3.Cross(array2[j], vector), vector2) < 0f)) ? 1 : (-1));
				}
			}
			Vector2[] array7 = new Vector2[vertexCount];
			if (mesh.HasTextureCoords(0))
			{
				List<Vector3D> list5 = mesh.TextureCoordinateChannels[0];
				for (int k = 0; k < vertexCount; k++)
				{
					array7[k] = new Vector2(list5[k].X, list5[k].Y);
				}
			}
			List<uint> list6 = new List<uint>(mesh.FaceCount * 3);
			foreach (Face face in mesh.Faces)
			{
				if (face.IndexCount == 3)
				{
					list6.Add((uint)face.Indices[0]);
					list6.Add((uint)face.Indices[1]);
					list6.Add((uint)face.Indices[2]);
				}
			}
			if (list3 == null)
			{
				ComputeTangents(array, array2, array7, list6, array3);
			}
			if (((array4 == null) ? item3 : array4[0]).GetDeterminant() < 0f)
			{
				for (int l = 0; l + 2 < list6.Count; l += 3)
				{
					List<uint> list7 = list6;
					int index = l + 1;
					int index2 = l + 2;
					uint value2 = list6[l + 2];
					uint value3 = list6[l + 1];
					list7[index] = value2;
					list6[index2] = value3;
				}
			}
			list.Add(new Posed(mesh.Name ?? $"mesh {item2}", mesh.MaterialIndex, array, array2, array3, array7, list6.ToArray()));
		}
		if (num > 0)
		{
			warnings.Add($"{num} bone reference(s) not found in the scene: those vertices keep their bind pose.");
		}
		if (!list.Any((Posed p) => p.Uv.Any((Vector2 u) => u != Vector2.Zero)))
		{
			warnings.Add("The model has no texture coordinates: textures cannot be applied.");
		}
		return (Parts: list, Skinned: item);
		void Walk(Node node, System.Numerics.Matrix4x4 parent)
		{
			System.Numerics.Matrix4x4 matrix4x2 = ToNumerics(node.Transform) * parent;
			global.TryAdd(node.Name ?? "", matrix4x2);
			foreach (int meshIndex in node.MeshIndices)
			{
				instances.Add((meshIndex, matrix4x2));
			}
			foreach (Node child in node.Children)
			{
				Walk(child, matrix4x2);
			}
		}
	}

	private static Posed Transform(Posed part, System.Numerics.Matrix4x4 m)
	{
		System.Numerics.Matrix4x4 normalMatrix = m;
		normalMatrix.Translation = Vector3.Zero;
		bool mirrored = m.GetDeterminant() < 0f;
		uint[] array = part.Indices;
		if (mirrored)
		{
			array = (uint[])array.Clone();
			for (int i = 0; i + 2 < array.Length; i += 3)
			{
				ref uint reference = ref array[i + 1];
				ref uint reference2 = ref array[i + 2];
				uint num = array[i + 2];
				uint num2 = array[i + 1];
				reference = num;
				reference2 = num2;
			}
		}
		return part with
		{
			Positions = part.Positions.Select((Vector3 p) => Vector3.Transform(p, m)).ToArray(),
			Normals = part.Normals.Select((Vector3 n) => SafeNormalize(Vector3.TransformNormal(n, normalMatrix), Vector3.UnitY)).ToArray(),
			Tangents = part.Tangents.Select((Vector4 t) => new Vector4(SafeNormalize(Vector3.TransformNormal(new Vector3(t.X, t.Y, t.Z), normalMatrix), Vector3.UnitX), mirrored ? (0f - t.W) : t.W)).ToArray(),
			Indices = array
		};
	}

	private static IEnumerable<CustomSubmesh> Split(Posed part)
	{
		if (part.Positions.Length <= 65000)
		{
			yield return new CustomSubmesh(part.Material, part.Positions, part.Normals, part.Tangents, part.Uv, part.Indices);
			yield break;
		}
		Dictionary<uint, uint> remap = new Dictionary<uint, uint>();
		List<Vector3> p = new List<Vector3>();
		List<Vector3> n = new List<Vector3>();
		List<Vector4> t = new List<Vector4>();
		List<Vector2> uv = new List<Vector2>();
		List<uint> ix = new List<uint>();
		for (int i = 0; i + 2 < part.Indices.Length; i += 3)
		{
			if (p.Count + 3 > 65000)
			{
				yield return new CustomSubmesh(part.Material, p.ToArray(), n.ToArray(), t.ToArray(), uv.ToArray(), ix.ToArray());
				remap.Clear();
				p.Clear();
				n.Clear();
				t.Clear();
				uv.Clear();
				ix.Clear();
			}
			for (int j = 0; j < 3; j++)
			{
				uint num = part.Indices[i + j];
				if (!remap.TryGetValue(num, out var value))
				{
					value = (remap[num] = (uint)p.Count);
					p.Add(part.Positions[num]);
					n.Add(part.Normals[num]);
					t.Add(part.Tangents[num]);
					uv.Add(part.Uv[num]);
				}
				ix.Add(value);
			}
		}
		if (ix.Count > 0)
		{
			yield return new CustomSubmesh(part.Material, p.ToArray(), n.ToArray(), t.ToArray(), uv.ToArray(), ix.ToArray());
		}
	}

	private static Vector3 SafeNormalize(Vector3 v, Vector3 fallback)
	{
		float num = v.LengthSquared();
		if (!(num > 1E-20f) || !float.IsFinite(num))
		{
			return fallback;
		}
		return Vector3.Normalize(v);
	}

	internal static void ComputeTangents(Vector3[] positions, Vector3[] normals, Vector2[] uv, IReadOnlyList<uint> indices, Vector4[] tangents)
	{
		Vector3[] array = new Vector3[positions.Length];
		Vector3[] array2 = new Vector3[positions.Length];
		for (int i = 0; i + 2 < indices.Count; i += 3)
		{
			uint num = indices[i];
			uint num2 = indices[i + 1];
			uint num3 = indices[i + 2];
			Vector3 vector = positions[num2] - positions[num];
			Vector3 vector2 = positions[num3] - positions[num];
			Vector2 vector3 = uv[num2] - uv[num];
			Vector2 vector4 = uv[num3] - uv[num];
			float num4 = vector3.X * vector4.Y - vector4.X * vector3.Y;
			if (!(MathF.Abs(num4) < 1E-12f))
			{
				num4 = 1f / num4;
				Vector3 vector5 = (vector * vector4.Y - vector2 * vector3.Y) * num4;
				Vector3 vector6 = (vector2 * vector3.X - vector * vector4.X) * num4;
				array[num] += vector5;
				array[num2] += vector5;
				array[num3] += vector5;
				array2[num] += vector6;
				array2[num2] += vector6;
				array2[num3] += vector6;
			}
		}
		for (int j = 0; j < positions.Length; j++)
		{
			Vector3 vector7 = normals[j];
			Vector3 value = array[j] - vector7 * Vector3.Dot(vector7, array[j]);
			if (value.LengthSquared() < 1E-12f)
			{
				value = ((MathF.Abs(vector7.X) < 0.9f) ? Vector3.Cross(vector7, Vector3.UnitX) : Vector3.Cross(vector7, Vector3.UnitY));
			}
			value = Vector3.Normalize(value);
			tangents[j] = new Vector4(value, (!(Vector3.Dot(Vector3.Cross(vector7, value), array2[j]) < 0f)) ? 1 : (-1));
		}
	}

	private static ImmutableArray<CustomMaterial> ReadMaterials(Scene scene, string modelPath, IReadOnlyList<string> roots, List<string> warnings, out ImmutableDictionary<string, string?> textures)
	{
		Dictionary<string, string?> found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string key = Path.GetExtension(modelPath).ToLowerInvariant();
		bool flag = ((key == ".gltf" || key == ".glb") ? true : false);
		bool flag2 = flag;
		HashSet<string> hashSet = (flag2 ? GltfDoubleSided(modelPath) : new HashSet<string>());
		ImmutableArray<CustomMaterial>.Builder builder = ImmutableArray.CreateBuilder<CustomMaterial>(scene.MaterialCount);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < scene.MaterialCount; i++)
		{
			Material m = scene.Materials[i];
			string text = (string.IsNullOrWhiteSpace(m.Name) ? $"Material {i + 1}" : m.Name.Trim());
			int num = 2;
			while (!hashSet2.Add(text))
			{
				text = $"{m.Name} {num}";
				num++;
			}
			MaterialProperty[] properties = m.GetAllProperties();
			string text2 = Texture(TextureType.Diffuse) ?? Texture(TextureType.BaseColor);
			string normalTexture = Texture(TextureType.Normals) ?? Texture(TextureType.NormalCamera) ?? (flag2 ? null : Texture(TextureType.Height));
			string text3 = Texture(TextureType.Emissive) ?? Texture(TextureType.EmissionColor);
			string text4 = Texture(TextureType.Opacity);
			string text5 = (flag2 ? Texture(TextureType.Unknown) : null);
			string text6 = Texture(TextureType.Roughness) ?? text5;
			string text7 = Texture(TextureType.Metalness) ?? text5;
			string text8 = ((text6 == null) ? Texture(TextureType.Shininess) : null);
			float[] array = Floats("$mat.gltf.pbrMetallicRoughness.baseColorFactor");
			Vector4 baseColor;
			if (array != null && array.Length >= 4)
			{
				baseColor = new Vector4(array[0], array[1], array[2], array[3]);
			}
			else
			{
				baseColor = (m.HasColorDiffuse ? new Vector4(m.ColorDiffuse.R, m.ColorDiffuse.G, m.ColorDiffuse.B, m.HasOpacity ? m.Opacity : 1f) : Vector4.One);
			}
			if (!flag2 && text2 != null)
			{
				baseColor = new Vector4(1f, 1f, 1f, baseColor.W);
			}
			float[] array2 = Floats("$mat.gltf.pbrMetallicRoughness.metallicFactor");
			float metalness = ((array2 != null && array2.Length > 0) ? array2[0] : 0f);
			float[] array3 = Floats("$mat.gltf.pbrMetallicRoughness.roughnessFactor");
			float roughness;
			if (array3 != null && array3.Length > 0)
			{
				roughness = array3[0];
			}
			else
			{
				roughness = ((m.HasShininess && m.Shininess > 0f) ? Math.Clamp(1f - MathF.Sqrt(m.Shininess / 1000f), 0.05f, 1f) : 0.6f);
			}
			Vector3 emissiveColor = (m.HasColorEmissive ? new Vector3(m.ColorEmissive.R, m.ColorEmissive.G, m.ColorEmissive.B) : Vector3.Zero);
			string text9 = Text("$mat.gltf.alphaMode") ?? ((text4 != null || baseColor.W < 0.99f) ? "MASK" : "OPAQUE");
			float[] array4 = Floats("$mat.gltf.alphaCutoff");
			float alphaThreshold = ((array4 != null && array4.Length > 0) ? array4[0] : 0.5f);
			bool flag3 = text.Contains("glass", StringComparison.OrdinalIgnoreCase) && text2 == null;
			builder.Add(new CustomMaterial(text)
			{
				Kind = (flag3 ? CustomMaterialKind.Glass : CustomMaterialKind.Standard),
				BaseColor = baseColor,
				BaseColorTexture = text2,
				Roughness = roughness,
				RoughnessTexture = (text6 ?? text8),
				RoughnessChannel = ((text5 != null && text6 == text5) ? 1 : 0),
				InvertRoughness = (text8 != null),
				Metalness = metalness,
				MetalnessTexture = text7,
				MetalnessChannel = ((text5 != null && text7 == text5) ? 2 : 0),
				NormalTexture = normalTexture,
				EmissiveColor = emissiveColor,
				EmissiveEV = ((emissiveColor.LengthSquared() > 0.0001f || text3 != null) ? 4 : 0),
				EmissiveTexture = text3,
				AlphaCutout = (text9 != "OPAQUE"),
				AlphaThreshold = alphaThreshold,
				DoubleSided = ((m.HasTwoSided && m.IsTwoSided) || hashSet.Contains(m.Name ?? ""))
			});
			float[]? Floats(string text11)
			{
				return properties.FirstOrDefault((MaterialProperty p) => p.Name == text11 && p.PropertyType == PropertyType.Float)?.GetFloatArrayValue();
			}
			string? Text(string text11)
			{
				return properties.FirstOrDefault((MaterialProperty p) => p.Name == text11 && p.PropertyType == PropertyType.String)?.GetStringValue();
			}
			string? Texture(TextureType type)
			{
				if (!m.GetMaterialTexture(type, 0, out var texture) || string.IsNullOrWhiteSpace(texture.FilePath))
				{
					return null;
				}
				string filePath = texture.FilePath;
				if (!found.ContainsKey(filePath))
				{
					found[filePath] = Locate(filePath, scene, modelPath, roots);
				}
				return filePath;
			}
		}
		if (builder.Count == 0)
		{
			builder.Add(new CustomMaterial("Default"));
		}
		foreach (KeyValuePair<string, string> item in found.Where((KeyValuePair<string, string> f) => f.Value == null))
		{
			item.Deconstruct(out key, out var _);
			string text10 = key;
			warnings.Add("Texture not found: " + Path.GetFileName(text10.Replace('\\', '/')));
		}
		textures = found.ToImmutableDictionary(StringComparer.OrdinalIgnoreCase);
		return builder.ToImmutable();
	}

	private static HashSet<string> GltfDoubleSided(string path)
	{
		try
		{
			byte[] array;
			if (Path.GetExtension(path).Equals(".glb", StringComparison.OrdinalIgnoreCase))
			{
				using BinaryReader binaryReader = new BinaryReader(File.OpenRead(path));
				if (binaryReader.ReadUInt32() != 1179937895)
				{
					return new HashSet<string>();
				}
				binaryReader.ReadUInt64();
				int num = binaryReader.ReadInt32();
				bool flag = binaryReader.ReadUInt32() != 1313821514;
				if (!flag)
				{
					bool flag2 = ((num <= 0 || num > 67108864) ? true : false);
					flag = flag2;
				}
				if (flag)
				{
					return new HashSet<string>();
				}
				array = binaryReader.ReadBytes(num);
			}
			else
			{
				if (new FileInfo(path).Length > 268435456)
				{
					return new HashSet<string>();
				}
				array = File.ReadAllBytes(path);
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(array);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			if (!jsonDocument.RootElement.TryGetProperty("materials", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return hashSet;
			}
			int num2 = 0;
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("doubleSided", out var value2) && value2.ValueKind == JsonValueKind.True)
				{
					hashSet.Add((item.TryGetProperty("name", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : $"materials_{num2}");
				}
				num2++;
			}
			return hashSet;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is JsonException) ? true : false)
		{
			return new HashSet<string>();
		}
	}

	private static string? Locate(string reference, Scene scene, string modelPath, IReadOnlyList<string> roots)
	{
		if (reference.StartsWith('*') || scene.GetEmbeddedTexture(reference) != null)
		{
			return "embedded:" + reference;
		}
		string text = reference.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(modelPath));
		try
		{
			if (Path.IsPathRooted(text) && File.Exists(text))
			{
				return text;
			}
			string fullPath = Path.GetFullPath(Path.Combine(directoryName, text));
			if (File.Exists(fullPath))
			{
				return fullPath;
			}
		}
		catch (Exception ex) when ((ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) ? true : false)
		{
		}
		string name = Path.GetFileName(text);
		if (name.Length == 0)
		{
			return null;
		}
		string stem = Path.GetFileNameWithoutExtension(name);
		foreach (string item in roots.Append(directoryName).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			if (Directory.Exists(item))
			{
				IEnumerable<string> source;
				try
				{
					source = Directory.EnumerateFiles(item, "*", SearchOption.AllDirectories).Take(20000).ToList();
				}
				catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
				{
					continue;
				}
				string text2 = source.FirstOrDefault((string f) => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
				if (text2 != null)
				{
					return text2;
				}
				string text3 = source.FirstOrDefault((string f) => Path.GetFileNameWithoutExtension(f).Equals(stem, StringComparison.OrdinalIgnoreCase) && TextureFiles.IsImage(f));
				if (text3 != null)
				{
					return text3;
				}
			}
		}
		return null;
	}
}
