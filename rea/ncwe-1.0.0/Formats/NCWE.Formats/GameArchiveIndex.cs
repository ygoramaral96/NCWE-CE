using System;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CP77.Common.Image;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Core.MeshEditing;
using NCWE.Core.Terrain;
using NCWE.Formats.CustomDecals;
using NCWE.Formats.CustomMeshes;
using NCWE.Formats.Fx;
using NCWE.Formats.Puppets;
using NCWE.Formats.Terrain;
using SharpDX;
using SharpGLTF.Memory;
using SharpGLTF.Schema2;
using WolvenKit.Common;
using WolvenKit.Common.DDS;
using WolvenKit.Common.FNV1A;
using WolvenKit.Common.PhysX;
using WolvenKit.Common.RED4;
using WolvenKit.Common.Services;
using WolvenKit.Core.Interfaces;
using WolvenKit.Modkit.RED4.GeneralStructs;
using WolvenKit.Modkit.RED4.Tools;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed class GameArchiveIndex : IDisposable
{
	public sealed record CableFacts(string Mesh, bool MeshIndexed, int Frames, float CableLength, float CableRadius, float Polyline, float TangentError, float SideTilt, float SideDrift, float Handedness, float RowScale, bool IdentitySetup, string Flags, float BoxSlack, float Streaming, float Secondary, float Diagonal, float CentreOffset, int Level);

	private sealed record ComponentInfo(string Name, MeshReference? Mesh, PlacementTransform Local, string? Parent, bool Platform = false)
	{
		public string? Slot { get; init; }

		public IReadOnlyDictionary<string, string>? Slots { get; init; }

		public ulong Rig { get; init; }

		public bool Skinned { get; init; }

		public bool Enabled { get; init; } = true;

		public ulong ChunkMask { get; init; } = ulong.MaxValue;
	}

	private sealed record TemplateInfo(string EntityClass, DoorSettings? Door, string DefaultAppearance, (string Name, ulong App, string AppName)[] Appearances, ComponentInfo[] Components);

	public sealed record SlotInfo(string Name, string Material, bool Local, int Parts);

	public sealed record ImportedMaterial(CustomMaterial Material, string Source, int Skipped);

	private sealed record MaterialChain(string Template, Dictionary<string, IRedType> Values)
	{
		public bool Masked { get; init; }
	}

	private sealed record SurfaceLayerTemplate(ulong Color, ulong Normal, ulong Roughness, ulong Metalness, float Tiling, Dictionary<string, System.Numerics.Vector3> ColorScales, Dictionary<string, float> NormalStrengths, Dictionary<string, System.Numerics.Vector2> RoughIn, Dictionary<string, System.Numerics.Vector2> RoughOut, Dictionary<string, System.Numerics.Vector2> MetalIn, Dictionary<string, System.Numerics.Vector2> MetalOut);

	public sealed record OccluderGeometry(System.Numerics.Vector3[] Positions, uint[] Indices, bool TwoSided, string DefaultType, int VertexBytes, int IndexBytes);

	public sealed record ChunkSide(int Index, uint Lod, string Mask, bool OneSided, string Material, string Template, string Alpha = "");

	private sealed class CatalogReadLog : ILoggerService
	{
		public List<string> Issues { get; } = new List<string>();

		public LoggerVerbosity LoggerVerbosity { get; private set; }

		public void SetLoggerVerbosity(LoggerVerbosity v)
		{
			LoggerVerbosity = v;
		}

		public void Info(string s)
		{
		}

		public void Warning(string s)
		{
			Issues.Add(s);
		}

		public void Error(string s)
		{
			Issues.Add(s);
		}

		public void Error(Exception e)
		{
			Issues.Add(e.Message);
		}

		public void Success(string s)
		{
		}

		public void Debug(string s)
		{
		}
	}

	private sealed record LinearImage(int Width, int Height, System.Numerics.Vector3[] Pixels);

	private sealed record MaskImage(int Width, int Height, byte[] Values);

	private sealed record LayerTemplate(ulong ColorTexture, float Tiling, Dictionary<string, System.Numerics.Vector3> Scales);

	private sealed record Layer(LinearImage? Color, System.Numerics.Vector3 Scale, System.Numerics.Vector2 Tile, System.Numerics.Vector2 Offset, float Opacity, MaskImage? Mask);

	public const string GeometryCachePath = "base\\worlds\\03_night_city\\sectors\\_generated\\collisions\\03_night_city.geometry_cache";

	private readonly object _geometryGate = new object();

	private (physicsGeometryCache Root, CR2WFile File, Dictionary<ulong, int> Sectors, int[] FirstKey)? _geometryCache;

	private bool _geometryTried;

	private readonly ConcurrentDictionary<ulong, IReadOnlyDictionary<ulong, CollisionMeshData>> _collisionGroups = new ConcurrentDictionary<ulong, IReadOnlyDictionary<ulong, CollisionMeshData>>();

	private readonly ConcurrentDictionary<ulong, DecalMaterial?> _decalMaterials = new ConcurrentDictionary<ulong, DecalMaterial>();

	private readonly ConcurrentDictionary<string, Dictionary<string, IRedType>> _templateDefaults = new ConcurrentDictionary<string, Dictionary<string, IRedType>>(StringComparer.OrdinalIgnoreCase);

	private readonly ConcurrentDictionary<ulong, System.Numerics.Vector2> _textureSizes = new ConcurrentDictionary<ulong, System.Numerics.Vector2>();

	private readonly ConcurrentDictionary<ulong, Lazy<Dictionary<string, PlacementTransform?>?>> _rigBones = new ConcurrentDictionary<ulong, Lazy<Dictionary<string, PlacementTransform?>>>();

	private readonly ConcurrentDictionary<(ulong, string), Lazy<EntityVisual?>> _entityVisuals = new ConcurrentDictionary<(ulong, string), Lazy<EntityVisual>>();

	private readonly ConcurrentDictionary<ulong, Lazy<TemplateInfo?>> _entityTemplates = new ConcurrentDictionary<ulong, Lazy<TemplateInfo>>();

	private readonly ConcurrentDictionary<ulong, Lazy<Dictionary<string, ComponentInfo[]>?>> _appearanceResources = new ConcurrentDictionary<ulong, Lazy<Dictionary<string, ComponentInfo[]>>>();

	private static readonly PlacementTransform Unknown = new PlacementTransform(new System.Numerics.Vector3(float.MaxValue), System.Numerics.Quaternion.Identity, System.Numerics.Vector3.One);

	private readonly ConcurrentDictionary<ulong, FoliageStance[]?> _foliage = new ConcurrentDictionary<ulong, FoliageStance[]>();

	private readonly List<Archive> _archives = new List<Archive>();

	private readonly Dictionary<ulong, FileEntry> _entries = new Dictionary<ulong, FileEntry>();

	private readonly SemaphoreSlim _worker = new SemaphoreSlim(1, 1);

	private readonly object _extractGate = new object();

	private Dictionary<string, ArchiveResource>? _meshesByName;

	private Dictionary<string, ArchiveResource>? _meshesByKey;

	private long _extractTicks;

	private readonly ConcurrentDictionary<Archive, Lazy<MemoryMappedFile>> _mappings = new ConcurrentDictionary<Archive, Lazy<MemoryMappedFile>>();

	private MaterialColors? _colors;

	private readonly ConcurrentDictionary<string, object?> _fx = new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);

	private readonly ConcurrentDictionary<ulong, IReadOnlyDictionary<string, string[]>?> _partSlots = new ConcurrentDictionary<ulong, IReadOnlyDictionary<string, string[]>>();

	private readonly ConcurrentDictionary<string, bool> _templateTwoSided = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

	private static readonly HashSet<string> ColorStages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"renderstage_gbuffer_regular", "renderstage_late_gbuffer_regular", "renderstage_post_gbuffer", "renderstage_hair_gbuffer_solid", "renderstage_transparent", "renderstage_transparent_notxaa", "renderstage_transparent_background", "renderstage_transparent_notxaa_background", "renderstage_transparent_back_face", "renderstage_unlit",
		"renderstage_screenspace_vfx", "renderstage_composition_element"
	};

	private StreamingDescriptor[]? _exteriorDescriptors;

	private readonly ConcurrentDictionary<ulong, IReadOnlyList<TerrainCollision>> _terrainCollisionSectors = new ConcurrentDictionary<ulong, IReadOnlyList<TerrainCollision>>();

	private StreamingDescriptor[]? _worldDescriptors;

	private readonly ConcurrentDictionary<ulong, MaterialChain?> _materialChains = new ConcurrentDictionary<ulong, MaterialChain>();

	private readonly ConcurrentDictionary<ulong, MaterialLayer[]?> _surfaceSetups = new ConcurrentDictionary<ulong, MaterialLayer[]>();

	private readonly ConcurrentDictionary<ulong, SurfaceLayerTemplate?> _surfaceTemplates = new ConcurrentDictionary<ulong, SurfaceLayerTemplate>();

	private string? _archiveSet;

	private readonly ConcurrentDictionary<ulong, ulong> _embeddedTextures = new ConcurrentDictionary<ulong, ulong>();

	private Dictionary<string, ulong>? _bakedProxyTextures;

	private static readonly System.Numerics.Vector3 PlainAsphalt = new System.Numerics.Vector3(0.06f, 0.06f, 0.062f);

	private readonly ConcurrentDictionary<ulong, System.Numerics.Vector3?> _bakeAsphalt = new ConcurrentDictionary<ulong, System.Numerics.Vector3?>();

	private static readonly string[] HiddenTemplates = new string[9] { "invisible", "blackwall", "silverhand", "cloak", "hud_", "gi_visible", "particles_", "fillable_fluid", "proxy_ad" };

	private static readonly string[] EmissiveTemplates = new string[8] { "neon_tubes", "signages", "parallaxscreen", "television_ad", "hologram", "neon_parallax", "diode_pavements", "animated_ceiling" };

	private NativePopulationCatalog? _nativePopulation;

	private readonly object _nativePopulationLock = new object();

	private readonly ConcurrentDictionary<ulong, OccluderGeometry?> _meshOccluders = new ConcurrentDictionary<ulong, OccluderGeometry>();

	private readonly ConcurrentDictionary<string, SurfaceTexture?> _surfaces = new ConcurrentDictionary<string, SurfaceTexture>();

	private readonly ConcurrentDictionary<ulong, LinearImage?> _layerColors = new ConcurrentDictionary<ulong, LinearImage>();

	private readonly ConcurrentDictionary<ulong, LayerTemplate?> _layerTemplates = new ConcurrentDictionary<ulong, LayerTemplate>();

	private const int LayerTextureSize = 512;

	private long _surfaceBytes;

	private long _layerBytes;

	private const long SurfaceCacheBytes = 402653184L;

	private const long LayerCacheBytes = 536870912L;

	public ConcurrentQueue<string> CollisionErrors { get; } = new ConcurrentQueue<string>();

	public bool CollisionMeshesAvailable => EntryOrNull(FNV1A64HashAlgorithm.HashString("base\\worlds\\03_night_city\\sectors\\_generated\\collisions\\03_night_city.geometry_cache")) != null;

	public ConcurrentQueue<string> EntityErrors { get; } = new ConcurrentQueue<string>();

	public ArchiveResource[] Meshes { get; private set; } = Array.Empty<ArchiveResource>();

	public ArchiveResource[] Sectors { get; private set; } = Array.Empty<ArchiveResource>();

	public ArchiveResource[] Blocks { get; private set; } = Array.Empty<ArchiveResource>();

	public ArchiveResource[] Worlds { get; private set; } = Array.Empty<ArchiveResource>();

	public string GameDirectory { get; }

	public int ArchiveCount => _archives.Count;

	public bool IncludeExpansion { get; }

	public bool ExpansionIndexed { get; private set; }

	public ICustomMeshSource? Custom { get; set; }

	public ICustomDecalSource? Decals { get; set; }

	public TimeSpan ExtractTime => Stopwatch.GetElapsedTime(0L, Interlocked.Read(in _extractTicks));

	public TimeSpan ExtractWaitTime => TimeSpan.Zero;

	public MaterialColors Colors => _colors ?? (_colors = new MaterialColors(this));

	public ICustomVfxSource? Vfx { get; set; }

	public MaterialStore? MaterialStore { get; set; }

	public SurfaceDiskCache? SurfaceCache { get; set; }

	private string ArchiveSet => _archiveSet ?? (_archiveSet = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', _archives.Select((Archive a) =>
	{
		FileInfo fileInfo = new FileInfo(a.ArchiveAbsolutePath);
		return $"{fileInfo.FullName.ToUpperInvariant()}:{fileInfo.Length}:{fileInfo.LastWriteTimeUtc.Ticks}";
	}).Order(StringComparer.Ordinal))))));

	public TextureDiskCache? TextureCache { get; set; }

	public ConcurrentQueue<string> SurfaceErrors { get; } = new ConcurrentQueue<string>();

	public (int Found, int Missing, List<string> MissingPaths) CountBended(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream input = ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return (Found: 0, Missing: 0, MissingPaths: new List<string>());
		}
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			int num = 0;
			int num2 = 0;
			List<string> list = new List<string>();
			foreach (CHandle<worldNode> node in worldStreamingSector2.Nodes)
			{
				if (node.Chunk is worldBendedMeshNode worldBendedMeshNode2)
				{
					if (EntryOrNull(worldBendedMeshNode2.Mesh.DepotPath.GetRedHash()) == null)
					{
						num2++;
						list.Add(worldBendedMeshNode2.Mesh.DepotPath.GetResolvedText() ?? worldBendedMeshNode2.Mesh.DepotPath.GetRedHash().ToString());
					}
					else
					{
						num++;
					}
				}
			}
			return (Found: num, Missing: num2, MissingPaths: list);
		}
	}

	public IEnumerable<string> InspectMeshRig(ulong meshHash)
	{
		FileEntry entry = EntryOrNull(meshHash) ?? throw new FileNotFoundException();
		using (MemoryStream data = ExtractEntry(entry, default))
		{
			using CR2WReader reader = new CR2WReader(data);
			if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
			{
				throw new InvalidDataException();
			}
			using (file)
			{
				CMesh mesh = (CMesh)file.RootChunk;
				yield return $"bbox ({mesh.BoundingBox.Min.X:F2};{mesh.BoundingBox.Min.Y:F2};{mesh.BoundingBox.Min.Z:F2})-({mesh.BoundingBox.Max.X:F2};{mesh.BoundingBox.Max.Y:F2};{mesh.BoundingBox.Max.Z:F2}) bones {mesh.BoneNames.Count} rig {mesh.BoneRigMatrices.Count} vertexBlocks {mesh.BoneVertexEpsilons.Count}";
				for (int i = 0; i < mesh.BoneNames.Count; i++)
				{
					string value = ((i < mesh.BoneRigMatrices.Count) ? Matrix(mesh.BoneRigMatrices[i]) : "-");
					yield return $"  bone {i} {mesh.BoneNames[i]} rig {value}";
				}
				foreach (CHandle<meshMeshAppearance> item in mesh.Appearances.Take(4))
				{
					meshMeshAppearance chunk = item.Chunk;
					if (chunk != null)
					{
						yield return $"  appearance {chunk.Name}: {string.Join(", ", chunk.ChunkMaterials.Select((CName m) => m.ToString()))}";
					}
				}
				if (mesh.RenderResourceBlob.Chunk is rendRenderMeshBlob rendMeshBlob)
				{
					MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(rendMeshBlob, mesh);
					yield return $"  submeshes {meshesinfo.vertCounts.Length} verts [{string.Join(",", meshesinfo.vertCounts)}] weights [{string.Join(",", meshesinfo.weightCounts)}] lods [{string.Join(",", meshesinfo.LODLvl)}]";
				}
			}
		}
		static string Matrix(CMatrix m)
		{
			return $"X({m.X.X:F2};{m.X.Y:F2};{m.X.Z:F2}) Y({m.Y.X:F2};{m.Y.Y:F2};{m.Y.Z:F2}) Z({m.Z.X:F2};{m.Z.Y:F2};{m.Z.Z:F2}) W({m.W.X:F2};{m.W.Y:F2};{m.W.Z:F2};{m.W.W:F2})";
		}
	}

	public IReadOnlyList<CableFacts> CableSurvey(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using (MemoryStream input = ExtractEntry(entry, default))
		{
			using CR2WReader cR2WReader = new CR2WReader(input);
			cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
			if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
			{
				throw new InvalidDataException();
			}
			List<CableFacts> list = new List<CableFacts>();
			using (file)
			{
				worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
				if (!(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
				{
					return list;
				}
				foreach (worldCompiledNodeInstanceSetupInfo item in worldNodeDataBuffer2)
				{
					if (!(worldStreamingSector2.Nodes[item.NodeIndex()].Chunk is worldCableMeshNode worldCableMeshNode2) || worldCableMeshNode2.DeformationData.Count < 2)
					{
						continue;
					}
					(System.Numerics.Vector3, System.Numerics.Vector3, System.Numerics.Vector3, System.Numerics.Vector3)[] array = worldCableMeshNode2.DeformationData.Select((CMatrix m) => (X: V(m.X), Y: V(m.Y), Z: V(m.Z), W: V(m.W))).ToArray();
					float num = 0f;
					float num2 = 0f;
					float num3 = 0f;
					float num4 = 0f;
					float num5 = 0f;
					float num6 = 0f;
					for (int num7 = 0; num7 < array.Length; num7++)
					{
						System.Numerics.Vector3 value = array[Math.Min(num7 + 1, array.Length - 1)].Item4 - array[Math.Max(num7 - 1, 0)].Item4;
						if (num7 > 0)
						{
							num += System.Numerics.Vector3.Distance(array[num7].Item4, array[num7 - 1].Item4);
						}
						if (value.LengthSquared() > 1E-08f)
						{
							num2 = MathF.Max(num2, (System.Numerics.Vector3.Normalize(value) + System.Numerics.Vector3.Normalize(array[num7].Item1)).Length());
						}
						num3 = MathF.Max(num3, MathF.Abs(System.Numerics.Vector3.Normalize(array[num7].Item3).Z));
						num4 = MathF.Max(num4, (array[num7].Item3 - array[0].Item3).Length());
						num5 += System.Numerics.Vector3.Dot(System.Numerics.Vector3.Cross(array[num7].Item1, array[num7].Item2), array[num7].Item3) / (float)array.Length;
						num6 = MathF.Max(num6, MathF.Max(MathF.Abs(array[num7].Item1.Length() - 1f), MathF.Max(MathF.Abs(array[num7].Item2.Length() - 1f), MathF.Abs(array[num7].Item3.Length() - 1f))));
					}
					System.Numerics.Vector3 vector = array.Aggregate(new System.Numerics.Vector3(float.MaxValue), (System.Numerics.Vector3 a, (System.Numerics.Vector3 X, System.Numerics.Vector3 Y, System.Numerics.Vector3 Z, System.Numerics.Vector3 W) r) => System.Numerics.Vector3.Min(a, r.W));
					System.Numerics.Vector3 vector2 = array.Aggregate(new System.Numerics.Vector3(float.MinValue), (System.Numerics.Vector3 a, (System.Numerics.Vector3 X, System.Numerics.Vector3 Y, System.Numerics.Vector3 Z, System.Numerics.Vector3 W) r) => System.Numerics.Vector3.Max(a, r.W));
					float boxSlack = MathF.Max((vector - V(worldCableMeshNode2.DeformedBox.Min)).Length(), (V(worldCableMeshNode2.DeformedBox.Max) - vector2).Length());
					bool identitySetup = MathF.Abs(item.Transform.Orientation.R) > 0.9999f && MathF.Abs(item.Scale.X - 1f) < 0.0001f && MathF.Abs(item.Scale.Y - 1f) < 0.0001f && MathF.Abs(item.Scale.Z - 1f) < 0.0001f;
					ulong redHash = worldCableMeshNode2.Mesh.DepotPath.GetRedHash();
					list.Add(new CableFacts(worldCableMeshNode2.Mesh.DepotPath.GetResolvedText() ?? redHash.ToString(), EntryOrNull(redHash) != null, array.Length, worldCableMeshNode2.CableLength, worldCableMeshNode2.CableRadius, num, num2, num3, num4, num5, num6, identitySetup, $"road={worldCableMeshNode2.IsBendedRoad} nav={worldCableMeshNode2.NavigationSetting.NavmeshImpact} shadows={worldCableMeshNode2.CastShadows}/{worldCableMeshNode2.CastLocalShadows} rain={worldCableMeshNode2.RemoveFromRainMap} version={worldCableMeshNode2.Version} zw={worldCableMeshNode2.DeformationData[0].Z.W:0.##} ww={worldCableMeshNode2.DeformationData[0].W.W:0.##}", boxSlack, item.StreamingDistance, item.SecondaryRefPointDistance, (vector2 - vector).Length(), ((vector + vector2) / 2f).Length(), (byte)worldStreamingSector2.Level));
				}
			}
			return list;
		}
		static System.Numerics.Vector3 V(WolvenKit.RED4.Types.Vector4 v)
		{
			return new System.Numerics.Vector3(v.X, v.Y, v.Z);
		}
	}

	public IEnumerable<string> InspectBended(ulong sectorHash, int limit = 2)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			int shown = 0;
			for (int i = 0; i < setups.Count; i++)
			{
				if (shown >= limit)
				{
					break;
				}
				worldCompiledNodeInstanceSetupInfo s = setups[i];
				worldNode chunk = sector.Nodes[s.NodeIndex()].Chunk;
				if (!(chunk is worldBendedMeshNode node))
				{
					continue;
				}
				shown++;
				yield return $"node {s.NodeIndex()} setup pos ({s.Transform.Position.X:F1};{s.Transform.Position.Y:F1};{s.Transform.Position.Z:F1}) scale ({s.Scale.X:F2};{s.Scale.Y:F2};{s.Scale.Z:F2}) road={node.IsBendedRoad} mesh {node.Mesh.DepotPath.GetResolvedText()}";
				yield return $"   appearance {node.MeshAppearance} shadows {node.CastShadows} local {node.CastLocalShadows} rainmap {node.RemoveFromRainMap} version {node.Version} visible {node.IsVisibleInGame} tag {node.Tag} nav {node.NavigationSetting.NavmeshImpact} streaming {s.StreamingDistance:F0}/{s.SecondaryRefPointDistance:F0} uk10 {s.NodeFlags} uk11 {s.StreamingPriority} bounds ({s.StreamingRefPoint.X:F1};{s.StreamingRefPoint.Y:F1};{s.StreamingRefPoint.Z:F1})-({s.PreboostStreamingRefPoint.X:F1};{s.PreboostStreamingRefPoint.Y:F1};{s.PreboostStreamingRefPoint.Z:F1})";
				yield return $"   deformation matrices {node.DeformationData.Count}; box min ({node.DeformedBox.Min.X:F1};{node.DeformedBox.Min.Y:F1};{node.DeformedBox.Min.Z:F1}) max ({node.DeformedBox.Max.X:F1};{node.DeformedBox.Max.Y:F1};{node.DeformedBox.Max.Z:F1})";
				foreach (CMatrix item in node.DeformationData.Take(3))
				{
					yield return $"   X({item.X.X:F2};{item.X.Y:F2};{item.X.Z:F2};{item.X.W:F2}) Y({item.Y.X:F2};{item.Y.Y:F2};{item.Y.Z:F2};{item.Y.W:F2}) Z({item.Z.X:F2};{item.Z.Y:F2};{item.Z.Z:F2};{item.Z.W:F2}) W({item.W.X:F2};{item.W.Y:F2};{item.W.Z:F2};{item.W.W:F2})";
				}
				FileEntry fileEntry = EntryOrNull(node.Mesh.DepotPath.GetRedHash());
				if (fileEntry == null)
				{
					yield return "   mesh missing";
					continue;
				}
				using MemoryStream md = ExtractEntry(fileEntry, default);
				using CR2WReader mr = new CR2WReader(md);
				if (mr.ReadFile(out CR2WFile file2) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file2 == null)
				{
					continue;
				}
				using (file2)
				{
					CMesh mesh = (CMesh)file2.RootChunk;
					if (!(mesh.RenderResourceBlob.Chunk is rendRenderMeshBlob rendMeshBlob))
					{
						yield return "   no blob";
						continue;
					}
					MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(rendMeshBlob, mesh);
					yield return $"   mesh bones {mesh.BoneNames.Count} ({string.Join(",", from b in mesh.BoneNames.Take(6)
						select b.ToString())}) weights per submesh [{string.Join(",", meshesinfo.weightCounts)}] bbox ({mesh.BoundingBox.Min.X:F1};{mesh.BoundingBox.Min.Y:F1};{mesh.BoundingBox.Min.Z:F1})-({mesh.BoundingBox.Max.X:F1};{mesh.BoundingBox.Max.Y:F1};{mesh.BoundingBox.Max.Z:F1})";
					if (mesh.BoneRigMatrices.Count > 0)
					{
						CMatrix cMatrix = mesh.BoneRigMatrices[0];
						yield return $"   rig0 W({cMatrix.W.X:F2};{cMatrix.W.Y:F2};{cMatrix.W.Z:F2})";
					}
				}
				continue;
			}
		}
	}

	public List<BendedNodeInfo> ReadBended(ulong sectorHash)
	{
		List<BendedNodeInfo> list = new List<BendedNodeInfo>();
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream input = ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return list;
		}
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			foreach (worldCompiledNodeInstanceSetupInfo item in (worldNodeDataBuffer)worldStreamingSector2.NodeData.Buffer.Data)
			{
				if (worldStreamingSector2.Nodes[item.NodeIndex()].Chunk is worldBendedMeshNode { DeformationData: var deformationData } worldBendedMeshNode2)
				{
					Matrix4x4[] deformation = deformationData.Select((CMatrix m) => new Matrix4x4(m.X.X, m.X.Y, m.X.Z, m.X.W, m.Y.X, m.Y.Y, m.Y.Z, m.Y.W, m.Z.X, m.Z.Y, m.Z.Z, m.Z.W, m.W.X, m.W.Y, m.W.Z, m.W.W)).ToArray();
					list.Add(new BendedNodeInfo(item.NodeIndex(), new System.Numerics.Vector3(item.Transform.Position.X, item.Transform.Position.Y, item.Transform.Position.Z), new System.Numerics.Quaternion(item.Transform.Orientation.I, item.Transform.Orientation.J, item.Transform.Orientation.K, item.Transform.Orientation.R), new System.Numerics.Vector3(item.Scale.X, item.Scale.Y, item.Scale.Z), worldBendedMeshNode2.Mesh.DepotPath.GetResolvedText() ?? "", worldBendedMeshNode2.Mesh.DepotPath.GetRedHash(), deformation, new System.Numerics.Vector3(worldBendedMeshNode2.DeformedBox.Min.X, worldBendedMeshNode2.DeformedBox.Min.Y, worldBendedMeshNode2.DeformedBox.Min.Z), new System.Numerics.Vector3(worldBendedMeshNode2.DeformedBox.Max.X, worldBendedMeshNode2.DeformedBox.Max.Y, worldBendedMeshNode2.DeformedBox.Max.Z), worldBendedMeshNode2.IsBendedRoad));
				}
			}
		}
		return list;
	}

	public CollisionMeshData? CollisionMesh(ulong sectorHash, ulong shapeHash)
	{
		if (CollisionGroup(sectorHash).TryGetValue(shapeHash, out CollisionMeshData value))
		{
			return value;
		}
		return CollisionGroup(0uL).GetValueOrDefault(shapeHash);
	}

	private IReadOnlyDictionary<ulong, CollisionMeshData> CollisionGroup(ulong sectorHash)
	{
		return _collisionGroups.GetOrAdd(sectorHash, (ulong hash) =>
		{
			(physicsGeometryCache, CR2WFile, Dictionary<ulong, int>, int[])? tuple = GeometryCache();
			if (!tuple.HasValue)
			{
				return new Dictionary<ulong, CollisionMeshData>();
			}
			(physicsGeometryCache, CR2WFile, Dictionary<ulong, int>, int[]) valueOrDefault = tuple.GetValueOrDefault();
			try
			{
				RedBuffer buffer;
				int num;
				if (hash == 0L)
				{
					buffer = valueOrDefault.Item1.AlwaysLoadedSectorDDB.Buffer;
					num = valueOrDefault.Item4[^1];
				}
				else
				{
					if (!valueOrDefault.Item3.TryGetValue(hash, out var value))
					{
						return new Dictionary<ulong, CollisionMeshData>();
					}
					buffer = valueOrDefault.Item1.BufferTableSectors[value].Buffer;
					num = valueOrDefault.Item4[value];
				}
				List<PhysXMesh> list;
				lock (_geometryGate)
				{
					list = GeometryCacheReader.ReadBuffer(buffer);
				}
				Dictionary<ulong, CollisionMeshData> dictionary = new Dictionary<ulong, CollisionMeshData>(list.Count);
				for (int i = 0; i < list.Count && num + i < valueOrDefault.Item1.SectorGeometries.Count; i++)
				{
					physicsGeometryKey physicsGeometryKey2 = valueOrDefault.Item1.SectorGeometries[num + i];
					ulong num2 = 0uL;
					for (int j = 0; j < 8; j++)
					{
						num2 |= (ulong)(byte)physicsGeometryKey2.Ta[j] << j * 8;
					}
					CollisionMeshData collisionMeshData = ToCollisionMesh(list[i]);
					if ((object)collisionMeshData != null)
					{
						dictionary[num2] = collisionMeshData;
					}
				}
				return dictionary;
			}
			catch (Exception ex) when (!(ex is OutOfMemoryException))
			{
				CollisionErrors.Enqueue($"{hash:x16}: {ex.GetType().Name}: {ex.Message}");
				return new Dictionary<ulong, CollisionMeshData>();
			}
		});
	}

	private (physicsGeometryCache Root, CR2WFile File, Dictionary<ulong, int> Sectors, int[] FirstKey)? GeometryCache()
	{
		lock (_geometryGate)
		{
			if (_geometryTried)
			{
				return _geometryCache;
			}
			_geometryTried = true;
			try
			{
				FileEntry fileEntry = EntryOrNull(FNV1A64HashAlgorithm.HashString("base\\worlds\\03_night_city\\sectors\\_generated\\collisions\\03_night_city.geometry_cache"));
				if (fileEntry == null)
				{
					return null;
				}
				if (new CR2WReader(ExtractEntry(fileEntry, default)).ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || !(file?.RootChunk is physicsGeometryCache physicsGeometryCache2))
				{
					return null;
				}
				Dictionary<ulong, int> dictionary = new Dictionary<ulong, int>();
				int[] array = new int[physicsGeometryCache2.BufferTableSectors.Count + 1];
				for (int i = 0; i < physicsGeometryCache2.BufferTableSectors.Count && i < physicsGeometryCache2.SectorEntries.Count; i++)
				{
					dictionary[physicsGeometryCache2.SectorEntries[i].SectorHash] = i;
					array[i] = (int)(uint)physicsGeometryCache2.SectorEntries[i].EntryOffset;
				}
				array[^1] = (int)(uint)physicsGeometryCache2.AlwaysLoadedSector.EntryOffset;
				_geometryCache = (physicsGeometryCache2, file, dictionary, array);
			}
			catch (Exception ex) when (!(ex is OutOfMemoryException))
			{
				CollisionErrors.Enqueue("geometry cache: " + ex.Message);
			}
			return _geometryCache;
		}
	}

	private static int CountMeshes(RedBuffer buffer)
	{
		return GeometryCacheReader.ReadBuffer(buffer).Count;
	}

	public IEnumerable<string> GeometryCacheReport(int groups)
	{
		(physicsGeometryCache, CR2WFile, Dictionary<ulong, int>, int[])? tuple = GeometryCache();
		if (tuple.HasValue)
		{
			(physicsGeometryCache Root, CR2WFile File, Dictionary<ulong, int> Sectors, int[] FirstKey) c = tuple.GetValueOrDefault();
			yield return $"buffers {c.Root.BufferTableSectors.Count}, sector entries {c.Root.SectorEntries.Count}, keys {c.Root.SectorGeometries.Count}, cache entries {c.Root.SectorCacheEntries.Count}";
			int cumulative = 0;
			for (int i = 0; i < Math.Min(groups, c.Root.BufferTableSectors.Count); i++)
			{
				physicsSectorEntry physicsSectorEntry2 = c.Root.SectorEntries[i];
				int count = CountMeshes(c.Root.BufferTableSectors[i].Buffer);
				yield return $"[{i}] sector {physicsSectorEntry2.SectorHash:x16} entryOffset {physicsSectorEntry2.EntryOffset} entrySize {physicsSectorEntry2.EntrySize} meshes {count} cumulative {cumulative} bytes {c.Root.BufferTableSectors[i].Buffer.MemSize}";
				cumulative += count;
			}
			yield break;
		}
		yield return "no geometry cache";
		foreach (string collisionError in CollisionErrors)
		{
			yield return collisionError;
		}
	}

	private static CollisionMeshData? ToCollisionMesh(PhysXMesh mesh)
	{
		if (!(mesh is BV4TriangleMesh { Vertices: var vertices } bV4TriangleMesh))
		{
			if (mesh is ConvexMesh convexMesh)
			{
				ConvexHullData hullData = convexMesh.HullData;
				System.Numerics.Vector3[] vertices2 = hullData.HullVertices.Select((SharpDX.Vector3 v) => new System.Numerics.Vector3(v.X, v.Y, v.Z)).ToArray();
				List<int> list = new List<int>();
				foreach (HullPolygonData polygon in hullData.Polygons)
				{
					int vRef = polygon.VRef8;
					for (int num = 1; num + 1 < polygon.NbVerts && vRef + num + 1 < hullData.VertexData8.Length; num++)
					{
						list.Add(hullData.VertexData8[vRef]);
						list.Add(hullData.VertexData8[vRef + num]);
						list.Add(hullData.VertexData8[vRef + num + 1]);
					}
				}
				return new CollisionMeshData(vertices2, list.ToArray(), Convex: true);
			}
			return null;
		}
		System.Numerics.Vector3[] vertices3 = vertices.Select((SharpDX.Vector3 v) => new System.Numerics.Vector3(v.X, v.Y, v.Z)).ToArray();
		int[] array = new int[bV4TriangleMesh.Triangles.Count * 3];
		for (int num2 = 0; num2 < bV4TriangleMesh.Triangles.Count; num2++)
		{
			for (int num3 = 0; num3 < 3; num3++)
			{
				array[num2 * 3 + num3] = (int)bV4TriangleMesh.Triangles[num2][num3];
			}
		}
		return new CollisionMeshData(vertices3, array, Convex: false);
	}

	public Task<DecalMaterial?> ReadDecalAsync(ulong hash, CancellationToken cancellation = default(CancellationToken))
	{
		return Task.Run(() => ReadDecal(hash), cancellation);
	}

	public static ulong ResourceHash(string? path)
	{
		if (!string.IsNullOrWhiteSpace(path))
		{
			return FNV1A64HashAlgorithm.HashString(path.Trim().Replace('/', '\\').ToLowerInvariant());
		}
		return 0uL;
	}

	public DecalMaterial? ReadDecal(ulong hash)
	{
		if (hash == 0L)
		{
			return null;
		}
		if (!_entries.ContainsKey(hash))
		{
			DecalMaterial decalMaterial = Decals?.Material(hash);
			if ((object)decalMaterial != null)
			{
				return decalMaterial;
			}
		}
		if (_decalMaterials.TryGetValue(hash, out DecalMaterial value))
		{
			return value;
		}
		DecalMaterial decalMaterial2 = null;
		try
		{
			MaterialChain materialChain = ExternalChain(hash, 0);
			if ((object)materialChain != null)
			{
				decalMaterial2 = DecalOf(materialChain, $"decal:{hash:x16}");
			}
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException || ex is ArgumentException) ? true : false)
		{
		}
		return _decalMaterials[hash] = decalMaterial2;
	}

	private DecalMaterial? DecalOf(MaterialChain chain, string key)
	{
		string template = chain.Template;
		if (!template.Contains("decal"))
		{
			return null;
		}
		Dictionary<string, IRedType> dictionary = new Dictionary<string, IRedType>(TemplateDefaults(template), StringComparer.Ordinal);
		foreach (var (key2, value) in chain.Values)
		{
			dictionary[key2] = value;
		}
		if (template.Contains("terrain_projected"))
		{
			System.Numerics.Vector4? vector = V4(dictionary, "BaseColorScale");
			System.Numerics.Vector4 vector3;
			if (!vector.HasValue)
			{
				System.Numerics.Vector3? vector2 = Color(dictionary, "BaseColorScale");
				if (vector2.HasValue)
				{
					System.Numerics.Vector3 valueOrDefault = vector2.GetValueOrDefault();
					vector3 = new System.Numerics.Vector4(valueOrDefault, 1f);
				}
				else
				{
					vector3 = System.Numerics.Vector4.One;
				}
			}
			else
			{
				vector3 = vector.GetValueOrDefault();
			}
			System.Numerics.Vector4 vector4 = vector3;
			return new DecalMaterial(key)
			{
				Diffuse = Tex(dictionary, "BaseColor"),
				Mask = Tex(dictionary, "AlphaMask"),
				Color = new System.Numerics.Vector3(vector4.X, vector4.Y, vector4.Z),
				Tiling = Math.Clamp(F(dictionary, "MaterialTiling", 1f), 0.01f, 4096f),
				MaskLevels = new System.Numerics.Vector2(F(dictionary, "AlphaMaskBlackPoint", 0f), F(dictionary, "AlphaMaskWhitePoint", 1f)),
				Microblend = Tex(dictionary, "Microblend"),
				MicroblendTiling = Math.Clamp(F(dictionary, "MicroblendTiling", 1f), 0.01f, 256f),
				MicroblendContrast = Math.Clamp(F(dictionary, "MicroblendContrast", 1f), 0f, 1f)
			};
		}
		ulong num = (template.Contains("emissive_color") ? Tex(dictionary, "Emissive") : Tex(dictionary, "DiffuseTexture"));
		if (num == 0L)
		{
			return null;
		}
		System.Numerics.Vector3 vector5 = Color(dictionary, "DiffuseColor") ?? System.Numerics.Vector3.One;
		bool flag = template.Contains("emissive");
		DecalMaterial decalMaterial = new DecalMaterial(key)
		{
			Diffuse = num,
			Color = (flag ? (Color(dictionary, "EmissiveColor") ?? vector5) : vector5),
			Alpha = Math.Clamp(F(dictionary, "DiffuseAlpha", 1f), 0f, 1f),
			DiffuseAsMask = (F(dictionary, "DiffuseTextureAsMaskTexture", 0f) > 0.5f),
			UvRect = PictureRect(dictionary, num),
			Emissive = (flag ? Intensity(F(dictionary, "EmissiveEV", 4f)) : 0f)
		};
		if (template.Contains("gradientmap"))
		{
			decalMaterial = decalMaterial with
			{
				Gradient = Tex(dictionary, "GradientMap"),
				Mask = Tex(dictionary, "MaskTexture")
			};
		}
		return decalMaterial;
	}

	private System.Numerics.Vector4 PictureRect(Dictionary<string, IRedType> v, ulong texture)
	{
		System.Numerics.Vector4? vector = V4(v, "SubRegion");
		System.Numerics.Vector4 valueOrDefault;
		System.Numerics.Vector2 vector2;
		if (vector.HasValue)
		{
			valueOrDefault = vector.GetValueOrDefault();
			if (valueOrDefault.Z > 0f && valueOrDefault.W > 0f)
			{
				vector = V4(v, "AtlasSize");
				if (vector.HasValue)
				{
					System.Numerics.Vector4 valueOrDefault2 = vector.GetValueOrDefault();
					if (valueOrDefault2.X > 0f && valueOrDefault2.Y > 0f)
					{
						vector2 = new System.Numerics.Vector2(valueOrDefault2.X, valueOrDefault2.Y);
						goto IL_00ba;
					}
				}
				float num = F(v, "AtlasSize", 0f);
				vector2 = ((num > 0f) ? new System.Numerics.Vector2(num) : TextureSize(texture));
				goto IL_00ba;
			}
		}
		goto IL_0151;
		IL_0151:
		int num2 = (int)Math.Clamp(MathF.Round(F(v, "SubUVx", 1f)), 1f, 64f);
		int num3 = (int)Math.Clamp(MathF.Round(F(v, "SubUVy", 1f)), 1f, 64f);
		if (num2 * num3 > 1)
		{
			int num4 = (int)Math.Clamp(MathF.Round(F(v, "Frame", 0f)), 0f, num2 * num3 - 1);
			return new System.Numerics.Vector4(1f / (float)num2, 1f / (float)num3, (float)(num4 % num2) / (float)num2, (float)(num4 / num2) / (float)num3);
		}
		return new System.Numerics.Vector4(1f, 1f, 0f, 0f);
		IL_00ba:
		System.Numerics.Vector2 vector3 = vector2;
		if (vector3.X > 0f && vector3.Y > 0f && valueOrDefault.X + valueOrDefault.Z <= vector3.X * 1.001f && valueOrDefault.Y + valueOrDefault.W <= vector3.Y * 1.001f)
		{
			return new System.Numerics.Vector4(valueOrDefault.Z / vector3.X, valueOrDefault.W / vector3.Y, valueOrDefault.X / vector3.X, valueOrDefault.Y / vector3.Y);
		}
		goto IL_0151;
	}

	private System.Numerics.Vector2 TextureSize(ulong hash)
	{
		if (hash != 0L)
		{
			return _textureSizes.GetOrAdd(hash, (ulong h) =>
			{
				try
				{
					return (WithResource(h, (CR2WFile file) => (!(file.RootChunk is CBitmapTexture cBitmapTexture)) ? null : ((object)new System.Numerics.Vector2((uint)cBitmapTexture.Width, (uint)cBitmapTexture.Height))) as System.Numerics.Vector2?).GetValueOrDefault();
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
				{
					return default;
				}
			});
		}
		return default;
	}

	private Dictionary<string, IRedType> TemplateDefaults(string template)
	{
		return _templateDefaults.GetOrAdd(template, (string path) =>
		{
			Dictionary<string, IRedType> values = new Dictionary<string, IRedType>(StringComparer.Ordinal);
			try
			{
				WithResource(FNV1A64HashAlgorithm.HashString(path), (CR2WFile file) =>
				{
					if (!(file.RootChunk is CMaterialTemplate { Parameters: var parameters }))
					{
						return (object?)null;
					}
					foreach (CHandle<CMaterialParameter> item in parameters.SelectMany((CArray<CHandle<CMaterialParameter>> group) => group))
					{
						CMaterialParameter chunk = item.Chunk;
						if (chunk != null)
						{
							string text = chunk.ParameterName.ToString();
							if (text != null && text.Length > 0)
							{
								IRedType redType = (IRedType)((chunk is CMaterialParameterScalar cMaterialParameterScalar) ? ((object)cMaterialParameterScalar.Scalar) : ((chunk is CMaterialParameterColor cMaterialParameterColor) ? cMaterialParameterColor.Color : ((chunk is CMaterialParameterVector cMaterialParameterVector) ? cMaterialParameterVector.Vector : ((!(chunk is CMaterialParameterTexture cMaterialParameterTexture)) ? null : ((object)cMaterialParameterTexture.Texture)))));
								IRedType redType2 = redType;
								if (redType2 != null)
								{
									values[text] = redType2;
								}
							}
						}
					}
					return file;
				});
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
			{
			}
			return values;
		});
	}

	public IEnumerable<string> DumpDecalMaterial(ulong hash)
	{
		DecalMaterial m = ReadDecal(hash);
		if ((object)m == null)
		{
			yield return "not a decal material";
			yield break;
		}
		yield return $"diffuse {TexturePath(m.Diffuse) ?? m.Diffuse.ToString("x16")}{(m.DiffuseAsMask ? " (as mask)" : "")} size {TextureSize(m.Diffuse)}";
		if (m.Mask != 0L)
		{
			yield return $"mask {TexturePath(m.Mask) ?? m.Mask.ToString("x16")} levels {m.MaskLevels}";
		}
		if (m.Gradient != 0L)
		{
			yield return "gradient " + (TexturePath(m.Gradient) ?? m.Gradient.ToString("x16"));
		}
		if (m.Microblend != 0L)
		{
			yield return $"microblend {TexturePath(m.Microblend) ?? m.Microblend.ToString("x16")} tiling {m.MicroblendTiling} contrast {m.MicroblendContrast}";
		}
		yield return $"color {m.Color} alpha {m.Alpha} rect {m.UvRect} tiling {m.Tiling} emissive {m.Emissive}";
	}

	public IEnumerable<string> InspectEntities(ulong sectorHash, string contains)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			yield break;
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			for (int i = 0; i < setups.Count; i++)
			{
				if (!(sector.Nodes[setups[i].NodeIndex()].Chunk is worldEntityNode { EntityTemplate: { DepotPath: var depotPath } } worldEntityNode2))
				{
					continue;
				}
				string text = depotPath.GetResolvedText() ?? worldEntityNode2.EntityTemplate.DepotPath.GetRedHash().ToString();
				if (!text.Contains(contains, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string value;
				if (worldEntityNode2.InstanceData.Chunk?.Buffer.Data is RedPackage redPackage)
				{
					value = string.Join(",", redPackage.Chunks.Select((RedBaseClass ch) => ch.GetType().Name));
				}
				else
				{
					value = ((worldEntityNode2.InstanceData.Chunk == null) ? "none" : "raw");
				}
				yield return $"{Path.GetFileName(entry.FileName)} #{i} {worldEntityNode2.GetType().Name} quest={setups[i].GlobalRef() != 0} app={worldEntityNode2.AppearanceName} {text} instance=[{value}]" + ((worldEntityNode2 is worldDeviceNode worldDeviceNode2) ? $" class={worldDeviceNode2.DeviceClassName} connections={worldDeviceNode2.DeviceConnections.Count}" : "");
			}
		}
	}

	public IEnumerable<string> DumpResource(ulong hash, int depth = 6)
	{
		FileEntry entry = EntryOrNull(hash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			List<string> list = new List<string>();
			Dump(file.RootChunk, "", depth, list, new HashSet<object>(ReferenceEqualityComparer.Instance));
			foreach (string item in list)
			{
				yield return item;
			}
		}
	}

	public IEnumerable<string> DumpInstanceData(ulong sectorHash, int placement, int depth = 6)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer worldNodeDataBuffer2 = (worldNodeDataBuffer)worldStreamingSector2.NodeData.Buffer.Data;
			worldNode? chunk = worldStreamingSector2.Nodes[worldNodeDataBuffer2[placement].NodeIndex()].Chunk;
			List<string> list = new List<string>();
			Dump(chunk, "", depth, list, new HashSet<object>(ReferenceEqualityComparer.Instance));
			foreach (string item in list)
			{
				yield return item;
			}
		}
	}

	public static void Dump(object? value, string indent, int depth, List<string> lines, HashSet<object> seen)
	{
		if (lines.Count > 4000 || value == null)
		{
			return;
		}
		if (!(value is RedPackage redPackage))
		{
			if (!(value is RedBaseClass redBaseClass) || !seen.Add(redBaseClass) || depth < 0)
			{
				return;
			}
			PropertyInfo[] properties = redBaseClass.GetType().GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);
			Type baseType = redBaseClass.GetType().BaseType;
			{
				foreach (PropertyInfo item in properties.Concat(((object)baseType != null) ? baseType.GetProperties(BindingFlags.Instance | BindingFlags.Public) : Array.Empty<PropertyInfo>()).DistinctBy((PropertyInfo p) => p.Name))
				{
					if (item.GetIndexParameters().Length != 0)
					{
						continue;
					}
					object value2;
					try
					{
						value2 = item.GetValue(redBaseClass);
					}
					catch
					{
						continue;
					}
					object obj2 = value2;
					if (obj2 == null)
					{
						continue;
					}
					if (!(obj2 is IRedRef { DepotPath: var depotPath }))
					{
						if (!(obj2 is IRedHandle redHandle))
						{
							if (!(obj2 is DataBuffer dataBuffer))
							{
								if (!(obj2 is SerializationDeferredDataBuffer serializationDeferredDataBuffer))
								{
									if (!(obj2 is IList list) || !(value2 is IRedArray))
									{
										if (obj2 is RedBaseClass redBaseClass2)
										{
											lines.Add(indent + item.Name + ": " + redBaseClass2.GetType().Name);
											Dump(redBaseClass2, indent + "  ", depth - 1, lines, seen);
											continue;
										}
										string text = value2.ToString();
										switch (text)
										{
										case null:
										case "0":
										case "False":
										case "None":
											continue;
										}
										if (text.Length != 0)
										{
											lines.Add(indent + item.Name + " = " + text);
										}
									}
									else
									{
										if (list.Count == 0)
										{
											continue;
										}
										lines.Add($"{indent}{item.Name} [{list.Count}]");
										int num = 0;
										foreach (object item2 in list)
										{
											if (num++ >= 24)
											{
												lines.Add(indent + "  …");
												break;
											}
											if ((item2 is RedBaseClass || item2 is IRedHandle) ? true : false)
											{
												lines.Add($"{indent}  [{num - 1}]");
												Dump((item2 is IRedHandle redHandle2) ? redHandle2.GetValue() : item2, indent + "    ", depth - 1, lines, seen);
											}
											else
											{
												lines.Add($"{indent}  [{num - 1}] {item2}");
											}
										}
									}
								}
								else
								{
									lines.Add(indent + item.Name + ": DeferredBuffer");
									Dump(serializationDeferredDataBuffer.Data, indent + "  ", depth - 1, lines, seen);
								}
							}
							else
							{
								lines.Add(indent + item.Name + ": DataBuffer");
								Dump(dataBuffer.Data, indent + "  ", depth - 1, lines, seen);
							}
						}
						else
						{
							RedBaseClass value3 = redHandle.GetValue();
							if (value3 != null)
							{
								lines.Add(indent + item.Name + " -> " + value3.GetType().Name);
								Dump(value3, indent + "  ", depth - 1, lines, seen);
							}
						}
					}
					else
					{
						string resolvedText = depotPath.GetResolvedText();
						if (resolvedText != null && resolvedText.Length > 0)
						{
							lines.Add(indent + item.Name + " = " + resolvedText);
						}
					}
				}
				return;
			}
		}
		lines.Add($"{indent}package ({redPackage.Chunks.Count} chunks)");
		for (int num2 = 0; num2 < redPackage.Chunks.Count; num2++)
		{
			lines.Add($"{indent}  chunk {num2}: {redPackage.Chunks[num2].GetType().Name}");
			if (depth > 0)
			{
				Dump(redPackage.Chunks[num2], indent + "    ", depth - 1, lines, seen);
			}
		}
	}

	public IEnumerable<string> SurveyCollisionAndOcclusion(IEnumerable<ulong> sectorHashes, bool dumpFirst)
	{
		Dictionary<string, int> shapeTypes = new Dictionary<string, int>();
		Dictionary<string, int> presets = new Dictionary<string, int>();
		Dictionary<string, int> proxies = new Dictionary<string, int>();
		Dictionary<string, int> materials = new Dictionary<string, int>();
		Dictionary<string, int> occluders = new Dictionary<string, int>();
		Dictionary<string, int> occluderMeshes = new Dictionary<string, int>();
		Dictionary<string, int> occluderTypes = new Dictionary<string, int>();
		Dictionary<string, int> shapeCombos = new Dictionary<string, int>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		bool flag = !dumpFirst;
		bool flag2 = !dumpFirst;
		bool flag3 = !dumpFirst;
		List<string> dumps = new List<string>();
		foreach (ulong sectorHash in sectorHashes)
		{
			FileEntry fileEntry = EntryOrNull(sectorHash);
			if (fileEntry == null)
			{
				continue;
			}
			CR2WFile file;
			using (MemoryStream input = ExtractEntry(fileEntry, default))
			{
				CR2WReader cR2WReader = new CR2WReader(input);
				cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
				if (cR2WReader.ReadFile(out file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
				{
					continue;
				}
				goto IL_0163;
			}
			IL_0163:
			using (file)
			{
				num++;
				foreach (CHandle<worldNode> node in ((worldStreamingSector)file.RootChunk).Nodes)
				{
					worldNode chunk = node.Chunk;
					if (chunk is worldCollisionNode worldCollisionNode2)
					{
						num2++;
						if (!flag)
						{
							flag = true;
							List<string> list = new List<string>();
							Dump(worldCollisionNode2, "  ", 2, list, new HashSet<object>(ReferenceEqualityComparer.Instance));
							dumps.Add("--- worldCollisionNode fields");
							dumps.AddRange(list.Where((string l) => !l.Contains("Actors")));
						}
						if (!(worldCollisionNode2.CompiledData.Buffer.Data is CollisionBuffer collisionBuffer))
						{
							continue;
						}
						foreach (CollisionActor actor in collisionBuffer.Actors)
						{
							num3++;
							Count(shapeCombos, string.Join("+", actor.Shapes.Select((WolvenKit.RED4.Archive.Buffer.CollisionShape s) => s.ShapeType.ToString())));
							foreach (WolvenKit.RED4.Archive.Buffer.CollisionShape shape in actor.Shapes)
							{
								Count(shapeTypes, $"{shape.GetType().Name}/{shape.ShapeType}");
								Count(presets, shape.Preset.ToString() ?? "");
								Count(proxies, shape.ProxyType.ToString());
								foreach (CName material in shape.Materials)
								{
									Count(materials, material.ToString() ?? "");
								}
							}
						}
					}
					else if (chunk != null && chunk.GetType().Name.Contains("Occluder"))
					{
						Count(occluders, chunk.GetType().Name);
						if (chunk is worldStaticOccluderMeshNode worldStaticOccluderMeshNode2)
						{
							Count(occluderMeshes, worldStaticOccluderMeshNode2.Mesh.DepotPath.GetResolvedText() ?? worldStaticOccluderMeshNode2.Mesh.DepotPath.GetRedHash().ToString("x16"));
						}
						if ((chunk is worldStaticOccluderMeshNode && !flag2) || (chunk is worldInstancedOccluderNode && !flag3))
						{
							if (chunk is worldStaticOccluderMeshNode)
							{
								flag2 = true;
							}
							else
							{
								flag3 = true;
							}
							List<string> list2 = new List<string>();
							Dump(chunk, "  ", 4, list2, new HashSet<object>(ReferenceEqualityComparer.Instance));
							dumps.Add("--- " + chunk.GetType().Name + " fields");
							dumps.AddRange(list2.Take(60));
						}
					}
					if (chunk is worldMeshNode worldMeshNode2)
					{
						Count(occluderTypes, $"{chunk.GetType().Name}:{worldMeshNode2.OccluderType}/{worldMeshNode2.OccluderAutohideDistanceScale}");
					}
				}
			}
		}
		yield return $"sectors {num}, collision nodes {num2}, actors {num3}";
		yield return "shape types: " + Top(shapeTypes, 20);
		yield return "actor shape combos: " + Top(shapeCombos, 12);
		yield return "presets: " + Top(presets, 30);
		yield return "proxy types: " + Top(proxies, 20);
		yield return "materials: " + Top(materials, 40);
		yield return "occluder nodes: " + Top(occluders, 10);
		yield return "occluder meshes: " + Top(occluderMeshes, 25);
		yield return "mesh occluder settings: " + Top(occluderTypes, 25);
		foreach (string item in dumps)
		{
			yield return item;
		}
		static void Count(Dictionary<string, int> d, string k)
		{
			d[k] = d.GetValueOrDefault(k) + 1;
		}
		static string Top(Dictionary<string, int> d, int n)
		{
			return string.Join(", ", from e in d.OrderByDescending((KeyValuePair<string, int> e) => e.Value).Take(n)
				select $"{((e.Key.Length == 0) ? "<none>" : e.Key)}={e.Value}");
		}
	}

	public IEnumerable<string> DumpInstancedOccluders(ulong sectorHash, int limit)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			int shown = 0;
			for (int i = 0; i < setups.Count; i++)
			{
				if (shown >= limit)
				{
					break;
				}
				worldNode chunk = sector.Nodes[setups[i].NodeIndex()].Chunk;
				if (!(chunk is worldInstancedOccluderNode node))
				{
					continue;
				}
				shown++;
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = setups[i];
				yield return $"placement {i} mesh {node.Mesh.DepotPath.GetResolvedText()} type {node.OccluderType} setup pos ({worldCompiledNodeInstanceSetupInfo2.Transform.Position.X:F2},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y:F2},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z:F2}) rot ({worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.I:F3},{worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.J:F3},{worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.K:F3},{worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.R:F3}) scale ({worldCompiledNodeInstanceSetupInfo2.Scale.X:F2},{worldCompiledNodeInstanceSetupInfo2.Scale.Y:F2},{worldCompiledNodeInstanceSetupInfo2.Scale.Z:F2}) instances {node.Buffer.Count}";
				foreach (worldInstancedOccluderNode_Buffer item in node.Buffer.Take(3))
				{
					yield return $"   u1 ({item.Unknown1.X:F3},{item.Unknown1.Y:F3},{item.Unknown1.Z:F3},{item.Unknown1.W:F3}) u2 ({item.Unknown2.X:F3},{item.Unknown2.Y:F3},{item.Unknown2.Z:F3},{item.Unknown2.W:F3}) u3 ({item.Unknown3.X:F3},{item.Unknown3.Y:F3},{item.Unknown3.Z:F3},{item.Unknown3.W:F3}) u4 ({item.Unknown4.X:F3},{item.Unknown4.Y:F3},{item.Unknown4.Z:F3},{item.Unknown4.W:F3})";
				}
			}
		}
	}

	public IEnumerable<string> DumpCollisionNodes(ulong sectorHash, int limit)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			int shown = 0;
			for (int i = 0; i < setups.Count; i++)
			{
				if (shown >= limit)
				{
					break;
				}
				worldNode chunk = sector.Nodes[setups[i].NodeIndex()].Chunk;
				if (!(chunk is worldCollisionNode node))
				{
					continue;
				}
				IParseableBuffer data2 = node.CompiledData.Buffer.Data;
				if (!(data2 is CollisionBuffer buffer))
				{
					continue;
				}
				shown++;
				WolvenKit.RED4.Archive.Buffer.CollisionShape[] shapes = buffer.Actors.SelectMany((CollisionActor a) => a.Shapes).ToArray();
				string categories = string.Join(" | ", node.StaticCollisionShapeCategories.Arr.Select((CArrayFixedSize<CUInt16> a) => string.Join(",", ((IEnumerable<CUInt16>)a).Select((Func<CUInt16, ushort>)((CUInt16 v) => v)))));
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = setups[i];
				yield return $"{node.DebugName} setup pos ({worldCompiledNodeInstanceSetupInfo2.Transform.Position.X:F1},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y:F1},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z:F1}) scale ({worldCompiledNodeInstanceSetupInfo2.Scale.X:F2}) streaming {worldCompiledNodeInstanceSetupInfo2.StreamingDistance:F0} lod {node.Lod} ver {node.ResourceVersion} sectorHash {node.SectorHash:x16} extents ({node.Extents.X:F2},{node.Extents.Y:F2},{node.Extents.Z:F2},{node.Extents.W:F2})";
				yield return $"   actors {buffer.Actors.Count} shapes {shapes.Length} (box {shapes.Count((WolvenKit.RED4.Archive.Buffer.CollisionShape s) => (Enums.physicsShapeType)s.ShapeType == Enums.physicsShapeType.Box)}, sphere {shapes.Count((WolvenKit.RED4.Archive.Buffer.CollisionShape s) => (Enums.physicsShapeType)s.ShapeType == Enums.physicsShapeType.Sphere)}, capsule {shapes.Count((WolvenKit.RED4.Archive.Buffer.CollisionShape s) => (Enums.physicsShapeType)s.ShapeType == Enums.physicsShapeType.Capsule)}, convex {shapes.Count((WolvenKit.RED4.Archive.Buffer.CollisionShape s) => (Enums.physicsShapeType)s.ShapeType == Enums.physicsShapeType.ConvexMesh)}, tri {shapes.Count((WolvenKit.RED4.Archive.Buffer.CollisionShape s) => (Enums.physicsShapeType)s.ShapeType == Enums.physicsShapeType.TriangleMesh)}) presets [{string.Join(",", shapes.Select((WolvenKit.RED4.Archive.Buffer.CollisionShape s) => s.Preset.ToString()).Distinct())}] num: infos {node.NumShapeInfos} presets {node.NumPresets} materials {node.NumMaterials}";
				yield return "   categories " + categories;
				System.Numerics.Vector3[] array = buffer.Actors.Select((CollisionActor a) => new System.Numerics.Vector3(a.Position.X, a.Position.Y, a.Position.Z)).ToArray();
				if (array.Length != 0)
				{
					System.Numerics.Vector3 vector = array.Aggregate(System.Numerics.Vector3.Min);
					System.Numerics.Vector3 vector2 = array.Aggregate(System.Numerics.Vector3.Max);
					yield return $"   actor positions min ({vector.X:F1},{vector.Y:F1},{vector.Z:F1}) max ({vector2.X:F1},{vector2.Y:F1},{vector2.Z:F1}) half ({(vector2 - vector).X / 2f:F2},{(vector2 - vector).Y / 2f:F2},{(vector2 - vector).Z / 2f:F2})";
				}
			}
		}
	}

	public IEnumerable<string> DumpCollisionsNear(ulong sectorHash, System.Numerics.Vector3 point, float radius)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			for (int i = 0; i < setups.Count; i++)
			{
				worldNode chunk = sector.Nodes[setups[i].NodeIndex()].Chunk;
				if (!(chunk is worldCollisionNode node))
				{
					continue;
				}
				IParseableBuffer data2 = node.CompiledData.Buffer.Data;
				if (!(data2 is CollisionBuffer buffer))
				{
					continue;
				}
				for (int a = 0; a < buffer.Actors.Count; a++)
				{
					CollisionActor actor = buffer.Actors[a];
					System.Numerics.Vector3 value = new System.Numerics.Vector3(actor.Position.X, actor.Position.Y, actor.Position.Z);
					if (System.Numerics.Vector3.Distance(value, point) > radius)
					{
						continue;
					}
					yield return $"placement {i} node {setups[i].NodeIndex()} {node.DebugName} actor {a}/{buffer.Actors.Count} pos ({value.X:F3},{value.Y:F3},{value.Z:F3}) rot ({actor.Orientation.I:F3},{actor.Orientation.J:F3},{actor.Orientation.K:F3},{actor.Orientation.R:F3}) scale ({actor.Scale.X:F3},{actor.Scale.Y:F3},{actor.Scale.Z:F3}) uk1 {actor.Uk1} uk2 {actor.Uk2:x16} shapes {actor.Shapes.Count}";
					foreach (WolvenKit.RED4.Archive.Buffer.CollisionShape shape in actor.Shapes)
					{
						string text = $"    {shape.GetType().Name} {shape.ShapeType} pos ({shape.Position.X:F2},{shape.Position.Y:F2},{shape.Position.Z:F2}) preset {shape.Preset} proxy {shape.ProxyType}";
						string text2;
						if (!(shape is CollisionShapeSimple collisionShapeSimple))
						{
							if (!(shape is CollisionShapeMesh collisionShapeMesh))
							{
								text2 = "";
							}
							else
							{
								string text3 = $" hash {collisionShapeMesh.Hash:x16} cooked ";
								CollisionMeshData collisionMeshData = CollisionMesh(node.SectorHash, collisionShapeMesh.Hash);
								text2 = text3 + (((object)collisionMeshData != null) ? $"{collisionMeshData.Vertices.Length} vertices {collisionMeshData.Indices.Length / 3} triangles convex={collisionMeshData.Convex}" : "MISSING");
							}
						}
						else
						{
							text2 = $" size ({collisionShapeSimple.Size.X:F2},{collisionShapeSimple.Size.Y:F2},{collisionShapeSimple.Size.Z:F2})";
						}
						yield return text + text2 + $" uk {shape.Uk1}/{shape.Uk2}/{shape.Uk3}";
					}
				}
			}
		}
	}

	public IEnumerable<object> CollisionMeshShapes(ulong sectorHash, System.Numerics.Vector3 min, System.Numerics.Vector3 max)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			for (int i = 0; i < setups.Count; i++)
			{
				worldNode chunk = sector.Nodes[setups[i].NodeIndex()].Chunk;
				if (!(chunk is worldCollisionNode node))
				{
					continue;
				}
				IParseableBuffer data2 = node.CompiledData.Buffer.Data;
				if (!(data2 is CollisionBuffer buffer))
				{
					continue;
				}
				for (int a = 0; a < buffer.Actors.Count; a++)
				{
					CollisionActor actor = buffer.Actors[a];
					System.Numerics.Vector3 position = new System.Numerics.Vector3(actor.Position.X, actor.Position.Y, actor.Position.Z);
					System.Numerics.Quaternion orientation = new System.Numerics.Quaternion(actor.Orientation.I, actor.Orientation.J, actor.Orientation.K, actor.Orientation.R);
					orientation = ((orientation.LengthSquared() > 1E-08f) ? System.Numerics.Quaternion.Normalize(orientation) : System.Numerics.Quaternion.Identity);
					System.Numerics.Vector3 scale = new System.Numerics.Vector3(actor.Scale.X, actor.Scale.Y, actor.Scale.Z);
					if (MathF.Abs(scale.X) < 1E-05f || MathF.Abs(scale.Y) < 1E-05f || MathF.Abs(scale.Z) < 1E-05f)
					{
						scale = System.Numerics.Vector3.One;
					}
					for (int s = 0; s < actor.Shapes.Count; s++)
					{
						if (!(actor.Shapes[s] is CollisionShapeMesh collisionShapeMesh))
						{
							continue;
						}
						CollisionMeshData collisionMeshData = CollisionMesh(node.SectorHash, collisionShapeMesh.Hash);
						if ((object)collisionMeshData != null)
						{
							System.Numerics.Quaternion value = new System.Numerics.Quaternion(collisionShapeMesh.Rotation.I, collisionShapeMesh.Rotation.J, collisionShapeMesh.Rotation.K, collisionShapeMesh.Rotation.R);
							value = ((value.LengthSquared() > 1E-08f) ? System.Numerics.Quaternion.Normalize(value) : System.Numerics.Quaternion.Identity);
							System.Numerics.Vector3 vector = new System.Numerics.Vector3(collisionShapeMesh.Position.X, collisionShapeMesh.Position.Y, collisionShapeMesh.Position.Z);
							float[] array = new float[collisionMeshData.Vertices.Length * 3];
							System.Numerics.Vector3 value2 = new System.Numerics.Vector3(float.MaxValue);
							System.Numerics.Vector3 value3 = new System.Numerics.Vector3(float.MinValue);
							for (int j = 0; j < collisionMeshData.Vertices.Length; j++)
							{
								System.Numerics.Vector3 value4 = position + System.Numerics.Vector3.Transform(scale * (vector + System.Numerics.Vector3.Transform(collisionMeshData.Vertices[j], value)), orientation);
								array[j * 3] = MathF.Round(value4.X, 3);
								array[j * 3 + 1] = MathF.Round(value4.Y, 3);
								array[j * 3 + 2] = MathF.Round(value4.Z, 3);
								value2 = System.Numerics.Vector3.Min(value2, value4);
								value3 = System.Numerics.Vector3.Max(value3, value4);
							}
							if (!(value3.X < min.X) && !(value2.X > max.X) && !(value3.Y < min.Y) && !(value2.Y > max.Y) && !(value3.Z < min.Z) && !(value2.Z > max.Z))
							{
								yield return new
								{
									id = $"s:{sectorHash:x16}:{setups[i].NodeIndex()}:{i}:{a}",
									shape = s,
									kind = (collisionMeshData.Convex ? "convexmesh" : "trianglemesh"),
									preset = (collisionShapeMesh.Preset.GetResolvedText() ?? ""),
									vertices = array,
									indices = collisionMeshData.Indices
								};
							}
						}
					}
				}
			}
		}
	}

	public IEnumerable<string> DumpSectorRefs(ulong sectorHash, int limit = 12)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			Dictionary<ulong, List<int>> byRef = new Dictionary<ulong, List<int>>();
			for (int i = 0; i < setups.Count; i++)
			{
				ulong num = setups[i].GlobalRef();
				if (num != 0L)
				{
					List<int> list3;
					if (!byRef.TryGetValue(num, out List<int> value))
					{
						List<int> list = (byRef[num] = new List<int>());
						list3 = list;
					}
					else
					{
						list3 = value;
					}
					list3.Add(i);
				}
			}
			yield return $"setups {setups.Count}, with global ref {byRef.Values.Sum((List<int> l) => l.Count)} ({byRef.Count} distinct); NodeRefs {sector.NodeRefs.Count}; PersistentNodes {sector.PersistentNodes.Count}; PersisentNodeIndex {sector.PersisentNodeIndex}; VariantNodes {sector.VariantNodes.Count}; VariantIndices [{string.Join(",", ((IEnumerable<CInt32>)sector.VariantIndices).Select((Func<CInt32, int>)((CInt32 v) => v)))}]";
			int matched = 0;
			int shown = 0;
			foreach (NodeRef nodeRef in sector.NodeRefs)
			{
				string value2 = nodeRef.GetResolvedText() ?? "";
				ulong num2 = nodeRef;
				ulong num3 = FNV1A64HashAlgorithm.HashString(value2);
				if (byRef.ContainsKey(num2) || byRef.ContainsKey(num3))
				{
					matched++;
				}
				if (shown++ < limit)
				{
					List<int> value3;
					List<int> value4;
					yield return $"  ref \"{value2}\" hash {num2:x16} fnv {num3:x16} -> {(byRef.TryGetValue(num2, out value3) ? ("setups " + string.Join(",", value3)) : (byRef.TryGetValue(num3, out value4) ? ("setups(fnv) " + string.Join(",", value4)) : "no setup"))}";
				}
			}
			yield return $"NodeRefs matching a setup global ref: {matched}/{sector.NodeRefs.Count}";
			shown = 0;
			foreach (RedBaseClass persistentNode in sector.PersistentNodes)
			{
				if (shown++ >= limit)
				{
					break;
				}
				List<string> list4 = new List<string>();
				Dump(persistentNode, "  ", 3, list4, new HashSet<object>(ReferenceEqualityComparer.Instance));
				yield return "  persistent: " + string.Join(" | ", list4.Select((string l) => l.Trim()));
			}
			int num4 = sector.PersisentNodeIndex;
			if (num4 >= 0 && num4 < sector.VariantIndices.Count)
			{
				int num5 = sector.VariantIndices[num4];
				int num6 = ((num4 + 1 < sector.VariantIndices.Count) ? ((int)sector.VariantIndices[num4 + 1]) : setups.Count);
				IEnumerable<string> values = from index in Enumerable.Range(num5, Math.Max(0, num6 - num5))
					select sector.Nodes[setups[index].NodeIndex()].Chunk?.GetType().Name ?? "?" into t
					group t by t into g
					select $"{g.Key}={g.Count()}";
				yield return $"persistent range {num4}: setups {num5}..{num6 - 1}: {string.Join(", ", values)}";
			}
		}
	}

	public IEnumerable<string> DumpNodes(ulong sectorHash, string type, int limit = 3)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			int shown = 0;
			for (int i = 0; i < setups.Count; i++)
			{
				if (shown >= limit)
				{
					break;
				}
				worldNode node = sector.Nodes[setups[i].NodeIndex()].Chunk;
				if (node == null || node.GetType().Name != type)
				{
					continue;
				}
				string filter = Environment.GetEnvironmentVariable("NCWE_DUMP_FILTER");
				if (filter != null && filter.Length > 0 && !node.GetType().GetProperties().Any((PropertyInfo p) =>
				{
					try
					{
						return p.GetValue(node)?.ToString() == filter;
					}
					catch
					{
						return false;
					}
				}))
				{
					continue;
				}
				shown++;
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = setups[i];
				System.Numerics.Quaternion rotation = new System.Numerics.Quaternion(worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.I, worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.J, worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.K, worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.R);
				System.Numerics.Vector3 vector = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, rotation);
				System.Numerics.Vector3 vector2 = System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitZ, rotation);
				yield return $"--- {type} placement {i} scale ({worldCompiledNodeInstanceSetupInfo2.Scale.X:F2},{worldCompiledNodeInstanceSetupInfo2.Scale.Y:F2},{worldCompiledNodeInstanceSetupInfo2.Scale.Z:F2}) streaming {worldCompiledNodeInstanceSetupInfo2.StreamingDistance:F0} +Y->({vector.X:F2},{vector.Y:F2},{vector.Z:F2}) -Z->({vector2.X:F2},{vector2.Y:F2},{vector2.Z:F2}) pos ({worldCompiledNodeInstanceSetupInfo2.Transform.Position.X:F2},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y:F2},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z:F2}) id {worldCompiledNodeInstanceSetupInfo2.PlacementId():x16} quest {worldCompiledNodeInstanceSetupInfo2.GlobalRef():x16} uk {worldCompiledNodeInstanceSetupInfo2.ProxyRef():x16}";
				PropertyInfo[] properties = node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public);
				foreach (PropertyInfo propertyInfo in properties)
				{
					if (propertyInfo.GetIndexParameters().Length != 0)
					{
						continue;
					}
					object value;
					try
					{
						value = propertyInfo.GetValue(node);
					}
					catch
					{
						continue;
					}
					string text;
					if (value != null)
					{
						if (!(value is IRedRef { DepotPath: var depotPath } redRef))
						{
							if (!(value is CColor cColor))
							{
								if (!(value is HDRColor hDRColor))
								{
									RedBaseClass redBaseClass = value as RedBaseClass;
									text = ((redBaseClass == null) ? (value.ToString() ?? "") : (redBaseClass.GetType().Name + " {" + string.Join(", ", (from q in redBaseClass.GetType().GetProperties()
										where q.GetIndexParameters().Length == 0
										select q).Take(8).Select((PropertyInfo q) =>
									{
										try
										{
											return q.Name + "=" + q.GetValue(redBaseClass);
										}
										catch
										{
											return q.Name;
										}
									})) + "}"));
								}
								else
								{
									text = $"hdr({hDRColor.Red:F2},{hDRColor.Green:F2},{hDRColor.Blue:F2},{hDRColor.Alpha:F2})";
								}
							}
							else
							{
								text = $"rgba({cColor.Red},{cColor.Green},{cColor.Blue},{cColor.Alpha})";
							}
						}
						else
						{
							text = depotPath.GetResolvedText() ?? redRef.DepotPath.GetRedHash().ToString();
						}
					}
					else
					{
						text = "null";
					}
					string text2 = text;
					yield return "  " + propertyInfo.Name + " = " + text2;
				}
			}
		}
	}

	public IEnumerable<string> InspectDestructibles(ulong sectorHash, int limit = 3)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			int shown = 0;
			for (int i = 0; i < setups.Count; i++)
			{
				if (shown >= limit)
				{
					break;
				}
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = setups[i];
				worldNode chunk = sector.Nodes[worldCompiledNodeInstanceSetupInfo2.NodeIndex()].Chunk;
				if (chunk is worldInstancedDestructibleMeshNode node)
				{
					shown++;
					yield return $"node {worldCompiledNodeInstanceSetupInfo2.NodeIndex()} setup pos ({worldCompiledNodeInstanceSetupInfo2.Transform.Position.X:F1},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y:F1},{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z:F1}) scale ({worldCompiledNodeInstanceSetupInfo2.Scale.X:F2}) mesh {node.Mesh.DepotPath.GetResolvedText()} static {node.StaticMesh.DepotPath.GetResolvedText()}";
					yield return $"   instanceTransforms {node.InstanceTransforms.Count}: " + string.Join(" ", from t in node.InstanceTransforms.Take(3)
						select $"({t.Position.X:F1},{t.Position.Y:F1},{t.Position.Z:F1})");
				}
			}
		}
	}

	public entEntityTemplate? ReadEntityTemplate(ulong hash)
	{
		FileEntry fileEntry = EntryOrNull(hash);
		if (fileEntry == null)
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		CR2WFile file;
		return (new CR2WReader(input).ReadFile(out file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError) ? (file?.RootChunk as entEntityTemplate) : null;
	}

	public string? ReadNodeReference(SourceAnchor anchor)
	{
		FileEntry fileEntry = EntryOrNull(anchor.Sector.Hash);
		if (fileEntry == null)
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return null;
		}
		using (file)
		{
			if (!(file.RootChunk is worldStreamingSector worldStreamingSector2) || !(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2) || worldNodeDataBuffer2.Count != anchor.ExpectedNodes || anchor.PlacementIndex >= worldNodeDataBuffer2.Count)
			{
				return null;
			}
			ulong num = worldNodeDataBuffer2[anchor.PlacementIndex].GlobalRef();
			if (num == 0L)
			{
				return null;
			}
			foreach (NodeRef nodeRef in worldStreamingSector2.NodeRefs)
			{
				if ((ulong)nodeRef == num)
				{
					string resolvedText = nodeRef.GetResolvedText();
					return (resolvedText != null && resolvedText.Length > 0) ? resolvedText : null;
				}
			}
			return null;
		}
	}

	public worldNode ReadTemplateNode(SourceAnchor anchor)
	{
		FileEntry entry = EntryOrNull(anchor.Sector.Hash) ?? throw new FileNotFoundException("Template sector is not installed: " + anchor.Sector.Path);
		using MemoryStream input = ExtractEntry(entry, default);
		CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || !(file?.RootChunk is worldStreamingSector worldStreamingSector2))
		{
			throw new InvalidDataException("Template sector could not be read: " + anchor.Sector.Path);
		}
		if (!(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2) || worldNodeDataBuffer2.Count != anchor.ExpectedNodes || anchor.PlacementIndex >= worldNodeDataBuffer2.Count || worldNodeDataBuffer2[anchor.PlacementIndex].NodeIndex() != anchor.NodeIndex)
		{
			throw new InvalidDataException("Template placement guards changed: " + anchor.ObjectId);
		}
		worldNode? worldNode2 = worldStreamingSector2.Nodes[anchor.NodeIndex].Chunk ?? throw new InvalidDataException("Template node is empty: " + anchor.ObjectId);
		if (worldNode2.GetType().Name != anchor.NodeType)
		{
			throw new InvalidDataException("Template node type changed: " + anchor.ObjectId);
		}
		return CookedNodes.Uncook(worldNode2, worldNodeDataBuffer2[anchor.PlacementIndex]);
	}

	public EntityVisual? ResolveEntity(ulong template, string appearance)
	{
		if (template != 0L)
		{
			return _entityVisuals.GetOrAdd((template, appearance ?? ""), ((ulong, string) key) => new Lazy<EntityVisual>(() => Resolve(key.Item1, key.Item2))).Value;
		}
		return null;
	}

	private EntityVisual? Resolve(ulong templateHash, string appearance)
	{
		try
		{
			TemplateInfo template = TemplateOf(templateHash);
			if ((object)template == null)
			{
				return null;
			}
			bool flag = (((appearance != null && appearance.Length == 0) || appearance == "default") ? true : false);
			string requested = (flag ? template.DefaultAppearance : appearance);
			(string, ulong, string) tuple = template.Appearances.FirstOrDefault(((string Name, ulong App, string AppName) a) => a.Name == requested);
			if (tuple.Item1 == null)
			{
				tuple = template.Appearances.FirstOrDefault(((string Name, ulong App, string AppName) a) => a.Name == template.DefaultAppearance);
			}
			if (tuple.Item1 == null && template.Appearances.Length != 0)
			{
				tuple = template.Appearances[0];
			}
			List<ComponentInfo> list = new List<ComponentInfo>(template.Components);
			ComponentInfo[] value;
			if (tuple.Item2 != 0L)
			{
				Dictionary<string, ComponentInfo[]> dictionary = AppearanceComponents(tuple.Item2);
				if (dictionary != null)
				{
					if (dictionary.TryGetValue(tuple.Item3, out value))
					{
						goto IL_011b;
					}
					if (dictionary.Count == 1)
					{
						ComponentInfo[] array = dictionary.Values.First();
						if ((value = array) != null)
						{
							goto IL_011b;
						}
					}
				}
			}
			goto IL_0123;
			IL_011b:
			list.AddRange(value);
			goto IL_0123;
			IL_0123:
			return new EntityVisual(Compose(list, RigBones), tuple.Item1 ?? requested, ImmutableCollectionsMarshal.AsImmutableArray(template.Appearances.Select(((string Name, ulong App, string AppName) a) => a.Name).ToArray()), template.EntityClass, template.Door);
		}
		catch (Exception ex)
		{
			EntityErrors.Enqueue($"{templateHash:x16}/{appearance}: {ex.GetType().Name}: {ex.Message} {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
			return null;
		}
	}

	private static ImmutableArray<EntityPart> Compose(List<ComponentInfo> components, Func<ulong, Dictionary<string, PlacementTransform?>?>? rigs = null)
	{
		Dictionary<string, ComponentInfo> byName = new Dictionary<string, ComponentInfo>(StringComparer.Ordinal);
		foreach (ComponentInfo component in components)
		{
			byName.TryAdd(component.Name, component);
		}
		return ImmutableCollectionsMarshal.AsImmutableArray((from c in components.Where((ComponentInfo c) => (object)c.Mesh != null && !Hidden(c, 0)).Take(96)
			select new EntityPart(c.Mesh, World(c, 0))
			{
				Moving = OnPlatform(c, 0)
			}).ToArray());
		PlacementTransform? BonePose(ComponentInfo c, ComponentInfo slotComponent)
		{
			string slot = c.Slot;
			if (slot != null)
			{
				string text = slotComponent.Slots?.GetValueOrDefault(slot);
				if (text != null)
				{
					string parent = slotComponent.Parent;
					if (parent != null && byName.TryGetValue(parent, out ComponentInfo value) && value.Rig != 0L)
					{
						Dictionary<string, PlacementTransform?> dictionary = rigs?.Invoke(value.Rig);
						if (dictionary != null && dictionary.TryGetValue(text, out var value2))
						{
							return value2 ?? Unknown;
						}
					}
				}
			}
			return null;
		}
		bool Hidden(ComponentInfo c, int depth)
		{
			string parent = c.Parent;
			if (parent != null && parent.Length > 0 && depth < 16 && byName.TryGetValue(parent, out ComponentInfo value) && (object)value != c)
			{
				if (!(BonePose(c, value) == Unknown))
				{
					return Hidden(value, depth + 1);
				}
				return true;
			}
			return false;
		}
		bool OnPlatform(ComponentInfo c, int depth)
		{
			if (!c.Platform)
			{
				string parent = c.Parent;
				if (parent != null && parent.Length > 0 && depth < 16 && byName.TryGetValue(parent, out ComponentInfo value) && (object)value != c)
				{
					return OnPlatform(value, depth + 1);
				}
				return false;
			}
			return true;
		}
		PlacementTransform World(ComponentInfo c, int depth)
		{
			string parent = c.Parent;
			if (parent == null || parent.Length <= 0 || depth >= 16 || !byName.TryGetValue(parent, out ComponentInfo value) || (object)value == c)
			{
				return c.Local;
			}
			PlacementTransform placementTransform = World(value, depth + 1);
			PlacementTransform? placementTransform2 = BonePose(c, value);
			if (placementTransform2.HasValue)
			{
				PlacementTransform valueOrDefault = placementTransform2.GetValueOrDefault();
				placementTransform = placementTransform.Apply(valueOrDefault);
			}
			return placementTransform.Apply(c.Local);
		}
	}

	private TemplateInfo? TemplateOf(ulong hash)
	{
		return _entityTemplates.GetOrAdd(hash, (ulong h) => new Lazy<TemplateInfo>(() =>
		{
			FileEntry fileEntry = EntryOrNull(h);
			if (fileEntry == null)
			{
				return (TemplateInfo?)null;
			}
			using MemoryStream input = ExtractEntry(fileEntry, default);
			using CR2WReader cR2WReader = new CR2WReader(input);
			if (cR2WReader.ReadFile(out CR2WFile file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null)
			{
				using (file)
				{
					if (!(file.RootChunk is entEntityTemplate { Entity: var entity } entEntityTemplate2))
					{
						return (TemplateInfo?)null;
					}
					entEntity entEntity2 = entity?.Chunk;
					ComponentInfo[] components = (entEntityTemplate2.Components ?? new CArray<entIComponent>()).Select((entIComponent c) => Component(c)).OfType<ComponentInfo>().ToArray();
					DoorSettings doorSettings = ((entEntity2 is FakeDoor) ? new DoorSettings
					{
						Decorative = true,
						DoorType = "NONE"
					} : ((!(entEntity2 is Door entity2)) ? null : ApplyEntity(new DoorSettings(), entity2)));
					DoorSettings doorSettings2 = doorSettings;
					if ((object)doorSettings2 != null && !doorSettings2.Decorative && entEntityTemplate2.Components.OfType<DoorController>().FirstOrDefault()?.PersistentState.Chunk is DoorControllerPS doorControllerPS)
					{
						doorSettings2 = ApplySetup(doorSettings2, doorControllerPS.DoorProperties);
					}
					(string, ulong, string)[] appearances = (from a in (entEntityTemplate2.Appearances ?? new CArray<entTemplateAppearance>()).OfType<entTemplateAppearance>()
						select (a.Name.ToString() ?? "", a.AppearanceResource.DepotPath.GetRedHash(), a.AppearanceName.ToString() ?? "")).ToArray();
					return new TemplateInfo(entEntity2?.GetType().Name ?? "", doorSettings2, entEntityTemplate2.DefaultAppearance.ToString() ?? "", appearances, components);
				}
			}
			return (TemplateInfo?)null;
		})).Value;
	}

	private Dictionary<string, ComponentInfo[]>? AppearanceComponents(ulong hash)
	{
		return _appearanceResources.GetOrAdd(hash, (ulong h) => new Lazy<Dictionary<string, ComponentInfo[]>>(() =>
		{
			FileEntry fileEntry = EntryOrNull(h);
			if (fileEntry == null)
			{
				return (Dictionary<string, ComponentInfo[]>?)null;
			}
			using MemoryStream input = ExtractEntry(fileEntry, default);
			using CR2WReader cR2WReader = new CR2WReader(input);
			if (cR2WReader.ReadFile(out CR2WFile file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null)
			{
				using (file)
				{
					if (!(file.RootChunk is appearanceAppearanceResource appearanceAppearanceResource2))
					{
						return (Dictionary<string, ComponentInfo[]>?)null;
					}
					Dictionary<string, ComponentInfo[]> dictionary = new Dictionary<string, ComponentInfo[]>(StringComparer.Ordinal);
					foreach (appearanceAppearanceDefinition item in (appearanceAppearanceResource2.Appearances ?? new CArray<CHandle<appearanceAppearanceDefinition>>()).Select((CHandle<appearanceAppearanceDefinition> a) => a.Chunk).OfType<appearanceAppearanceDefinition>())
					{
						dictionary.TryAdd(item.Name.ToString() ?? "", (item.Components ?? new CArray<entIComponent>()).Select((entIComponent c) => Component(c)).OfType<ComponentInfo>().ToArray());
					}
					return dictionary;
				}
			}
			return (Dictionary<string, ComponentInfo[]>?)null;
		})).Value;
	}

	private ComponentInfo? Component(IRedType? value)
	{
		if (!(value is entIPlacedComponent { LocalTransform: var localTransform } entIPlacedComponent2))
		{
			return null;
		}
		WolvenKit.RED4.Types.Quaternion quaternion = localTransform?.Orientation;
		PlacementTransform placementTransform = new PlacementTransform(new System.Numerics.Vector3(Fixed(localTransform?.Position?.X), Fixed(localTransform?.Position?.Y), Fixed(localTransform?.Position?.Z)), (quaternion == null) ? System.Numerics.Quaternion.Identity : Normalize(new System.Numerics.Quaternion(quaternion.I, quaternion.J, quaternion.K, quaternion.R)), System.Numerics.Vector3.One);
		string parent = (entIPlacedComponent2.ParentTransform?.Chunk)?.BindName.ToString();
		object obj;
		if (entIPlacedComponent2.ParentTransform?.Chunk is entHardTransformBinding { SlotName: var slotName })
		{
			string text = slotName.ToString();
			if (text != null && text.Length > 0 && text != "None")
			{
				obj = text;
				goto IL_0151;
			}
		}
		obj = null;
		goto IL_0151;
		IL_0151:
		string slot = (string)obj;
		MeshReference mesh = null;
		if (!(value is entMeshComponent entMeshComponent2))
		{
			if (!(value is entSkinnedMeshComponent entSkinnedMeshComponent2))
			{
				if (value is entPhysicalDestructionComponent entPhysicalDestructionComponent2)
				{
					mesh = MeshRef(entPhysicalDestructionComponent2.Mesh.DepotPath, entPhysicalDestructionComponent2.MeshAppearance.ToString());
				}
			}
			else
			{
				mesh = MeshRef(entSkinnedMeshComponent2.Mesh.DepotPath, entSkinnedMeshComponent2.MeshAppearance.ToString());
			}
		}
		else
		{
			mesh = MeshRef(entMeshComponent2.Mesh.DepotPath, entMeshComponent2.MeshAppearance.ToString());
			System.Numerics.Vector3 scale = ((entMeshComponent2.VisualScale == null) ? System.Numerics.Vector3.One : new System.Numerics.Vector3(entMeshComponent2.VisualScale.X, entMeshComponent2.VisualScale.Y, entMeshComponent2.VisualScale.Z));
			if (scale.X > 0f && scale.Y > 0f && scale.Z > 0f)
			{
				placementTransform = placementTransform with
				{
					Scale = scale
				};
			}
		}
		return new ComponentInfo(entIPlacedComponent2.Name.ToString() ?? "", mesh, placementTransform, parent, value is gameMovingPlatform)
		{
			Slot = slot,
			Slots = ((value is entSlotComponent { Slots: var slots }) ? (from x in slots.Where((entSlot x) =>
				{
					string text2 = x.BoneName.ToString();
					return text2 != null && text2.Length > 0 && text2 != "None";
				})
				group x by x.SlotName.ToString() ?? "").ToDictionary((IGrouping<string, entSlot> g) => g.Key, (IGrouping<string, entSlot> g) => g.First().BoneName.ToString(), StringComparer.Ordinal) : null),
			Rig = ((value is entAnimatedComponent { Rig: { DepotPath: var depotPath } }) ? depotPath.GetRedHash() : 0),
			Skinned = (value is entSkinnedMeshComponent),
			Enabled = (!(value is entSkinnedMeshComponent entSkinnedMeshComponent3) || (bool)entSkinnedMeshComponent3.IsEnabled),
			ChunkMask = ((value is entSkinnedMeshComponent entSkinnedMeshComponent4) ? ((ulong)entSkinnedMeshComponent4.ChunkMask) : ulong.MaxValue)
		};
		static float Fixed(FixedPoint? p)
		{
			if (p != null)
			{
				return (float)(int)p.Bits / 131072f;
			}
			return 0f;
		}
	}

	private Dictionary<string, PlacementTransform?>? RigBones(ulong hash)
	{
		return _rigBones.GetOrAdd(hash, (ulong h) => new Lazy<Dictionary<string, PlacementTransform?>>(() =>
		{
			FileEntry fileEntry = EntryOrNull(h);
			if (fileEntry == null)
			{
				return (Dictionary<string, PlacementTransform?>?)null;
			}
			using MemoryStream input = ExtractEntry(fileEntry, default);
			using CR2WReader cR2WReader = new CR2WReader(input);
			if (cR2WReader.ReadFile(out CR2WFile file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null)
			{
				using (file)
				{
					if (!(file.RootChunk is animRig animRig2) || animRig2.BoneNames.Count != animRig2.BoneTransforms.Count)
					{
						return (Dictionary<string, PlacementTransform?>?)null;
					}
					int count = animRig2.BoneNames.Count;
					System.Numerics.Vector3[] array = new System.Numerics.Vector3[count];
					System.Numerics.Quaternion[] array2 = new System.Numerics.Quaternion[count];
					Dictionary<string, PlacementTransform?> dictionary = new Dictionary<string, PlacementTransform?>(StringComparer.Ordinal);
					for (int i = 0; i < count; i++)
					{
						QsTransform qsTransform = animRig2.BoneTransforms[i];
						System.Numerics.Quaternion quaternion = Normalize(new System.Numerics.Quaternion(qsTransform.Rotation.I, qsTransform.Rotation.J, qsTransform.Rotation.K, qsTransform.Rotation.R));
						System.Numerics.Vector3 vector = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(qsTransform.Translation.X, qsTransform.Translation.Y, qsTransform.Translation.Z), quaternion);
						int num = ((i < animRig2.BoneParentIndexes.Count) ? ((short)animRig2.BoneParentIndexes[i]) : (-1));
						if (num >= 0 && num < i)
						{
							array[i] = array[num] + System.Numerics.Vector3.Transform(vector, array2[num]);
							array2[i] = array2[num] * quaternion;
						}
						else
						{
							array[i] = vector;
							array2[i] = quaternion;
						}
						System.Numerics.Vector3 vector2 = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX, array2[i]);
						float angle = MathF.Atan2(vector2.Y, vector2.X);
						bool flag = num <= 0;
						dictionary.TryAdd(animRig2.BoneNames[i].ToString() ?? "", flag ? new PlacementTransform?(new PlacementTransform(array[i], System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, angle), System.Numerics.Vector3.One)) : ((PlacementTransform?)null));
					}
					return dictionary;
				}
			}
			return (Dictionary<string, PlacementTransform?>?)null;
		})).Value;
	}

	private MeshReference? MeshRef(ResourcePath path, string? appearance)
	{
		ulong redHash = path.GetRedHash();
		if (redHash != 0L)
		{
			FileEntry fileEntry = EntryOrNull(redHash);
			if (fileEntry != null)
			{
				ulong hash = redHash;
				string path2 = path.GetResolvedText() ?? fileEntry.FileName;
				bool flag = ((appearance == null || (appearance != null && appearance.Length == 0) || appearance == "None") ? true : false);
				return new MeshReference(hash, path2, flag ? "default" : appearance);
			}
		}
		return null;
	}

	public async Task<MeshAsset> ReadEntityMeshAsync(ulong template, string appearance, bool surfaced, int surfaceSize = 512, CancellationToken cancellation = default(CancellationToken))
	{
		(MeshAsset, PlacementTransform, string)[] sources = (await Task.WhenAll(((await Task.Run(() => ResolveEntity(template, appearance), cancellation).ConfigureAwait(continueOnCapturedContext: false)) ?? throw new FileNotFoundException("The entity template could not be read.")).Parts.Select(async (EntityPart part) =>
		{
			_ = 1;
			try
			{
				MeshAsset meshAsset = ((!surfaced) ? (await ReadMeshConcurrentAsync(part.Mesh.Hash, cancellation, 100663296L, 134217728L).ConfigureAwait(continueOnCapturedContext: false)) : (await ReadSurfacedMeshAsync(part.Mesh.Hash, surfaceSize, cancellation, part.Mesh.Appearance).ConfigureAwait(continueOnCapturedContext: false)));
				MeshAsset item = meshAsset;
				return (item, part.Local, part.Mesh.Appearance);
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				return ((MeshAsset Mesh, PlacementTransform Local, string Appearance)?)null;
			}
		}).ToArray()).ConfigureAwait(continueOnCapturedContext: false)).OfType<(MeshAsset, PlacementTransform, string)>().ToArray();
		return MeshMerge.Merge(Find(template)?.Path ?? template.ToString(), sources);
	}

	private static System.Numerics.Quaternion Normalize(System.Numerics.Quaternion q)
	{
		if (!(q.LengthSquared() < 1E-08f))
		{
			return System.Numerics.Quaternion.Normalize(q);
		}
		return System.Numerics.Quaternion.Identity;
	}

	internal static DoorSettings ApplyEntity(DoorSettings door, Door entity)
	{
		DoorSettings doorSettings = door with { };
		string text = entity.DoorOpeningType.ToString();
		doorSettings.Opening = ((text != null && text.Length > 0 && DoorSettings.Openings.Contains(text)) ? text : door.Opening);
		doorSettings.CloseDelay = (((float)entity.AutomaticCloseDelay >= 0f) ? ((float)entity.AutomaticCloseDelay) : door.CloseDelay);
		return doorSettings;
	}

	internal static DoorSettings ApplySetup(DoorSettings door, DoorSetup? setup)
	{
		if (setup == null)
		{
			return door;
		}
		string text = setup.DoorType.ToString();
		string text2 = setup.InitialDoorState.ToString();
		return door with
		{
			DoorType = (DoorSettings.Types.Contains(text) ? text : door.DoorType),
			InitialState = (DoorSettings.States.Contains(text2) ? text2 : door.InitialState),
			ClosesAutomatically = setup.AutomaticallyClosesItself,
			OpeningSpeed = (((float)setup.OpeningSpeed > 0f) ? ((float)setup.OpeningSpeed) : door.OpeningSpeed),
			PlayerCanToggleLock = setup.CanPlayerToggleLockState
		};
	}

	public static DoorSettings ApplyInstanceData(DoorSettings door, worldEntityNode node)
	{
		if (door.Decorative || !(node.InstanceData?.Chunk?.Buffer?.Data is RedPackage redPackage))
		{
			return door;
		}
		foreach (RedBaseClass chunk2 in redPackage.Chunks)
		{
			if (chunk2 is DoorController { PersistentState: { Chunk: DoorControllerPS chunk } })
			{
				door = ApplySetup(door, chunk.DoorProperties);
			}
			else if (chunk2 is Door entity)
			{
				door = ApplyEntity(door, entity);
			}
		}
		return door;
	}

	public PuppetModelSource? CharacterPuppet(string path, string appearance)
	{
		TemplateInfo template = TemplateOf(FNV1A64HashAlgorithm.HashString(path));
		if ((object)template == null)
		{
			return null;
		}
		bool flag = (((appearance != null && appearance.Length == 0) || appearance == "default") ? true : false);
		string requested = (flag ? template.DefaultAppearance : appearance);
		(string, ulong, string) tuple = template.Appearances.FirstOrDefault(((string Name, ulong App, string AppName) a) => a.Name == requested);
		if (tuple.Item1 == null)
		{
			tuple = template.Appearances.FirstOrDefault(((string Name, ulong App, string AppName) a) => a.Name == template.DefaultAppearance);
		}
		if (tuple.Item1 == null && template.Appearances.Length != 0)
		{
			tuple = template.Appearances[0];
		}
		List<ComponentInfo> list = new List<ComponentInfo>(template.Components);
		if (tuple.Item2 != 0L)
		{
			Dictionary<string, ComponentInfo[]> dictionary = AppearanceComponents(tuple.Item2);
			if (dictionary != null && (dictionary.TryGetValue(tuple.Item3, out var value) || (dictionary.Count == 1 && (value = dictionary.Values.First()) != null)))
			{
				list.AddRange(value);
			}
		}
		string[] array = (from text in (from c in list
				where c.Rig != 0
				select Find(c.Rig)?.Path).OfType<string>().Distinct(StringComparer.Ordinal)
			orderby (!text.EndsWith("_base.rig", StringComparison.Ordinal)) ? 1 : 0
			select text).ToArray();
		PuppetMeshSource[] array2 = list.Where((ComponentInfo c) => c.Skinned && c.Enabled && c.ChunkMask != 0L && (object)c.Mesh != null).Select((ComponentInfo c) =>
		{
			string path2 = c.Mesh.Path;
			System.Numerics.Vector4 color = ((path2.Contains("\\base_bodies\\", StringComparison.Ordinal) || path2.Contains("\\head\\", StringComparison.Ordinal)) ? new System.Numerics.Vector4(0.55f, 0.69f, 0.73f, 1f) : new System.Numerics.Vector4(0.23f, 0.36f, 0.43f, 1f));
			return new PuppetMeshSource(path2, color)
			{
				ChunkMask = c.ChunkMask
			};
		}).ToArray();
		if (array.Length == 0 || array2.Length == 0)
		{
			return null;
		}
		return new PuppetModelSource(tuple.Item1 ?? requested, array, array2);
	}

	public IReadOnlyList<(string Resource, ulong Hash, bool Present, bool Embedded, System.Numerics.Vector3 Position, int Stances)> FoliageResources(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream input = ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		List<(string, ulong, bool, bool, System.Numerics.Vector3, int)> list = new List<(string, ulong, bool, bool, System.Numerics.Vector3, int)>();
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			if (!(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
			{
				return list;
			}
			HashSet<ulong> hashSet = (from e in file.EmbeddedFiles
				where e.Content is worldFoliageCompiledResource
				select e.FileName.GetRedHash()).ToHashSet();
			foreach (worldCompiledNodeInstanceSetupInfo item in worldNodeDataBuffer2)
			{
				if (worldStreamingSector2.Nodes[item.NodeIndex()].Chunk is worldFoliageNode { FoliageResource: { DepotPath: var depotPath } } worldFoliageNode2)
				{
					ulong redHash = depotPath.GetRedHash();
					list.Add((worldFoliageNode2.FoliageResource.DepotPath.GetResolvedText() ?? redHash.ToString(), redHash, EntryOrNull(redHash) != null, hashSet.Contains(redHash), new System.Numerics.Vector3(item.Transform.Position.X, item.Transform.Position.Y, item.Transform.Position.Z), (int)(uint)worldFoliageNode2.PopulationSpanInfo.StancesCount));
				}
			}
		}
		return list;
	}

	public IReadOnlyList<(string Mesh, System.Numerics.Vector3 Position, int Plants, float Streaming)> FoliageNodes(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream input = ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		List<(string, System.Numerics.Vector3, int, float)> list = new List<(string, System.Numerics.Vector3, int, float)>();
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			if (!(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
			{
				return list;
			}
			foreach (worldCompiledNodeInstanceSetupInfo item in worldNodeDataBuffer2)
			{
				if (worldStreamingSector2.Nodes[item.NodeIndex()].Chunk is worldFoliageNode worldFoliageNode2)
				{
					list.Add((Path.GetFileNameWithoutExtension(worldFoliageNode2.Mesh.DepotPath.GetResolvedText() ?? "?"), new System.Numerics.Vector3(item.Transform.Position.X, item.Transform.Position.Y, item.Transform.Position.Z), (int)(uint)worldFoliageNode2.PopulationSpanInfo.StancesCount, worldFoliageNode2.StreamingDistance));
				}
			}
		}
		return list;
	}

	public IReadOnlyList<(ulong Hash, string Name, string Archive, uint Size)> UnnamedEntries()
	{
		return (from e in _entries.Values
			where !e.FileName.Contains('\\')
			orderby e.Size descending
			select (Key: e.Key, FileName: e.FileName, Path.GetFileName(e.Archive.ArchiveAbsolutePath), Size: e.Size)).ToArray();
	}

	public IEnumerable<string> EmbeddedResources(ulong hash)
	{
		FileEntry fileEntry = EntryOrNull(hash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(fileEntry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			yield return $"{fileEntry.FileName}: root {file.RootChunk.GetType().Name}, {file.EmbeddedFiles.Count} embedded";
			foreach (ICR2WEmbeddedFile embeddedFile in file.EmbeddedFiles)
			{
				yield return $"  {embeddedFile.FileName.GetResolvedText() ?? "?"} #{embeddedFile.FileName.GetRedHash():x16} {embeddedFile.Content?.GetType().Name ?? "null"} indexed={EntryOrNull(embeddedFile.FileName.GetRedHash()) != null}" + ((embeddedFile.Content is worldFoliageCompiledResource worldFoliageCompiledResource2) ? $" version {worldFoliageCompiledResource2.Version} populations {worldFoliageCompiledResource2.PopulationCount} buckets {worldFoliageCompiledResource2.BucketCount} buffer {((worldFoliageCompiledResource2.DataBuffer.Buffer.Data is FoliageBuffer foliageBuffer) ? $"FoliageBuffer {foliageBuffer.Populations.Count}/{foliageBuffer.Buckets.Count}" : (worldFoliageCompiledResource2.DataBuffer.Buffer.Data?.GetType().Name ?? $"raw {worldFoliageCompiledResource2.DataBuffer.Buffer.GetBytes().Length} bytes"))}" : "");
			}
		}
	}

	public string RootTypeOf(ulong hash)
	{
		FileEntry fileEntry = EntryOrNull(hash);
		if (fileEntry == null)
		{
			return "(missing)";
		}
		try
		{
			using MemoryStream input = ExtractEntry(fileEntry, default);
			using CR2WReader cR2WReader = new CR2WReader(input);
			cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
			CR2WFile file;
			return (cR2WReader.ReadFile(out file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null) ? Dispose(file) : "(unreadable)";
		}
		catch (Exception ex)
		{
			return "(" + ex.GetType().Name + ")";
		}
		static string Dispose(CR2WFile cR2WFile)
		{
			using (cR2WFile)
			{
				return cR2WFile.RootChunk.GetType().Name;
			}
		}
	}

	public IEnumerable<string> InspectFoliage(ulong sectorHash, int limit = 3)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			int shown = 0;
			for (int i = 0; i < setups.Count; i++)
			{
				if (shown >= limit)
				{
					break;
				}
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = setups[i];
				worldNode chunk = sector.Nodes[worldCompiledNodeInstanceSetupInfo2.NodeIndex()].Chunk;
				if (!(chunk is worldFoliageNode node))
				{
					continue;
				}
				shown++;
				worldFoliagePopulationSpanInfo span = node.PopulationSpanInfo;
				yield return $"node {worldCompiledNodeInstanceSetupInfo2.NodeIndex()} setup ({worldCompiledNodeInstanceSetupInfo2.Transform.Position.X:F1};{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y:F1};{worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z:F1}) mesh {node.Mesh.DepotPath.GetResolvedText()} stances {span.StancesBegin}+{span.StancesCount} resource {node.FoliageResource.DepotPath.GetResolvedText()}";
				FileEntry fileEntry = EntryOrNull(node.FoliageResource.DepotPath.GetRedHash());
				if (fileEntry == null)
				{
					yield return "   resource missing";
					continue;
				}
				using MemoryStream rdata = ExtractEntry(fileEntry, default);
				using (CR2WReader rreader = new CR2WReader(rdata))
				{
					if (rreader.ReadFile(out CR2WFile file2) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file2 == null)
					{
						yield return "   unreadable";
						goto end_IL_036f;
					}
					using (file2)
					{
						worldFoliageCompiledResource worldFoliageCompiledResource2 = (worldFoliageCompiledResource)file2.RootChunk;
						IParseableBuffer data2 = worldFoliageCompiledResource2.DataBuffer.Buffer.Data;
						if (!(data2 is FoliageBuffer buffer))
						{
							yield return "   buffer type " + (worldFoliageCompiledResource2.DataBuffer.Buffer.Data?.GetType().Name ?? "null");
							continue;
						}
						yield return $"   populations {buffer.Populations.Count} buckets {buffer.Buckets.Count}";
						foreach (Foliage_Class1 item in buffer.Populations.Skip((int)(uint)span.StancesBegin).Take(3))
						{
							yield return $"   stance ({item.Position.X:F1};{item.Position.Y:F1};{item.Position.Z:F1}) scale {item.Scale:F2} rot ({item.Rotation.X:F2};{item.Rotation.Y:F2};{item.Rotation.Z:F2};{item.Rotation.W:F2})";
						}
					}
					goto end_IL_0356;
					end_IL_036f:;
				}
				end_IL_0356:;
			}
		}
	}

	internal FoliageStance[]? FoliageStances(ulong hash)
	{
		if (hash != 0L)
		{
			return _foliage.GetOrAdd(hash, (ulong h) =>
			{
				try
				{
					return ReadFoliagePopulation(h)?.Stances;
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
				{
					return (FoliageStance[]?)null;
				}
			});
		}
		return null;
	}

	internal Func<ulong, FoliageStance[]?> FoliageOf(CR2WFile sector)
	{
		Dictionary<ulong, FoliageStance[]?> carried = null;
		return (ulong hash) =>
		{
			FoliageStance[] array = FoliageStances(hash);
			if (array != null)
			{
				return array;
			}
			if (hash == 0L)
			{
				return (FoliageStance[]?)null;
			}
			if (carried == null)
			{
				carried = new Dictionary<ulong, FoliageStance[]>();
			}
			if (!carried.TryGetValue(hash, out FoliageStance[] value))
			{
				value = (carried[hash] = FoliagePopulation.Carried(sector, hash)?.Stances);
			}
			return value;
		};
	}

	internal FoliagePopulation? ReadFoliagePopulation(ulong hash)
	{
		FileEntry fileEntry = EntryOrNull(hash);
		if (fileEntry == null)
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return null;
		}
		using (file)
		{
			return FoliagePopulation.Of(file.RootChunk);
		}
	}

	internal ulong FoliageTemplate(ulong preferred)
	{
		if (preferred != 0L && EntryOrNull(preferred) != null)
		{
			return preferred;
		}
		return _entries.Values.Where((FileEntry e) => e.Extension.Equals(".cfoliage", StringComparison.OrdinalIgnoreCase)).OrderBy((FileEntry e) => e.FileName, StringComparer.Ordinal).FirstOrDefault()?.Key ?? 0;
	}

	public GameArchiveIndex(string gameDirectory, bool includeExpansion = false)
	{
		GameDirectory = Path.GetFullPath(gameDirectory);
		IncludeExpansion = includeExpansion;
	}

	public async Task BuildAsync(IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken))
	{
		await _worker.WaitAsync(cancellation);
		try
		{
			await Task.Run(() =>
			{
				if (_archives.Count != 0)
				{
					throw new InvalidOperationException("Archive index is already initialized.");
				}
				OodleBootstrap.LoadFromGame(GameDirectory);
				progress?.Report("Loading resource path dictionary...");
				HashService hashService = new HashService();
				List<string> list = (from p in Directory.EnumerateFiles(Path.Combine(GameDirectory, "archive", "pc", "content"), "*.archive")
					where Path.GetFileName(p).StartsWith("basegame_", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p).StartsWith("memoryresident", StringComparison.OrdinalIgnoreCase)
					orderby (!Path.GetFileName(p).StartsWith("memoryresident", StringComparison.OrdinalIgnoreCase)) ? 1 : 0
					select p).ThenBy((string p) => p, StringComparer.OrdinalIgnoreCase).ToList();
				string path = Path.Combine(GameDirectory, "archive", "pc", "ep1");
				if (IncludeExpansion && Directory.Exists(path))
				{
					list.InsertRange(0, Directory.EnumerateFiles(path, "ep1_*.archive").Order(StringComparer.OrdinalIgnoreCase));
					ExpansionIndexed = true;
				}
				foreach (string item in list)
				{
					cancellation.ThrowIfCancellationRequested();
					progress?.Report("Indexing " + Path.GetFileName(item) + "...");
					WolvenKit.RED4.Archive.IO.EFileReadErrorCodes eFileReadErrorCodes = new ArchiveReader().ReadArchive(item, hashService, out Archive ar);
					if (eFileReadErrorCodes != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError)
					{
						ar?.Dispose();
						throw new InvalidDataException($"Archive read failed: {item}: {eFileReadErrorCodes}");
					}
					_archives.Add(ar);
					foreach (FileEntry item2 in ar.Files.Values.OfType<FileEntry>())
					{
						_entries.TryAdd(item2.Key, item2);
					}
				}
				Meshes = (from e in _entries.Values
					where e.Extension.Equals(".mesh", StringComparison.OrdinalIgnoreCase)
					select new ArchiveResource(e.Key, e.FileName, Path.GetFileName(e.Archive.ArchiveAbsolutePath), e.Size)).OrderBy((ArchiveResource e) => e.Path, StringComparer.Ordinal).ToArray();
				Sectors = ResourcesOfType(".streamingsector");
				Blocks = ResourcesOfType(".streamingblock");
				Worlds = ResourcesOfType(".streamingworld");
				progress?.Report($"Ready: {Meshes.Length:N0} meshes in {_archives.Count} archives{(ExpansionIndexed ? " (with Phantom Liberty)" : "")}.");
			}, cancellation);
		}
		finally
		{
			_worker.Release();
		}
	}

	private ArchiveResource[] ResourcesOfType(string extension)
	{
		return (from e in _entries.Values
			where e.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase)
			select new ArchiveResource(e.Key, e.FileName, Path.GetFileName(e.Archive.ArchiveAbsolutePath), e.Size)).OrderBy((ArchiveResource e) => e.Path, StringComparer.Ordinal).ToArray();
	}

	public ArchiveResource? MeshByFileName(string fileName)
	{
		if (_meshesByName == null)
		{
			_meshesByName = Meshes.GroupBy((ArchiveResource m) => Path.GetFileName(m.Path), StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, ArchiveResource> g) => g.Key, (IGrouping<string, ArchiveResource> g) => g.OrderBy((ArchiveResource m) => (!m.Path.Contains("\\base_proxy\\", StringComparison.OrdinalIgnoreCase)) ? 1 : 0).First(), StringComparer.OrdinalIgnoreCase);
		}
		return _meshesByName.GetValueOrDefault(fileName);
	}

	public ArchiveResource? BendedTemplate(string fileName)
	{
		string text = Path.GetFileNameWithoutExtension(fileName);
		while (true)
		{
			ArchiveResource archiveResource = MeshByFileName(text + ".mesh");
			if ((object)archiveResource != null)
			{
				return archiveResource;
			}
			ArchiveResource archiveResource2 = MeshByFileName(text + "_mproxy.mesh");
			if ((object)archiveResource2 != null)
			{
				return archiveResource2;
			}
			ArchiveResource archiveResource3 = MeshByNameKey(NameKey(text));
			if ((object)archiveResource3 != null)
			{
				return archiveResource3;
			}
			ArchiveResource archiveResource4 = MeshByNameKey(NameKey(text + "_mproxy"));
			if ((object)archiveResource4 != null)
			{
				return archiveResource4;
			}
			int num = text.LastIndexOf('_');
			if (num <= 0 || text.Substring(0, num).Count((char ch) => ch == '_') < 1)
			{
				break;
			}
			text = text.Substring(0, num);
		}
		Match match = Regex.Match(Path.GetFileNameWithoutExtension(fileName), "^(.+?_)\\d+m(?:_|$)");
		if (!match.Success)
		{
			return null;
		}
		string prefix = NameKey(match.Groups[1].Value);
		MeshByNameKey(string.Empty);
		KeyValuePair<string, ArchiveResource>[] source = _meshesByKey.Where((KeyValuePair<string, ArchiveResource> e) => e.Key.StartsWith(prefix, StringComparison.Ordinal) && Regex.IsMatch(e.Key.Substring(prefix.Length), "^\\d+m")).ToArray();
		return (from e in source.Where((KeyValuePair<string, ArchiveResource> e) => Regex.IsMatch(e.Key.Substring(prefix.Length), "^\\d+m(mproxy)?$")).Concat(source.OrderBy((KeyValuePair<string, ArchiveResource> e) => e.Key.Length))
			orderby e.Key.Length
			select e.Value).FirstOrDefault();
	}

	private ArchiveResource? MeshByNameKey(string key)
	{
		MeshByFileName(string.Empty);
		if (_meshesByKey == null)
		{
			_meshesByKey = _meshesByName.GroupBy((KeyValuePair<string, ArchiveResource> e) => NameKey(Path.GetFileNameWithoutExtension(e.Key)), StringComparer.Ordinal).ToDictionary((IGrouping<string, KeyValuePair<string, ArchiveResource>> g) => g.Key, (IGrouping<string, KeyValuePair<string, ArchiveResource>> g) => g.OrderBy((KeyValuePair<string, ArchiveResource> e) => (!e.Value.Path.Contains("\\base_proxy\\", StringComparison.OrdinalIgnoreCase)) ? 1 : 0).First().Value, StringComparer.Ordinal);
		}
		if (key.Length != 0)
		{
			return _meshesByKey.GetValueOrDefault(key);
		}
		return null;
	}

	public static string NameKey(string name)
	{
		return new string(Regex.Replace(name.ToLowerInvariant(), "(?<=\\d)x(?=\\d)", "").Where(char.IsAsciiLetterOrDigit).ToArray());
	}

	internal FileEntry? EntryOrNull(ulong hash)
	{
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			return null;
		}
		return value;
	}

	public ArchiveResource? Find(ulong hash)
	{
		ArchiveResource archiveResource;
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			archiveResource = Custom?.Find(hash);
			if ((object)archiveResource == null)
			{
				return Decals?.Find(hash);
			}
		}
		else
		{
			archiveResource = new ArchiveResource(value.Key, value.FileName, Path.GetFileName(value.Archive.ArchiveAbsolutePath), value.Size);
		}
		return archiveResource;
	}

	public bool IsCustom(ulong hash)
	{
		if (!_entries.ContainsKey(hash))
		{
			return Custom?.Has(hash) ?? false;
		}
		return false;
	}

	public async Task<MeshAsset> LoadMeshAsync(ulong hash, CancellationToken cancellation = default(CancellationToken), long maximumCpuBytes = long.MaxValue, long maximumSourceBytes = 268435456L, bool allowSkinned = false)
	{
		await _worker.WaitAsync(cancellation);
		try
		{
			return await Task.Run(() => LoadMesh(hash, cancellation, maximumCpuBytes, maximumSourceBytes, allowSkinned), cancellation);
		}
		finally
		{
			_worker.Release();
		}
	}

	public async Task<ReferenceComparison> CompareWithWolvenKitAsync(ulong hash, MeshAsset actual, CancellationToken cancellation = default(CancellationToken))
	{
		await _worker.WaitAsync(cancellation);
		try
		{
			return await Task.Run(() =>
			{
				FileEntry entry = _entries[hash];
				using MemoryStream memoryStream = ExtractEntry(entry, cancellation);
				if (Convert.ToHexString(SHA256.HashData(memoryStream.GetBuffer().AsSpan(0, checked((int)memoryStream.Length)))) != actual.SourceHash)
				{
					throw new InvalidDataException("Source changed during reference validation.");
				}
				memoryStream.Position = 0L;
				using CR2WReader cR2WReader = new CR2WReader(memoryStream);
				if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
				{
					throw new InvalidDataException("Reference CR2W parse failed.");
				}
				using (file)
				{
					ModelRoot modelRoot = MeshTools.GetModel(file, lodFilter: false, includeRig: false, ulong.MaxValue) ?? throw new InvalidDataException("Reference glTF export failed.");
					if (modelRoot.LogicalMeshes.Count != actual.Parts.Length)
					{
						throw new InvalidDataException("Reference submesh count differs.");
					}
					List<System.Numerics.Vector3> list = new List<System.Numerics.Vector3>();
					float num = 0f;
					int num2 = 0;
					for (int i = 0; i < actual.Parts.Length; i++)
					{
						cancellation.ThrowIfCancellationRequested();
						MeshPart meshPart = actual.Parts[i];
						MeshPrimitive meshPrimitive = modelRoot.LogicalMeshes[i].Primitives.Single();
						IList<System.Numerics.Vector3> list2 = meshPrimitive.GetVertexAccessor("POSITION").AsVector3Array();
						IntegerArray integerArray = meshPrimitive.GetIndexAccessor().AsIndicesArray();
						if (list2.Count != meshPart.Vertices.Length || integerArray.Count != meshPart.Indices.Length)
						{
							throw new InvalidDataException("Reference geometry counts differ.");
						}
						for (int j = 0; j < list2.Count; j++)
						{
							num = Math.Max(num, System.Numerics.Vector3.Distance(list2[j], meshPart.Vertices[j].Position));
						}
						for (int k = 0; k < integerArray.Count; k += 3)
						{
							if (integerArray[k] != meshPart.Indices[k + 1] || integerArray[k + 1] != meshPart.Indices[k] || integerArray[k + 2] != meshPart.Indices[k + 2])
							{
								throw new InvalidDataException("Reference triangle topology differs.");
							}
						}
						list.AddRange(list2);
						num2 += integerArray.Count / 3;
					}
					NCWE.Core.Bounds3 bounds = NCWE.Core.Bounds3.From(list);
					float num3 = Math.Max(System.Numerics.Vector3.Distance(bounds.Min, actual.Bounds.Min), System.Numerics.Vector3.Distance(bounds.Max, actual.Bounds.Max));
					if (num > 1E-05f || num3 > 1E-05f)
					{
						throw new InvalidDataException("Reference coordinates or bounds differ.");
					}
					if (modelRoot.LogicalNodes.Any((Node n) => n.LocalMatrix != Matrix4x4.Identity))
					{
						throw new InvalidDataException("Unexpected reference node transform.");
					}
					return new ReferenceComparison("WolvenKit 9.0.1 GetModel / glTF", actual.Parts.Length, list.Count, num2, num, num3, TopologyMatches: true);
				}
			}, cancellation);
		}
		finally
		{
			_worker.Release();
		}
	}

	public Task<MeshAsset> ReadSurfacedMeshAsync(ulong hash, int size = 1024, CancellationToken cancellation = default(CancellationToken), string appearance = "default")
	{
		return Task.Run(() => LoadMesh(hash, cancellation, 268435456L, 268435456L, allowSkinned: true, Math.Clamp(size, 64, 4096), appearance), cancellation);
	}

	public Task<MeshAsset> ReadMeshConcurrentAsync(ulong hash, CancellationToken cancellation = default(CancellationToken), long maximumCpuBytes = long.MaxValue, long maximumSourceBytes = 268435456L)
	{
		return Task.Run(() => LoadMesh(hash, cancellation, maximumCpuBytes, maximumSourceBytes, allowSkinned: true), cancellation);
	}

	private MemoryMappedFile Mapping(Archive archive)
	{
		return _mappings.GetOrAdd(archive, (Archive a) => new Lazy<MemoryMappedFile>(() => MemoryMappedFile.CreateFromFile(new FileStream(a.ArchiveAbsolutePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess), null, 0L, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false))).Value;
	}

	internal MemoryStream ExtractEntry(FileEntry entry, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		MemoryStream memoryStream = new MemoryStream(checked((int)Math.Max(0u, entry.Size)));
		long timestamp = Stopwatch.GetTimestamp();
		Archive archive = (Archive)entry.Archive;
		archive.CopyFileToStream(memoryStream, entry.Key, decompressBuffers: false, Mapping(archive));
		Interlocked.Add(ref _extractTicks, Stopwatch.GetTimestamp() - timestamp);
		memoryStream.Position = 0L;
		return memoryStream;
	}

	public (int Same, int Different, string? FirstDifference) CompareExtraction(IEnumerable<ulong> hashes)
	{
		int num = 0;
		int num2 = 0;
		string text = null;
		foreach (ulong hash in hashes)
		{
			FileEntry fileEntry = _entries[hash];
			using MemoryStream memoryStream = new MemoryStream();
			lock (_extractGate)
			{
				try
				{
					fileEntry.Extract(memoryStream);
				}
				finally
				{
					((Archive)fileEntry.Archive).ReleaseFileHandle();
				}
			}
			bool[] array = new bool[2] { false, true };
			foreach (bool flag in array)
			{
				using MemoryStream memoryStream2 = new MemoryStream();
				((Archive)fileEntry.Archive).CopyFileToStream(memoryStream2, hash, flag, Mapping((Archive)fileEntry.Archive));
				bool flag2 = memoryStream2.Length == memoryStream.Length && ((ReadOnlySpan<byte>)memoryStream2.GetBuffer().AsSpan(0, (int)memoryStream2.Length)).SequenceEqual((ReadOnlySpan<byte>)memoryStream.GetBuffer().AsSpan(0, (int)memoryStream.Length));
				if (!flag)
				{
					if (flag2)
					{
						num++;
						continue;
					}
					num2++;
					if (text == null)
					{
						text = $"{fileEntry.FileName} decompress=false ref={memoryStream.Length} mapped={memoryStream2.Length}";
					}
				}
				else if (flag2 && text == null)
				{
					text = fileEntry.FileName + " also equal with decompress=true";
				}
			}
		}
		return (Same: num, Different: num2, FirstDifference: text);
	}

	private MeshAsset LoadMesh(ulong hash, CancellationToken cancellation, long maximumCpuBytes, long maximumSourceBytes, bool allowSkinned = false, int surfaces = 0, string appearance = "default")
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			ICustomMeshSource? custom = Custom;
			if (custom == null || !custom.Has(hash))
			{
				throw new FileNotFoundException($"Unknown resource hash: {hash}");
			}
			return Custom.LoadMesh(hash, surfaces, cancellation, CustomOneSided);
		}
		if (value.Size > maximumSourceBytes)
		{
			throw new NotSupportedException("Mesh exceeds the configured source resource budget.");
		}
		using MemoryStream memoryStream = ExtractEntry(value, cancellation);
		string sourceHash = Convert.ToHexString(SHA256.HashData(memoryStream.GetBuffer().AsSpan(0, checked((int)memoryStream.Length))));
		memoryStream.Position = 0L;
		using CR2WReader cR2WReader = new CR2WReader(memoryStream);
		WolvenKit.RED4.Archive.IO.EFileReadErrorCodes eFileReadErrorCodes = cR2WReader.ReadFile(out CR2WFile file);
		if (eFileReadErrorCodes != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException($"CR2W read failed: {eFileReadErrorCodes}");
		}
		using (file)
		{
			if (!(file.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk } } cMesh))
			{
				if (file.RootChunk is CMesh mesh)
				{
					MeshAsset meshAsset = OccluderAsMesh(mesh, value.FileName, sourceHash, Path.GetFileName(value.Archive.ArchiveAbsolutePath), stopwatch.Elapsed.TotalMilliseconds);
					if ((object)meshAsset != null)
					{
						return meshAsset;
					}
				}
				throw new NotSupportedException("Resource has no supported static mesh render buffer.");
			}
			MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(chunk, cMesh);
			if (!allowSkinned && meshesinfo.weightCounts.Any((uint w) => w != 0))
			{
				throw new NotSupportedException("Skinned meshes are outside the static-mesh viewer's support.");
			}
			checked
			{
				if (meshesinfo.vertCounts.Sum((uint v) => unchecked((long)v) * 24L) + meshesinfo.indCounts.Sum((uint v) => unchecked((long)v) * 4L) > maximumCpuBytes)
				{
					throw new NotSupportedException("Decoded mesh exceeds the configured CPU/GPU asset budget.");
				}
			}
			using MemoryStream gfs = new MemoryStream(chunk.RenderBuffer.Buffer.GetBytes());
			List<RawMeshContainer> list = MeshTools.ContainRawMesh(gfs, meshesinfo, lodFilter: false, ulong.MaxValue);
			List<MeshPart> list2 = new List<MeshPart>();
			List<int> list3 = new List<int>();
			bool[] array = ChunkOneSided(cMesh, chunk);
			for (int num = 0; num < list.Count; num++)
			{
				RawMeshContainer rawMeshContainer = list[num];
				cancellation.ThrowIfCancellationRequested();
				System.Numerics.Vector3[] positions = rawMeshContainer.positions;
				if (positions == null || positions.Length <= 0)
				{
					continue;
				}
				uint[] indices = rawMeshContainer.indices;
				if (indices != null && indices.Length > 0)
				{
					list3.Add(num);
					System.Numerics.Vector3[] array2 = ((rawMeshContainer.normals?.Length == rawMeshContainer.positions.Length) ? rawMeshContainer.normals : RecalculateNormals(rawMeshContainer.positions, rawMeshContainer.indices));
					MeshVertex[] array3 = GeometryArrays.Allocate<MeshVertex>(rawMeshContainer.positions.Length);
					bool flag = IsTerrain(value.FileName);
					for (int num2 = 0; num2 < array3.Length; num2++)
					{
						System.Numerics.Vector3 vector = SafeNormal(array2[num2]);
						array3[num2] = new MeshVertex(rawMeshContainer.positions[num2], (flag && vector.Y < 0f) ? (-vector) : vector);
					}
					uint[] array4 = GeometryArrays.Allocate<uint>(rawMeshContainer.indices.Length);
					rawMeshContainer.indices.AsSpan().CopyTo(array4);
					MeshPart meshPart = new MeshPart(rawMeshContainer.name ?? $"Submesh {list2.Count}", rawMeshContainer.lod, array3, array4)
					{
						Uv = ((surfaces > 0 && rawMeshContainer.texCoords0?.Length == rawMeshContainer.positions.Length) ? rawMeshContainer.texCoords0.Select((System.Numerics.Vector2 t) => new System.Numerics.Vector2(t.X, 1f - t.Y)).ToArray() : null),
						OneSided = (num < array.Length && array[num])
					};
					meshPart.Validate();
					list2.Add(meshPart);
				}
			}
			if (list2.Count == 0)
			{
				throw new NotSupportedException("Mesh contains no drawable static triangles.");
			}
			return new MeshAsset(value.FileName, sourceHash, list2.ToArray(), MeshBounds(list2), Path.GetFileName(value.Archive.ArchiveAbsolutePath), stopwatch.Elapsed.TotalMilliseconds)
			{
				AppearanceColors = (IsTerrain(value.FileName) ? TerrainColors(list2.Count) : (IsJunctionProxy(value.FileName) ? JunctionColors(list2.Count) : AppearanceColors(cMesh, list3, list.Count, value.FileName))),
				PartTextures = ((surfaces > 0) ? BakeSurfaces(cMesh, list3, surfaces, cancellation, appearance) : null),
				ObjectType = (byte)(IsTerrain(value.FileName) ? Enums.ERenderObjectType.ROT_Terrain : ((Enums.ERenderObjectType)cMesh.ObjectType))
			};
		}
	}

	private static bool IsJunctionProxy(string? path)
	{
		if (path != null && path.Contains("\\road_meshes\\i_roadintersection", StringComparison.OrdinalIgnoreCase))
		{
			return path.EndsWith("\\prx.mesh", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static Dictionary<string, System.Numerics.Vector4[]> JunctionColors(int parts)
	{
		return new Dictionary<string, System.Numerics.Vector4[]> { ["default"] = Enumerable.Repeat(new System.Numerics.Vector4(0.11f, 0.11f, 0.12f, 1f), parts).ToArray() };
	}

	private static bool IsTerrain(string? path)
	{
		return path?.Contains("\\_global\\terrain\\", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	private static Dictionary<string, System.Numerics.Vector4[]> TerrainColors(int parts)
	{
		return new Dictionary<string, System.Numerics.Vector4[]> { ["default"] = Enumerable.Repeat(new System.Numerics.Vector4(0.34f, 0.27f, 0.19f, 1f), parts).ToArray() };
	}

	private Dictionary<string, System.Numerics.Vector4[]>? AppearanceColors(CMesh mesh, List<int> kept, int rawCount, string? meshPath)
	{
		try
		{
			Dictionary<string, System.Numerics.Vector4> dictionary = new Dictionary<string, System.Numerics.Vector4>(StringComparer.Ordinal);
			foreach (CMeshMaterialEntry materialEntry in mesh.MaterialEntries)
			{
				string text = materialEntry.Name.ToString() ?? "";
				int num = (ushort)materialEntry.Index;
				CMaterialInstance cMaterialInstance = (materialEntry.IsLocalInstance ? (((num < mesh.LocalMaterialBuffer.Materials.Count) ? mesh.LocalMaterialBuffer.Materials[num] : ((num < mesh.LocalMaterialInstances.Count) ? mesh.LocalMaterialInstances[num].Chunk : null)) as CMaterialInstance) : null);
				System.Numerics.Vector3? vector;
				if ((bool)materialEntry.IsLocalInstance)
				{
					vector = Colors.ForInstance(cMaterialInstance);
				}
				else
				{
					vector = ((num < mesh.ExternalMaterials.Count) ? Colors.External(mesh.ExternalMaterials[num].DepotPath.GetRedHash()) : ((System.Numerics.Vector3?)null));
				}
				System.Numerics.Vector3? vector2 = vector;
				if (!vector2.HasValue)
				{
					vector = MaterialColors.GuessFromNames(text, cMaterialInstance?.BaseMaterial.DepotPath.GetResolvedText() ?? ((!materialEntry.IsLocalInstance && num < mesh.ExternalMaterials.Count) ? mesh.ExternalMaterials[num].DepotPath.GetResolvedText() : null), meshPath);
				}
				System.Numerics.Vector4 value;
				if (vector.HasValue)
				{
					System.Numerics.Vector3 valueOrDefault = vector.GetValueOrDefault();
					value = new System.Numerics.Vector4(valueOrDefault, 1f);
				}
				else
				{
					value = default;
				}
				dictionary[text] = value;
			}
			Dictionary<string, System.Numerics.Vector4[]> dictionary2 = new Dictionary<string, System.Numerics.Vector4[]>(StringComparer.Ordinal);
			foreach (meshMeshAppearance item in mesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>())
			{
				if (item.ChunkMaterials.Count >= rawCount)
				{
					System.Numerics.Vector4[] array = new System.Numerics.Vector4[kept.Count];
					for (int num2 = 0; num2 < kept.Count; num2++)
					{
						array[num2] = dictionary.GetValueOrDefault(item.ChunkMaterials[kept[num2]].ToString() ?? "");
					}
					dictionary2.TryAdd(item.Name.ToString() ?? "default", array);
				}
			}
			return (dictionary2.Count == 0) ? null : dictionary2;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
		{
			return null;
		}
	}

	private static NCWE.Core.Bounds3 MeshBounds(List<MeshPart> parts)
	{
		System.Numerics.Vector3 vector = new System.Numerics.Vector3(float.PositiveInfinity);
		System.Numerics.Vector3 vector2 = new System.Numerics.Vector3(float.NegativeInfinity);
		foreach (MeshPart part in parts)
		{
			MeshVertex[] vertices = part.Vertices;
			for (int i = 0; i < vertices.Length; i++)
			{
				MeshVertex meshVertex = vertices[i];
				vector = System.Numerics.Vector3.Min(vector, meshVertex.Position);
				vector2 = System.Numerics.Vector3.Max(vector2, meshVertex.Position);
			}
		}
		return new NCWE.Core.Bounds3(vector, vector2);
	}

	private static System.Numerics.Vector3 SafeNormal(System.Numerics.Vector3 v)
	{
		if (!float.IsFinite(v.LengthSquared()) || !(v.LengthSquared() > 1E-10f))
		{
			return System.Numerics.Vector3.UnitY;
		}
		return System.Numerics.Vector3.Normalize(v);
	}

	private static System.Numerics.Vector3[] RecalculateNormals(System.Numerics.Vector3[] positions, uint[] indices)
	{
		System.Numerics.Vector3[] array = new System.Numerics.Vector3[positions.Length];
		for (int i = 0; i + 2 < indices.Length; i += 3)
		{
			uint num = indices[i];
			uint num2 = indices[i + 1];
			uint num3 = indices[i + 2];
			if (num >= positions.Length || num2 >= positions.Length || num3 >= positions.Length)
			{
				throw new InvalidDataException("Invalid mesh index.");
			}
			System.Numerics.Vector3 vector = System.Numerics.Vector3.Cross(positions[num2] - positions[num], positions[num3] - positions[num]);
			array[num] += vector;
			array[num2] += vector;
			array[num3] += vector;
		}
		return array;
	}

	public void Dispose()
	{
		foreach (Lazy<MemoryMappedFile> value in _mappings.Values)
		{
			if (value.IsValueCreated)
			{
				value.Value.Dispose();
			}
		}
		_mappings.Clear();
		foreach (Archive archive in _archives)
		{
			archive.Dispose();
		}
		_archives.Clear();
		_entries.Clear();
		Meshes = Array.Empty<ArchiveResource>();
		Sectors = Array.Empty<ArchiveResource>();
		Blocks = Array.Empty<ArchiveResource>();
		Worlds = Array.Empty<ArchiveResource>();
		_worker.Dispose();
	}

	public FxSystem? ReadParticleSystem(string depotPath)
	{
		if (!VfxPaths.IsCustom(depotPath))
		{
			return _fx.GetOrAdd("p|" + depotPath, (string _) =>
			{
				try
				{
					using CR2WFile cR2WFile = ReadFile(depotPath);
					return (cR2WFile?.RootChunk is CParticleSystem system) ? ParticleReader.ReadSystem(system, depotPath, ReadMaterialInstance) : null;
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is InvalidCastException || ex is ArgumentException || ex is NullReferenceException) ? true : false)
				{
					return (object?)null;
				}
			}) as FxSystem;
		}
		return Vfx?.ReadParticleSystem(depotPath);
	}

	public FxEffect? ReadEffect(string depotPath)
	{
		if (!VfxPaths.IsCustom(depotPath))
		{
			return _fx.GetOrAdd("e|" + depotPath, (string _) =>
			{
				try
				{
					using CR2WFile cR2WFile = ReadFile(depotPath);
					return (cR2WFile?.RootChunk is worldEffect effect) ? ParticleReader.ReadEffect(effect, depotPath) : null;
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is InvalidCastException || ex is ArgumentException || ex is NullReferenceException) ? true : false)
				{
					return (object?)null;
				}
			}) as FxEffect;
		}
		return Vfx?.ReadEffect(depotPath);
	}

	private CMaterialInstance? ReadMaterialInstance(string depotPath)
	{
		try
		{
			using CR2WFile cR2WFile = ReadFile(depotPath);
			return cR2WFile?.RootChunk as CMaterialInstance;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IOException) ? true : false)
		{
			return null;
		}
	}

	public IReadOnlyList<SlotInfo> MeshSlots(ulong meshHash, string? appearance = null)
	{
		CustomMeshInfo customMeshInfo = CustomInfo(meshHash);
		if ((object)customMeshInfo != null)
		{
			List<SlotInfo> list = new List<SlotInfo>();
			list.AddRange(customMeshInfo.Materials.Select((CustomMaterial m, int i) => new SlotInfo(CustomMeshCooker.SlotName(m, i), (m.Kind == CustomMaterialKind.Game) ? (m.GameMaterial ?? "") : m.Kind.ToString(), Local: true, 1)));
			return new _003C_003Ez__ReadOnlyList<SlotInfo>(list);
		}
		MeshMaterials meshMaterials = DescribeMaterials(meshHash);
		MeshAppearanceInfo look = meshMaterials.Appearances.FirstOrDefault((MeshAppearanceInfo a) => a.Name == (appearance ?? "default")) ?? meshMaterials.Appearances.FirstOrDefault((MeshAppearanceInfo a) => a.Name == "default") ?? meshMaterials.Appearances.FirstOrDefault();
		List<SlotInfo> list2 = new List<SlotInfo>();
		list2.AddRange(meshMaterials.Slots.Select((MaterialSlot s) => new SlotInfo(s.Name, s.Reference ?? s.BaseMaterial ?? "", s.Local, look?.ChunkMaterials.Count((string c) => c == s.Name) ?? 0)));
		return new _003C_003Ez__ReadOnlyList<SlotInfo>(list2);
	}

	private CustomMeshInfo? CustomInfo(ulong meshHash)
	{
		if (_entries.ContainsKey(meshHash) || !(Custom is CustomMeshLibrary customMeshLibrary))
		{
			return null;
		}
		return customMeshLibrary.ByHash(meshHash);
	}

	public Task<IReadOnlyList<MeshMaterialInfo>> ReadSlotMaterialsAsync(ulong meshHash, string? appearance, CancellationToken cancellation = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			IReadOnlyList<MeshMaterialInfo> result = Array.Empty<MeshMaterialInfo>();
			if (!_entries.TryGetValue(meshHash, out FileEntry value))
			{
				return result;
			}
			using MemoryStream input = ExtractEntry(value, cancellation);
			using CR2WReader cR2WReader = new CR2WReader(input);
			cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
			if (cR2WReader.ReadFile(out CR2WFile file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null)
			{
				using (file)
				{
					if (!(file.RootChunk is CMesh { Appearances: var appearances } cMesh))
					{
						return result;
					}
					meshMeshAppearance[] source = appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>().ToArray();
					List<string> source2 = (source.FirstOrDefault((meshMeshAppearance a) => a.Name.ToString() == (appearance ?? "default")) ?? source.FirstOrDefault((meshMeshAppearance a) => a.Name.ToString() == "default") ?? source.FirstOrDefault())?.ChunkMaterials.Select((CName c) => c.ToString() ?? "").ToList() ?? new List<string>();
					List<MeshMaterialInfo> list = new List<MeshMaterialInfo>();
					foreach (string name in (from e in cMesh.MaterialEntries
						select e.Name.ToString() ?? "" into n
						where n.Length > 0
						select n).Distinct(StringComparer.Ordinal))
					{
						cancellation.ThrowIfCancellationRequested();
						SurfaceMaterial material = null;
						string template = "";
						try
						{
							material = ViewedSlot(cMesh, name, meshHash, value.FileName, out template);
						}
						catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
						{
						}
						list.Add(new MeshMaterialInfo(name, material, template, Enumerable.Count(source2, (string c) => c == name)));
					}
					return list;
				}
			}
			return result;
		}, cancellation);
	}

	public IReadOnlyDictionary<string, string[]>? PartSlots(ulong meshHash)
	{
		return _partSlots.GetOrAdd(meshHash, (ulong hash) =>
		{
			CustomMeshInfo custom = CustomInfo(hash);
			if ((object)custom != null && Custom is CustomMeshLibrary customMeshLibrary)
			{
				CustomGeometry customGeometry = customMeshLibrary.Geometry(custom);
				return new Dictionary<string, string[]>(StringComparer.Ordinal) { ["default"] = customGeometry.Submeshes.Select((CustomSubmesh s) => CustomMeshCooker.SlotName((s.Material < custom.Materials.Length) ? custom.Materials[s.Material] : new CustomMaterial("Default"), Math.Clamp(s.Material, 0, Math.Max(0, custom.Materials.Length - 1)))).ToArray() };
			}
			if (!_entries.TryGetValue(hash, out FileEntry value))
			{
				return (IReadOnlyDictionary<string, string[]>?)null;
			}
			try
			{
				using MemoryStream input = ExtractEntry(value, default);
				using CR2WReader cR2WReader = new CR2WReader(input);
				cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
				if (cR2WReader.ReadFile(out CR2WFile file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null)
				{
					using (file)
					{
						if (file.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk } } cMesh)
						{
							MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(chunk, cMesh);
							using MemoryStream gfs = new MemoryStream(chunk.RenderBuffer.Buffer.GetBytes());
							List<RawMeshContainer> raw = MeshTools.ContainRawMesh(gfs, meshesinfo, lodFilter: false, ulong.MaxValue);
							int[] source = Enumerable.Range(0, raw.Count).Where((int r) =>
							{
								System.Numerics.Vector3[] positions = raw[r].positions;
								if (positions != null && positions.Length > 0)
								{
									uint[] indices = raw[r].indices;
									if (indices != null)
									{
										return indices.Length > 0;
									}
									return false;
								}
								return false;
							}).ToArray();
							Dictionary<string, string[]> dictionary = new Dictionary<string, string[]>(StringComparer.Ordinal);
							foreach (meshMeshAppearance appearance in cMesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>())
							{
								if (appearance.ChunkMaterials.Count >= raw.Count)
								{
									dictionary.TryAdd(appearance.Name.ToString() ?? "default", source.Select((int k) => appearance.ChunkMaterials[k].ToString() ?? "").ToArray());
								}
							}
							return dictionary;
						}
						return (IReadOnlyDictionary<string, string[]>?)null;
					}
				}
				return (IReadOnlyDictionary<string, string[]>?)null;
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException || ex is ArgumentException) ? true : false)
			{
				return (IReadOnlyDictionary<string, string[]>?)null;
			}
		});
	}

	public ImportedMaterial ImportSlotMaterial(ulong meshHash, string slot, bool editable = true)
	{
		string text = Find(meshHash)?.Path ?? meshHash.ToString("x16");
		CustomMeshInfo customMeshInfo = CustomInfo(meshHash);
		if ((object)customMeshInfo != null)
		{
			(CustomMaterial m, int i) tuple = customMeshInfo.Materials.Select((CustomMaterial m, int i) => (m: m, i: i)).FirstOrDefault(((CustomMaterial m, int i) x) => CustomMeshCooker.SlotName(x.m, x.i) == slot);
			if ((object)tuple.m == null)
			{
				throw new InvalidDataException($"No slot {slot} on {text}.");
			}
			if (tuple.m.TextureFiles().Any())
			{
				throw new InvalidDataException("This custom mesh's textures are in its own folder: edit its materials in Custom ▸ Materials, or remake the material in the bank.");
			}
			return new ImportedMaterial(tuple.m with
			{
				Name = slot
			}, text + " · " + slot, 0);
		}
		if (!_entries.TryGetValue(meshHash, out FileEntry value))
		{
			throw new FileNotFoundException("Unknown mesh: " + text);
		}
		using MemoryStream input = ExtractEntry(value, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException("Unreadable mesh: " + text);
		}
		using (file)
		{
			if (!(file.RootChunk is CMesh cMesh))
			{
				throw new InvalidDataException("Not a mesh: " + text);
			}
			CMeshMaterialEntry? cMeshMaterialEntry = cMesh.MaterialEntries.FirstOrDefault((CMeshMaterialEntry x) => x.Name.ToString() == slot) ?? throw new InvalidDataException($"No slot {slot} on {text}.");
			string source = text + " · " + slot;
			int num = (ushort)cMeshMaterialEntry.Index;
			if (!cMeshMaterialEntry.IsLocalInstance)
			{
				string resolvedText = ((num < cMesh.ExternalMaterials.Count) ? cMesh.ExternalMaterials[num].DepotPath : default(ResourcePath)).GetResolvedText();
				if (resolvedText == null || resolvedText.Length <= 0)
				{
					throw new InvalidDataException("Slot " + slot + " refers to a material the archives do not name.");
				}
				string path = resolvedText;
				ImportedMaterial importedMaterial = ImportMaterialFile(path, editable);
				return importedMaterial with
				{
					Material = importedMaterial.Material with
					{
						Name = slot
					},
					Source = source
				};
			}
			CMaterialInstance instance = (((num < cMesh.LocalMaterialBuffer.Materials.Count) ? cMesh.LocalMaterialBuffer.Materials[num] : ((num < cMesh.LocalMaterialInstances.Count) ? cMesh.LocalMaterialInstances[num].Chunk : ((num < cMesh.PreloadLocalMaterialInstances.Count) ? cMesh.PreloadLocalMaterialInstances[num].Chunk : null))) as CMaterialInstance) ?? throw new InvalidDataException("Slot " + slot + " has no material instance.");
			int skipped;
			return new ImportedMaterial(Instance(slot, instance, out skipped), source, skipped);
		}
	}

	public ImportedMaterial ImportMaterialFile(string path, bool editable = true)
	{
		string text = path.Trim().Replace('/', '\\');
		ulong num = FNV1A64HashAlgorithm.HashString(text);
		if (!_entries.ContainsKey(num))
		{
			throw new FileNotFoundException("Not in the game's archives: " + text);
		}
		string name = Path.GetFileNameWithoutExtension(text);
		if (!editable || !text.EndsWith(".mi", StringComparison.OrdinalIgnoreCase))
		{
			return new ImportedMaterial(new CustomMaterial(name)
			{
				Kind = CustomMaterialKind.Game,
				GameMaterial = text
			}, text, 0);
		}
		int skipped = 0;
		return new ImportedMaterial(WithResource(num, (CR2WFile f) => (!(f.RootChunk is CMaterialInstance instance)) ? null : Instance(name, instance, out skipped)) ?? throw new InvalidDataException("Not a material instance: " + text), text, skipped);
	}

	private static CustomMaterial Instance(string name, CMaterialInstance instance, out int skipped)
	{
		string resolvedText = instance.BaseMaterial.DepotPath.GetResolvedText();
		if (string.IsNullOrEmpty(resolvedText))
		{
			throw new InvalidDataException("This material's base material is not named in the archives.");
		}
		return new CustomMaterial(name)
		{
			Kind = CustomMaterialKind.Instance,
			BaseMaterial = resolvedText,
			Parameters = MaterialInstances.Parameters(instance, out skipped)
		};
	}

	public IEnumerable<string> MaterialFiles(string text, int limit = 60)
	{
		return (from p in _entries.Values.Select((FileEntry e) => e.FileName).OfType<string>()
			where (p.EndsWith(".mi", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".mt", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".remt", StringComparison.OrdinalIgnoreCase)) && p.Contains(text, StringComparison.OrdinalIgnoreCase)
			orderby p.Length
			select p).Take(limit);
	}

	public IReadOnlyList<MaterialParameter> BaseParameters(string path)
	{
		ulong hash = FNV1A64HashAlgorithm.HashString(path.Trim());
		List<MaterialParameter> result = new List<MaterialParameter>();
		try
		{
			WithResource(hash, (Func<CR2WFile, object?>)((CR2WFile file) =>
			{
				RedBaseClass rootChunk = file.RootChunk;
				if (!(rootChunk is CMaterialInstance))
				{
					if (rootChunk is CMaterialTemplate { Parameters: var parameters })
					{
						foreach (CHandle<CMaterialParameter> item in parameters.SelectMany((CArray<CHandle<CMaterialParameter>> group) => group))
						{
							CMaterialParameter chunk = item.Chunk;
							if (chunk != null)
							{
								MaterialParameter materialParameter = TemplateDefault(chunk);
								if ((object)materialParameter != null)
								{
									result.Add(materialParameter);
								}
							}
						}
					}
				}
				else
				{
					MaterialChain materialChain = ExternalChain(hash, 0);
					if ((object)materialChain != null)
					{
						foreach (var (name, value) in materialChain.Values.OrderBy((KeyValuePair<string, IRedType> p) => p.Key, StringComparer.Ordinal))
						{
							MaterialParameter materialParameter2 = MaterialInstances.Parameter(name, value);
							if ((object)materialParameter2 != null)
							{
								result.Add(materialParameter2);
							}
						}
						if (materialChain.Template.Length > 0)
						{
							result.AddRange(from p in BaseParameters(materialChain.Template)
								where result.All((MaterialParameter q) => q.Name != p.Name)
								select p);
						}
					}
				}
				return file;
			}));
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
		{
		}
		return result;
	}

	private static MaterialParameter? TemplateDefault(CMaterialParameter parameter)
	{
		string text = parameter.ParameterName.ToString() ?? "";
		if (text.Length == 0)
		{
			return null;
		}
		if (!(parameter is CMaterialParameterScalar cMaterialParameterScalar))
		{
			if (!(parameter is CMaterialParameterColor cMaterialParameterColor))
			{
				if (!(parameter is CMaterialParameterVector cMaterialParameterVector))
				{
					if (!(parameter is CMaterialParameterTexture cMaterialParameterTexture))
					{
						if (!(parameter is CMaterialParameterMultilayerSetup cMaterialParameterMultilayerSetup))
						{
							if (!(parameter is CMaterialParameterMultilayerMask cMaterialParameterMultilayerMask))
							{
								if (parameter is CMaterialParameterCube cMaterialParameterCube)
								{
									return new MaterialParameter(text, MaterialParameterType.Resource)
									{
										Text = (cMaterialParameterCube.Texture.DepotPath.GetResolvedText() ?? ""),
										ResourceType = "ITexture"
									};
								}
								return null;
							}
							return new MaterialParameter(text, MaterialParameterType.Resource)
							{
								Text = (cMaterialParameterMultilayerMask.Mask.DepotPath.GetResolvedText() ?? ""),
								ResourceType = "Multilayer_Mask"
							};
						}
						return new MaterialParameter(text, MaterialParameterType.Resource)
						{
							Text = (cMaterialParameterMultilayerSetup.Setup.DepotPath.GetResolvedText() ?? ""),
							ResourceType = "Multilayer_Setup"
						};
					}
					return new MaterialParameter(text, MaterialParameterType.Resource)
					{
						Text = (cMaterialParameterTexture.Texture.DepotPath.GetResolvedText() ?? ""),
						ResourceType = "ITexture"
					};
				}
				return new MaterialParameter(text, MaterialParameterType.Vector)
				{
					Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[4]
					{
						cMaterialParameterVector.Vector.X,
						cMaterialParameterVector.Vector.Y,
						cMaterialParameterVector.Vector.Z,
						cMaterialParameterVector.Vector.W
					})
				};
			}
			return new MaterialParameter(text, MaterialParameterType.Color)
			{
				Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[4]
				{
					(int)(byte)cMaterialParameterColor.Color.Red,
					(int)(byte)cMaterialParameterColor.Color.Green,
					(int)(byte)cMaterialParameterColor.Color.Blue,
					(int)(byte)cMaterialParameterColor.Color.Alpha
				})
			};
		}
		return new MaterialParameter(text, MaterialParameterType.Float)
		{
			Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[1] { cMaterialParameterScalar.Scalar })
		};
	}

	public SurfaceMaterial? MaterialSurface(CustomMaterial material, string key, Func<string, string, string> texture)
	{
		try
		{
			MaterialChain? materialChain;
			if (material.Kind == CustomMaterialKind.Game)
			{
				string gameMaterial = material.GameMaterial;
				if (gameMaterial != null)
				{
					materialChain = GameMaterialChain(gameMaterial);
					goto IL_002a;
				}
			}
			materialChain = Chain(MaterialInstances.Build(material, texture), 0);
			goto IL_002a;
			IL_002a:
			MaterialChain materialChain2 = materialChain;
			return ((object)materialChain2 == null) ? null : Classify(materialChain2, key);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException || ex is ArgumentException) ? true : false)
		{
			return null;
		}
	}

	private MaterialChain? GameMaterialChain(string path)
	{
		string text = path.Trim().Replace('/', '\\');
		ulong hash = FNV1A64HashAlgorithm.HashString(text);
		if (!text.EndsWith(".mi", StringComparison.OrdinalIgnoreCase))
		{
			return new MaterialChain(text.ToLowerInvariant(), new Dictionary<string, IRedType>());
		}
		return ExternalChain(hash, 0);
	}

	public byte[] MeshVariant(ulong meshHash, IReadOnlyDictionary<string, string> slots)
	{
		if (!_entries.TryGetValue(meshHash, out FileEntry value))
		{
			throw new FileNotFoundException("Not in the game's archives: " + meshHash.ToString("x16"));
		}
		using MemoryStream memoryStream = ExtractEntry(value, default);
		return MaterialVariants.Write(memoryStream.ToArray(), slots);
	}

	public EditableSource ReadEditableMesh(ulong hash, bool allLods = false, CancellationToken cancellation = default(CancellationToken))
	{
		Stream stream;
		string path;
		string fingerprint;
		if (_entries.TryGetValue(hash, out FileEntry value))
		{
			stream = ExtractEntry(value, cancellation);
			path = value.FileName ?? $"{hash}.mesh";
			fingerprint = Convert.ToHexString(value.SHA1Hash);
		}
		else
		{
			CookedFile cookedFile = CustomMeshFile(hash, cancellation);
			if ((object)cookedFile == null)
			{
				throw new FileNotFoundException("This mesh is neither in the game's archives nor in the custom mesh library.");
			}
			stream = new MemoryStream(cookedFile.Bytes);
			path = cookedFile.Path;
			fingerprint = Convert.ToHexString(SHA1.HashData(cookedFile.Bytes));
		}
		using (stream)
		{
			using CR2WReader cR2WReader = new CR2WReader(stream);
			if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
			{
				throw new InvalidDataException("The mesh could not be read.");
			}
			using (file)
			{
				if (!(file.RootChunk is CMesh cMesh))
				{
					throw new NotSupportedException("This resource is not a mesh.");
				}
				var (editableMesh, chunkCount, appearances, surfaceParts) = EditableMeshReader.Read(cMesh, allLods, cancellation);
				if (cMesh.RenderResourceBlob?.Chunk is rendRenderMeshBlob blob)
				{
					bool[] array = ChunkOneSided(cMesh, blob);
					foreach (EditablePart part in editableMesh.Parts)
					{
						part.OneSided = part.Chunk < array.Length && array[part.Chunk];
					}
				}
				editableMesh.ObjectType = (byte)(Enums.ERenderObjectType)cMesh.ObjectType;
				return new EditableSource(editableMesh, path, fingerprint, chunkCount, appearances, surfaceParts);
			}
		}
	}

	public CookedFile? CustomMeshFile(ulong hash, CancellationToken cancellation = default(CancellationToken))
	{
		if (IsCustom(hash))
		{
			ICustomMeshSource custom = Custom;
			if (custom != null)
			{
				string path = custom.Find(hash)?.Path;
				IReadOnlyList<CookedFile> source = custom.Cook(hash, this, null, cancellation);
				return source.FirstOrDefault((CookedFile f) => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)) ?? source.FirstOrDefault((CookedFile f) => f.Path.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase));
			}
		}
		return null;
	}

	public CR2WFile? ReadMeshFile(string depotPath)
	{
		CR2WFile cR2WFile = ReadFile(depotPath);
		if (cR2WFile != null)
		{
			return cR2WFile;
		}
		CookedFile cookedFile = CustomMeshFile(FNV1A64HashAlgorithm.HashString(depotPath));
		if ((object)cookedFile == null)
		{
			return null;
		}
		using MemoryStream input = new MemoryStream(cookedFile.Bytes);
		using CR2WReader cR2WReader = new CR2WReader(input);
		CR2WFile file;
		return (cR2WReader.ReadFile(out file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError) ? file : null;
	}

	public bool Contains(string depotPath)
	{
		if (!_entries.ContainsKey(FNV1A64HashAlgorithm.HashString(depotPath)))
		{
			return Vfx?.Has(depotPath) ?? false;
		}
		return true;
	}

	public byte[]? ReadBytes(string depotPath)
	{
		if (!_entries.TryGetValue(FNV1A64HashAlgorithm.HashString(depotPath), out FileEntry value))
		{
			return null;
		}
		using MemoryStream memoryStream = ExtractEntry(value, default);
		return memoryStream.ToArray();
	}

	public CR2WFile? ReadFile(string depotPath)
	{
		byte[] array = ReadBytes(depotPath);
		if (array == null)
		{
			return null;
		}
		using MemoryStream input = new MemoryStream(array);
		using CR2WReader cR2WReader = new CR2WReader(input);
		CR2WFile file;
		return (cR2WReader.ReadFile(out file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError) ? file : null;
	}

	public IEnumerable<string> PathsWithExtension(params string[] extensions)
	{
		return from e in _entries.Values.Where((FileEntry e) =>
			{
				if (extensions.Any((string x) => e.Extension.Equals(x, StringComparison.OrdinalIgnoreCase)))
				{
					string fileName = e.FileName;
					if (fileName != null)
					{
						return fileName.Length > 0;
					}
					return false;
				}
				return false;
			})
			select e.FileName;
	}

	public static (bool Clockwise, bool Counter) Windings(string cull, string frontWinding)
	{
		if (cull == "CULL_None")
		{
			return (Clockwise: true, Counter: true);
		}
		bool flag = frontWinding != "FRONTFACE_CCW";
		if (cull != "CULL_Front" != flag)
		{
			return (Clockwise: false, Counter: true);
		}
		return (Clockwise: true, Counter: false);
	}

	public static bool DrawsBothSides(IEnumerable<(string Stage, string Cull, string FrontWinding)> passes)
	{
		bool flag = false;
		foreach (var (item, cull, frontWinding) in passes)
		{
			if (ColorStages.Contains(item))
			{
				flag |= Windings(cull, frontWinding).Counter;
			}
		}
		return flag;
	}

	private bool TemplateTwoSided(string template)
	{
		if (template.Length != 0)
		{
			return _templateTwoSided.GetOrAdd(template, (string path) =>
			{
				try
				{
					List<(string, string, string)> list = WithResource(FNV1A64HashAlgorithm.HashString(path), (CR2WFile file) => (file.RootChunk is CMaterialTemplate { Techniques: var techniques }) ? (from p in techniques.SelectMany((MaterialTechnique technique) => technique.Passes)
						select (p.StagePassNameRegular.ToString() ?? "", p.RasterizerMode.CullMode.ToString(), p.RasterizerMode.FrontWinding.ToString())).ToList() : null);
					return list != null && DrawsBothSides(list);
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
				{
					return false;
				}
			});
		}
		return false;
	}

	private string SlotTemplate(CMesh mesh, string name)
	{
		CMeshMaterialEntry cMeshMaterialEntry = mesh.MaterialEntries.FirstOrDefault((CMeshMaterialEntry e) => e.Name.ToString() == name);
		if (cMeshMaterialEntry == null)
		{
			return "";
		}
		int num = (ushort)cMeshMaterialEntry.Index;
		if ((bool)cMeshMaterialEntry.IsLocalInstance)
		{
			CMaterialInstance instance = ((num < mesh.LocalMaterialBuffer.Materials.Count) ? mesh.LocalMaterialBuffer.Materials[num] : ((num < mesh.LocalMaterialInstances.Count) ? mesh.LocalMaterialInstances[num].Chunk : ((num < mesh.PreloadLocalMaterialInstances.Count) ? mesh.PreloadLocalMaterialInstances[num].Chunk : null))) as CMaterialInstance;
			return Chain(instance, 0)?.Template ?? "";
		}
		return ExternalChain((num < mesh.ExternalMaterials.Count) ? mesh.ExternalMaterials[num].DepotPath.GetRedHash() : 0, 0)?.Template ?? "";
	}

	internal bool CustomOneSided(CustomMaterial material)
	{
		if (material.DoubleSided)
		{
			return false;
		}
		try
		{
			string text;
			switch (material.Kind)
			{
			case CustomMaterialKind.Glass:
				text = "base\\materials\\glass.mt";
				break;
			case CustomMaterialKind.Game:
			{
				string gameMaterial = material.GameMaterial;
				if (gameMaterial != null && gameMaterial.Length > 0)
				{
					text = GameMaterialChain(gameMaterial)?.Template ?? "";
					break;
				}
				goto default;
			}
			case CustomMaterialKind.Instance:
			{
				string baseMaterial = material.BaseMaterial;
				if (baseMaterial != null && baseMaterial.Length > 0)
				{
					text = GameMaterialChain(baseMaterial)?.Template ?? "";
					break;
				}
				goto default;
			}
			default:
				text = "engine\\materials\\metal_base.remt";
				break;
			}
			string template = text;
			return !TemplateTwoSided(template);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException || ex is ArgumentException) ? true : false)
		{
			return true;
		}
	}

	internal bool[] ChunkOneSided(CMesh mesh, rendRenderMeshBlob blob)
	{
		CArray<rendChunk> renderChunkInfos = blob.Header.RenderChunkInfos;
		bool[] array = new bool[renderChunkInfos.Count];
		CArray<CName> cArray = mesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>().FirstOrDefault()?.ChunkMaterials;
		Dictionary<string, bool> dictionary = new Dictionary<string, bool>(StringComparer.Ordinal);
		for (int num = 0; num < array.Length; num++)
		{
			if (((Enums.EMeshChunkFlags)renderChunkInfos[num].RenderMask).HasFlag(Enums.EMeshChunkFlags.MCF_IsTwoSided))
			{
				continue;
			}
			string text = ((cArray != null && num < cArray.Count) ? (cArray[num].ToString() ?? "") : "");
			if (!dictionary.TryGetValue(text, out var value))
			{
				try
				{
					value = TemplateTwoSided(SlotTemplate(mesh, text));
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
				{
					value = false;
				}
				dictionary[text] = value;
			}
			array[num] = !value;
		}
		return array;
	}

	public IReadOnlyList<TerrainCollision> TerrainCollisions(ulong sectorHash)
	{
		FileEntry fileEntry = EntryOrNull(sectorHash);
		if (fileEntry == null)
		{
			return Array.Empty<TerrainCollision>();
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return Array.Empty<TerrainCollision>();
		}
		using (file)
		{
			if (!(file.RootChunk is worldStreamingSector worldStreamingSector2) || !(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
			{
				return Array.Empty<TerrainCollision>();
			}
			List<TerrainCollision> list = new List<TerrainCollision>();
			for (int i = 0; i < worldNodeDataBuffer2.Count; i++)
			{
				worldCompiledNodeInstanceSetupInfo setup = worldNodeDataBuffer2[i];
				if (setup.NodeIndex() < worldStreamingSector2.Nodes.Count && worldStreamingSector2.Nodes[setup.NodeIndex()].Chunk is worldTerrainCollisionNode worldTerrainCollisionNode2)
				{
					TerrainCollision terrainCollision = TerrainCollisionReader.FromNode(sectorHash, fileEntry.FileName ?? sectorHash.ToString("X16"), i, setup, worldTerrainCollisionNode2);
					if ((object)terrainCollision != null)
					{
						list.Add(terrainCollision with
						{
							ExpectedNodes = worldNodeDataBuffer2.Count,
							Node = (worldTerrainCollisionNode)worldTerrainCollisionNode2.DeepCopy()
						});
					}
				}
			}
			return list;
		}
	}

	public CR2WFile? ReadTerrainCell(TerrainCell cell)
	{
		return ReadFile(cell.MeshPath);
	}

	public (MaskData? Mask, TextureData? Normal, TextureData? Tint) ReadTerrainCellTextures(TerrainCell cell)
	{
		using CR2WFile cR2WFile = ReadTerrainCell(cell);
		RedBaseClass redBaseClass = cR2WFile?.RootChunk;
		CMesh mesh = redBaseClass as CMesh;
		if (mesh == null)
		{
			return (Mask: null, Normal: null, Tint: null);
		}
		ulong num = Named("BaseColor");
		ulong num2 = Named("GlobalNormal");
		MaskData item = null;
		TextureData item2 = null;
		TextureData item3 = null;
		foreach (ICR2WEmbeddedFile embeddedFile in cR2WFile.EmbeddedFiles)
		{
			ulong redHash = embeddedFile.FileName.GetRedHash();
			if (embeddedFile.Content is Multilayer_Mask multilayer_Mask && multilayer_Mask.RenderResourceBlob.RenderResourceBlobPC?.Chunk is rendRenderMultilayerMaskBlob blob)
			{
				MaskLayers maskLayers = MultilayerMaskCodec.Decode(blob);
				item = TerrainTextures.Mask(new TerrainPaintLayers
				{
					Width = maskLayers.Width,
					Height = maskLayers.Height,
					Span = 1f,
					Layers = maskLayers.Layers
				});
			}
			else
			{
				if (!(embeddedFile.Content is CBitmapTexture texture) || (redHash != num && redHash != num2))
				{
					continue;
				}
				RgbaImage rgbaImage = XbmReader.Decode(texture);
				if ((object)rgbaImage != null)
				{
					if (redHash == num2)
					{
						item2 = TerrainTextures.Rgba8(rgbaImage.Width, rgbaImage.Height, rgbaImage.Pixels);
					}
					else
					{
						item3 = TerrainTextures.Rgba8(rgbaImage.Width, rgbaImage.Height, rgbaImage.Pixels);
					}
				}
			}
		}
		return (Mask: item, Normal: item2, Tint: item3);
		ulong Named(string key)
		{
			return (from p in mesh.PreloadLocalMaterialInstances.Select((CHandle<IMaterial> h) => h.Chunk).OfType<CMaterialInstance>().SelectMany((CMaterialInstance i) => i.Values)
				where p.Key == (CName)key && p.Value is IRedRef
				select ((IRedRef)p.Value).DepotPath.GetRedHash()).FirstOrDefault();
		}
	}

	private async Task<StreamingDescriptor[]> ExteriorDescriptorsAsync(CancellationToken cancellation)
	{
		if (_exteriorDescriptors == null)
		{
			_exteriorDescriptors = (await WorldDescriptorsAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false)).Where((StreamingDescriptor d) => d.Category == "Exterior").ToArray();
		}
		return _exteriorDescriptors;
	}

	private async Task<StreamingDescriptor[]> WorldDescriptorsAsync(CancellationToken cancellation)
	{
		if (_worldDescriptors == null)
		{
			ArchiveResource archiveResource = Worlds.FirstOrDefault((ArchiveResource w) => w.Path.EndsWith("\\03_night_city.streamingworld", StringComparison.OrdinalIgnoreCase));
			if ((object)archiveResource == null)
			{
				return Array.Empty<StreamingDescriptor>();
			}
			_worldDescriptors = (await LoadWorldCatalogAsync(archiveResource.Hash, null, cancellation).ConfigureAwait(continueOnCapturedContext: false)).Descriptors.Where((StreamingDescriptor d) => d.HasValidBounds && d.Sector.Resolved).ToArray();
		}
		return _worldDescriptors;
	}

	public async Task<IReadOnlyList<FoliagePlacement>> FindFoliageAsync(System.Numerics.Vector2 minimum, System.Numerics.Vector2 maximum, CancellationToken cancellation = default(CancellationToken))
	{
		StreamingDescriptor[] source = await WorldDescriptorsAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false);
		List<FoliagePlacement> list = new List<FoliagePlacement>();
		Dictionary<ulong, FoliagePopulation> dictionary = new Dictionary<ulong, FoliagePopulation>();
		foreach (ResourceProvenance item in (from d in source
			where d.GameBounds.Min.X <= maximum.X && d.GameBounds.Max.X >= minimum.X && d.GameBounds.Min.Y <= maximum.Y && d.GameBounds.Max.Y >= minimum.Y
			select d.Sector).DistinctBy((ResourceProvenance s) => s.Hash))
		{
			cancellation.ThrowIfCancellationRequested();
			FileEntry fileEntry = EntryOrNull(item.Hash);
			if (fileEntry == null)
			{
				continue;
			}
			using MemoryStream input = ExtractEntry(fileEntry, default);
			using CR2WReader cR2WReader = new CR2WReader(input);
			cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
			if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
			{
				continue;
			}
			using (file)
			{
				if (!(file.RootChunk is worldStreamingSector worldStreamingSector2) || !(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
				{
					continue;
				}
				Dictionary<ulong, FoliagePopulation> dictionary2 = null;
				for (int num = 0; num < worldNodeDataBuffer2.Count; num++)
				{
					worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = worldNodeDataBuffer2[num];
					if (worldCompiledNodeInstanceSetupInfo2.NodeIndex() >= worldStreamingSector2.Nodes.Count || !(worldStreamingSector2.Nodes[worldCompiledNodeInstanceSetupInfo2.NodeIndex()].Chunk is worldFoliageNode worldFoliageNode2) || (float)worldCompiledNodeInstanceSetupInfo2.Transform.Position.X < minimum.X || (float)worldCompiledNodeInstanceSetupInfo2.Transform.Position.X > maximum.X || (float)worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y < minimum.Y || (float)worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y > maximum.Y)
					{
						continue;
					}
					ulong redHash = worldFoliageNode2.FoliageResource.DepotPath.GetRedHash();
					if (!dictionary.TryGetValue(redHash, out var value))
					{
						value = (dictionary[redHash] = ReadFoliageResource(redHash));
					}
					if ((object)value == null && redHash != 0L && !(dictionary2 ?? (dictionary2 = new Dictionary<ulong, FoliagePopulation>())).TryGetValue(redHash, out value))
					{
						value = (dictionary2[redHash] = FoliagePopulation.Carried(file, redHash));
					}
					if ((object)value != null)
					{
						FoliagePopulation foliagePopulation3 = value;
						worldFoliagePopulationSpanInfo populationSpanInfo = worldFoliageNode2.PopulationSpanInfo;
						int num2 = (int)(uint)populationSpanInfo.StancesBegin;
						int num3 = (int)(uint)populationSpanInfo.StancesCount;
						int num4 = (int)(uint)populationSpanInfo.CketBegin;
						int num5 = (int)(uint)populationSpanInfo.CketCount;
						if (num3 != 0 && num2 >= 0 && num2 + num3 <= foliagePopulation3.Stances.Length && num4 + num5 <= foliagePopulation3.Buckets.Length)
						{
							list.Add(new FoliagePlacement(Transform: new PlacementTransform(new System.Numerics.Vector3(worldCompiledNodeInstanceSetupInfo2.Transform.Position.X, worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y, worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z), System.Numerics.Quaternion.Normalize(new System.Numerics.Quaternion(worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.I, worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.J, worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.K, worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.R)), new System.Numerics.Vector3(worldCompiledNodeInstanceSetupInfo2.Scale.X, worldCompiledNodeInstanceSetupInfo2.Scale.Y, worldCompiledNodeInstanceSetupInfo2.Scale.Z)), SectorPath: fileEntry.FileName ?? item.Path, ExpectedNodes: worldNodeDataBuffer2.Count, Placement: num, Node: (worldFoliageNode)worldFoliageNode2.DeepCopy(), Stances: foliagePopulation3.Stances.AsSpan(num2, num3).ToArray(), Buckets: foliagePopulation3.Buckets.AsSpan(num4, num5).ToArray(), Resource: redHash));
						}
					}
				}
			}
		}
		return list;
	}

	internal CR2WFile? ReadFile(ulong hash)
	{
		FileEntry fileEntry = EntryOrNull(hash);
		if (fileEntry == null)
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		CR2WFile file;
		return (cR2WReader.ReadFile(out file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError) ? file : null;
	}

	private FoliagePopulation? ReadFoliageResource(ulong hash)
	{
		try
		{
			return ReadFoliagePopulation(hash);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
		{
			return null;
		}
	}

	public async Task<TerrainCollision?> FindTerrainCollisionAsync(TerrainCell cell, CancellationToken cancellation = default(CancellationToken))
	{
		if ((await ExteriorDescriptorsAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false)).Length == 0)
		{
			return null;
		}
		System.Numerics.Vector2 centre = cell.Centre;
		foreach (IReadOnlyList<TerrainCollision> value in _terrainCollisionSectors.Values)
		{
			TerrainCollision terrainCollision = value.FirstOrDefault((TerrainCollision c) => MathF.Abs(c.NodePosition.X - centre.X) < 1f && MathF.Abs(c.NodePosition.Y - centre.Y) < 1f);
			if ((object)terrainCollision != null)
			{
				return terrainCollision;
			}
		}
		foreach (ulong item in (from d in _exteriorDescriptors
			where d.GameBounds.Min.X <= centre.X && d.GameBounds.Max.X >= centre.X && d.GameBounds.Min.Y <= centre.Y && d.GameBounds.Max.Y >= centre.Y
			orderby d.Level, d.GameBounds.Size.X * d.GameBounds.Size.Y
			select d.Sector.Hash).Distinct())
		{
			cancellation.ThrowIfCancellationRequested();
			TerrainCollision terrainCollision2 = _terrainCollisionSectors.GetOrAdd(item, TerrainCollisions).FirstOrDefault((TerrainCollision c) => MathF.Abs(c.NodePosition.X - centre.X) < 1f && MathF.Abs(c.NodePosition.Y - centre.Y) < 1f);
			if ((object)terrainCollision2 != null)
			{
				return terrainCollision2;
			}
		}
		return null;
	}

	public SectorSnapshot ConvertForeignSector(CR2WFile file, worldStreamingSector sector, ulong hash, string path, string fingerprint)
	{
		return SectorReader.Convert(sector, new ResourceIdentity(hash, path, fingerprint), Find, default, 100000, FoliageOf(file), BendedTemplate, ResolveEntity);
	}

	public IEnumerable<string> AllPaths()
	{
		return _entries.Values.Select((FileEntry e) => e.FileName);
	}

	public IReadOnlyList<ArchiveResource> ResourcesWithExtension(params string[] extensions)
	{
		return (from e in _entries.Values
			where e.FileName.Contains('\\') && extensions.Any((string x) => e.FileName.EndsWith(x, StringComparison.OrdinalIgnoreCase))
			select new ArchiveResource(e.Key, e.FileName, Path.GetFileName(e.Archive.ArchiveAbsolutePath), e.Size)).OrderBy((ArchiveResource r) => r.Path, StringComparer.OrdinalIgnoreCase).ToArray();
	}

	public IEnumerable<string> InspectMaterials(ulong meshHash)
	{
		FileEntry entry = EntryOrNull(meshHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			yield break;
		}
		using (file)
		{
			CMesh mesh = (CMesh)file.RootChunk;
			yield return $"buffers: localBuffer={mesh.LocalMaterialBuffer.Materials.Count} localInstances={mesh.LocalMaterialInstances.Count} preload={mesh.PreloadLocalMaterialInstances.Count} external={mesh.ExternalMaterials.Count} preloadExternal={mesh.PreloadExternalMaterials.Count}";
			yield return "appearances: " + string.Join(", ", from a in mesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>()
				select $"{a.Name}[{string.Join("|", a.ChunkMaterials.Select((CName m) => m.ToString()))}]");
			foreach (CMeshMaterialEntry materialEntry in mesh.MaterialEntries)
			{
				int num = (ushort)materialEntry.Index;
				if ((bool)materialEntry.IsLocalInstance)
				{
					IMaterial material;
					if (num < mesh.LocalMaterialBuffer.Materials.Count)
					{
						material = mesh.LocalMaterialBuffer.Materials[num];
					}
					else if (num < mesh.LocalMaterialInstances.Count)
					{
						material = mesh.LocalMaterialInstances[num].Chunk;
					}
					else
					{
						material = ((num < mesh.PreloadLocalMaterialInstances.Count) ? mesh.PreloadLocalMaterialInstances[num].Chunk : null);
					}
					if (material is CMaterialInstance mi)
					{
						yield return $"slot {materialEntry.Name} local base={mi.BaseMaterial.DepotPath.GetResolvedText()}";
						foreach (CKeyValuePair value in mi.Values)
						{
							yield return $"    {value.Key} = {Describe(value.Value)}";
						}
					}
					else
					{
						yield return $"slot {materialEntry.Name} local {material?.GetType().Name}";
					}
				}
				else
				{
					yield return $"slot {materialEntry.Name} external {((num < mesh.ExternalMaterials.Count) ? mesh.ExternalMaterials[num].DepotPath.GetResolvedText() : "?")}";
				}
			}
		}
	}

	private static string Describe(IRedType? value)
	{
		if (!(value is IRedRef redRef))
		{
			if (!(value is CColor cColor))
			{
				if (!(value is WolvenKit.RED4.Types.Vector4 vector))
				{
					if (!(value is CFloat cFloat))
					{
						if (value == null)
						{
							return "null";
						}
						return value.GetType().Name + " " + value;
					}
					return $"float {cFloat}";
				}
				return $"vec4 {vector.X},{vector.Y},{vector.Z},{vector.W}";
			}
			return $"color {cColor.Red},{cColor.Green},{cColor.Blue},{cColor.Alpha}";
		}
		return "ref " + (redRef.DepotPath.GetResolvedText() ?? redRef.DepotPath.GetRedHash().ToString());
	}

	public Task<MeshSurface?> ReadSurfaceAsync(ulong hash, CancellationToken cancellation = default(CancellationToken))
	{
		return Task.Run(() => ReadSurface(hash, cancellation), cancellation);
	}

	private MeshSurface? ReadSurface(ulong hash, CancellationToken cancellation)
	{
		if (!_entries.ContainsKey(hash))
		{
			return null;
		}
		SurfaceDiskCache surfaceCache = SurfaceCache;
		ResourceProvenance resourceProvenance = Provenance(hash);
		object obj;
		if (surfaceCache != null)
		{
			string entrySha = resourceProvenance.EntrySha1;
			if (entrySha != null && entrySha.Length == 40)
			{
				obj = SurfaceDiskCache.Key(resourceProvenance, ArchiveSet);
				goto IL_0049;
			}
		}
		obj = null;
		goto IL_0049;
		IL_0049:
		string text = (string)obj;
		if (text != null)
		{
			MeshSurface meshSurface = surfaceCache.Read(text, hash);
			if ((object)meshSurface != null)
			{
				return NoteEmbedded(meshSurface);
			}
		}
		MeshSurface meshSurface2 = ReadSurfaceFromArchive(hash, cancellation);
		if (text != null && (object)meshSurface2 != null)
		{
			surfaceCache.Store(text, meshSurface2);
		}
		return NoteEmbedded(meshSurface2);
	}

	private MeshSurface? NoteEmbedded(MeshSurface? surface)
	{
		if ((object)surface == null)
		{
			return null;
		}
		foreach (SurfaceMaterial[] value in surface.Appearances.Values)
		{
			foreach (SurfaceMaterial surfaceMaterial in value)
			{
				if ((object)surfaceMaterial != null)
				{
					Note(surfaceMaterial.BaseColor);
					Note(surfaceMaterial.Normal);
					Note(surfaceMaterial.Roughness);
					Note(surfaceMaterial.Metalness);
					Note(surfaceMaterial.Emissive);
					Note(surfaceMaterial.GlobalNormal);
				}
			}
		}
		return surface;
		void Note(ulong texture)
		{
			if (texture != 0L && !_entries.ContainsKey(texture))
			{
				_embeddedTextures.TryAdd(texture, surface.Mesh);
			}
		}
	}

	private MeshSurface? ReadSurfaceFromArchive(ulong hash, CancellationToken cancellation)
	{
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(value, cancellation);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return null;
		}
		using (file)
		{
			RedBaseClass rootChunk = file.RootChunk;
			CMesh mesh = rootChunk as CMesh;
			Dictionary<string, SurfaceMaterial?> slots;
			bool roadBake;
			if (mesh != null)
			{
				CHandle<IRenderResourceBlob> renderResourceBlob = mesh.RenderResourceBlob;
				if (renderResourceBlob != null && renderResourceBlob.Chunk is rendRenderMeshBlob rendRenderMeshBlob2)
				{
					MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(rendRenderMeshBlob2, mesh);
					using MemoryStream gfs = new MemoryStream(rendRenderMeshBlob2.RenderBuffer.Buffer.GetBytes());
					List<RawMeshContainer> list = MeshTools.ContainRawMesh(gfs, meshesinfo, lodFilter: false, ulong.MaxValue);
					List<int> list2 = new List<int>();
					List<System.Numerics.Vector2[]> list3 = new List<System.Numerics.Vector2[]>();
					List<int> list4 = new List<int>();
					for (int i = 0; i < list.Count; i++)
					{
						cancellation.ThrowIfCancellationRequested();
						RawMeshContainer rawMeshContainer = list[i];
						System.Numerics.Vector3[] positions = rawMeshContainer.positions;
						if (positions == null || positions.Length <= 0)
						{
							continue;
						}
						uint[] indices = rawMeshContainer.indices;
						if (indices != null && indices.Length > 0)
						{
							list2.Add(i);
							list4.Add(rawMeshContainer.positions.Length);
							list3.Add((rawMeshContainer.texCoords0?.Length == rawMeshContainer.positions.Length) ? rawMeshContainer.texCoords0.Select((System.Numerics.Vector2 t) => (!float.IsFinite(t.X) || !float.IsFinite(t.Y)) ? System.Numerics.Vector2.Zero : new System.Numerics.Vector2(t.X, 1f - t.Y)).ToArray() : null);
						}
					}
					slots = new Dictionary<string, SurfaceMaterial>(StringComparer.Ordinal);
					roadBake = value.FileName?.Contains("\\_external\\road_meshes\\", StringComparison.OrdinalIgnoreCase) ?? false;
					Dictionary<string, SurfaceMaterial[]> dictionary = new Dictionary<string, SurfaceMaterial[]>(StringComparer.Ordinal);
					foreach (meshMeshAppearance item in mesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>())
					{
						if (item.ChunkMaterials.Count >= list.Count)
						{
							SurfaceMaterial[] array = new SurfaceMaterial[list2.Count];
							for (int num = 0; num < list2.Count; num++)
							{
								array[num] = Slot(item.ChunkMaterials[list2[num]].ToString() ?? "");
							}
							dictionary.TryAdd(item.Name.ToString() ?? "default", array);
						}
					}
					SurfaceMaterial road = RoadTemplateMaterial(value.FileName);
					if ((object)road != null)
					{
						string[] array2 = dictionary.Keys.ToArray();
						foreach (string key in array2)
						{
							dictionary[key] = dictionary[key].Select((SurfaceMaterial _) => road).ToArray();
						}
						if (dictionary.Count == 0)
						{
							dictionary["default"] = list2.Select((int _) => road).ToArray();
						}
					}
					else
					{
						string fileName = value.FileName;
						if (fileName != null && fileName.Contains("\\_external\\road_meshes\\", StringComparison.OrdinalIgnoreCase))
						{
							string[] array2 = dictionary.Keys.ToArray();
							foreach (string key2 in array2)
							{
								dictionary[key2] = dictionary[key2].Select((SurfaceMaterial m) =>
								{
									if ((object)m != null && m.Kind == SurfaceKind.Standard)
									{
										if (m.BaseColor != 0L)
										{
											GameArchiveIndex gameArchiveIndex = this;
											SurfaceMaterial surfaceMaterial = m with
											{
												Key = m.Key + ":road"
											};
											System.Numerics.Vector4 baseColorScale = m.BaseColorScale;
											baseColorScale.W = 1f;
											surfaceMaterial.BaseColorScale = baseColorScale;
											return gameArchiveIndex.RoadDetail(surfaceMaterial);
										}
										return RoadDetail(new SurfaceMaterial(m.Key + ":road", SurfaceKind.Standard)
										{
											BaseColorScale = new System.Numerics.Vector4(PlainAsphalt, 1f)
										}, PlainAsphalt);
									}
									return m;
								}).ToArray();
							}
						}
					}
					int k;
					for (k = 0; k < list2.Count; k++)
					{
						if (list3[k] != null)
						{
							continue;
						}
						System.Numerics.Vector4? vector = dictionary.Values.Select((SurfaceMaterial[] m) => m[k]?.GeneratedUv).FirstOrDefault((System.Numerics.Vector4? g) =>
						{
							if (g.HasValue)
							{
								System.Numerics.Vector4 valueOrDefault = g.GetValueOrDefault();
								return valueOrDefault != default(System.Numerics.Vector4);
							}
							return false;
						});
						if (vector.HasValue)
						{
							System.Numerics.Vector4 gen = vector.GetValueOrDefault();
							list3[k] = list[list2[k]].positions.Select((System.Numerics.Vector3 p) => new System.Numerics.Vector2(p.X * gen.X + gen.Z, 1f - ((0f - p.Z) * gen.Y + gen.W))).ToArray();
						}
					}
					return new MeshSurface(hash, list3.ToArray(), list4.ToArray(), dictionary);
				}
			}
			return null;
			SurfaceMaterial? Slot(string name)
			{
				if (slots.TryGetValue(name, out SurfaceMaterial value2))
				{
					return value2;
				}
				SurfaceMaterial surfaceMaterial = null;
				try
				{
					surfaceMaterial = ResolveSlot(mesh, name, hash, out string _, roadBake);
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
				{
				}
				return slots[name] = surfaceMaterial;
			}
		}
	}

	private SurfaceMaterial? RoadTemplateMaterial(string? meshPath)
	{
		if (meshPath == null || !meshPath.Contains("\\street\\tool\\", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		Dictionary<string, ulong> dictionary = LazyInitializer.EnsureInitialized(ref _bakedProxyTextures, () => _entries.Values.Where((FileEntry e) =>
		{
			string fileName = e.FileName;
			return fileName != null && fileName.Contains("\\_external\\proxy\\", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".xbm", StringComparison.OrdinalIgnoreCase);
		}).GroupBy((FileEntry e) => NameKey(Path.GetFileNameWithoutExtension(e.FileName)), StringComparer.Ordinal).ToDictionary((IGrouping<string, FileEntry> g) => g.Key, (IGrouping<string, FileEntry> g) => g.First().Key, StringComparer.Ordinal));
		string text = Path.GetFileNameWithoutExtension(meshPath);
		if (text.EndsWith("_mproxy", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 7);
		}
		if (!dictionary.TryGetValue(NameKey(text + "_d"), out var value))
		{
			return null;
		}
		dictionary.TryGetValue(NameKey(text + "_r"), out var value2);
		return RoadDetail(new SurfaceMaterial($"road:{value:x16}", SurfaceKind.Standard)
		{
			BaseColor = value,
			Roughness = value2
		});
	}

	private SurfaceMaterial RoadDetail(SurfaceMaterial bake, System.Numerics.Vector3? known = null)
	{
		MaterialLayer[] array = SurfaceSetup(Hash("base\\environment\\street\\common\\textures\\default\\ml_street_a_asphalt_no_line.mlsetup"));
		if (array != null && array.Length > 0)
		{
			System.Numerics.Vector3? vector = known ?? BakeAsphalt(bake.BaseColor);
			if (vector.HasValue)
			{
				System.Numerics.Vector3 valueOrDefault = vector.GetValueOrDefault();
				return bake with
				{
					Layers = ImmutableCollectionsMarshal.AsImmutableArray(new MaterialLayer[1] { array[0] }),
					DetailSize = 18f,
					DetailBase = valueOrDefault,
					RoughnessScale = 0.35f,
					RoughnessBias = 0.6f
				};
			}
		}
		return bake;
	}

	private System.Numerics.Vector3? BakeAsphalt(ulong texture)
	{
		if (texture != 0L)
		{
			return _bakeAsphalt.GetOrAdd(texture, (ulong t) =>
			{
				try
				{
					RgbaImage image = WithResource(t, (CR2WFile file) => (!(file.RootChunk is CBitmapTexture texture2)) ? null : XbmReader.Decode(texture2, 64));
					if ((object)image == null || image.Width * image.Height == 0)
					{
						return (System.Numerics.Vector3?)null;
					}
					System.Numerics.Vector3[] array = (from i in Enumerable.Range(0, image.Width * image.Height)
						select new System.Numerics.Vector3(L(image.Pixels[i * 4]), L(image.Pixels[i * 4 + 1]), L(image.Pixels[i * 4 + 2])) into c
						orderby c.X * 0.3f + c.Y * 0.59f + c.Z * 0.11f
						select c).ToArray();
					System.Numerics.Vector3[] array2 = array.Skip(array.Length / 5).Take(Math.Max(1, array.Length / 5)).ToArray();
					return array2.Aggregate(System.Numerics.Vector3.Zero, (System.Numerics.Vector3 a, System.Numerics.Vector3 c) => a + c) / array2.Length;
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException || ex is ArgumentException) ? true : false)
				{
					return (System.Numerics.Vector3?)null;
				}
			});
		}
		return null;
		static float L(byte b)
		{
			return MathF.Pow((float)(int)b / 255f, 2.2f);
		}
	}

	private static ulong Hash(string path)
	{
		return FNV1A64HashAlgorithm.HashString(path);
	}

	private SurfaceMaterial? ViewedSlot(CMesh mesh, string name, ulong hash, string? meshPath, out string template)
	{
		SurfaceMaterial surfaceMaterial = RoadTemplateMaterial(meshPath);
		if ((object)surfaceMaterial != null)
		{
			template = "road proxy bake + street asphalt (placeholder in the template)";
			return surfaceMaterial;
		}
		return ResolveSlot(mesh, name, hash, out template);
	}

	public Task<IReadOnlyList<MeshMaterialInfo>> ReadMeshMaterialsAsync(ulong hash, string? appearanceName, CancellationToken cancellation = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			IReadOnlyList<MeshMaterialInfo> result = Array.Empty<MeshMaterialInfo>();
			if (!_entries.TryGetValue(hash, out FileEntry value))
			{
				return result;
			}
			using MemoryStream input = ExtractEntry(value, cancellation);
			using CR2WReader cR2WReader = new CR2WReader(input);
			cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
			if (cR2WReader.ReadFile(out CR2WFile file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null)
			{
				using (file)
				{
					if (!(file.RootChunk is CMesh { Appearances: var appearances } cMesh))
					{
						return result;
					}
					meshMeshAppearance[] source = appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>().ToArray();
					meshMeshAppearance meshMeshAppearance2 = source.FirstOrDefault((meshMeshAppearance a) => a.Name.ToString() == (appearanceName ?? "default")) ?? source.FirstOrDefault((meshMeshAppearance a) => a.Name.ToString() == "default") ?? source.FirstOrDefault();
					List<string?> source2 = ((meshMeshAppearance2 != null) ? meshMeshAppearance2.ChunkMaterials.Select((CName c) => c.ToString() ?? "").ToList() : cMesh.MaterialEntries.Select((CMeshMaterialEntry e) => e.Name.ToString() ?? "").ToList());
					List<MeshMaterialInfo> list = new List<MeshMaterialInfo>();
					foreach (IGrouping<string, string> item in source2.GroupBy((string n) => n, StringComparer.Ordinal))
					{
						SurfaceMaterial material = null;
						string template = "";
						try
						{
							material = ViewedSlot(cMesh, item.Key, hash, value.FileName, out template);
						}
						catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
						{
						}
						list.Add(new MeshMaterialInfo(item.Key, material, template, item.Count()));
					}
					return list;
				}
			}
			return result;
		}, cancellation);
	}

	public IEnumerable<string> DumpSetup(string path)
	{
		MaterialLayer[] layers = SurfaceSetup(FNV1A64HashAlgorithm.HashString(path));
		if (layers == null)
		{
			yield return "not a setup";
			yield break;
		}
		for (int i = 0; i < layers.Length; i++)
		{
			MaterialLayer materialLayer = layers[i];
			yield return $"layer {i}: tile {materialLayer.Tile:0.##} opacity {materialLayer.Opacity:0.##} color {TexturePath(materialLayer.Color)} normal {TexturePath(materialLayer.Normal)} rough {TexturePath(materialLayer.Roughness)} scale {materialLayer.ColorScale} normal strength {materialLayer.NormalStrength:0.##} rough levels {materialLayer.RoughLevels} metal levels {materialLayer.MetalLevels}";
		}
	}

	public RgbaImage? DecodeTexture(string path, int maximum = 2048)
	{
		return WithResource(FNV1A64HashAlgorithm.HashString(path), (CR2WFile file) => (!(file.RootChunk is CBitmapTexture texture)) ? null : XbmReader.Decode(texture, maximum));
	}

	public IEnumerable<string> DumpMeshUvs(ulong hash)
	{
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			yield return "not found";
			yield break;
		}
		using (MemoryStream data = ExtractEntry(value, default))
		{
			using CR2WReader reader = new CR2WReader(data);
			if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null || !(file.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk } } cMesh))
			{
				yield return "unreadable";
				yield break;
			}
			MeshesInfo meshesinfo = MeshTools.GetMeshesinfo(chunk, cMesh);
			using MemoryStream buffer = new MemoryStream(chunk.RenderBuffer.Buffer.GetBytes());
			List<RawMeshContainer> raw = MeshTools.ContainRawMesh(buffer, meshesinfo, lodFilter: false, ulong.MaxValue);
			_003C_003Ec__DisplayClass249_0 CS_0024_003C_003E8__locals8 = default;
			for (int r = 0; r < raw.Count; r++)
			{
				RawMeshContainer p = raw[r];
				System.Numerics.Vector3[] positions = p.positions;
				if (positions == null || positions.Length <= 0)
				{
					continue;
				}
				yield return $"part {r} '{p.name}' lod {p.lod}: {p.positions.Length} vertices, x {p.positions.Min((System.Numerics.Vector3 q) => q.X):0.##}..{p.positions.Max((System.Numerics.Vector3 q) => q.X):0.##} y {p.positions.Min((System.Numerics.Vector3 q) => q.Y):0.##}..{p.positions.Max((System.Numerics.Vector3 q) => q.Y):0.##} z {p.positions.Min((System.Numerics.Vector3 q) => q.Z):0.##}..{p.positions.Max((System.Numerics.Vector3 q) => q.Z):0.##}";
				CS_0024_003C_003E8__locals8.normals = p.normals;
				if (CS_0024_003C_003E8__locals8.normals != null && CS_0024_003C_003E8__locals8.normals.Length > 0)
				{
					yield return $"   normal y {CS_0024_003C_003E8__locals8.normals.Min((System.Numerics.Vector3 n) => n.Y):0.##}..{CS_0024_003C_003E8__locals8.normals.Max((System.Numerics.Vector3 n) => n.Y):0.##} (mean {CS_0024_003C_003E8__locals8.normals.Average((System.Numerics.Vector3 n) => n.Y):0.##})";
					yield return $"   facing (game axes): +X {Count((System.Numerics.Vector3 n) => n.X > 0.5f)}, -X {Count((System.Numerics.Vector3 n) => n.X < -0.5f)}, +Y {Count((System.Numerics.Vector3 n) => n.Z < -0.5f)}, -Y {Count((System.Numerics.Vector3 n) => n.Z > 0.5f)}, up {Count((System.Numerics.Vector3 n) => n.Y > 0.5f)}, down {Count((System.Numerics.Vector3 n) => n.Y < -0.5f)} of {CS_0024_003C_003E8__locals8.normals.Length}";
				}
				yield return "   uv0 " + Range(p.texCoords0?.Select((System.Numerics.Vector2 t) => (X: t.X, Y: t.Y)));
				yield return "   uv1 " + Range(p.texCoords1?.Select((System.Numerics.Vector2 t) => (X: t.X, Y: t.Y)));
				CS_0024_003C_003E8__locals8 = default;
				int Count(Func<System.Numerics.Vector3, bool> test)
				{
					return CS_0024_003C_003E8__locals8.normals.Count((System.Numerics.Vector3 n) => test(new System.Numerics.Vector3(n.X, n.Y, n.Z)));
				}
			}
		}
		static string Range(IEnumerable<(float X, float Y)>? values)
		{
			List<(float, float)> list = ((values != null) ? values.ToList() : null);
			if (list != null && list.Count > 0)
			{
				return $"u {list.Min(((float X, float Y) v) => v.X):0.###}..{list.Max(((float X, float Y) v) => v.X):0.###} v {list.Min(((float X, float Y) v) => v.Y):0.###}..{list.Max(((float X, float Y) v) => v.Y):0.###}";
			}
			return "none";
		}
	}

	public IEnumerable<string> DumpMaterialChain(ulong hash)
	{
		MaterialChain chain = ExternalChain(hash, 0);
		if ((object)chain == null)
		{
			yield return "not a material";
			yield break;
		}
		yield return "template " + chain.Template;
		foreach (var (text2, redType2) in chain.Values.OrderBy((KeyValuePair<string, IRedType> p) => p.Key, StringComparer.Ordinal))
		{
			string text3 = text2;
			string text4;
			if (redType2 is CFloat cFloat)
			{
				text4 = ((float)cFloat).ToString(CultureInfo.InvariantCulture);
			}
			else if (redType2 is CColor cColor)
			{
				text4 = $"color {cColor.Red},{cColor.Green},{cColor.Blue},{cColor.Alpha}";
			}
			else if (redType2 is WolvenKit.RED4.Types.Vector4 vector)
			{
				text4 = $"vec4 {vector.X},{vector.Y},{vector.Z},{vector.W}";
			}
			else
			{
				text4 = ((!(redType2 is IRedRef redRef)) ? (redType2.GetType().Name + " " + redType2) : ("ref " + (redRef.DepotPath.GetResolvedText() ?? redRef.DepotPath.GetRedHash().ToString("x16"))));
			}
			yield return "  " + text3 + " = " + text4;
		}
	}

	public string? TexturePath(ulong hash)
	{
		if (hash == 0L || !_entries.TryGetValue(hash, out FileEntry value))
		{
			return null;
		}
		return value.FileName;
	}

	public Task<IReadOnlyList<(string Slot, SurfaceMaterial? Material, string Template)>> ReadMaterialSlotsAsync(ulong hash, CancellationToken cancellation = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			IReadOnlyList<(string, SurfaceMaterial, string)> result = Array.Empty<(string, SurfaceMaterial, string)>();
			if (!_entries.TryGetValue(hash, out FileEntry value))
			{
				return result;
			}
			using MemoryStream input = ExtractEntry(value, cancellation);
			using CR2WReader cR2WReader = new CR2WReader(input);
			cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
			if (cR2WReader.ReadFile(out CR2WFile file) == WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError && file != null)
			{
				using (file)
				{
					if (!(file.RootChunk is CMesh cMesh))
					{
						return result;
					}
					List<(string, SurfaceMaterial, string)> list = new List<(string, SurfaceMaterial, string)>();
					foreach (CMeshMaterialEntry materialEntry in cMesh.MaterialEntries)
					{
						string text = materialEntry.Name.ToString() ?? "";
						SurfaceMaterial item = null;
						string template = "";
						try
						{
							item = ViewedSlot(cMesh, text, hash, value.FileName, out template);
						}
						catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
						{
						}
						list.Add((text, item, template));
					}
					return list;
				}
			}
			return result;
		}, cancellation);
	}

	private SurfaceMaterial? ResolveSlot(CMesh mesh, string name, ulong meshHash)
	{
		string template;
		return ResolveSlot(mesh, name, meshHash, out template);
	}

	private SurfaceMaterial? ResolveSlot(CMesh mesh, string name, ulong meshHash, out string template, bool cutUnmasked = false)
	{
		template = "";
		CMeshMaterialEntry cMeshMaterialEntry = mesh.MaterialEntries.FirstOrDefault((CMeshMaterialEntry e) => e.Name.ToString() == name);
		if (cMeshMaterialEntry == null)
		{
			return null;
		}
		int num = (ushort)cMeshMaterialEntry.Index;
		MaterialChain materialChain;
		string key;
		if ((bool)cMeshMaterialEntry.IsLocalInstance)
		{
			CMaterialInstance instance = ((num < mesh.LocalMaterialBuffer.Materials.Count) ? mesh.LocalMaterialBuffer.Materials[num] : ((num < mesh.LocalMaterialInstances.Count) ? mesh.LocalMaterialInstances[num].Chunk : ((num < mesh.PreloadLocalMaterialInstances.Count) ? mesh.PreloadLocalMaterialInstances[num].Chunk : null))) as CMaterialInstance;
			materialChain = Chain(instance, 0);
			key = $"{meshHash:x16}:{name}";
		}
		else
		{
			ulong num2 = ((num < mesh.ExternalMaterials.Count) ? mesh.ExternalMaterials[num].DepotPath.GetRedHash() : 0);
			materialChain = ExternalChain(num2, 0);
			key = $"mi:{num2:x16}";
		}
		if ((object)materialChain == null)
		{
			return null;
		}
		template = materialChain.Template;
		return Classify(materialChain, key, cutUnmasked);
	}

	private MaterialChain? Chain(CMaterialInstance? instance, int depth)
	{
		if (instance == null || depth > 8)
		{
			return null;
		}
		ResourcePath depotPath = instance.BaseMaterial.DepotPath;
		string text = depotPath.GetResolvedText() ?? "";
		MaterialChain materialChain = ((text.EndsWith(".mi", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".w2mi", StringComparison.OrdinalIgnoreCase)) ? (ExternalChain(depotPath.GetRedHash(), depth + 1) ?? new MaterialChain("", new Dictionary<string, IRedType>())) : new MaterialChain(text.ToLowerInvariant(), new Dictionary<string, IRedType>()));
		Dictionary<string, IRedType> dictionary = new Dictionary<string, IRedType>(materialChain.Values, StringComparer.Ordinal);
		foreach (CKeyValuePair value in instance.Values)
		{
			if (value.Value != null)
			{
				dictionary[value.Key.ToString() ?? ""] = value.Value;
			}
		}
		return new MaterialChain(materialChain.Template, dictionary)
		{
			Masked = ((bool)instance.EnableMask || materialChain.Masked)
		};
	}

	private MaterialChain? ExternalChain(ulong hash, int depth)
	{
		if (hash == 0L || depth > 8)
		{
			return null;
		}
		if (_materialChains.TryGetValue(hash, out MaterialChain value))
		{
			return value;
		}
		MaterialChain materialChain = null;
		try
		{
			materialChain = WithResource(hash, (CR2WFile file) =>
			{
				RedBaseClass rootChunk = file.RootChunk;
				if (rootChunk is CMaterialInstance instance)
				{
					return Chain(instance, depth);
				}
				FileEntry value2;
				return (rootChunk is CMaterialTemplate) ? new MaterialChain((_entries.TryGetValue(hash, out value2) ? (value2.FileName ?? "") : "").ToLowerInvariant(), new Dictionary<string, IRedType>()) : null;
			});
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
		{
		}
		return _materialChains[hash] = materialChain;
	}

	public static bool IsLayeredTemplate(string template)
	{
		if (!template.Contains("multilayered"))
		{
			return template.Contains("vehicle_destr_blendshape");
		}
		return true;
	}

	public static bool IsHiddenTemplate(string template)
	{
		if (!IsLayeredTemplate(template))
		{
			return HiddenTemplates.Any(template.Contains);
		}
		return false;
	}

	private SurfaceMaterial? Classify(MaterialChain chain, string key, bool cutUnmasked = false)
	{
		string template = chain.Template;
		Dictionary<string, IRedType> v = chain.Values;
		if (template.Length == 0)
		{
			return null;
		}
		System.Numerics.Vector4? vector;
		if (IsLayeredTemplate(template))
		{
			SurfaceMaterial surfaceMaterial = Multilayer(v);
			if ((object)surfaceMaterial != null && template.Contains("terrain"))
			{
				vector = V4(v, "UVGenScaleOffset");
				if (vector.HasValue)
				{
					System.Numerics.Vector4 valueOrDefault = vector.GetValueOrDefault();
					return surfaceMaterial with
					{
						GeneratedUv = valueOrDefault,
						BaseColor = Tex(v, "BaseColor")
					};
				}
			}
			return surfaceMaterial;
		}
		if (IsHiddenTemplate(template))
		{
			return new SurfaceMaterial(key, SurfaceKind.Hidden);
		}
		if (template.Contains("earth_globe_atmosphere") || template.Contains("earth_globe_lights"))
		{
			return new SurfaceMaterial(key, SurfaceKind.Hidden);
		}
		Dictionary<string, IRedType> defaults;
		if (template.Contains("earth_globe"))
		{
			defaults = TemplateDefaults(template);
			return new SurfaceMaterial(key, SurfaceKind.Standard)
			{
				Backdrop = true,
				BaseColor = Picture("BaseColor"),
				Normal = Picture("Normal"),
				NormalStrength = P("NormalStrength", 0.4f),
				Roughness = Picture("WaterMask"),
				RoughnessScale = Math.Clamp(P("OceanRoughness", 0.2f), 0.05f, 1f) - 0.85f,
				RoughnessBias = 0.85f,
				Clouds = Picture("Clouds"),
				Opacity = Math.Clamp(P("CloudIntensity", 1f), 0f, 1f)
			};
		}
		if (template.Contains("starfield"))
		{
			Dictionary<string, IRedType> v2 = TemplateDefaults(template);
			ulong num = Tex(v, "Galaxy");
			ulong baseColor = ((num != 0L) ? num : Tex(v2, "Galaxy"));
			return new SurfaceMaterial(key, SurfaceKind.Emissive)
			{
				Backdrop = true,
				BaseColor = baseColor,
				UvTransform = new System.Numerics.Vector4(1f, 2f, 0f, -0.5f),
				EmissiveColor = System.Numerics.Vector3.One,
				EmissiveIntensity = Math.Clamp(F(v, "GalaxyIntensity", F(v2, "GalaxyIntensity", 1f)) * 1.5f, 0.2f, 4f)
			};
		}
		if (template.Contains("water"))
		{
			System.Numerics.Vector3 tint = Color(v, "ScatteringColor") ?? new System.Numerics.Vector3(0.02f, 0.09f, 0.1f);
			float num2 = tint.X * 0.3f + tint.Y * 0.59f + tint.Z * 0.11f;
			return new SurfaceMaterial(key, SurfaceKind.Water)
			{
				Tint = tint,
				Opacity = ((num2 > 0.1f) ? 0.4f : 0.85f),
				Normal = Tex(v, "Normal", "NormalTexture")
			};
		}
		if (template.Contains("metal_base_ui"))
		{
			return new SurfaceMaterial(key, SurfaceKind.Standard)
			{
				BaseColorScale = new System.Numerics.Vector4(0.03f, 0.035f, 0.045f, 1f),
				RoughnessScale = 0f,
				RoughnessBias = 0.12f,
				EmissiveColor = new System.Numerics.Vector3(0.25f, 0.45f, 0.8f),
				EmissiveIntensity = 0.012f
			};
		}
		if (template.Contains("window_parallax") || template.Contains("window_interior"))
		{
			return new SurfaceMaterial(key, SurfaceKind.Window)
			{
				BaseColor = Tex(v, "WindowTexture"),
				Emissive = Tex(v, "RoomAtlas"),
				Normal = Tex(v, "Normal"),
				Roughness = Tex(v, "Roughness"),
				Tint = (Color(v, "TintColorAtNight") ?? new System.Numerics.Vector3(1f, 0.72f, 0.45f)),
				EmissiveIntensity = Intensity(F(v, "EmissiveEV", 4f)),
				NormalStrength = F(v, "NormalStrength", 1f)
			};
		}
		if (template.Contains("glass"))
		{
			return new SurfaceMaterial(key, SurfaceKind.Glass)
			{
				Tint = (Color(v, "TintColor") ?? System.Numerics.Vector3.One),
				Opacity = Math.Clamp(F(v, "Opacity", 0.12f), 0.02f, 1f),
				Normal = Tex(v, "Normal"),
				Roughness = Tex(v, "Roughness"),
				BaseColor = Tex(v, "MaskTexture"),
				NormalStrength = F(v, "NormalStrength", 1f),
				UvTransform = new System.Numerics.Vector4(F(v, "UvTilingX", 1f), F(v, "UvTilingY", 1f), F(v, "UvOffsetX", 0f), F(v, "UvOffsetY", 0f))
			};
		}
		if (template.Contains("mesh_decal"))
		{
			System.Numerics.Vector3 vector2 = Color(v, "DiffuseColor") ?? System.Numerics.Vector3.One;
			bool flag = template.Contains("emissive");
			return new SurfaceMaterial(key, SurfaceKind.Decal)
			{
				BaseColor = Tex(v, "DiffuseTexture"),
				Normal = Tex(v, "NormalTexture"),
				Roughness = Tex(v, "RoughnessTexture"),
				Metalness = Tex(v, "MetalnessTexture"),
				BaseColorScale = new System.Numerics.Vector4(vector2, 1f),
				Opacity = Math.Clamp(F(v, "DiffuseAlpha", 1f), 0f, 1f),
				NormalStrength = F(v, "NormalAlpha", 1f),
				UvTransform = new System.Numerics.Vector4(F(v, "UVScaleX", 1f), F(v, "UVScaleY", 1f), F(v, "UVOffsetX", 0f), F(v, "UVOffsetY", 0f)),
				EmissiveColor = (flag ? vector2 : default(System.Numerics.Vector3)),
				EmissiveIntensity = (flag ? Intensity(F(v, "EmissiveEV", 4f)) : 0f)
			};
		}
		Dictionary<string, IRedType> defaults2;
		if (template.Contains("light_gradients"))
		{
			defaults2 = TemplateDefaults(template);
			System.Numerics.Vector3 vector3 = Color(v, "BottomColor") ?? Color(defaults2, "BottomColor") ?? new System.Numerics.Vector3(0.072f, 0.539f, 1f);
			System.Numerics.Vector3 vector4 = Color(v, "TopColor") ?? Color(defaults2, "TopColor") ?? new System.Numerics.Vector3(0f, 1f, 0.374f);
			System.Numerics.Vector3 vector5 = (vector3 + vector4) * 0.5f;
			return new SurfaceMaterial(key, SurfaceKind.LightGradient)
			{
				EmissiveColor = vector5,
				BaseColorScale = new System.Numerics.Vector4(vector5, 1f),
				EmissiveIntensity = 0.6f,
				Gradient = new LightGradient(vector3, vector4, P2("AdditiveAlphaBlend", 0f), P2("LerpGradient", 0f), P2("Multiplier", 1f), P2("MinProximityAlpha", 0.035f), P2("MaxProximityAlpha", 0.05f), P2("GroundPosition", 45f), P2("TopPosition", 200f), P2("GradientDirection", 0.704641f), P2("RoundGradientPosition", 0.150591f), P2("RoundGradientScale", 1f), P2("DistanceToSurfaceModifier", 100f))
			};
		}
		if (template.Contains("speedtree"))
		{
			return new SurfaceMaterial(key, SurfaceKind.Foliage)
			{
				BaseColor = Tex(v, "DiffuseMap"),
				Normal = Tex(v, "NormalMap"),
				AlphaThreshold = ((template.Contains("onesided") || template.Contains("seams")) ? 0f : 0.45f)
			};
		}
		if (EmissiveTemplates.Any(template.Contains))
		{
			System.Numerics.Vector3? vector6 = Color(v, "color", "Color", "ColorOneStart", "EmissiveColor", "EmissiveColor1");
			float ev = F(v, "EmissiveEV", F(v, "Emissive", 4f));
			ulong num3 = Tex(v, "MainTexture", "ParalaxTexture", "AdTexture", "SignTexture", "tex1", "DiffuseTexture");
			bool flag2 = num3 == 0L && !vector6.HasValue;
			System.Numerics.Vector3 vector7 = (flag2 ? new System.Numerics.Vector3(0.15f, 0.35f, 0.6f) : (vector6 ?? System.Numerics.Vector3.One));
			bool flag3 = template.Contains("parallaxscreen") || template.Contains("television_ad");
			float num4 = Math.Max(1f, F(v, "TilesWidth", 1f));
			float num5 = Math.Max(1f, F(v, "TilesHeight", 1f));
			return new SurfaceMaterial(key, SurfaceKind.Emissive)
			{
				BaseColor = num3,
				EmissiveColor = vector7,
				EmissiveIntensity = (flag2 ? 0.15f : Intensity(ev)),
				BaseColorScale = new System.Numerics.Vector4(vector7, 1f),
				Screen = new System.Numerics.Vector4((num4 * num5 > 1f) ? num4 : 0f, (num4 * num5 > 1f) ? num5 : 0f, Math.Max(0f, F(v, "PlaySpeed", 0f)), flag3 ? 1 : 0)
			};
		}
		ulong num6 = Tex(v, "BaseColor", "DiffuseTexture", "Diffuse", "DiffuseMap", "MainTexture");
		vector = V4(v, "BaseColorScale");
		System.Numerics.Vector4 vector9;
		if (!vector.HasValue)
		{
			System.Numerics.Vector3? vector8 = Color(v, "BaseColorScale");
			if (!vector8.HasValue)
			{
				vector9 = ((num6 == 0L) ? new System.Numerics.Vector4(0.45f, 0.45f, 0.45f, 1f) : System.Numerics.Vector4.One);
			}
			else
			{
				System.Numerics.Vector3 valueOrDefault2 = vector8.GetValueOrDefault();
				vector9 = new System.Numerics.Vector4(valueOrDefault2, 1f);
			}
		}
		else
		{
			vector9 = vector.GetValueOrDefault();
		}
		System.Numerics.Vector4 vector10 = vector9;
		System.Numerics.Vector3? vector11 = Color(v, "EmissiveColor", "EmissiveColor1");
		float num7 = F(v, "EmissiveEV", F(v, "Zone0EmissiveEV", 0f));
		ulong num8 = Tex(v, "Emissive", "EmissiveTexture");
		float num9 = F(v, "LayerTile", 1f);
		SurfaceMaterial surfaceMaterial2 = new SurfaceMaterial(key, SurfaceKind.Standard)
		{
			BaseColor = num6,
			Normal = Tex(v, "Normal", "NormalTexture", "NormalMap"),
			Roughness = Tex(v, "Roughness", "RoughnessTexture"),
			Metalness = Tex(v, "Metalness", "MetalnessTexture"),
			Emissive = num8
		};
		SurfaceMaterial surfaceMaterial3 = surfaceMaterial2;
		System.Numerics.Vector4 baseColorScale = vector10;
		baseColorScale.W = 1f;
		surfaceMaterial3.BaseColorScale = baseColorScale;
		surfaceMaterial2.UvTransform = new System.Numerics.Vector4(num9, num9, 0f, 0f);
		surfaceMaterial2.RoughnessScale = F(v, "RoughnessScale", 1f);
		surfaceMaterial2.RoughnessBias = F(v, "RoughnessBias", 0f);
		surfaceMaterial2.MetalnessScale = F(v, "MetalnessScale", 1f);
		surfaceMaterial2.MetalnessBias = F(v, "MetalnessBias", 0f);
		surfaceMaterial2.NormalStrength = F(v, "NormalStrength", 1f);
		SurfaceMaterial surfaceMaterial4 = surfaceMaterial2;
		float alphaThreshold;
		if (chain.Masked)
		{
			alphaThreshold = F(v, "AlphaThreshold", F(TemplateDefaults(template), "AlphaThreshold", 0.38f));
		}
		else
		{
			alphaThreshold = (cutUnmasked ? F(v, "AlphaThreshold", 0f) : 0f);
		}
		surfaceMaterial4.AlphaThreshold = alphaThreshold;
		surfaceMaterial2.EmissiveColor = vector11 ?? System.Numerics.Vector3.One;
		surfaceMaterial2.EmissiveIntensity = ((num7 > 0f && !template.Contains("proxy") && (num8 != 0L || vector11.HasValue)) ? Intensity(num7) : 0f);
		return surfaceMaterial2;
		float P(string name, float fallback)
		{
			return F(v, name, F(defaults, name, fallback));
		}
		float P2(string name, float fallback)
		{
			return F(v, name, F(defaults2, name, fallback));
		}
		ulong Picture(string name)
		{
			ulong num10 = Tex(v, name);
			if (num10 == 0L)
			{
				return Tex(defaults, name);
			}
			return num10;
		}
	}

	internal static float Intensity(float ev)
	{
		return Math.Clamp(0.25f + ev * 0.15f, 0.1f, 4f);
	}

	private SurfaceMaterial? Multilayer(Dictionary<string, IRedType> v)
	{
		ulong num = Tex(v, "MultilayerSetup");
		ulong num2 = Tex(v, "MultilayerMask");
		if (num != 0L && num2 != 0L)
		{
			MaterialLayer[] array = SurfaceSetup(num);
			if (array != null && array.Length > 0)
			{
				ulong num3 = Tex(v, "GlobalNormal");
				System.Numerics.Vector4? vector = V4(v, "GlobalNormalUVScale");
				System.Numerics.Vector4? vector2 = V4(v, "GlobalNormalUVBias");
				SurfaceMaterial surfaceMaterial = new SurfaceMaterial($"ml:{num:x16}:{num2:x16}:{num3:x16}", SurfaceKind.Multilayer)
				{
					Mask = num2,
					Layers = ImmutableCollectionsMarshal.AsImmutableArray(array.ToArray()),
					GlobalNormal = num3,
					NormalStrength = F(v, "GlobalNormalIntensity", 1f)
				};
				float? num4 = vector?.X;
				float x = ((num4.HasValue && num4.GetValueOrDefault() > 0f) ? vector.Value.X : 1f);
				num4 = vector?.Y;
				surfaceMaterial.GlobalNormalTransform = new System.Numerics.Vector4(x, (num4.HasValue && num4.GetValueOrDefault() > 0f) ? vector.Value.Y : 1f, vector2?.X ?? 0f, vector2?.Y ?? 0f);
				return surfaceMaterial;
			}
		}
		return null;
	}

	private MaterialLayer[]? SurfaceSetup(ulong hash)
	{
		return _surfaceSetups.GetOrAdd(hash, (ulong h) =>
		{
			try
			{
				return WithResource(h, (CR2WFile file) =>
				{
					if (!(file.RootChunk is Multilayer_Setup multilayer_Setup))
					{
						return (MaterialLayer[]?)null;
					}
					List<MaterialLayer> list = new List<MaterialLayer>(multilayer_Setup.Layers.Count);
					foreach (Multilayer_Layer layer in multilayer_Setup.Layers)
					{
						SurfaceLayerTemplate surfaceLayerTemplate = SurfaceTemplate(layer.Material.DepotPath.GetRedHash());
						System.Numerics.Vector3 colorScale = surfaceLayerTemplate?.ColorScales.GetValueOrDefault(Name(layer.ColorScale), System.Numerics.Vector3.One) ?? System.Numerics.Vector3.One;
						float normalStrength = (((object)surfaceLayerTemplate != null && (surfaceLayerTemplate.NormalStrengths.TryGetValue(Name(layer.NormalStrength), out var value) || surfaceLayerTemplate.NormalStrengths.TryGetValue("null", out value))) ? value : 1f);
						System.Numerics.Vector2 vector = Levels(surfaceLayerTemplate?.RoughIn, layer.RoughLevelsIn);
						System.Numerics.Vector2 vector2 = Levels(surfaceLayerTemplate?.RoughOut, layer.RoughLevelsOut);
						System.Numerics.Vector2 vector3 = Levels(surfaceLayerTemplate?.MetalIn, layer.MetalLevelsIn);
						System.Numerics.Vector2 vector4 = Levels(surfaceLayerTemplate?.MetalOut, layer.MetalLevelsOut);
						list.Add(new MaterialLayer(surfaceLayerTemplate?.Color ?? 0, surfaceLayerTemplate?.Normal ?? 0, surfaceLayerTemplate?.Roughness ?? 0, surfaceLayerTemplate?.Metalness ?? 0, colorScale, (float)layer.MatTile * (surfaceLayerTemplate?.Tiling ?? 1f), new System.Numerics.Vector2(layer.OffsetU, layer.OffsetV), layer.Opacity, normalStrength, new System.Numerics.Vector4(vector.X, vector.Y, vector2.X, vector2.Y), new System.Numerics.Vector4(vector3.X, vector3.Y, vector4.X, vector4.Y)));
					}
					return list.ToArray();
				});
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
			{
				return (MaterialLayer[]?)null;
			}
		});
		static System.Numerics.Vector2 Levels(Dictionary<string, System.Numerics.Vector2>? table, CName name)
		{
			if (table == null || (!table.TryGetValue(Name(name), out var value) && !table.TryGetValue("null", out value)))
			{
				return new System.Numerics.Vector2(1f, 0f);
			}
			return value;
		}
		static string Name(CName n)
		{
			return n.ToString() ?? "null";
		}
	}

	private SurfaceLayerTemplate? SurfaceTemplate(ulong hash)
	{
		if (hash != 0L)
		{
			return _surfaceTemplates.GetOrAdd(hash, (ulong h) =>
			{
				try
				{
					return WithResource(h, (CR2WFile file) =>
					{
						if (!(file.RootChunk is Multilayer_LayerTemplate { Overrides: var overrides } multilayer_LayerTemplate))
						{
							return (SurfaceLayerTemplate?)null;
						}
						Dictionary<string, System.Numerics.Vector3> dictionary = new Dictionary<string, System.Numerics.Vector3>(StringComparer.Ordinal);
						foreach (Multilayer_LayerTemplateOverridesColor item in overrides.ColorScale)
						{
							if (item.V.Count >= 3)
							{
								dictionary[item.N.ToString() ?? ""] = new System.Numerics.Vector3(item.V[0], item.V[1], item.V[2]);
							}
						}
						Dictionary<string, float> dictionary2 = new Dictionary<string, float>(StringComparer.Ordinal);
						foreach (Multilayer_LayerTemplateOverridesNormalStrength item2 in overrides.NormalStrength)
						{
							dictionary2[item2.N.ToString() ?? ""] = item2.V;
						}
						float num = multilayer_LayerTemplate.TilingMultiplier;
						return new SurfaceLayerTemplate(multilayer_LayerTemplate.ColorTexture.DepotPath.GetRedHash(), multilayer_LayerTemplate.NormalTexture.DepotPath.GetRedHash(), multilayer_LayerTemplate.RoughnessTexture.DepotPath.GetRedHash(), multilayer_LayerTemplate.MetalnessTexture.DepotPath.GetRedHash(), (num > 0f) ? num : 1f, dictionary, dictionary2, Levels(overrides.RoughLevelsIn), Levels(overrides.RoughLevelsOut), Levels(overrides.MetalLevelsIn), Levels(overrides.MetalLevelsOut));
					});
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
				{
					return (SurfaceLayerTemplate?)null;
				}
			});
		}
		return null;
		static Dictionary<string, System.Numerics.Vector2> Levels(CArray<Multilayer_LayerTemplateOverridesLevels> list)
		{
			Dictionary<string, System.Numerics.Vector2> dictionary = new Dictionary<string, System.Numerics.Vector2>(StringComparer.Ordinal);
			foreach (Multilayer_LayerTemplateOverridesLevels item3 in list)
			{
				if (item3.V.Count >= 2)
				{
					dictionary[item3.N.ToString() ?? ""] = new System.Numerics.Vector2(item3.V[0], item3.V[1]);
				}
			}
			return dictionary;
		}
	}

	private static ulong Tex(Dictionary<string, IRedType> v, params string[] keys)
	{
		foreach (string key in keys)
		{
			if (v.TryGetValue(key, out IRedType value) && value is IRedRef { DepotPath: var depotPath })
			{
				ulong redHash = depotPath.GetRedHash();
				if (redHash != 0L)
				{
					return redHash;
				}
			}
		}
		return 0uL;
	}

	private static float F(Dictionary<string, IRedType> v, string key, float fallback)
	{
		if (!v.TryGetValue(key, out IRedType value) || !(value is CFloat cFloat) || !float.IsFinite(cFloat))
		{
			return fallback;
		}
		return cFloat;
	}

	private static System.Numerics.Vector4? V4(Dictionary<string, IRedType> v, string key)
	{
		if (!v.TryGetValue(key, out IRedType value) || !(value is WolvenKit.RED4.Types.Vector4 vector))
		{
			return null;
		}
		return new System.Numerics.Vector4(vector.X, vector.Y, vector.Z, vector.W);
	}

	private static System.Numerics.Vector3? Color(Dictionary<string, IRedType> v, params string[] keys)
	{
		foreach (string key in keys)
		{
			if (v.TryGetValue(key, out IRedType value))
			{
				if (value is CColor cColor)
				{
					return new System.Numerics.Vector3(Linear(cColor.Red), Linear(cColor.Green), Linear(cColor.Blue));
				}
				if (value is WolvenKit.RED4.Types.Vector4 vector)
				{
					return new System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
				}
			}
		}
		return null;
	}

	private static float Linear(byte b)
	{
		return MathF.Pow((float)(int)b / 255f, 2.2f);
	}

	private string? TextureKey(ulong texture, ulong holder, int maximumSize, bool mask)
	{
		if (TextureCache != null && PerfSwitches.On("texture-cache"))
		{
			string entrySha = Provenance(holder).EntrySha1;
			if (entrySha != null && entrySha.Length == 40)
			{
				return TextureDiskCache.Key(texture, entrySha, maximumSize, mask);
			}
		}
		return null;
	}

	public Task<TextureData?> ReadTextureAsync(ulong hash, int maximumSize, CancellationToken cancellation = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			if (!_entries.ContainsKey(hash))
			{
				TextureData textureData = Decals?.Texture(hash, maximumSize);
				if ((object)textureData != null)
				{
					return textureData;
				}
			}
			if (!_entries.ContainsKey(hash))
			{
				TextureData textureData2 = Vfx?.Texture(hash, maximumSize);
				if ((object)textureData2 != null)
				{
					return textureData2;
				}
			}
			if (!_entries.ContainsKey(hash) && _embeddedTextures.TryGetValue(hash, out var value))
			{
				string text = TextureKey(hash, value, maximumSize, mask: false);
				if (text != null)
				{
					TextureData textureData3 = TextureCache.ReadTexture(text);
					if ((object)textureData3 != null)
					{
						return textureData3;
					}
				}
				try
				{
					TextureData textureData4 = WithResource(value, (CR2WFile file) => (!(file.EmbeddedFiles.FirstOrDefault((ICR2WEmbeddedFile e) => e.FileName.GetRedHash() == hash)?.Content is CBitmapTexture texture)) ? null : TextureMips(texture, maximumSize));
					if (text != null && (object)textureData4 != null)
					{
						TextureCache.Store(text, textureData4);
					}
					return textureData4;
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException || ex is ArgumentException) ? true : false)
				{
					return (TextureData)null;
				}
			}
			string text2 = (_entries.ContainsKey(hash) ? TextureKey(hash, hash, maximumSize, mask: false) : null);
			if (text2 != null)
			{
				TextureData textureData5 = TextureCache.ReadTexture(text2);
				if ((object)textureData5 != null)
				{
					return textureData5;
				}
			}
			try
			{
				TextureData textureData6 = WithResource(hash, (CR2WFile file) => (!(file.RootChunk is CBitmapTexture texture)) ? null : TextureMips(texture, maximumSize));
				if (text2 != null && (object)textureData6 != null)
				{
					TextureCache.Store(text2, textureData6);
				}
				return textureData6;
			}
			catch (Exception ex2) when ((ex2 is InvalidDataException || ex2 is NotSupportedException || ex2 is IOException || ex2 is InvalidCastException || ex2 is ArgumentException) ? true : false)
			{
				return (TextureData)null;
			}
		}, cancellation);
	}

	public Task<MaskData?> ReadMaskAsync(ulong hash, int maximumSize, CancellationToken cancellation = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			string text = (_entries.ContainsKey(hash) ? TextureKey(hash, hash, maximumSize, mask: true) : null);
			if (text != null)
			{
				MaskData maskData = TextureCache.ReadMask(text);
				if ((object)maskData != null)
				{
					return maskData;
				}
			}
			MaskData maskData2 = DecodeMask(hash, maximumSize);
			if (text != null && (object)maskData2 != null)
			{
				TextureCache.Store(text, maskData2);
			}
			return maskData2;
		}, cancellation);
	}

	private MaskData? DecodeMask(ulong hash, int maximumSize)
	{
		try
		{
			return WithResource(hash, (CR2WFile file) =>
			{
				if (!(file.RootChunk is Multilayer_Mask mask))
				{
					return (MaskData?)null;
				}
				MaskImage[] array = ReadMasks(mask, maximumSize);
				if (array.Length == 0)
				{
					return (MaskData?)null;
				}
				int width = array[0].Width;
				int height = array[0].Height;
				byte[] array2 = new byte[width * height * array.Length];
				for (int i = 0; i < array.Length; i++)
				{
					array[i].Values.AsSpan(0, width * height).CopyTo(array2.AsSpan(i * width * height));
				}
				return new MaskData(width, height, array.Length, array2);
			});
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException || ex is ArgumentException) ? true : false)
		{
			return null;
		}
	}

	public static int RowPitch(uint declared, int rowBytes, int rows, uint levelBytes)
	{
		if (declared < rowBytes || (rows - 1) * declared + rowBytes > levelBytes)
		{
			return rowBytes;
		}
		return (int)declared;
	}

	internal static TextureData? TextureMips(CBitmapTexture texture, int maximum)
	{
		if (!(texture.RenderTextureResource.RenderResourceBlobPC.Chunk is rendRenderTextureBlobPC { Header: var header } rendRenderTextureBlobPC2))
		{
			return null;
		}
		int num = (ushort)header.SizeInfo.Width;
		int num2 = (ushort)header.SizeInfo.Height;
		int count = header.MipMapInfo.Count;
		if (num <= 0 || num2 <= 0 || count == 0)
		{
			return null;
		}
		Enums.ETextureCompression eTextureCompression = texture.Setup.Compression;
		Enums.ETextureRawFormat eTextureRawFormat = texture.Setup.RawFormat;
		TextureEncoding? textureEncoding;
		switch (eTextureCompression)
		{
		case Enums.ETextureCompression.TCM_None:
			textureEncoding = eTextureRawFormat switch
			{
				Enums.ETextureRawFormat.TRF_Grayscale => (TextureEncoding?)TextureEncoding.R8, 
				Enums.ETextureRawFormat.TRF_TrueColor => TextureEncoding.Rgba8, 
				_ => null, 
			};
			break;
		case Enums.ETextureCompression.TCM_DXTNoAlpha:
			textureEncoding = TextureEncoding.BC1;
			break;
		case Enums.ETextureCompression.TCM_DXTAlpha:
		case Enums.ETextureCompression.TCM_DXTAlphaLinear:
			textureEncoding = TextureEncoding.BC3;
			break;
		case Enums.ETextureCompression.TCM_QualityR:
			textureEncoding = TextureEncoding.BC4;
			break;
		case Enums.ETextureCompression.TCM_Normalmap:
		case Enums.ETextureCompression.TCM_QualityRG:
		case Enums.ETextureCompression.TCM_Normals:
			textureEncoding = TextureEncoding.BC5;
			break;
		case Enums.ETextureCompression.TCM_QualityColor:
			textureEncoding = TextureEncoding.BC7;
			break;
		default:
			textureEncoding = null;
			break;
		}
		TextureEncoding? textureEncoding2 = textureEncoding;
		if (textureEncoding2.HasValue)
		{
			TextureEncoding valueOrDefault = textureEncoding2.GetValueOrDefault();
			bool flag = valueOrDefault - 6 <= TextureEncoding.BC2;
			bool flag2 = !flag;
			int num3;
			switch (valueOrDefault)
			{
			case TextureEncoding.BC1:
			case TextureEncoding.BC4:
				num3 = 8;
				break;
			case TextureEncoding.R8:
				num3 = 1;
				break;
			case TextureEncoding.Rgba8:
				num3 = 4;
				break;
			default:
				num3 = 16;
				break;
			}
			int num4 = num3;
			int i;
			for (i = 0; i + 1 < count && Math.Max(num >> i, num2 >> i) > maximum; i++)
			{
			}
			while (flag2 && i > 0 && ((num >> i) % 4 != 0 || (num2 >> i) % 4 != 0))
			{
				i--;
			}
			int num5 = Math.Max(1, num >> i);
			int num6 = Math.Max(1, num2 >> i);
			if (flag2 && (num5 % 4 != 0 || num6 % 4 != 0))
			{
				return null;
			}
			byte[] bytes = rendRenderTextureBlobPC2.TextureData.Buffer.GetBytes();
			List<byte[]> list = new List<byte[]>();
			List<int> list2 = new List<int>();
			for (int j = i; j < count; j++)
			{
				int num7 = Math.Max(1, num >> j);
				int num8 = Math.Max(1, num2 >> j);
				int num9 = (flag2 ? ((num8 + 3) / 4) : num8);
				int num10 = (flag2 ? ((num7 + 3) / 4 * num4) : (num7 * num4));
				rendRenderTextureBlobMipMapInfo rendRenderTextureBlobMipMapInfo2 = header.MipMapInfo[j];
				int num11 = (int)(uint)rendRenderTextureBlobMipMapInfo2.Placement.Offset;
				int num12 = RowPitch(rendRenderTextureBlobMipMapInfo2.Layout.RowPitch, num10, num9, rendRenderTextureBlobMipMapInfo2.Placement.Size);
				if (num11 < 0 || num11 + (long)(num9 - 1) * (long)num12 + num10 > bytes.Length)
				{
					break;
				}
				byte[] array = new byte[num9 * num10];
				for (int k = 0; k < num9; k++)
				{
					bytes.AsSpan(num11 + k * num12, num10).CopyTo(array.AsSpan(k * num10));
				}
				list.Add(array);
				list2.Add(num10);
			}
			if (list.Count == 0)
			{
				return null;
			}
			flag = texture.Setup.IsGamma;
			if (flag)
			{
				bool flag3;
				switch (valueOrDefault)
				{
				case TextureEncoding.BC1:
				case TextureEncoding.BC2:
				case TextureEncoding.BC3:
				case TextureEncoding.BC7:
				case TextureEncoding.Rgba8:
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag = flag3;
			}
			bool srgb = flag;
			return new TextureData(num5, num6, valueOrDefault, srgb, list.ToArray(), list2.ToArray());
		}
		return null;
	}

	public MeshMaterials DescribeMaterials(ulong hash)
	{
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			throw new FileNotFoundException($"Unknown resource hash: {hash}");
		}
		using MemoryStream input = ExtractEntry(value, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException("CR2W read failed.");
		}
		using (file)
		{
			if (!(file.RootChunk is CMesh { Appearances: var appearances } cMesh))
			{
				throw new NotSupportedException("Not a mesh.");
			}
			MeshAppearanceInfo[] appearances2 = (from a in appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>()
				select new MeshAppearanceInfo(a.Name.ToString() ?? "", a.ChunkMaterials.Select((CName m) => m.ToString() ?? "").ToArray())).ToArray();
			List<MaterialSlot> list = new List<MaterialSlot>();
			for (int num = 0; num < cMesh.MaterialEntries.Count; num++)
			{
				CMeshMaterialEntry cMeshMaterialEntry = cMesh.MaterialEntries[num];
				string name = cMeshMaterialEntry.Name.ToString() ?? $"material {num}";
				int num2 = (ushort)cMeshMaterialEntry.Index;
				if ((bool)cMeshMaterialEntry.IsLocalInstance)
				{
					IMaterial material;
					if (num2 < cMesh.LocalMaterialBuffer.Materials.Count)
					{
						material = cMesh.LocalMaterialBuffer.Materials[num2];
					}
					else if (num2 < cMesh.LocalMaterialInstances.Count)
					{
						material = cMesh.LocalMaterialInstances[num2].Chunk;
					}
					else
					{
						material = ((num2 < cMesh.PreloadLocalMaterialInstances.Count) ? cMesh.PreloadLocalMaterialInstances[num2].Chunk : null);
					}
					list.Add(Describe(num, name, local: true, null, material));
				}
				else
				{
					string reference = ((num2 < cMesh.ExternalMaterials.Count) ? (cMesh.ExternalMaterials[num2].DepotPath.GetResolvedText() ?? cMesh.ExternalMaterials[num2].DepotPath.GetRedHash().ToString()) : null);
					list.Add(new MaterialSlot(num, name, Local: false, reference, null, Array.Empty<MaterialValue>()));
				}
			}
			return new MeshMaterials(value.FileName, appearances2, list.ToArray());
		}
	}

	private static MaterialSlot Describe(int index, string name, bool local, string? reference, IMaterial? material)
	{
		if (!(material is CMaterialInstance { BaseMaterial: { DepotPath: var depotPath } } cMaterialInstance))
		{
			return new MaterialSlot(index, name, local, reference, material?.GetType().Name, Array.Empty<MaterialValue>());
		}
		string baseMaterial2 = depotPath.GetResolvedText() ?? cMaterialInstance.BaseMaterial.DepotPath.GetRedHash().ToString();
		MaterialValue[] values = cMaterialInstance.Values.Select((CKeyValuePair v) => new MaterialValue(v.Key.ToString() ?? "", v.Value?.GetType().Name ?? "null", Format(v.Value))).ToArray();
		return new MaterialSlot(index, name, local, reference, baseMaterial2, values);
	}

	private static string Format(IRedType? value)
	{
		if (value != null)
		{
			if (!(value is IRedRef { DepotPath: var depotPath } redRef))
			{
				if (!(value is CColor cColor))
				{
					if (!(value is WolvenKit.RED4.Types.Vector4 vector))
					{
						if (!(value is CFloat cFloat))
						{
							if (value is CName cName)
							{
								return cName.ToString() ?? "";
							}
							return value.GetType().Name;
						}
						return ((float)cFloat).ToString("0.###", CultureInfo.InvariantCulture);
					}
					return $"({vector.X:0.###},{vector.Y:0.###},{vector.Z:0.###},{vector.W:0.###})";
				}
				return $"rgba({cColor.Red},{cColor.Green},{cColor.Blue},{cColor.Alpha})";
			}
			return depotPath.GetResolvedText() ?? redRef.DepotPath.GetRedHash().ToString();
		}
		return "";
	}

	public NativePopulationCatalog NativePopulation()
	{
		lock (_nativePopulationLock)
		{
			return _nativePopulation ?? (_nativePopulation = NativePopulationCatalog.Load(this));
		}
	}

	private ElementProperties? PopulationOf(worldNode node, ulong reference)
	{
		ElementProperties elementProperties;
		if (node is worldCompiledCommunityAreaNode node2)
		{
			CommunitySettings communitySettings = NativePopulation().Community(node2);
			elementProperties = (((object)communitySettings != null && communitySettings.Entries.Length > 0) ? new ElementProperties(ElementKind.Community)
			{
				Community = communitySettings
			} : null);
		}
		else
		{
			elementProperties = PopulationNodes.Read(node);
			WorkspotSettings workspotSettings = elementProperties?.Workspot;
			if ((object)workspotSettings != null)
			{
				if (!NativePopulation().Workspots.TryGetValue(reference, out NativeWorkspotState value))
				{
					return null;
				}
				elementProperties = elementProperties with
				{
					Workspot = workspotSettings with
					{
						Enabled = value.Enabled
					}
				};
			}
		}
		if ((object)elementProperties == null)
		{
			return null;
		}
		try
		{
			return elementProperties.Validated();
		}
		catch (InvalidDataException)
		{
			return null;
		}
	}

	internal static OccluderGeometry? ReadOccluderGeometry(CMesh mesh)
	{
		foreach (CHandle<meshMeshParameter> parameter in mesh.Parameters)
		{
			meshMeshParameter chunk = parameter.Chunk;
			if (chunk == null)
			{
				continue;
			}
			Type type = chunk.GetType();
			object obj = type.GetProperty("OccluderResource")?.GetValue(chunk);
			if (obj == null || !(obj.GetType().GetProperty("Chunk")?.GetValue(obj) is visOccluderMeshResource visOccluderMeshResource2))
			{
				continue;
			}
			byte[] bytes = visOccluderMeshResource2.Vertices.Buffer.GetBytes();
			byte[] bytes2 = visOccluderMeshResource2.Indices.Buffer.GetBytes();
			if (bytes.Length < 36 || bytes2.Length < 6)
			{
				continue;
			}
			System.Numerics.Vector3 vector = new System.Numerics.Vector3(visOccluderMeshResource2.BoundingBox.Min.X, visOccluderMeshResource2.BoundingBox.Min.Y, visOccluderMeshResource2.BoundingBox.Min.Z);
			System.Numerics.Vector3 vector2 = new System.Numerics.Vector3(visOccluderMeshResource2.BoundingBox.Max.X, visOccluderMeshResource2.BoundingBox.Max.Y, visOccluderMeshResource2.BoundingBox.Max.Z);
			System.Numerics.Vector3[] positions = null;
			int[] array = new int[2] { 12, 16 };
			foreach (int num in array)
			{
				if (bytes.Length % num == 0)
				{
					Span<float> span = MemoryMarshal.Cast<byte, float>(bytes.AsSpan());
					System.Numerics.Vector3[] array2 = new System.Numerics.Vector3[bytes.Length / num];
					bool flag = true;
					float num2 = 0.01f + (vector2 - vector).Length() * 0.001f;
					for (int j = 0; (j < array2.Length) & flag; j++)
					{
						System.Numerics.Vector3 vector3 = new System.Numerics.Vector3(span[j * num / 4], span[j * num / 4 + 1], span[j * num / 4 + 2]);
						flag = float.IsFinite(vector3.X) && float.IsFinite(vector3.Y) && float.IsFinite(vector3.Z) && vector3.X >= vector.X - num2 && vector3.Y >= vector.Y - num2 && vector3.Z >= vector.Z - num2 && vector3.X <= vector2.X + num2 && vector3.Y <= vector2.Y + num2 && vector3.Z <= vector2.Z + num2;
						array2[j] = vector3;
					}
					if (flag)
					{
						positions = array2;
						break;
					}
				}
			}
			if (positions == null)
			{
				continue;
			}
			uint[] array3 = null;
			if (bytes2.Length % 2 == 0)
			{
				Span<ushort> span2 = MemoryMarshal.Cast<byte, ushort>(bytes2.AsSpan());
				if (span2.Length % 3 == 0)
				{
					array3 = new uint[span2.Length];
					for (int k = 0; k < span2.Length; k++)
					{
						array3[k] = span2[k];
					}
				}
				if (array3 != null && array3.Any((uint num3) => num3 >= positions.Length))
				{
					array3 = null;
				}
			}
			if (array3 == null && bytes2.Length % 12 == 0)
			{
				array3 = MemoryMarshal.Cast<byte, uint>(bytes2.AsSpan()).ToArray();
				if (array3.Any((uint num3) => num3 >= positions.Length))
				{
					array3 = null;
				}
			}
			if (array3 != null && array3.Length >= 3)
			{
				string defaultType = type.GetProperty("DefaultOccluderType")?.GetValue(chunk)?.ToString() ?? "";
				return new OccluderGeometry(positions, array3, visOccluderMeshResource2.TwoSided, defaultType, bytes.Length, bytes2.Length);
			}
		}
		return null;
	}

	private static MeshAsset? OccluderAsMesh(CMesh mesh, string path, string sourceHash, string archive, double milliseconds)
	{
		OccluderGeometry occluderGeometry = ReadOccluderGeometry(mesh);
		if ((object)occluderGeometry == null)
		{
			return null;
		}
		System.Numerics.Vector3[] array = occluderGeometry.Positions.Select(Coordinates.GameToView).ToArray();
		System.Numerics.Vector3[] array2 = RecalculateNormals(array, occluderGeometry.Indices);
		MeshVertex[] array3 = new MeshVertex[array.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array3[i] = new MeshVertex(array[i], SafeNormal(array2[i]));
		}
		MeshPart meshPart = new MeshPart("occluder", 1u, array3, occluderGeometry.Indices);
		meshPart.Validate();
		int num = 1;
		List<MeshPart> list = new List<MeshPart>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = meshPart;
		List<MeshPart> list2 = list;
		return new MeshAsset(path, sourceHash, list2.ToArray(), MeshBounds(list2), archive, milliseconds);
	}

	public OccluderGeometry? MeshOccluderOf(ulong hash)
	{
		return _meshOccluders.GetOrAdd(hash, (ulong h) =>
		{
			try
			{
				return WithResource(h, (CR2WFile file) => (!(file.RootChunk is CMesh mesh)) ? null : ReadOccluderGeometry(mesh));
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
			{
				return (OccluderGeometry?)null;
			}
		});
	}

	public IEnumerable<string> DumpOccluderMesh(string path)
	{
		ulong hash = FNV1A64HashAlgorithm.HashString(path);
		List<string> lines = new List<string>();
		try
		{
			WithResource(hash, (CR2WFile file) =>
			{
				if (!(file.RootChunk is CMesh cMesh))
				{
					lines.Add("not a mesh");
					return (object?)null;
				}
				List<string> list = lines;
				string text;
				if (cMesh != null)
				{
					CHandle<IRenderResourceBlob> renderResourceBlob = cMesh.RenderResourceBlob;
					if (renderResourceBlob != null && renderResourceBlob.Chunk is rendRenderMeshBlob)
					{
						text = "yes";
						goto IL_0055;
					}
				}
				text = "none";
				goto IL_0055;
				IL_0055:
				list.Add("render buffer: " + text);
				OccluderGeometry occluderGeometry = ReadOccluderGeometry(cMesh);
				if ((object)occluderGeometry == null)
				{
					lines.Add("no occluder among its parameters (or an unknown layout)");
					return (object?)null;
				}
				System.Numerics.Vector3 vector = occluderGeometry.Positions.Aggregate(System.Numerics.Vector3.Min);
				System.Numerics.Vector3 vector2 = occluderGeometry.Positions.Aggregate(System.Numerics.Vector3.Max);
				lines.Add(FormattableString.Invariant($"occluder: {occluderGeometry.Positions.Length} vertices ({occluderGeometry.VertexBytes} bytes), {occluderGeometry.Indices.Length / 3} triangles ({occluderGeometry.IndexBytes} bytes), two-sided {occluderGeometry.TwoSided}, default type {occluderGeometry.DefaultType}"));
				lines.Add(FormattableString.Invariant($"  game axes: x {vector.X:0.###}..{vector2.X:0.###}  y {vector.Y:0.###}..{vector2.Y:0.###}  z {vector.Z:0.###}..{vector2.Z:0.###}"));
				foreach (System.Numerics.Vector3 item in occluderGeometry.Positions.Take(8))
				{
					lines.Add(FormattableString.Invariant($"  ({item.X:0.###}, {item.Y:0.###}, {item.Z:0.###})"));
				}
				return file;
			});
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException || ex is InvalidCastException) ? true : false)
		{
			lines.Add("unreadable: " + ex.Message);
		}
		return lines;
	}

	public IReadOnlyList<ChunkSide> ChunkSides(ulong hash)
	{
		return WithResource(hash, (CR2WFile file) =>
		{
			if (!(file.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk }, Appearances: var appearances } cMesh))
			{
				return (List<ChunkSide>?)null;
			}
			CArray<CName> cArray = appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>().FirstOrDefault()?.ChunkMaterials;
			bool[] array = ChunkOneSided(cMesh, chunk);
			List<ChunkSide> list = new List<ChunkSide>();
			for (int num = 0; num < chunk.Header.RenderChunkInfos.Count; num++)
			{
				rendChunk rendChunk2 = chunk.Header.RenderChunkInfos[num];
				string text = ((cArray != null && num < cArray.Count) ? (cArray[num].ToString() ?? "") : "");
				string template = SlotTemplate(cMesh, text);
				list.Add(new ChunkSide(num, (byte)rendChunk2.LodMask, ((Enums.EMeshChunkFlags)rendChunk2.RenderMask/*cast due to constrained. prefix*/).ToString(), array[num], text, template, AlphaNote(cMesh, text, template)));
			}
			return list;
		}) ?? new List<ChunkSide>();
	}

	private string AlphaNote(CMesh mesh, string name, string template)
	{
		CMeshMaterialEntry cMeshMaterialEntry = mesh.MaterialEntries.FirstOrDefault((CMeshMaterialEntry e) => e.Name.ToString() == name);
		if (cMeshMaterialEntry == null)
		{
			return "";
		}
		int num = (ushort)cMeshMaterialEntry.Index;
		CMaterialInstance cMaterialInstance = null;
		MaterialChain materialChain;
		if ((bool)cMeshMaterialEntry.IsLocalInstance)
		{
			cMaterialInstance = ((num < mesh.LocalMaterialBuffer.Materials.Count) ? mesh.LocalMaterialBuffer.Materials[num] : ((num < mesh.LocalMaterialInstances.Count) ? mesh.LocalMaterialInstances[num].Chunk : ((num < mesh.PreloadLocalMaterialInstances.Count) ? mesh.PreloadLocalMaterialInstances[num].Chunk : null))) as CMaterialInstance;
			materialChain = Chain(cMaterialInstance, 0);
		}
		else
		{
			materialChain = ExternalChain((num < mesh.ExternalMaterials.Count) ? mesh.ExternalMaterials[num].DepotPath.GetRedHash() : 0, 0);
		}
		string value = (((object)materialChain != null && materialChain.Values.TryGetValue("AlphaThreshold", out IRedType value2) && value2 is CFloat cFloat) ? ((float)cFloat).ToString("0.###", CultureInfo.InvariantCulture) : "-");
		string value3 = ((TemplateDefaults(template).TryGetValue("AlphaThreshold", out IRedType value4) && value4 is CFloat cFloat2) ? ((float)cFloat2).ToString("0.###", CultureInfo.InvariantCulture) : "-");
		return $"mask {((cMaterialInstance == null) ? "?" : (cMaterialInstance.EnableMask ? "on" : "off"))} chain-mask {(((object)materialChain != null && materialChain.Masked) ? "on" : "off")} threshold {value} default {value3}";
	}

	public string DescribeTexture(ulong hash)
	{
		string path = TexturePath(hash) ?? "(not in the archives)";
		try
		{
			return WithResource(hash, (CR2WFile file) =>
			{
				if (file.RootChunk is CBitmapTexture cBitmapTexture)
				{
					string value = ((cBitmapTexture.RenderTextureResource.RenderResourceBlobPC.Chunk is rendRenderTextureBlobPC rendRenderTextureBlobPC2) ? $"{rendRenderTextureBlobPC2.Header.SizeInfo.Width}x{rendRenderTextureBlobPC2.Header.SizeInfo.Height} mips {rendRenderTextureBlobPC2.Header.MipMapInfo.Count} type {rendRenderTextureBlobPC2.Header.TextureInfo.Type} slices {rendRenderTextureBlobPC2.Header.TextureInfo.SliceCount} data {rendRenderTextureBlobPC2.TextureData.Buffer.GetBytes().Length} pitch {((rendRenderTextureBlobPC2.Header.MipMapInfo.Count > 0) ? ((uint)rendRenderTextureBlobPC2.Header.MipMapInfo[0].Layout.RowPitch) : 0)}" : ("no PC blob (" + (cBitmapTexture.RenderTextureResource.RenderResourceBlobPC.Chunk?.GetType().Name ?? "none") + ")"));
					TextureData textureData = TextureMips(cBitmapTexture, 1024);
					return $"{hash:x16} {path}: {cBitmapTexture.Width}x{cBitmapTexture.Height} {cBitmapTexture.Setup.Compression} {cBitmapTexture.Setup.RawFormat} gamma {cBitmapTexture.Setup.IsGamma} group {cBitmapTexture.Setup.Group} streamable {cBitmapTexture.Setup.IsStreamable} | {value} | loader: {(((object)textureData == null) ? "REFUSED" : $"{textureData.Width}x{textureData.Height} {textureData.Encoding} {textureData.Mips.Length} mips")}";
				}
				return $"{hash:x16} {path}: a {file.RootChunk.GetType().Name}, not a texture";
			}) ?? $"{hash:x16} {path}: unreadable";
		}
		catch (Exception ex)
		{
			return $"{hash:x16} {path}: {ex.GetType().Name} {ex.Message}";
		}
	}

	public IReadOnlyList<(string Stage, string Cull)> TemplatePasses(ulong hash)
	{
		return WithResource(hash, (CR2WFile file) => (file.RootChunk is CMaterialTemplate { Techniques: var techniques }) ? (from p in techniques.SelectMany((MaterialTechnique t) => t.Passes)
			select (p.StagePassNameRegular.ToString() ?? "", p.RasterizerMode.CullMode.ToString() + ((p.RasterizerMode.FrontWinding.ToString() == "FRONTFACE_CW") ? "" : ("/" + p.RasterizerMode.FrontWinding)))).ToList() : null) ?? new List<(string, string)>();
	}

	public IEnumerable<(string Path, ulong Hash)> MaterialTemplates()
	{
		return (from e in _entries.Values.Where((FileEntry e) =>
			{
				string fileName = e.FileName;
				return fileName != null && fileName.Length > 0 && (e.Extension.Equals(".mt", StringComparison.OrdinalIgnoreCase) || e.Extension.Equals(".remt", StringComparison.OrdinalIgnoreCase));
			})
			select (e.FileName, Key: e.Key)).OrderBy(((string, ulong Key) e) => e.Item1, StringComparer.OrdinalIgnoreCase);
	}

	public IReadOnlyList<(string Material, string Template, string[] Keys, System.Numerics.Vector3 Scale, bool Flip, float Hide, System.Numerics.Vector3 Position)> DecalSurvey(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream input = ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		List<(string, string, string[], System.Numerics.Vector3, bool, float, System.Numerics.Vector3)> list = new List<(string, string, string[], System.Numerics.Vector3, bool, float, System.Numerics.Vector3)>();
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			if (!(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
			{
				return list;
			}
			foreach (worldCompiledNodeInstanceSetupInfo item in worldNodeDataBuffer2)
			{
				if (worldStreamingSector2.Nodes[item.NodeIndex()].Chunk is worldStaticDecalNode worldStaticDecalNode2)
				{
					MaterialChain materialChain = ExternalChain(worldStaticDecalNode2.Material.DepotPath.GetRedHash(), 0);
					list.Add((worldStaticDecalNode2.Material.DepotPath.GetResolvedText() ?? "", materialChain?.Template ?? "", materialChain?.Values.Keys.ToArray() ?? Array.Empty<string>(), new System.Numerics.Vector3(item.Scale.X, item.Scale.Y, item.Scale.Z), (bool)worldStaticDecalNode2.HorizontalFlip || (bool)worldStaticDecalNode2.VerticalFlip, worldStaticDecalNode2.AutoHideDistance, new System.Numerics.Vector3(item.Transform.Position.X, item.Transform.Position.Y, item.Transform.Position.Z)));
				}
			}
		}
		return list;
	}

	public IEnumerable<string> DumpSetupFields(ulong sectorHash, ulong id, int placementIndex)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			for (int i = 0; i < setups.Count; i++)
			{
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = setups[i];
				string text;
				if (worldCompiledNodeInstanceSetupInfo2.PlacementId() == id)
				{
					text = "patchedNode";
				}
				else if (worldCompiledNodeInstanceSetupInfo2.GlobalRef() == id)
				{
					text = "globalNodeId";
				}
				else if (worldCompiledNodeInstanceSetupInfo2.ProxyRef() == id)
				{
					text = "proxyMeshId";
				}
				else
				{
					text = (((ulong)worldCompiledNodeInstanceSetupInfo2.ExternalInplaceResourceHash.DepotPath == id) ? "externalInplace" : null);
				}
				if (text != null)
				{
					yield return $"id found in setup {i} ({text}) {sector.Nodes[worldCompiledNodeInstanceSetupInfo2.NodeIndex()].Chunk?.GetType().Name}";
				}
			}
			if (placementIndex < setups.Count)
			{
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo3 = setups[placementIndex];
				yield return $"setup {placementIndex}: {sector.Nodes[worldCompiledNodeInstanceSetupInfo3.NodeIndex()].Chunk?.GetType().Name} node {worldCompiledNodeInstanceSetupInfo3.NodeIndex()} entry {worldCompiledNodeInstanceSetupInfo3.InstanceIndex} patched {worldCompiledNodeInstanceSetupInfo3.PlacementId():X16} global {worldCompiledNodeInstanceSetupInfo3.GlobalRef():X16} proxy {worldCompiledNodeInstanceSetupInfo3.ProxyRef():X16} at {worldCompiledNodeInstanceSetupInfo3.Position()}";
			}
		}
	}

	public IReadOnlyDictionary<string, int> NodeCensus(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream input = ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			if (!(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
			{
				return dictionary;
			}
			foreach (worldCompiledNodeInstanceSetupInfo item in worldNodeDataBuffer2)
			{
				string key = worldStreamingSector2.Nodes[item.NodeIndex()].Chunk?.GetType().Name ?? "(empty)";
				dictionary[key] = dictionary.GetValueOrDefault(key) + 1;
			}
		}
		return dictionary;
	}

	public IEnumerable<string> DumpTemplateParameters(string template)
	{
		foreach (var (text2, redType2) in TemplateDefaults(template.Trim().ToLowerInvariant()).OrderBy((KeyValuePair<string, IRedType> p) => p.Key, StringComparer.Ordinal))
		{
			string text3 = text2;
			string text4;
			if (redType2 is CFloat cFloat)
			{
				text4 = ((float)cFloat).ToString(CultureInfo.InvariantCulture);
			}
			else if (redType2 is CColor cColor)
			{
				text4 = $"color {cColor.Red},{cColor.Green},{cColor.Blue},{cColor.Alpha}";
			}
			else if (redType2 is WolvenKit.RED4.Types.Vector4 vector)
			{
				text4 = FormattableString.Invariant($"vec4 {(float)vector.X},{(float)vector.Y},{(float)vector.Z},{(float)vector.W}");
			}
			else
			{
				text4 = ((!(redType2 is IRedRef redRef)) ? (redType2.GetType().Name + " " + redType2) : ("ref " + (redRef.DepotPath.GetResolvedText() ?? redRef.DepotPath.GetRedHash().ToString("x16")) + ((redRef.DepotPath.GetRedHash() != 0L && EntryOrNull(redRef.DepotPath.GetRedHash()) == null) ? "  (not in the archives)" : "")));
			}
			yield return text3 + " = " + text4;
		}
	}

	public string MeshObjectType(ulong hash)
	{
		try
		{
			return WithResource(hash, (CR2WFile file) => (!(file.RootChunk is CMesh { ObjectType: var objectType })) ? "(not a mesh)" : objectType.ToString()) ?? "(unreadable)";
		}
		catch (Exception ex)
		{
			return "(" + ex.GetType().Name + ")";
		}
	}

	public IReadOnlyList<(bool Threshold, float Angle, bool Stretch, float Alpha, string Mode, string Surface, string Material)> DecalFacingSurvey(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream input = ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		List<(bool, float, bool, float, string, string, string)> list = new List<(bool, float, bool, float, string, string, string)>();
		using (file)
		{
			worldStreamingSector worldStreamingSector2 = (worldStreamingSector)file.RootChunk;
			if (!(worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2))
			{
				return list;
			}
			foreach (worldCompiledNodeInstanceSetupInfo item in worldNodeDataBuffer2)
			{
				if (worldStreamingSector2.Nodes[item.NodeIndex()].Chunk is worldStaticDecalNode worldStaticDecalNode2)
				{
					list.Add((worldStaticDecalNode2.EnableNormalTreshold, worldStaticDecalNode2.NormalThreshold, worldStaticDecalNode2.IsStretchingEnabled, worldStaticDecalNode2.Alpha, worldStaticDecalNode2.DecalRenderMode.ToString(), worldStaticDecalNode2.SurfaceType.ToString(), Path.GetFileName(worldStaticDecalNode2.Material.DepotPath.GetResolvedText() ?? "")));
				}
			}
		}
		return list;
	}

	public IEnumerable<string> DumpDecalsNear(ulong sectorHash, System.Numerics.Vector3 point, float radius, bool materials = true)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer setups = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			for (int i = 0; i < setups.Count; i++)
			{
				worldNode chunk = sector.Nodes[setups[i].NodeIndex()].Chunk;
				if (!(chunk is worldStaticDecalNode node))
				{
					continue;
				}
				worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = setups[i];
				System.Numerics.Vector3 value = new System.Numerics.Vector3(worldCompiledNodeInstanceSetupInfo2.Transform.Position.X, worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y, worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z);
				if (System.Numerics.Vector3.Distance(value, point) > radius)
				{
					continue;
				}
				string path = node.Material.DepotPath.GetResolvedText() ?? node.Material.DepotPath.GetRedHash().ToString("x16");
				yield return $"placement {i} node {worldCompiledNodeInstanceSetupInfo2.NodeIndex()} {node.DebugName} pos ({value.X:F3},{value.Y:F3},{value.Z:F3}) rot ({worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.I:F4},{worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.J:F4},{worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.K:F4},{worldCompiledNodeInstanceSetupInfo2.Transform.Orientation.R:F4}) scale ({worldCompiledNodeInstanceSetupInfo2.Scale.X:F3},{worldCompiledNodeInstanceSetupInfo2.Scale.Y:F3},{worldCompiledNodeInstanceSetupInfo2.Scale.Z:F3})";
				yield return "    material " + path;
				List<string> list = new List<string>();
				PropertyInfo[] properties = typeof(worldStaticDecalNode).GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);
				foreach (PropertyInfo propertyInfo in properties)
				{
					if (!(propertyInfo.Name == "Material") && propertyInfo.GetIndexParameters().Length == 0)
					{
						object value2;
						try
						{
							value2 = propertyInfo.GetValue(node);
						}
						catch (Exception)
						{
							continue;
						}
						list.Add($"{propertyInfo.Name}={((value2 is HDRColor hDRColor) ? $"({hDRColor.Red:0.###},{hDRColor.Green:0.###},{hDRColor.Blue:0.###},{hDRColor.Alpha:0.###})" : value2)}");
					}
				}
				yield return "    " + string.Join(" ", list);
				if (!materials)
				{
					continue;
				}
				foreach (string item in DumpMaterialChain(node.Material.DepotPath.GetRedHash()))
				{
					yield return "      " + item;
				}
			}
		}
	}

	public RoadRig? ReadRoadRig(ulong meshHash)
	{
		FileEntry fileEntry = EntryOrNull(meshHash);
		if (fileEntry == null)
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return null;
		}
		using (file)
		{
			return (file.RootChunk is CMesh mesh) ? RoadRig.Of(mesh) : null;
		}
	}

	public async Task<SectorSnapshot> LoadSectorAsync(ulong hash, CancellationToken cancellation = default(CancellationToken), long maximumSourceBytes = 268435456L)
	{
		await _worker.WaitAsync(cancellation);
		try
		{
			return await Task.Run(() => LoadSector(hash, cancellation, maximumSourceBytes), cancellation);
		}
		finally
		{
			_worker.Release();
		}
	}

	public Task<SectorSnapshot> ReadSectorConcurrentAsync(ulong hash, CancellationToken cancellation = default(CancellationToken), long maximumSourceBytes = 268435456L)
	{
		return Task.Run(() => LoadSector(hash, cancellation, maximumSourceBytes), cancellation);
	}

	private SectorSnapshot LoadSector(ulong hash, CancellationToken cancellation, long maximumSourceBytes)
	{
		cancellation.ThrowIfCancellationRequested();
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			throw new FileNotFoundException($"Unknown sector {hash}.");
		}
		if (value.Size > maximumSourceBytes)
		{
			throw new NotSupportedException("Sector exceeds the configured source resource budget.");
		}
		using MemoryStream memoryStream = ExtractEntry(value, cancellation);
		string fingerprint = Convert.ToHexString(SHA256.HashData(memoryStream.GetBuffer().AsSpan(0, checked((int)memoryStream.Length))));
		using CR2WReader cR2WReader = new CR2WReader(memoryStream);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		WolvenKit.RED4.Archive.IO.EFileReadErrorCodes eFileReadErrorCodes = cR2WReader.ReadFile(out CR2WFile file);
		if (eFileReadErrorCodes != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException($"Sector CR2W read failed: {eFileReadErrorCodes}");
		}
		using (file)
		{
			return SectorReader.Convert((file.RootChunk as worldStreamingSector) ?? throw new InvalidDataException("Resource is not a streaming sector."), new ResourceIdentity(hash, value.FileName, fingerprint), Find, cancellation, 100000, FoliageOf(file), BendedTemplate, ResolveEntity, PopulationOf);
		}
	}

	public ResourceProvenance Provenance(ulong hash, string? fallbackPath = null)
	{
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			return new ResourceProvenance(hash, fallbackPath ?? $"{hash}.bin", null, null, 0L);
		}
		return new ResourceProvenance(hash, value.FileName, Path.GetFileName(value.Archive.ArchiveAbsolutePath), Convert.ToHexString(value.SHA1Hash), value.Size);
	}

	public async Task<StreamingCatalog> LoadWorldCatalogCachedAsync(ulong worldHash, SnapshotCache cache, IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken))
	{
		ResourceProvenance resourceProvenance = Provenance(worldHash);
		string key = SnapshotCache.Key("catalog", resourceProvenance.Hash.ToString("x16"), resourceProvenance.EntrySha1 ?? "", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(',', Blocks.Select((ArchiveResource b) => Provenance(b.Hash).EntrySha1))))));
		progress?.Report("Reading cached Night City streaming catalog...");
		StreamingCatalog streamingCatalog = await Task.Run(() => cache.Read<StreamingCatalog>(key), cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if ((object)streamingCatalog != null && streamingCatalog.SchemaVersion == 1)
		{
			return streamingCatalog;
		}
		StreamingCatalog streamingCatalog2 = await LoadWorldCatalogAsync(worldHash, progress, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		cache.Store(key, streamingCatalog2);
		return streamingCatalog2;
	}

	public async Task<StreamingCatalog> LoadWorldCatalogAsync(ulong worldHash, IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken))
	{
		await _worker.WaitAsync(cancellation);
		try
		{
			return await Task.Run(() =>
			{
				ResourceIdentity identity;
				StreamingWorldSnapshot streamingWorldSnapshot;
				using (CR2WFile cR2WFile = ReadCatalogResource(worldHash, cancellation, out identity))
				{
					streamingWorldSnapshot = StreamingCatalogReader.ConvertWorld((cR2WFile.RootChunk as worldStreamingWorld) ?? throw new InvalidDataException("Resource is not a streaming world."), identity, Provenance(worldHash), Provenance);
				}
				ImmutableArray<StreamingBlockSnapshot>.Builder builder = ImmutableArray.CreateBuilder<StreamingBlockSnapshot>();
				ImmutableArray<string>.Builder builder2 = ImmutableArray.CreateBuilder<string>();
				HashSet<ulong> hashSet = new HashSet<ulong>();
				foreach (ResourceProvenance blockReference in streamingWorldSnapshot.BlockReferences)
				{
					cancellation.ThrowIfCancellationRequested();
					if (!hashSet.Add(blockReference.Hash))
					{
						builder2.Add("Duplicate block reference: " + blockReference.Path);
					}
					else if (!blockReference.Resolved)
					{
						builder2.Add("Block missing from archive profile: " + blockReference.Path);
					}
					else
					{
						progress?.Report($"Reading streaming block {hashSet.Count}/{streamingWorldSnapshot.BlockReferences.Length}: {blockReference.Path}");
						try
						{
							ResourceIdentity identity2;
							using CR2WFile cR2WFile2 = ReadCatalogResource(blockReference.Hash, cancellation, out identity2);
							if (!(cR2WFile2.RootChunk is worldStreamingBlock block))
							{
								throw new InvalidDataException("Resource is not a streaming block.");
							}
							builder.Add(StreamingCatalogReader.ConvertBlock(block, identity2, blockReference, Provenance, cancellation));
						}
						catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is IOException) ? true : false)
						{
							builder2.Add(blockReference.Path + ": " + ex.Message);
						}
					}
				}
				return new StreamingCatalog(1, "vanilla-content-v1", streamingWorldSnapshot, builder.ToImmutable(), builder2.ToImmutable());
			}, cancellation);
		}
		finally
		{
			_worker.Release();
		}
	}

	private CR2WFile ReadCatalogResource(ulong hash, CancellationToken cancellation, out ResourceIdentity identity)
	{
		cancellation.ThrowIfCancellationRequested();
		if (!_entries.TryGetValue(hash, out FileEntry value))
		{
			throw new FileNotFoundException($"Unknown resource {hash}.");
		}
		if (value.Size > 268435456)
		{
			throw new NotSupportedException("Streaming metadata exceeds the 256 MiB resource limit.");
		}
		using MemoryStream memoryStream = ExtractEntry(value, cancellation);
		cancellation.ThrowIfCancellationRequested();
		identity = new ResourceIdentity(hash, value.FileName, Convert.ToHexString(SHA256.HashData(memoryStream.GetBuffer().AsSpan(0, checked((int)memoryStream.Length)))));
		CatalogReadLog catalogReadLog = new CatalogReadLog();
		using CR2WReader cR2WReader = new CR2WReader(memoryStream)
		{
			LoggerService = catalogReadLog
		};
		WolvenKit.RED4.Archive.IO.EFileReadErrorCodes eFileReadErrorCodes = cR2WReader.ReadFile(out CR2WFile file);
		if (eFileReadErrorCodes != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null || catalogReadLog.Issues.Count != 0)
		{
			file?.Dispose();
			throw new InvalidDataException($"Streaming metadata CR2W read failed: {eFileReadErrorCodes}. {string.Join("; ", catalogReadLog.Issues)}");
		}
		return file;
	}

	public T? ReadStreamingSector<T>(ulong sectorHash, Func<worldStreamingSector, T> read) where T : class
	{
		FileEntry fileEntry = EntryOrNull(sectorHash);
		if (fileEntry == null)
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return null;
		}
		using (file)
		{
			return (file.RootChunk is worldStreamingSector arg) ? read(arg) : null;
		}
	}

	private IReadOnlyList<SurfaceTexture?>? BakeSurfaces(CMesh mesh, List<int> kept, int size, CancellationToken cancellation, string appearanceName = "default")
	{
		meshMeshAppearance[] source = mesh.Appearances.Select((CHandle<meshMeshAppearance> a) => a.Chunk).OfType<meshMeshAppearance>().ToArray();
		meshMeshAppearance meshMeshAppearance2 = source.FirstOrDefault((meshMeshAppearance a) => a.Name.ToString() == appearanceName) ?? source.FirstOrDefault((meshMeshAppearance a) => a.Name.ToString() == "default") ?? source.FirstOrDefault();
		if (meshMeshAppearance2 == null)
		{
			return null;
		}
		SurfaceTexture[] array = new SurfaceTexture[kept.Count];
		bool flag = false;
		for (int num = 0; num < kept.Count; num++)
		{
			if (kept[num] >= meshMeshAppearance2.ChunkMaterials.Count)
			{
				continue;
			}
			string slot = meshMeshAppearance2.ChunkMaterials[kept[num]].ToString() ?? "";
			CMeshMaterialEntry cMeshMaterialEntry = mesh.MaterialEntries.FirstOrDefault((CMeshMaterialEntry e) => e.Name.ToString() == slot);
			if (cMeshMaterialEntry == null || !cMeshMaterialEntry.IsLocalInstance)
			{
				continue;
			}
			int num2 = (ushort)cMeshMaterialEntry.Index;
			if (!(((num2 < mesh.LocalMaterialBuffer.Materials.Count) ? mesh.LocalMaterialBuffer.Materials[num2] : ((num2 < mesh.LocalMaterialInstances.Count) ? mesh.LocalMaterialInstances[num2].Chunk : ((num2 < mesh.PreloadLocalMaterialInstances.Count) ? mesh.PreloadLocalMaterialInstances[num2].Chunk : null))) is CMaterialInstance cMaterialInstance))
			{
				continue;
			}
			ulong num3 = 0uL;
			ulong num4 = 0uL;
			foreach (CKeyValuePair value in cMaterialInstance.Values)
			{
				if (value.Value is IRedRef redRef)
				{
					string text = value.Key.ToString() ?? "";
					if (text == "MultilayerSetup")
					{
						num3 = redRef.DepotPath.GetRedHash();
					}
					else if (text == "MultilayerMask")
					{
						num4 = redRef.DepotPath.GetRedHash();
					}
				}
			}
			if (num3 != 0L && num4 != 0L)
			{
				array[num] = Surface($"ml:{num3:x16}:{num4:x16}:{size}", num3, num4, size, cancellation);
				flag |= (object)array[num] != null;
			}
		}
		if (!flag)
		{
			return null;
		}
		return array;
	}

	public IReadOnlyList<StreetLayer> StreetLayers(ulong meshHash)
	{
		return WithResource(meshHash, (CR2WFile file) =>
		{
			if (!(file.RootChunk is CMesh cMesh))
			{
				return (List<StreetLayer>?)null;
			}
			List<StreetLayer> list = new List<StreetLayer>();
			foreach (CMeshMaterialEntry item in cMesh.MaterialEntries.Where((CMeshMaterialEntry e) => e.IsLocalInstance))
			{
				int num = (ushort)item.Index;
				if (((num < cMesh.LocalMaterialBuffer.Materials.Count) ? cMesh.LocalMaterialBuffer.Materials[num] : ((num < cMesh.LocalMaterialInstances.Count) ? cMesh.LocalMaterialInstances[num].Chunk : ((num < cMesh.PreloadLocalMaterialInstances.Count) ? cMesh.PreloadLocalMaterialInstances[num].Chunk : null))) is CMaterialInstance cMaterialInstance)
				{
					string text = null;
					string text2 = null;
					foreach (CKeyValuePair value in cMaterialInstance.Values)
					{
						if (value.Value is IRedRef redRef)
						{
							string text3 = value.Key.ToString() ?? "";
							if (text3 == "MultilayerSetup")
							{
								text = redRef.DepotPath.GetResolvedText();
							}
							else if (text3 == "MultilayerMask")
							{
								text2 = redRef.DepotPath.GetResolvedText();
							}
						}
					}
					if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(text2))
					{
						list.Add(new StreetLayer(text, text2));
					}
				}
			}
			return list;
		}) ?? new List<StreetLayer>();
	}

	private SurfaceTexture? Surface(string key, ulong setup, ulong mask, int size, CancellationToken cancellation)
	{
		if (_surfaces.TryGetValue(key, out SurfaceTexture value))
		{
			return value;
		}
		SurfaceTexture value2 = TryBake(key, setup, mask, size, cancellation);
		if (Interlocked.Add(ref _surfaceBytes, (long)size * (long)size * 4) > 402653184)
		{
			_surfaces.Clear();
			Interlocked.Exchange(ref _surfaceBytes, 0L);
		}
		return _surfaces.GetOrAdd(key, value2);
	}

	private LinearImage? LayerColor(ulong hash)
	{
		if (_layerColors.TryGetValue(hash, out LinearImage value))
		{
			return value;
		}
		LinearImage linearImage = DecodeLayerColor(hash);
		if (Interlocked.Add(ref _layerBytes, (long)(linearImage?.Pixels.Length ?? 0) * 12L) > 536870912)
		{
			_layerColors.Clear();
			Interlocked.Exchange(ref _layerBytes, 0L);
		}
		return _layerColors.GetOrAdd(hash, linearImage);
	}

	private SurfaceTexture? TryBake(string key, ulong setupHash, ulong maskHash, int size, CancellationToken cancellation)
	{
		try
		{
			return BakeMultilayer(key, setupHash, maskHash, size, cancellation);
		}
		catch (Exception ex) when (!cancellation.IsCancellationRequested)
		{
			SurfaceErrors.Enqueue($"{key}: {ex.GetType().Name}: {ex.Message}");
			return null;
		}
	}

	public SurfaceTexture? BakeMultilayer(string key, ulong setupHash, ulong maskHash, int size, CancellationToken cancellation = default(CancellationToken))
	{
		MaskImage[] masks = WithResource(maskHash, (CR2WFile file) => (!(file.RootChunk is Multilayer_Mask mask)) ? null : ReadMasks(mask, size)) ?? throw new InvalidDataException("Unreadable multilayer mask.");
		Layer[] layers = WithResource(setupHash, (CR2WFile file) => (!(file.RootChunk is Multilayer_Setup { Layers: var layers2 })) ? null : layers2.Select((Multilayer_Layer layer, int i) =>
		{
			LayerTemplate layerTemplate = Template(layer.Material.DepotPath.GetRedHash());
			float value = (float)layer.MatTile * (layerTemplate?.Tiling ?? 1f);
			System.Numerics.Vector3 scale = (((object)layerTemplate != null) ? layerTemplate.Scales.GetValueOrDefault(layer.ColorScale.ToString() ?? "", System.Numerics.Vector3.One) : System.Numerics.Vector3.One);
			object color;
			if ((object)layerTemplate != null && layerTemplate.ColorTexture != 0L)
			{
				LayerTemplate layerTemplate2 = layerTemplate;
				color = LayerColor(layerTemplate2.ColorTexture);
			}
			else
			{
				color = null;
			}
			return new Layer((LinearImage?)color, scale, new System.Numerics.Vector2(value), new System.Numerics.Vector2(layer.OffsetU, layer.OffsetV), layer.Opacity, (i < masks.Length) ? masks[i] : null);
		}).ToArray()) ?? throw new InvalidDataException("Unreadable multilayer setup.");
		cancellation.ThrowIfCancellationRequested();
		byte[] rgba = new byte[size * size * 4];
		Parallel.For(0, size, new ParallelOptions
		{
			CancellationToken = cancellation
		}, (int y) =>
		{
			for (int i = 0; i < size; i++)
			{
				System.Numerics.Vector2 vector = new System.Numerics.Vector2(((float)i + 0.5f) / (float)size, ((float)y + 0.5f) / (float)size);
				System.Numerics.Vector3 value = System.Numerics.Vector3.Zero;
				for (int j = 0; j < layers.Length; j++)
				{
					Layer layer = layers[j];
					float num;
					if (j != 0)
					{
						MaskImage mask = layer.Mask;
						num = (((object)mask != null) ? Sample(mask, vector) : 0f);
					}
					else
					{
						num = 1f;
					}
					float num2 = num * layer.Opacity;
					if (!(num2 <= 0f))
					{
						System.Numerics.Vector3 scale = layer.Scale;
						LinearImage color = layer.Color;
						System.Numerics.Vector3 value2 = scale * (((object)color != null) ? Sample(color, vector * layer.Tile + layer.Offset) : System.Numerics.Vector3.One);
						value = System.Numerics.Vector3.Lerp(value, value2, Math.Min(num2, 1f));
					}
				}
				int num3 = (y * size + i) * 4;
				rgba[num3] = Encode(value.X);
				rgba[num3 + 1] = Encode(value.Y);
				rgba[num3 + 2] = Encode(value.Z);
				rgba[num3 + 3] = byte.MaxValue;
			}
		});
		return new SurfaceTexture(key, size, size, rgba);
	}

	private static byte Encode(float linear)
	{
		return (byte)Math.Clamp(MathF.Pow(Math.Clamp(linear, 0f, 1f), 0.45454544f) * 255f + 0.5f, 0f, 255f);
	}

	private LayerTemplate? Template(ulong hash)
	{
		if (hash != 0L)
		{
			return _layerTemplates.GetOrAdd(hash, (ulong h) =>
			{
				try
				{
					return WithResource(h, (CR2WFile file) =>
					{
						if (!(file.RootChunk is Multilayer_LayerTemplate multilayer_LayerTemplate))
						{
							return (LayerTemplate?)null;
						}
						Dictionary<string, System.Numerics.Vector3> dictionary = new Dictionary<string, System.Numerics.Vector3>(StringComparer.Ordinal);
						foreach (Multilayer_LayerTemplateOverridesColor item in multilayer_LayerTemplate.Overrides.ColorScale)
						{
							if (item.V.Count >= 3)
							{
								dictionary[item.N.ToString() ?? ""] = new System.Numerics.Vector3(item.V[0], item.V[1], item.V[2]);
							}
						}
						float num = multilayer_LayerTemplate.TilingMultiplier;
						return new LayerTemplate(multilayer_LayerTemplate.ColorTexture.DepotPath.GetRedHash(), (num > 0f) ? num : 1f, dictionary);
					});
				}
				catch (Exception)
				{
					return (LayerTemplate?)null;
				}
			});
		}
		return null;
	}

	private LinearImage? DecodeLayerColor(ulong hash)
	{
		try
		{
			return WithResource(hash, (CR2WFile file) =>
			{
				if (file.RootChunk is CBitmapTexture cBitmapTexture)
				{
					(int, int, byte[])? tuple = DecodeBitmap(cBitmapTexture, 512);
					if (tuple.HasValue)
					{
						(int, int, byte[]) valueOrDefault = tuple.GetValueOrDefault();
						int item = valueOrDefault.Item1;
						int item2 = valueOrDefault.Item2;
						byte[] item3 = valueOrDefault.Item3;
						bool flag = cBitmapTexture.Setup.IsGamma;
						System.Numerics.Vector3[] array = new System.Numerics.Vector3[item * item2];
						for (int i = 0; i < array.Length; i++)
						{
							System.Numerics.Vector3 vector = new System.Numerics.Vector3((int)item3[i * 4], (int)item3[i * 4 + 1], (int)item3[i * 4 + 2]) / 255f;
							array[i] = (flag ? new System.Numerics.Vector3(MathF.Pow(vector.X, 2.2f), MathF.Pow(vector.Y, 2.2f), MathF.Pow(vector.Z, 2.2f)) : vector);
						}
						return new LinearImage(item, item2, array);
					}
				}
				return (LinearImage?)null;
			});
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static MaskImage[] ReadMasks(Multilayer_Mask mask, int target)
	{
		if (!(mask.RenderResourceBlob.RenderResourceBlobPC.Chunk is rendRenderMultilayerMaskBlobPC { Header: var header } rendRenderMultilayerMaskBlobPC2))
		{
			throw new InvalidDataException("No mask blob.");
		}
		uint atlasWidth = header.AtlasWidth;
		uint num = header.AtlasHeight;
		uint maskWidth = header.MaskWidth;
		uint maskHeight = header.MaskHeight;
		uint tileSize = header.MaskTileSize;
		if (tileSize == 0 || maskWidth == 0 || maskHeight == 0)
		{
			throw new InvalidDataException("Empty mask.");
		}
		byte[] atlas = new byte[atlasWidth * num];
		if (!BlockCompression.DecodeBC(rendRenderMultilayerMaskBlobPC2.AtlasData.Buffer.GetBytes(), ref atlas, atlasWidth, num, BlockCompression.BlockCompressionType.BC4))
		{
			throw new InvalidDataException("Mask atlas decompression failed.");
		}
		uint[] tiles = MemoryMarshal.Cast<byte, uint>(rendRenderMultilayerMaskBlobPC2.TilesData.Buffer.GetBytes()).ToArray();
		uint tilesX = DivCeil(maskWidth, tileSize);
		uint lowOffset = tilesX * DivCeil(maskHeight, tileSize);
		uint scale = (((uint)header.MaskWidthLow == 0 || maskWidth < (uint)header.MaskWidthLow) ? ((CUInt32)1u) : (maskWidth / header.MaskWidthLow));
		uint lowTilesX = DivCeil(maskWidth / scale, tileSize);
		int width = (int)Math.Min(maskWidth, (uint)target);
		int height = (int)Math.Min(maskHeight, (uint)target);
		MaskImage[] array = new MaskImage[(uint)header.NumLayers];
		for (int i = 0; i < array.Length; i++)
		{
			byte[] values = new byte[width * height];
			int l = i;
			Parallel.For(0, height, (int y) =>
			{
				uint y2 = (uint)(y * maskHeight / height);
				for (int j = 0; j < width; j++)
				{
					uint x = (uint)(j * maskWidth / width);
					values[y * width + j] = (byte)((Single(x, y2, l, 0u, 1u, tilesX, out var value) || Single(x, y2, l, lowOffset, scale, lowTilesX, out value)) ? value : 0);
				}
			});
			array[i] = new MaskImage(width, height, values);
		}
		return array;
		static uint DivCeil(uint num2, uint r)
		{
			return (num2 + r - 1) / r;
		}
		bool Single(uint x, uint y, int layer, uint offset, uint smallScale, uint widthInTiles, out byte value)
		{
			value = 0;
			uint num2 = widthInTiles * (y / tileSize / smallScale) + x / tileSize / smallScale + offset;
			if (num2 * 2 + 1 >= tiles.Length)
			{
				return false;
			}
			uint num3 = tiles[num2 * 2];
			uint num4 = tiles[num2 * 2 + 1];
			if ((num4 & (uint)(1 << layer)) == 0)
			{
				return false;
			}
			uint num5 = (uint)BitOperations.PopCount(num4 & (uint)((1 << layer) - 1));
			if (num3 + num5 >= tiles.Length)
			{
				return false;
			}
			uint num6 = tiles[num3 + num5];
			uint num7 = num6 & 0x3FF;
			uint num8 = (num6 >> 10) & 0x3FF;
			uint num9 = (num6 >> 20) & 0xF;
			uint num10 = (num6 >> 24) & 0xF;
			uint num11 = tileSize + 2;
			uint num12 = Math.Min((x >> (int)num9) % tileSize, tileSize - 1) + 1 + num7 * num11;
			uint num13 = Math.Min((y >> (int)num10) % tileSize, tileSize - 1) + 1 + num8 * num11;
			uint num14 = num12 + num13 * atlasWidth;
			if (num14 >= atlas.Length)
			{
				return false;
			}
			value = atlas[num14];
			return true;
		}
	}

	internal static (int Width, int Height, byte[] Rgba)? DecodeBitmap(CBitmapTexture texture, int maximum)
	{
		if (!(texture.RenderTextureResource.RenderResourceBlobPC.Chunk is rendRenderTextureBlobPC { Header: var header } rendRenderTextureBlobPC2))
		{
			return null;
		}
		int num = (ushort)header.SizeInfo.Width;
		int num2 = (ushort)header.SizeInfo.Height;
		int count = header.MipMapInfo.Count;
		if (num <= 0 || num2 <= 0 || count == 0)
		{
			return null;
		}
		Enums.ETextureCompression eTextureCompression = texture.Setup.Compression;
		Enums.ETextureRawFormat eTextureRawFormat = texture.Setup.RawFormat;
		DXGI_FORMAT dXGI_FORMAT;
		switch (eTextureCompression)
		{
		case Enums.ETextureCompression.TCM_None:
			dXGI_FORMAT = eTextureRawFormat switch
			{
				Enums.ETextureRawFormat.TRF_Grayscale => DXGI_FORMAT.DXGI_FORMAT_R8_UNORM, 
				Enums.ETextureRawFormat.TRF_TrueColor => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, 
				_ => throw new NotSupportedException($"Raw texture format {eTextureRawFormat} is not supported."), 
			};
			break;
		case Enums.ETextureCompression.TCM_DXTNoAlpha:
			dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM;
			break;
		case Enums.ETextureCompression.TCM_DXTAlpha:
		case Enums.ETextureCompression.TCM_DXTAlphaLinear:
			dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM;
			break;
		case Enums.ETextureCompression.TCM_QualityR:
			dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC4_UNORM;
			break;
		case Enums.ETextureCompression.TCM_Normalmap:
		case Enums.ETextureCompression.TCM_QualityRG:
		case Enums.ETextureCompression.TCM_Normals:
			dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC5_UNORM;
			break;
		case Enums.ETextureCompression.TCM_QualityColor:
			dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM;
			break;
		default:
			throw new NotSupportedException($"Texture compression {eTextureCompression} is not supported.");
		}
		DXGI_FORMAT format = dXGI_FORMAT;
		int i;
		for (i = 0; i + 1 < count && Math.Max(num >> i, num2 >> i) > maximum; i++)
		{
		}
		int num3 = Math.Max(1, num >> i);
		int num4 = Math.Max(1, num2 >> i);
		rendRenderTextureBlobMipMapInfo rendRenderTextureBlobMipMapInfo2 = header.MipMapInfo[i];
		byte[] bytes = rendRenderTextureBlobPC2.TextureData.Buffer.GetBytes();
		(bool Block, int Bytes) tuple = Layout(format);
		bool item = tuple.Block;
		int item2 = tuple.Bytes;
		int num5 = (item ? Math.Max(1, (num4 + 3) / 4) : num4);
		int num6 = (item ? (Math.Max(1, (num3 + 3) / 4) * item2) : (num3 * item2));
		int num7 = RowPitch(rendRenderTextureBlobMipMapInfo2.Layout.RowPitch, num6, num5, rendRenderTextureBlobMipMapInfo2.Placement.Size);
		byte[] array = new byte[num5 * num6];
		for (int j = 0; j < num5; j++)
		{
			bytes.AsSpan((int)(uint)rendRenderTextureBlobMipMapInfo2.Placement.Offset + j * num7, num6).CopyTo(array.AsSpan(j * num6));
		}
		return (num3, num4, DecodePixels(format, num3, num4, array));
	}

	private T? WithResource<T>(ulong hash, Func<CR2WFile, T?> work) where T : class
	{
		FileEntry fileEntry = EntryOrNull(hash);
		if (fileEntry == null)
		{
			return null;
		}
		using MemoryStream input = ExtractEntry(fileEntry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			return null;
		}
		using (file)
		{
			return work(file);
		}
	}

	private static float Sample(MaskImage image, System.Numerics.Vector2 uv)
	{
		float num = Math.Clamp(uv.X * (float)image.Width - 0.5f, 0f, image.Width - 1);
		float num2 = Math.Clamp(uv.Y * (float)image.Height - 0.5f, 0f, image.Height - 1);
		int num3 = (int)num;
		int num4 = (int)num2;
		int num5 = Math.Min(num3 + 1, image.Width - 1);
		int num6 = Math.Min(num4 + 1, image.Height - 1);
		float num7 = num - (float)num3;
		float num8 = num2 - (float)num4;
		byte[] values = image.Values;
		float num9 = (float)(int)values[num4 * image.Width + num3] * (1f - num7) + (float)(int)values[num4 * image.Width + num5] * num7;
		float num10 = (float)(int)values[num6 * image.Width + num3] * (1f - num7) + (float)(int)values[num6 * image.Width + num5] * num7;
		return (num9 * (1f - num8) + num10 * num8) / 255f;
	}

	private static System.Numerics.Vector3 Sample(LinearImage image, System.Numerics.Vector2 uv)
	{
		float num = (uv.X - MathF.Floor(uv.X)) * (float)image.Width - 0.5f;
		float num2 = (uv.Y - MathF.Floor(uv.Y)) * (float)image.Height - 0.5f;
		int num3 = (int)MathF.Floor(num);
		int num4 = (int)MathF.Floor(num2);
		float amount = num - (float)num3;
		float amount2 = num2 - (float)num4;
		int num5 = W(num3, image.Width);
		int num6 = W(num3 + 1, image.Width);
		int num7 = W(num4, image.Height);
		int num8 = W(num4 + 1, image.Height);
		System.Numerics.Vector3[] pixels = image.Pixels;
		System.Numerics.Vector3 value = System.Numerics.Vector3.Lerp(pixels[num7 * image.Width + num5], pixels[num7 * image.Width + num6], amount);
		System.Numerics.Vector3 value2 = System.Numerics.Vector3.Lerp(pixels[num8 * image.Width + num5], pixels[num8 * image.Width + num6], amount);
		return System.Numerics.Vector3.Lerp(value, value2, amount2);
		static int W(int i, int n)
		{
			return (i % n + n) % n;
		}
	}

	internal static (int Width, int Height, byte[] Rgba) DecodeDds(byte[] dds, int maximum)
	{
		if (dds.Length < 128 || BinaryPrimitives.ReadUInt32LittleEndian(dds) != 542327876)
		{
			throw new InvalidDataException("Not a DDS image.");
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(12));
		int num2 = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(16));
		int num3 = Math.Max(1, BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(28)));
		uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(84));
		int num5 = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(88));
		int num6 = 128;
		DXGI_FORMAT format;
		if (num4 == 808540228)
		{
			format = (DXGI_FORMAT)BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(128));
			num6 = 148;
			goto IL_01a1;
		}
		uint num7 = num4;
		DXGI_FORMAT dXGI_FORMAT;
		if (num7 <= 843666497)
		{
			if (num7 <= 826889281)
			{
				if (num7 != 0)
				{
					if (num7 == 826889281)
					{
						goto IL_013d;
					}
					goto IL_0160;
				}
				if (num5 == 8)
				{
					dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_R8_UNORM;
				}
				else
				{
					if (num5 != 32)
					{
						goto IL_0160;
					}
					dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM;
				}
			}
			else
			{
				if (num7 != 827611204)
				{
					if (num7 == 843666497)
					{
						goto IL_0143;
					}
					goto IL_0160;
				}
				dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM;
			}
		}
		else
		{
			if (num7 > 894720068)
			{
				if (num7 == 1429488450)
				{
					goto IL_013d;
				}
				if (num7 == 1429553986)
				{
					goto IL_0143;
				}
				goto IL_0160;
			}
			if (num7 != 861165636)
			{
				if (num7 != 894720068)
				{
					goto IL_0160;
				}
				dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM;
			}
			else
			{
				dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM;
			}
		}
		goto IL_019d;
		IL_013d:
		dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC4_UNORM;
		goto IL_019d;
		IL_0160:
		throw new NotSupportedException($"DDS format {num4:x8} is not supported.");
		IL_01a1:
		(bool, int) tuple = Layout(format);
		bool block = tuple.Item1;
		int bytes = tuple.Item2;
		int num8 = num2;
		int num9 = num;
		for (int i = 0; i + 1 < num3; i++)
		{
			if (Math.Max(num8, num9) <= maximum)
			{
				break;
			}
			num6 += Size(num8, num9);
			num8 = Math.Max(1, num8 / 2);
			num9 = Math.Max(1, num9 / 2);
		}
		return (Width: num8, Height: num9, Rgba: DecodePixels(format, num8, num9, dds.AsSpan(num6, Size(num8, num9)).ToArray()));
		IL_0143:
		dXGI_FORMAT = DXGI_FORMAT.DXGI_FORMAT_BC5_UNORM;
		goto IL_019d;
		IL_019d:
		format = dXGI_FORMAT;
		goto IL_01a1;
		int Size(int lw, int lh)
		{
			if (!block)
			{
				return lw * lh * bytes;
			}
			return Math.Max(1, (lw + 3) / 4) * Math.Max(1, (lh + 3) / 4) * bytes;
		}
	}

	private static byte[] DecodePixels(DXGI_FORMAT format, int w, int h, byte[] data)
	{
		bool item = Layout(format).Block;
		byte[] array = new byte[w * h * 4];
		if (item)
		{
			BlockCompression.BlockCompressionType blockCompressionType;
			switch (format)
			{
			case DXGI_FORMAT.DXGI_FORMAT_BC1_TYPELESS:
			case DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM:
			case DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM_SRGB:
				blockCompressionType = BlockCompression.BlockCompressionType.BC1;
				break;
			case DXGI_FORMAT.DXGI_FORMAT_BC2_TYPELESS:
			case DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM:
			case DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM_SRGB:
				blockCompressionType = BlockCompression.BlockCompressionType.BC2;
				break;
			case DXGI_FORMAT.DXGI_FORMAT_BC3_TYPELESS:
			case DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM:
			case DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM_SRGB:
				blockCompressionType = BlockCompression.BlockCompressionType.BC3;
				break;
			case DXGI_FORMAT.DXGI_FORMAT_BC4_TYPELESS:
			case DXGI_FORMAT.DXGI_FORMAT_BC4_UNORM:
			case DXGI_FORMAT.DXGI_FORMAT_BC4_SNORM:
				blockCompressionType = BlockCompression.BlockCompressionType.BC4;
				break;
			case DXGI_FORMAT.DXGI_FORMAT_BC5_TYPELESS:
			case DXGI_FORMAT.DXGI_FORMAT_BC5_UNORM:
			case DXGI_FORMAT.DXGI_FORMAT_BC5_SNORM:
				blockCompressionType = BlockCompression.BlockCompressionType.BC5;
				break;
			default:
				blockCompressionType = BlockCompression.BlockCompressionType.BC7;
				break;
			}
			BlockCompression.BlockCompressionType bcType = blockCompressionType;
			int num = Math.Max(4, (w + 3) / 4 * 4);
			int num2 = Math.Max(4, (h + 3) / 4 * 4);
			byte[] dataRaw = Array.Empty<byte>();
			if (!BlockCompression.DecodeBC(data, ref dataRaw, (uint)num, (uint)num2, bcType))
			{
				throw new InvalidDataException("Block decompression failed.");
			}
			int num3 = dataRaw.Length / (num * num2);
			for (int i = 0; i < h; i++)
			{
				for (int j = 0; j < w; j++)
				{
					int num4 = (i * num + j) * num3;
					int num5 = (i * w + j) * 4;
					byte b = dataRaw[num4];
					byte b2 = ((num3 > 1) ? dataRaw[num4 + 1] : b);
					byte b3 = ((num3 > 2) ? dataRaw[num4 + 2] : b);
					array[num5] = b;
					array[num5 + 1] = b2;
					array[num5 + 2] = b3;
					array[num5 + 3] = byte.MaxValue;
				}
			}
		}
		else if (format == DXGI_FORMAT.DXGI_FORMAT_R8_UNORM)
		{
			for (int k = 0; k < w * h; k++)
			{
				array[k * 4] = (array[k * 4 + 1] = (array[k * 4 + 2] = data[k]));
				array[k * 4 + 3] = byte.MaxValue;
			}
		}
		else if ((format == DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM || format == DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM_SRGB) ? true : false)
		{
			for (int l = 0; l < w * h; l++)
			{
				array[l * 4] = data[l * 4 + 2];
				array[l * 4 + 1] = data[l * 4 + 1];
				array[l * 4 + 2] = data[l * 4];
				array[l * 4 + 3] = data[l * 4 + 3];
			}
		}
		else
		{
			data.AsSpan(0, array.Length).CopyTo(array);
		}
		return array;
	}

	private static (bool Block, int Bytes) Layout(DXGI_FORMAT format)
	{
		switch (format)
		{
		case DXGI_FORMAT.DXGI_FORMAT_BC1_TYPELESS:
		case DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM_SRGB:
		case DXGI_FORMAT.DXGI_FORMAT_BC4_TYPELESS:
		case DXGI_FORMAT.DXGI_FORMAT_BC4_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_BC4_SNORM:
			return (Block: true, Bytes: 8);
		case DXGI_FORMAT.DXGI_FORMAT_BC2_TYPELESS:
		case DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM_SRGB:
		case DXGI_FORMAT.DXGI_FORMAT_BC3_TYPELESS:
		case DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM_SRGB:
		case DXGI_FORMAT.DXGI_FORMAT_BC5_TYPELESS:
		case DXGI_FORMAT.DXGI_FORMAT_BC5_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_BC5_SNORM:
		case DXGI_FORMAT.DXGI_FORMAT_BC7_TYPELESS:
		case DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM_SRGB:
			return (Block: true, Bytes: 16);
		case DXGI_FORMAT.DXGI_FORMAT_R8_UNORM:
			return (Block: false, Bytes: 1);
		case DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM_SRGB:
		case DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM:
		case DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM_SRGB:
			return (Block: false, Bytes: 4);
		default:
			throw new NotSupportedException($"Texture format {format} is not supported.");
		}
	}

	public IEnumerable<string> InspectTerrain(ulong sectorHash)
	{
		FileEntry entry = EntryOrNull(sectorHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		reader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			yield break;
		}
		using (file)
		{
			worldStreamingSector sector = (worldStreamingSector)file.RootChunk;
			worldNodeDataBuffer source = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
			foreach (worldCompiledNodeInstanceSetupInfo item in source.Take(100000))
			{
				if (sector.Nodes[item.NodeIndex()].Chunk is worldCableMeshNode { Mesh: { DepotPath: var depotPath } } worldCableMeshNode2)
				{
					string value = depotPath.GetResolvedText() ?? worldCableMeshNode2.Mesh.DepotPath.GetRedHash().ToString();
					yield return $"cable {item.NodeIndex()} mesh {value} indexed={EntryOrNull(worldCableMeshNode2.Mesh.DepotPath.GetRedHash()) != null} frames={worldCableMeshNode2.DeformationData.Count} len={worldCableMeshNode2.CableLength}";
				}
				else if (sector.Nodes[item.NodeIndex()].Chunk is worldTerrainCollisionNode worldTerrainCollisionNode2)
				{
					byte[] bytes = worldTerrainCollisionNode2.HeightfieldGeometry.Buffer.GetBytes();
					yield return $"collision {item.NodeIndex()} pos ({item.Transform.Position.X:F1};{item.Transform.Position.Y:F1};{item.Transform.Position.Z:F1}) actor ({worldTerrainCollisionNode2.ActorTransform.Position.X:F1};{worldTerrainCollisionNode2.ActorTransform.Position.Y:F1};{worldTerrainCollisionNode2.ActorTransform.Position.Z:F1}) rot ({worldTerrainCollisionNode2.ActorTransform.Orientation.I:F3};{worldTerrainCollisionNode2.ActorTransform.Orientation.J:F3};{worldTerrainCollisionNode2.ActorTransform.Orientation.K:F3};{worldTerrainCollisionNode2.ActorTransform.Orientation.R:F3}) extents ({worldTerrainCollisionNode2.Extents.X:F1};{worldTerrainCollisionNode2.Extents.Y:F1};{worldTerrainCollisionNode2.Extents.Z:F1};{worldTerrainCollisionNode2.Extents.W:F1}) rows×{worldTerrainCollisionNode2.RowScale} cols×{worldTerrainCollisionNode2.ColumnScale} height×{worldTerrainCollisionNode2.HeightScale} stream {worldTerrainCollisionNode2.StreamingDistance} materials [{string.Join(", ", worldTerrainCollisionNode2.Materials.Select((CName m) => m.ToString()))}] indices [{string.Join(", ", worldTerrainCollisionNode2.MaterialIndices.Take(16))}] buffer {bytes.Length} bytes: {Convert.ToHexString(bytes.AsSpan(0, Math.Min(96, bytes.Length)))}";
				}
				else if (sector.Nodes[item.NodeIndex()].Chunk is worldTerrainProxyMeshNode { Mesh: { DepotPath: var depotPath2 } } worldTerrainProxyMeshNode2)
				{
					string value2 = depotPath2.GetResolvedText() ?? worldTerrainProxyMeshNode2.Mesh.DepotPath.GetRedHash().ToString();
					yield return $"proxy {item.NodeIndex()} pos ({item.Transform.Position.X:F1};{item.Transform.Position.Y:F1};{item.Transform.Position.Z:F1}) rot ({item.Transform.Orientation.I:F3};{item.Transform.Orientation.J:F3};{item.Transform.Orientation.K:F3};{item.Transform.Orientation.R:F3}) scale ({item.Scale.X:F2};{item.Scale.Y:F2};{item.Scale.Z:F2}) stream {item.StreamingDistance} nearHide {worldTerrainProxyMeshNode2.NearAutoHideDistance} mesh {value2}";
				}
				else if (sector.Nodes[item.NodeIndex()].Chunk is worldTerrainMeshNode { MeshRef: { DepotPath: var depotPath3 } } worldTerrainMeshNode2)
				{
					ulong redHash = depotPath3.GetRedHash();
					string value3 = ((redHash == 0L) ? "-" : (worldTerrainMeshNode2.MeshRef.DepotPath.GetResolvedText() ?? redHash.ToString()));
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(84, 21);
					defaultInterpolatedStringHandler.AppendLiteral("node ");
					defaultInterpolatedStringHandler.AppendFormatted(item.NodeIndex());
					defaultInterpolatedStringHandler.AppendLiteral(" pos (");
					defaultInterpolatedStringHandler.AppendFormatted(item.Transform.Position.X, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.Transform.Position.Y, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.Transform.Position.Z, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(") rot (");
					defaultInterpolatedStringHandler.AppendFormatted(item.Transform.Orientation.I, "F3");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.Transform.Orientation.J, "F3");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.Transform.Orientation.K, "F3");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.Transform.Orientation.R, "F3");
					defaultInterpolatedStringHandler.AppendLiteral(") scale (");
					defaultInterpolatedStringHandler.AppendFormatted(item.Scale.X, "F2");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.Scale.Y, "F2");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.Scale.Z, "F2");
					defaultInterpolatedStringHandler.AppendLiteral(") stream ");
					defaultInterpolatedStringHandler.AppendFormatted(item.StreamingDistance);
					defaultInterpolatedStringHandler.AppendLiteral(" bounds (");
					defaultInterpolatedStringHandler.AppendFormatted(item.StreamingRefPoint.X, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.StreamingRefPoint.Y, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.StreamingRefPoint.Z, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(")-(");
					defaultInterpolatedStringHandler.AppendFormatted(item.PreboostStreamingRefPoint.X, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.PreboostStreamingRefPoint.Y, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(";");
					defaultInterpolatedStringHandler.AppendFormatted(item.PreboostStreamingRefPoint.Z, "F0");
					defaultInterpolatedStringHandler.AppendLiteral(") ref ");
					defaultInterpolatedStringHandler.AppendFormatted(value3);
					defaultInterpolatedStringHandler.AppendLiteral(" indexed=");
					defaultInterpolatedStringHandler.AppendFormatted(EntryOrNull(redHash) != null);
					defaultInterpolatedStringHandler.AppendLiteral(" embedded=");
					CMesh cMesh = worldTerrainMeshNode2.Mesh?.Chunk;
					defaultInterpolatedStringHandler.AppendFormatted((cMesh != null) ? ("yes blob=" + cMesh.RenderResourceBlob?.Chunk?.GetType().Name) : "no");
					yield return defaultInterpolatedStringHandler.ToStringAndClear();
				}
			}
		}
	}

	public IEnumerable<string> TerrainFiles(string folder)
	{
		IEnumerable<IGrouping<string, string>> enumerable = from p in AllPaths()
			where p.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
			group p by Path.GetExtension(p).ToLowerInvariant();
		foreach (IGrouping<string, string> item in enumerable)
		{
			yield return $"{item.Key}: {item.Count()} (first {item.Min()}, last {item.Max()})";
		}
	}

	public IEnumerable<string> InspectTerrainCell(ulong meshHash)
	{
		FileEntry entry = EntryOrNull(meshHash) ?? throw new FileNotFoundException();
		using MemoryStream data = ExtractEntry(entry, default);
		using CR2WReader reader = new CR2WReader(data);
		if (reader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException();
		}
		using (file)
		{
			CMesh cMesh = (CMesh)file.RootChunk;
			List<string> list = new List<string>();
			if (cMesh.RenderResourceBlob?.Chunk is rendRenderMeshBlob { Header: var header } rendRenderMeshBlob2)
			{
				list.Add($"blob v{header.Version} processing {header.DataProcessing} lods [{string.Join(",", header.RenderLODs)}] chunks {header.RenderChunkInfos.Count} renderChunks bytes {header.RenderChunks.Count} topology {header.Topology.Count} topologyData {header.TopologyData.Count} topologyMeta {header.TopologyMetadata.Count} customData {header.CustomData.Count} vb {header.VertexBufferSize} ib {header.IndexBufferSize} @ {header.IndexBufferOffset} buffer {rendRenderMeshBlob2.RenderBuffer.Buffer.GetBytes().Length} lodLevels [{string.Join(",", cMesh.LodLevelInfo)}] q scale ({header.QuantizationScale.X};{header.QuantizationScale.Y};{header.QuantizationScale.Z};{header.QuantizationScale.W}) offset ({header.QuantizationOffset.X};{header.QuantizationOffset.Y};{header.QuantizationOffset.Z};{header.QuantizationOffset.W})");
				for (int i = 0; i < header.Topology.Count; i++)
				{
					list.Add($"  topology {i}: data {header.Topology[i].Data.Count} meta {header.Topology[i].Metadata.Count} strides {header.Topology[i].DataStride}/{header.Topology[i].MetadataStride}");
				}
				foreach (rendChunk renderChunkInfo in header.RenderChunkInfos)
				{
					list.Add($"  chunk vertices {renderChunkInfo.NumVertices} @ {renderChunkInfo.ChunkVertices.ByteOffsets[0]} indices {renderChunkInfo.NumIndices} @ {renderChunkInfo.ChunkIndices.TeOffset} factory {renderChunkInfo.VertexFactory} lodMask {renderChunkInfo.LodMask} renderMask {renderChunkInfo.RenderMask} base {renderChunkInfo.BaseRenderMask} merged {renderChunkInfo.MergedRenderMask} materialIds [{string.Join(",", renderChunkInfo.MaterialId)}]");
				}
				foreach (Box item in cMesh.Parameters.Select((CHandle<meshMeshParameter> p) => p.Chunk).OfType<meshMeshParamTerrain>().SelectMany((meshMeshParamTerrain p) => p.ChunkBoundingBoxes))
				{
					list.Add($"  box ({item.Min.X:F1};{item.Min.Y:F1};{item.Min.Z:F1})-({item.Max.X:F1};{item.Max.Y:F1};{item.Max.Z:F1})");
				}
				list.Add($"mesh flags: objectType {cMesh.ObjectType} shadows {cMesh.CastGlobalShadowsCachedInCook}/{cMesh.CastLocalShadowsCachedInCook} rt {cMesh.CastsRayTracedShadowsFromOriginalGeometry} parameters [{string.Join(",", cMesh.Parameters.Select((CHandle<meshMeshParameter> p) => p.Chunk?.GetType().Name))}] area ({cMesh.SurfaceAreaPerAxis.X:F0};{cMesh.SurfaceAreaPerAxis.Y:F0};{cMesh.SurfaceAreaPerAxis.Z:F0})");
			}
			foreach (CMaterialInstance item2 in cMesh.PreloadLocalMaterialInstances.Select((CHandle<IMaterial> h) => h.Chunk).OfType<CMaterialInstance>())
			{
				list.Add("material " + item2.BaseMaterial.DepotPath.GetResolvedText());
				foreach (CKeyValuePair value3 in item2.Values)
				{
					IRedType value = value3.Value;
					string text;
					if (value is IRedRef { DepotPath: var depotPath } redRef)
					{
						text = depotPath.GetResolvedText() ?? $"0x{redRef.DepotPath.GetRedHash():X16}";
					}
					else
					{
						text = ((!(value is WolvenKit.RED4.Types.Vector4 vector)) ? (value3.Value?.ToString() ?? "null") : $"({vector.X}; {vector.Y}; {vector.Z}; {vector.W})");
					}
					string value2 = text;
					list.Add($"  {value3.Key} = {value2} [{value3.Value?.GetType().Name}]");
				}
			}
			foreach (ICR2WEmbeddedFile embeddedFile in file.EmbeddedFiles)
			{
				list.Add("embedded " + embeddedFile.FileName.GetResolvedText() + " " + embeddedFile.Content?.GetType().Name);
				RedBaseClass content = embeddedFile.Content;
				if (!(content is CBitmapTexture cBitmapTexture))
				{
					if (content is Multilayer_Mask multilayer_Mask && multilayer_Mask.RenderResourceBlob.RenderResourceBlobPC?.Chunk is rendRenderMultilayerMaskBlobPC rendRenderMultilayerMaskBlobPC2)
					{
						list.Add($"  layers {rendRenderMultilayerMaskBlobPC2.Header.NumLayers} atlas {rendRenderMultilayerMaskBlobPC2.Header.AtlasWidth}x{rendRenderMultilayerMaskBlobPC2.Header.AtlasHeight} mask {rendRenderMultilayerMaskBlobPC2.Header.MaskWidth}x{rendRenderMultilayerMaskBlobPC2.Header.MaskHeight} lowres {rendRenderMultilayerMaskBlobPC2.Header.MaskWidthLow}x{rendRenderMultilayerMaskBlobPC2.Header.MaskHeightLow} tile {rendRenderMultilayerMaskBlobPC2.Header.MaskTileSize} flags {rendRenderMultilayerMaskBlobPC2.Header.Flags} atlas bytes {rendRenderMultilayerMaskBlobPC2.AtlasData.Buffer.GetBytes().Length} tiles bytes {rendRenderMultilayerMaskBlobPC2.TilesData.Buffer.GetBytes().Length}");
					}
				}
				else if (cBitmapTexture.RenderTextureResource.RenderResourceBlobPC?.Chunk is rendRenderTextureBlobPC rendRenderTextureBlobPC2)
				{
					list.Add($"  {cBitmapTexture.Width}x{cBitmapTexture.Height} {cBitmapTexture.Setup.RawFormat} compression {cBitmapTexture.Setup.Compression} group {cBitmapTexture.Setup.Group} mips {rendRenderTextureBlobPC2.Header.TextureInfo.MipCount} slices {rendRenderTextureBlobPC2.Header.TextureInfo.SliceCount} bytes {rendRenderTextureBlobPC2.TextureData.Buffer.GetBytes().Length} linear={!cBitmapTexture.Setup.IsGamma}");
				}
			}
			foreach (string item3 in list)
			{
				yield return item3;
			}
		}
	}

	public async Task<PackedWorld> PackFilesAsync(IReadOnlyCollection<CookedFile> files, string rawDirectory, string archivePath, CancellationToken cancellation = default(CancellationToken))
	{
		await _worker.WaitAsync(cancellation);
		try
		{
			return await Task.Run(() => WorldResourceWriter.Pack(GameDirectory, new GeneratedWorld("", Array.Empty<GeneratedResource>(), Array.Empty<AuthoredResourceLocation>()), rawDirectory, archivePath, cancellation, files), cancellation);
		}
		finally
		{
			_worker.Release();
		}
	}

	public async Task<PackedWorld> PackAuthoredWorldAsync(Guid project, IReadOnlyCollection<AuthoredPlacement> objects, IReadOnlyDictionary<ulong, ExportMeshInfo> meshes, string rawDirectory, string archivePath, CancellationToken cancellation = default(CancellationToken), IReadOnlyCollection<AuthoredRoadSegment>? roads = null, IReadOnlyCollection<(AuthoredElement Element, worldNode? Template, entEntityTemplate? DoorTemplate)>? elements = null, IReadOnlyCollection<AuthoredCollision>? collisions = null, IReadOnlyDictionary<string, worldNode>? objectTemplates = null, IReadOnlyCollection<CookedFile>? customFiles = null, IReadOnlyCollection<PreparedNode>? prepared = null, IReadOnlyCollection<GeneratedResource>? extraResources = null)
	{
		await _worker.WaitAsync(cancellation);
		try
		{
			return await Task.Run(() =>
			{
				GeneratedWorld generatedWorld = WorldResourceWriter.Build(project, objects, meshes, roads, elements, collisions, objectTemplates, prepared, extraResources);
				try
				{
					return WorldResourceWriter.Pack(GameDirectory, generatedWorld, rawDirectory, archivePath, cancellation, customFiles);
				}
				finally
				{
					GeneratedResource[] resources = generatedWorld.Resources;
					for (int i = 0; i < resources.Length; i++)
					{
						resources[i].File.Dispose();
					}
				}
			}, cancellation);
		}
		finally
		{
			_worker.Release();
		}
	}
}
