// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core;
using SharpGLTF.Schema2;
using WolvenKit.Common;
using WolvenKit.Common.Model.Arguments;
using WolvenKit.Common.Services;
using WolvenKit.Core.Interfaces;
using WolvenKit.Modkit.RED4;
using WolvenKit.Modkit.RED4.GeneralStructs;
using WolvenKit.Modkit.RED4.Tools;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.CustomMeshes;

public static class CustomMeshCooker
{
	private sealed class CookLogger : ILoggerService
	{
		public List<string> Errors { get; } = new List<string>();

		public LoggerVerbosity LoggerVerbosity { get; private set; }

		public void SetLoggerVerbosity(LoggerVerbosity verbosity)
		{
			LoggerVerbosity = verbosity;
		}

		public void Info(string s)
		{
		}

		public void Warning(string s)
		{
		}

		public void Error(string s)
		{
			Errors.Add(s);
		}

		public void Error(Exception exception)
		{
			Errors.Add(exception.Message);
		}

		public void Success(string s)
		{
		}

		public void Debug(string s)
		{
		}
	}

	public const int Format = 3;

	public const string StandardTemplate = "engine\\materials\\metal_base.remt";

	public const string GlassTemplate = "base\\materials\\glass.mt";

	public const string MultilayerTemplate = "engine\\materials\\multilayered.mt";

	public const string WhiteTexture = "engine\\textures\\editor\\white.xbm";

	private static readonly string[] MeshTemplates = new string[2] { "base\\environment\\decoration\\lighting\\residential\\poor_desk_lamp\\poor_desk_lamp_f.mesh", "base\\environment\\decoration\\misc\\paper\\magazine\\magazine_a.mesh" };

	public const double MaxDroppedTriangles = 0.005;

	public static IReadOnlyList<CookedFile> Cook(CustomMeshInfo info, CustomGeometry geometry, string textureFolder, GameArchiveIndex index, string workDirectory, IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken))
	{
		List<CookedFile> files = new List<CookedFile>();
		Dictionary<(int Material, char Channel), string> textures = new Dictionary<(int, char), string>();
		int i;
		for (i = 0; i < info.Materials.Length; i++)
		{
			CustomMaterial m = info.Materials[i];
			CustomMaterialKind kind = m.Kind;
			if ((uint)(kind - 2) <= 1u)
			{
				continue;
			}
			Add('d', m.BaseColorTexture, (RgbaImage x) => x, (RgbaImage x) => (m.AlphaCutout && x.HasAlpha()) ? TextureKind.ColorAlpha : TextureKind.Color);
			Add('n', m.NormalTexture, (RgbaImage x) => (!m.FlipNormalGreen) ? x : TextureFiles.FlipGreen(x), (RgbaImage _) => TextureKind.Normal);
			if (m.Kind == CustomMaterialKind.Standard)
			{
				Add('r', m.RoughnessTexture, (RgbaImage x) => TextureFiles.Channel(x, m.RoughnessChannel, m.InvertRoughness), (RgbaImage _) => TextureKind.Gray);
				Add('m', m.MetalnessTexture, (RgbaImage x) => TextureFiles.Channel(x, m.MetalnessChannel, invert: false), (RgbaImage _) => TextureKind.Gray);
				if (m.EmissiveEV > 0f)
				{
					Add('e', m.EmissiveTexture, (RgbaImage x) => x, (RgbaImage _) => TextureKind.Color);
				}
			}
			if (m.Kind != CustomMaterialKind.Instance)
			{
				continue;
			}
			foreach (MaterialParameter p in m.Parameters.Where((MaterialParameter materialParameter) => materialParameter.File != null))
			{
				Add(ParameterChannel(m, p.Name), p.File, (RgbaImage x) => x, (RgbaImage x) => MaterialInstances.TextureKindFor(p.Name, x));
			}
			void Add(char channel, string? file, Func<RgbaImage, RgbaImage> prepare, Func<RgbaImage, TextureKind> func)
			{
				if (file != null)
				{
					cancellation.ThrowIfCancellationRequested();
					string path = Path.Combine(textureFolder, file);
					if (File.Exists(path))
					{
						progress?.Report($"Texture {m.Name} ({channel})…");
						RgbaImage rgbaImage = prepare(TextureFiles.Fit(TextureFiles.Load(path), info.Import.MaxTextureSize));
						string text = CustomMeshPaths.Texture(info.Id, i, channel);
						files.Add(new CookedFile(text, XbmWriter.Write(rgbaImage, func(rgbaImage))));
						textures[(i, channel)] = text;
					}
				}
			}
		}
		progress?.Report("Mesh…");
		files.Insert(0, new CookedFile(info.MeshPath, BuildMesh(info, geometry, index, workDirectory, textures)));
		return files;
	}

	private static byte[] BuildMesh(CustomMeshInfo info, CustomGeometry geometry, GameArchiveIndex index, string work, IReadOnlyDictionary<(int, char), string> textures)
	{
		Directory.CreateDirectory(work);
		string text = Path.Combine(work, info.Id + ".glb");
		WriteGlb(geometry, text);
		CMesh cMesh = Template(index);
		rendRenderMeshBlob rendRenderMeshBlob2 = (rendRenderMeshBlob)cMesh.RenderResourceBlob.Chunk;
		cMesh.Parameters.Clear();
		cMesh.MaterialEntries.Clear();
		cMesh.ExternalMaterials.Clear();
		cMesh.LocalMaterialInstances.Clear();
		cMesh.LocalMaterialBuffer = new meshMeshMaterialBuffer();
		cMesh.PreloadExternalMaterials.Clear();
		cMesh.PreloadLocalMaterialInstances.Clear();
		cMesh.InplaceResources.Clear();
		cMesh.Appearances.Clear();
		cMesh.FloatTrackNames.Clear();
		cMesh.BoneNames.Clear();
		cMesh.BoneRigMatrices.Clear();
		cMesh.BoneVertexEpsilons.Clear();
		cMesh.LodBoneMask.Clear();
		cMesh.LodLevelInfo = new CArray<CFloat> { 0f };
		cMesh.ObjectType = Enums.ERenderObjectType.ROT_Static;
		rendRenderMeshBlob2.Header.BonePositions.Clear();
		rendRenderMeshBlob2.Header.SpeedTreeWind.Clear();
		rendRenderMeshBlob2.Header.OpacityMicromaps.Clear();
		rendRenderMeshBlob2.Header.CustomData.Clear();
		rendRenderMeshBlob2.Header.TopologyData.Clear();
		rendRenderMeshBlob2.Header.TopologyMetadata.Clear();
		rendRenderMeshBlob2.Header.Topology.Clear();
		rendRenderMeshBlob2.Header.RenderLODs = new CArray<CFloat> { 0f };
		rendRenderMeshBlob2.Header.RenderChunkInfos.Clear();
		foreach (CustomSubmesh submesh in geometry.Submeshes)
		{
			Enums.EMeshChunkFlags eMeshChunkFlags = Enums.EMeshChunkFlags.MCF_RenderInScene | Enums.EMeshChunkFlags.MCF_RenderInShadows;
			CustomMaterial? customMaterial = info.Materials.ElementAtOrDefault(submesh.Material);
			if ((object)customMaterial != null && customMaterial.DoubleSided)
			{
				eMeshChunkFlags |= Enums.EMeshChunkFlags.MCF_IsTwoSided;
			}
			rendRenderMeshBlob2.Header.RenderChunkInfos.Add(new rendChunk
			{
				RenderMask = eMeshChunkFlags,
				LodMask = (byte)1
			});
		}
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(CustomCr2w.Write(cMesh));
		memoryStream.Position = 0L;
		CookLogger cookLogger = new CookLogger();
		HashService hashService = new HashService(autoLoad: false);
		HookService hookService = new HookService();
		if (!new ModTools(cookLogger, null, hashService, new Red4ParserService(hashService, cookLogger, hookService), null, hookService).ImportMesh(args: new GltfImportArgs
		{
			ImportMaterials = false,
			OverrideMeshNameWithNodeName = true,
			FillEmpty = false,
			ImportGarmentSupport = false
		}, inGltfFile: new FileInfo(text), inMeshStream: memoryStream))
		{
			throw new InvalidDataException("WolvenKit could not write the mesh geometry." + ((cookLogger.Errors.Count > 0) ? (" " + string.Join(" ", cookLogger.Errors)) : ""));
		}
		using CR2WFile cR2WFile = CustomCr2w.Read(memoryStream.ToArray());
		if (!(cR2WFile.RootChunk is CMesh cMesh2) || !(cMesh2.RenderResourceBlob.Chunk is rendRenderMeshBlob rendRenderMeshBlob3))
		{
			throw new InvalidDataException("The generated mesh has no render data.");
		}
		if (rendRenderMeshBlob3.Header.RenderChunkInfos.Count != geometry.Submeshes.Length)
		{
			throw new InvalidDataException($"The generated mesh has {rendRenderMeshBlob3.Header.RenderChunkInfos.Count} chunks for {geometry.Submeshes.Length} pieces.");
		}
		ApplyMaterials(cMesh2, info, geometry, textures);
		cMesh2.SurfaceAreaPerAxis = SurfaceArea(geometry);
		cMesh2.GeometryHash = CustomMeshInfo.Fnv1a64($"{info.MeshPath}:{info.Version}:{geometry.Submeshes.Sum((CustomSubmesh s) => s.Positions.Length)}");
		byte[] array = CustomCr2w.Write(cMesh2);
		Verify(array, geometry);
		return array;
	}

	private static CMesh Template(GameArchiveIndex index)
	{
		foreach (string item in MeshTemplates.Concat((from p in index.PathsWithExtension(".mesh")
			where p.Contains("\\decoration\\", StringComparison.OrdinalIgnoreCase)
			select p).Take(200)))
		{
			CR2WFile cR2WFile = index.ReadFile(item);
			if (cR2WFile?.RootChunk is CMesh { RenderResourceBlob: { } renderResourceBlob } cMesh && renderResourceBlob.Chunk is rendRenderMeshBlob && cMesh.BoneNames.Count == 0 && (Enums.ERenderObjectType)cMesh.ObjectType == Enums.ERenderObjectType.ROT_Static)
			{
				return cMesh;
			}
			cR2WFile?.Dispose();
		}
		throw new InvalidOperationException("No static game mesh found to start the custom mesh from (open the game first).");
	}

	internal static void WriteGlb(CustomGeometry geometry, string path)
	{
		ModelRoot modelRoot = ModelRoot.CreateModel();
		Scene scene = modelRoot.UseScene("scene");
		for (int i = 0; i < geometry.Submeshes.Length; i++)
		{
			CustomSubmesh customSubmesh = geometry.Submeshes[i];
			string name = $"piece_{i:0000}";
			Mesh mesh = modelRoot.CreateMesh(name);
			mesh.CreatePrimitive().WithVertexAccessor("POSITION", customSubmesh.Positions).WithVertexAccessor("NORMAL", customSubmesh.Normals)
				.WithVertexAccessor("TANGENT", customSubmesh.Tangents)
				.WithVertexAccessor("TEXCOORD_0", customSubmesh.Uv)
				.WithIndicesAccessor(PrimitiveType.TRIANGLES, customSubmesh.Indices.Select((uint x) => (int)x).ToArray());
			scene.CreateNode(name).Mesh = mesh;
		}
		modelRoot.SaveGLB(path);
	}

	internal static string SlotName(CustomMaterial m, int index)
	{
		string text = new string(m.Name.ToLowerInvariant().Select((char c) =>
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
		return $"m{index:00}" + ((text.Length > 0) ? ("_" + ((text.Length > 32) ? text.Substring(0, 32) : text)) : "");
	}

	private static void ApplyMaterials(CMesh mesh, CustomMeshInfo info, CustomGeometry geometry, IReadOnlyDictionary<(int, char), string> textures)
	{
		mesh.MaterialEntries.Clear();
		mesh.ExternalMaterials.Clear();
		mesh.LocalMaterialInstances.Clear();
		mesh.LocalMaterialBuffer = new meshMeshMaterialBuffer();
		mesh.Appearances.Clear();
		string[] array = new string[Math.Max(1, info.Materials.Length)];
		for (int i = 0; i < array.Length; i++)
		{
			CustomMaterial m = ((i < info.Materials.Length) ? info.Materials[i] : new CustomMaterial("Default"));
			array[i] = SlotName(m, i);
			if (m.Kind == CustomMaterialKind.Game && !string.IsNullOrWhiteSpace(m.GameMaterial))
			{
				mesh.MaterialEntries.Add(new CMeshMaterialEntry
				{
					Name = array[i],
					Index = (ushort)mesh.ExternalMaterials.Count,
					IsLocalInstance = false
				});
				mesh.ExternalMaterials.Add(new CResourceAsyncReference<IMaterial>(m.GameMaterial));
				continue;
			}
			mesh.MaterialEntries.Add(new CMeshMaterialEntry
			{
				Name = array[i],
				Index = (ushort)mesh.LocalMaterialBuffer.Materials.Count,
				IsLocalInstance = true
			});
			CArray<IMaterial> materials = mesh.LocalMaterialBuffer.Materials;
			CMaterialInstance item;
			switch (m.Kind)
			{
			case CustomMaterialKind.Glass:
				item = Glass(m, i, textures);
				break;
			case CustomMaterialKind.Multilayer:
				if (!string.IsNullOrWhiteSpace(m.MultilayerSetup) && !string.IsNullOrWhiteSpace(m.MultilayerMask))
				{
					item = Multilayer(m);
					break;
				}
				goto default;
			case CustomMaterialKind.Instance:
				if (!string.IsNullOrWhiteSpace(m.BaseMaterial))
				{
					item = MaterialInstances.FromParameters(m, (string parameter, string file) => textures.GetValueOrDefault((i, ParameterChannel(m, parameter))) ?? "engine\\textures\\editor\\white.xbm");
					break;
				}
				goto default;
			default:
				item = Standard(m, i, textures);
				break;
			}
			materials.Add(item);
		}
		meshMeshAppearance meshMeshAppearance2 = new meshMeshAppearance
		{
			Name = "default"
		};
		foreach (CustomSubmesh submesh in geometry.Submeshes)
		{
			meshMeshAppearance2.ChunkMaterials.Add(array[Math.Clamp(submesh.Material, 0, array.Length - 1)]);
		}
		mesh.Appearances.Add(new CHandle<meshMeshAppearance>(meshMeshAppearance2));
	}

	internal static char ParameterChannel(CustomMaterial m, string parameter)
	{
		return (char)(65 + Math.Max(0, (from p in m.Parameters
			where p.File != null
			select p.Name).ToList().IndexOf(parameter)));
	}

	internal static CMaterialInstance Instance(string template)
	{
		return new CMaterialInstance
		{
			BaseMaterial = new CResourceReference<IMaterial>(template),
			Values = new CArray<CKeyValuePair>(),
			ResourceVersion = (byte)4
		};
	}

	private static void Set(CMaterialInstance instance, string key, IRedType value)
	{
		instance.Values.Add(new CKeyValuePair(key, value));
	}

	private static CResourceReference<ITexture> Texture(string path)
	{
		return new CResourceReference<ITexture>(path);
	}

	private static float Linear(float srgb)
	{
		if (!(srgb <= 0.04045f))
		{
			return MathF.Pow((srgb + 0.055f) / 1.055f, 2.4f);
		}
		return srgb / 12.92f;
	}

	private static WolvenKit.RED4.Types.Vector4 V4(float x, float y, float z, float w)
	{
		return new WolvenKit.RED4.Types.Vector4
		{
			X = x,
			Y = y,
			Z = z,
			W = w
		};
	}

	private static CColor Color(System.Numerics.Vector3 c, float a = 1f)
	{
		return new CColor
		{
			Red = (byte)Math.Clamp(c.X * 255f, 0f, 255f),
			Green = (byte)Math.Clamp(c.Y * 255f, 0f, 255f),
			Blue = (byte)Math.Clamp(c.Z * 255f, 0f, 255f),
			Alpha = (byte)Math.Clamp(a * 255f, 0f, 255f)
		};
	}

	internal static CMaterialInstance Standard(CustomMaterial m, int i, IReadOnlyDictionary<(int, char), string> textures)
	{
		CMaterialInstance cMaterialInstance = Instance("engine\\materials\\metal_base.remt");
		Set(cMaterialInstance, "BaseColor", Texture(textures.TryGetValue((i, 'd'), out string value) ? value : "engine\\textures\\editor\\white.xbm"));
		Set(cMaterialInstance, "BaseColorScale", V4(Linear(m.BaseColor.X), Linear(m.BaseColor.Y), Linear(m.BaseColor.Z), m.BaseColor.W));
		if (textures.TryGetValue((i, 'r'), out string value2))
		{
			Set(cMaterialInstance, "Roughness", Texture(value2));
			Set(cMaterialInstance, "RoughnessScale", (CFloat)1f);
			Set(cMaterialInstance, "RoughnessBias", (CFloat)0f);
		}
		else
		{
			Set(cMaterialInstance, "RoughnessScale", (CFloat)0f);
			Set(cMaterialInstance, "RoughnessBias", (CFloat)Math.Clamp(m.Roughness, 0f, 1f));
		}
		if (textures.TryGetValue((i, 'm'), out string value3))
		{
			Set(cMaterialInstance, "Metalness", Texture(value3));
			Set(cMaterialInstance, "MetalnessScale", (CFloat)1f);
			Set(cMaterialInstance, "MetalnessBias", (CFloat)0f);
		}
		else
		{
			Set(cMaterialInstance, "MetalnessScale", (CFloat)0f);
			Set(cMaterialInstance, "MetalnessBias", (CFloat)Math.Clamp(m.Metalness, 0f, 1f));
		}
		if (textures.TryGetValue((i, 'n'), out string value4))
		{
			Set(cMaterialInstance, "Normal", Texture(value4));
			Set(cMaterialInstance, "NormalStrength", (CFloat)m.NormalStrength);
		}
		if (m.AlphaCutout)
		{
			cMaterialInstance.EnableMask = true;
			Set(cMaterialInstance, "AlphaThreshold", (CFloat)Math.Clamp(m.AlphaThreshold, 0f, 1f));
		}
		if (m.EmissiveEV > 0f)
		{
			Set(cMaterialInstance, "Emissive", Texture(textures.TryGetValue((i, 'e'), out string value5) ? value5 : "engine\\textures\\editor\\white.xbm"));
			Set(cMaterialInstance, "EmissiveColor", Color((m.EmissiveColor.LengthSquared() > 0f) ? m.EmissiveColor : System.Numerics.Vector3.One));
			Set(cMaterialInstance, "EmissiveEV", (CFloat)m.EmissiveEV);
		}
		return cMaterialInstance;
	}

	internal static CMaterialInstance Multilayer(CustomMaterial m)
	{
		CMaterialInstance cMaterialInstance = Instance("engine\\materials\\multilayered.mt");
		Set(cMaterialInstance, "MultilayerSetup", new CResourceReference<Multilayer_Setup>(m.MultilayerSetup));
		Set(cMaterialInstance, "MultilayerMask", new CResourceReference<Multilayer_Mask>(m.MultilayerMask));
		return cMaterialInstance;
	}

	internal static CMaterialInstance Glass(CustomMaterial m, int i, IReadOnlyDictionary<(int, char), string> textures)
	{
		CMaterialInstance cMaterialInstance = Instance("base\\materials\\glass.mt");
		Set(cMaterialInstance, "TintColor", Color(new System.Numerics.Vector3(m.BaseColor.X, m.BaseColor.Y, m.BaseColor.Z)));
		Set(cMaterialInstance, "Opacity", (CFloat)Math.Clamp(m.GlassOpacity, 0f, 1f));
		if (textures.TryGetValue((i, 'n'), out string value))
		{
			Set(cMaterialInstance, "Normal", Texture(value));
			Set(cMaterialInstance, "NormalStrength", (CFloat)m.NormalStrength);
		}
		return cMaterialInstance;
	}

	private static WolvenKit.RED4.Types.Vector3 SurfaceArea(CustomGeometry geometry)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		foreach (CustomSubmesh submesh in geometry.Submeshes)
		{
			for (int i = 0; i + 2 < submesh.Indices.Length; i += 3)
			{
				System.Numerics.Vector3 vector = submesh.Positions[submesh.Indices[i]];
				System.Numerics.Vector3 vector2 = System.Numerics.Vector3.Cross(submesh.Positions[submesh.Indices[i + 1]] - vector, submesh.Positions[submesh.Indices[i + 2]] - vector) * 0.5f;
				num += (double)MathF.Abs(vector2.X);
				num2 += (double)MathF.Abs(vector2.Z);
				num3 += (double)MathF.Abs(vector2.Y);
			}
		}
		return new WolvenKit.RED4.Types.Vector3
		{
			X = (float)num,
			Y = (float)num2,
			Z = (float)num3
		};
	}

	private static void Verify(byte[] bytes, CustomGeometry geometry)
	{
		using CR2WFile cR2WFile = CustomCr2w.Read(bytes);
		if (!(cR2WFile.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk } } cMesh))
		{
			throw new InvalidDataException("The generated mesh cannot be read back.");
		}
		MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(chunk, cMesh);
		using MemoryStream gfs = new MemoryStream(chunk.RenderBuffer.Buffer.GetBytes());
		List<RawMeshContainer> list = MeshTools.ContainRawMesh(gfs, meshesinfo, lodFilter: false, ulong.MaxValue);
		if (list.Count != geometry.Submeshes.Length)
		{
			throw new InvalidDataException($"The generated mesh holds {list.Count} pieces instead of {geometry.Submeshes.Length}.");
		}
		for (int i = 0; i < list.Count; i++)
		{
			int num = list[i].positions?.Length ?? 0;
			int num2 = list[i].indices?.Length ?? 0;
			int num3 = geometry.Submeshes[i].Positions.Length;
			int num4 = geometry.Submeshes[i].Indices.Length;
			if (!PieceIntact(num, num2, num3, num4))
			{
				throw new InvalidDataException($"Piece {i} of the generated mesh lost geometry ({num} vertices and {num2} indices written, {num3} and {num4} expected).");
			}
		}
		meshMeshAppearance meshMeshAppearance2 = cMesh.Appearances.FirstOrDefault()?.Chunk;
		if (meshMeshAppearance2 == null || meshMeshAppearance2.ChunkMaterials.Count != list.Count)
		{
			throw new InvalidDataException("The generated mesh's appearance does not cover every piece.");
		}
	}

	public static bool PieceIntact(int vertices, int indices, int expectedVertices, int expectedIndices)
	{
		if (vertices != expectedVertices || indices % 3 != 0 || indices > expectedIndices)
		{
			return false;
		}
		double num = (double)(expectedIndices - indices) / 3.0;
		double num2 = (double)expectedIndices / 3.0;
		return num <= Math.Max(num2 * 0.005, Math.Min(4.0, num2 * 0.02));
	}
}
