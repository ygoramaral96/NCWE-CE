using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Core.Animation;
using NCWE.Core.Animation.Locomotion;
using NCWE.Core.Fx;
using NCWE.Core.Import;
using NCWE.Core.MeshEditing;
using NCWE.Core.Navigation;
using NCWE.Core.Puppets;
using NCWE.Core.Terrain;
using NCWE.Export;
using NCWE.Formats;
using NCWE.Formats.Animation;
using NCWE.Formats.CustomDecals;
using NCWE.Formats.CustomMeshes;
using NCWE.Formats.CustomSounds;
using NCWE.Formats.Fx;
using NCWE.Formats.GameAudio;
using NCWE.Formats.Import;
using NCWE.Formats.Navigation;
using NCWE.Formats.Puppets;
using NCWE.Formats.Terrain;
using NCWE.Formats.Traffic;
using NCWE.Render;
using NCWE.Studio.Viewport;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using WolvenKit.Common.FNV1A;

namespace NCWE.Studio.Session;

[WinRTRuntimeClassName("Windows.Foundation.IClosable")]
[WinRTExposedType(typeof(NCWE_Studio_AutomationWinRTTypeDetails))]
internal sealed class StudioSession : IDisposable
{
	public sealed record PackageExport(LocomotionPackageResult Result, string? ExampleDirectory);

	public sealed record AssetFacts(string Path, string Kind, Vector3 Min, Vector3 Max, ImmutableArray<string> Appearances, string DefaultAppearance, int Parts, int Triangles, string EntityClass, DoorSettings? Door);

	public sealed record RegionQuery(Vector3? Center, float Radius, Vector3? Min, Vector3? Max, IReadOnlySet<string>? Kinds, string[] Terms, bool Game, bool Project, bool IncludeDeleted, bool EditableOnly);

	public sealed record Prefab(int Version, string Name, ImmutableArray<PrefabItem> Items)
	{
		public ImmutableArray<ProjectMaterial> Materials { get; init; } = ImmutableArray<ProjectMaterial>.Empty;
	}

	public sealed record PrefabItem(string Kind, string Name, PlacementTransform Transform)
	{
		public MeshReference? Mesh { get; init; }

		public ElementProperties? Element { get; init; }

		public ImmutableArray<CollisionShape> Shapes { get; init; } = ImmutableArray<CollisionShape>.Empty;

		public ulong CookedSector { get; init; }

		public MeshOccluder? Occluder { get; init; }

		public ImmutableArray<SlotMaterial> Materials { get; init; } = ImmutableArray<SlotMaterial>.Empty;
	}

	public enum AlignEdge
	{
		Min,
		Center,
		Max
	}

	public sealed record ClipboardContent(string Format, int Version, Vector3 Pivot, Prefab Prefab);

	public enum EditLayer
	{
		Scene,
		Collision,
		Occlusion,
		Navigation,
		Interior,
		Zone
	}

	private sealed record RoadShapeSet(ImmutableArray<CollisionShape> Shapes);

	private sealed record ShapeMesh(Vector3[] Vertices, int[] Triangles, int[] Edges);

	private sealed class SectorRender
	{
		public required SectorSnapshot Sector;

		public required Dictionary<ulong, RenderPlacement[]> ByMesh;

		public required RenderPlacement[] Placeholders;

		public required MarkerEntry[] Markers;

		public RenderDecalGroup? Decals;

		public readonly Dictionary<ulong, RenderGroup> Groups = new Dictionary<ulong, RenderGroup>();

		public RenderGroup? PlaceholderGroup;

		public RenderGroup[] Drawn = Array.Empty<RenderGroup>();

		public long DrawnVersion = -1L;

		public RenderGroupSet? Set;

		public bool SetPlaceholders;

		public HashSet<TerrainCell>? FoliageCells;
	}

	internal readonly record struct MarkerEntry(string Id, Vector3 Position, DebugMarker Marker, bool Editable, ElementProperties? Properties = null, Quaternion Rotation = default(Quaternion), Vector3 Scale = default(Vector3));

	public sealed record ElementStamp(string Name, ElementProperties Properties, SourceAnchor? Template = null)
	{
		public NifPlacementHelper? NifHelper { get; init; }

		public Vector3? Scale { get; init; }
	}

	public sealed record ElevatorStamp(ElevatorType Type, string Appearance);

	private readonly record struct ElevatorPiece(string Id, int Floor, ImmutableArray<EntityPart> Parts, PlacementTransform Transform);

	public readonly record struct ElevatorLabel(Vector2 Screen, string Text, string Detail, string ElevatorId, int Floor, bool Selected, bool Title);

	private sealed class PlayingEffect
	{
		public required string Id;

		public required string Resource;

		public required Task<object?> Load;

		public FxPlayback? Playback;

		public Vector3 Position;

		public Quaternion Rotation = Quaternion.Identity;

		public float HideDistance = 50f;

		public bool Wanted;

		public bool Failed;

		public readonly Dictionary<(FxEmitterInstance Emitter, int Mesh), ParticleBatch> Batches = new Dictionary<(FxEmitterInstance, int), ParticleBatch>();
	}

	public readonly record struct MarkerIcon(string Id, Vector2 Screen, float Radius, Vector4 Color, string Kind, bool Selected, bool Editable, float Alpha, float Depth)
	{
		public bool Authored { get; init; } = false;
	}

	private sealed class MarqueeOccluders
	{
		private readonly record struct Rect(Vector2 Min, Vector2 Max);

		private const int Cell = 32;

		private readonly DrawnPlacement[] _items;

		private readonly MeshAsset?[] _meshes;

		private readonly Rect[] _rects;

		private readonly Dictionary<(int, int), List<int>> _bins = new Dictionary<(int, int), List<int>>();

		private readonly CameraFrame _frame;

		private readonly Vector2 _viewport;

		private readonly bool _fronts;

		public int Count => _items.Length;

		public DrawnPlacement Item(int i)
		{
			return _items[i];
		}

		public MeshAsset Mesh(int i)
		{
			return _meshes[i];
		}

		public MarqueeOccluders(IReadOnlyList<DrawnPlacement> drawn, IReadOnlyDictionary<ulong, MeshAsset> assets, CameraFrame frame, Vector2 viewport, Vector2 min, Vector2 max, bool fronts = false)
		{
			_frame = frame;
			_viewport = viewport;
			_fronts = fronts;
			List<DrawnPlacement> list = new List<DrawnPlacement>();
			List<MeshAsset> list2 = new List<MeshAsset>();
			List<Rect> list3 = new List<Rect>();
			foreach (DrawnPlacement item2 in drawn)
			{
				if (!assets.TryGetValue(item2.MeshHash, out MeshAsset value) || value.SourceHash != item2.MeshFingerprint)
				{
					continue;
				}
				Rect item = ScreenRect(value.Bounds, item2.RelativeModel);
				int count = list.Count;
				list.Add(item2);
				list2.Add(value);
				list3.Add(item);
				if (item.Max.X < min.X || item.Max.Y < min.Y || item.Min.X > max.X || item.Min.Y > max.Y)
				{
					continue;
				}
				int num = (int)MathF.Floor(MathF.Max(item.Min.X, min.X) / 32f);
				int num2 = (int)MathF.Floor(MathF.Min(item.Max.X, max.X) / 32f);
				int num3 = (int)MathF.Floor(MathF.Max(item.Min.Y, min.Y) / 32f);
				int num4 = (int)MathF.Floor(MathF.Min(item.Max.Y, max.Y) / 32f);
				for (int i = num3; i <= num4; i++)
				{
					for (int j = num; j <= num2; j++)
					{
						List<int> list6;
						if (!_bins.TryGetValue((j, i), out List<int> value2))
						{
							List<int> list4 = (_bins[(j, i)] = new List<int>());
							list6 = list4;
						}
						else
						{
							list6 = value2;
						}
						list6.Add(count);
					}
				}
			}
			_items = list.ToArray();
			_meshes = list2.ToArray();
			_rects = list3.ToArray();
		}

		private Rect ScreenRect(Bounds3 bounds, Matrix4x4 model)
		{
			Vector2 vector = new Vector2(float.PositiveInfinity);
			Vector2 vector2 = new Vector2(float.NegativeInfinity);
			for (int i = 0; i < 8; i++)
			{
				Vector4 vector3 = Vector4.Transform(new Vector4(Vector3.Transform(new Vector3(((i & 1) == 0) ? bounds.Min.X : bounds.Max.X, ((i & 2) == 0) ? bounds.Min.Y : bounds.Max.Y, ((i & 4) == 0) ? bounds.Min.Z : bounds.Max.Z), model), 1f), _frame.ViewProjection);
				if (vector3.W <= 0.001f)
				{
					return new Rect(new Vector2(float.NegativeInfinity), new Vector2(float.PositiveInfinity));
				}
				Vector2 value = new Vector2((vector3.X / vector3.W * 0.5f + 0.5f) * _viewport.X, (0.5f - vector3.Y / vector3.W * 0.5f) * _viewport.Y);
				vector = Vector2.Min(vector, value);
				vector2 = Vector2.Max(vector2, value);
			}
			return new Rect(vector, vector2);
		}

		private Ray3 Ray(Vector2 pixel)
		{
			return ScenePicking.ViewRay(pixel, _viewport, _frame.View, _frame.Projection);
		}

		private (float Distance, string? Id) Nearest(Ray3 ray, Vector2 pixel, string? ignore, float limit)
		{
			if (!_bins.TryGetValue(((int)MathF.Floor(pixel.X / 32f), (int)MathF.Floor(pixel.Y / 32f)), out List<int> value))
			{
				return (Distance: float.PositiveInfinity, Id: null);
			}
			float num = limit;
			string item = null;
			foreach (int item2 in value)
			{
				DrawnPlacement drawnPlacement = _items[item2];
				if (ignore != null && drawnPlacement.Id == ignore)
				{
					continue;
				}
				Rect rect = _rects[item2];
				if (pixel.X < rect.Min.X || pixel.Y < rect.Min.Y || pixel.X > rect.Max.X || pixel.Y > rect.Max.Y)
				{
					continue;
				}
				float? num2 = ScenePicking.Intersect(ray, _meshes[item2], drawnPlacement.RelativeModel, drawnPlacement.LodMask, _fronts);
				if (num2.HasValue)
				{
					float valueOrDefault = num2.GetValueOrDefault();
					if (valueOrDefault < num)
					{
						num = valueOrDefault;
						item = drawnPlacement.Id;
					}
				}
			}
			return (Distance: num, Id: item);
		}

		public bool PointVisible(Vector2 pixel, float distance, float tolerance)
		{
			return Nearest(Ray(pixel), pixel, null, distance - tolerance).Id == null;
		}

		public bool PlacementVisible(int index, Vector2 min, Vector2 max)
		{
			DrawnPlacement drawnPlacement = _items[index];
			MeshAsset meshAsset = _meshes[index];
			Rect rect = _rects[index];
			Vector2 vector = Vector2.Max(rect.Min, min);
			Vector2 vector2 = Vector2.Min(rect.Max, max);
			Vector3 relative = Vector3.Transform(meshAsset.Bounds.Center, drawnPlacement.RelativeModel);
			List<Vector2> list = new List<Vector2>(5);
			Vector2? vector3 = ProjectRelative(relative, _frame, _viewport);
			if (vector3.HasValue)
			{
				Vector2 valueOrDefault = vector3.GetValueOrDefault();
				list.Add(valueOrDefault);
			}
			if (float.IsFinite(vector.X) && float.IsFinite(vector2.X) && float.IsFinite(vector.Y) && float.IsFinite(vector2.Y))
			{
				(float, float)[] array = new (float, float)[4]
				{
					(0.25f, 0.25f),
					(0.75f, 0.25f),
					(0.25f, 0.75f),
					(0.75f, 0.75f)
				};
				for (int i = 0; i < array.Length; i++)
				{
					var (num, num2) = array[i];
					list.Add(new Vector2(vector.X + (vector2.X - vector.X) * num, vector.Y + (vector2.Y - vector.Y) * num2));
				}
			}
			foreach (Vector2 item in list)
			{
				Ray3 ray = Ray(item);
				float num3 = ScenePicking.Intersect(ray, meshAsset, drawnPlacement.RelativeModel, drawnPlacement.LodMask, _fronts) ?? EntryDistance(ray, meshAsset.Bounds, drawnPlacement.RelativeModel);
				if (float.IsFinite(num3) && Nearest(ray, item, drawnPlacement.Id, num3 - MathF.Max(0.25f, num3 * 0.02f)).Id == null)
				{
					return true;
				}
			}
			return false;
		}

		private static float EntryDistance(Ray3 ray, Bounds3 bounds, Matrix4x4 model)
		{
			if (!Matrix4x4.Invert(model, out var result))
			{
				return float.PositiveInfinity;
			}
			Vector3 vector = Vector3.Transform(ray.Origin, result);
			Vector3 vector2 = Vector3.TransformNormal(ray.Direction, result);
			float num = 0f;
			float num2 = float.PositiveInfinity;
			for (int i = 0; i < 3; i++)
			{
				if (MathF.Abs(vector2[i]) < 1E-10f)
				{
					if (vector[i] < bounds.Min[i] || vector[i] > bounds.Max[i])
					{
						return float.PositiveInfinity;
					}
					continue;
				}
				float x = (bounds.Min[i] - vector[i]) / vector2[i];
				float y = (bounds.Max[i] - vector[i]) / vector2[i];
				num = MathF.Max(num, MathF.Min(x, y));
				num2 = MathF.Min(num2, MathF.Max(x, y));
				if (num2 < num)
				{
					return float.PositiveInfinity;
				}
			}
			return num;
		}
	}

	public sealed record MaterialTrial(IReadOnlyList<string> Ids, IReadOnlyCollection<string>? Slots, SurfaceMaterial? Surface, string Signature);

	private sealed class EditedState
	{
		public required ulong Key;

		public ulong SourceHash;

		public ImmutableArray<MeshEditOp> Ops = ImmutableArray<MeshEditOp>.Empty;

		public EditableMesh? Committed;

		public EditableMesh? BeforeLast;

		public MeshEditOp? PreviewOp;

		public EditableMesh? Result;

		public MeshAsset? Asset;

		public EditableSource? Source;

		public string? Error;
	}

	private sealed class SelectionFacts(EditableMesh mesh, ImmutableArray<PartIndices> selected, MeshSelectMode mode)
	{
		public readonly EditableMesh Mesh = mesh;

		public readonly ImmutableArray<PartIndices> Selected = selected;

		public readonly MeshSelectMode Mode = mode;

		private ImmutableArray<PartIndices>? _faces;

		private ImmutableArray<PartIndices>? _vertices;

		private ImmutableArray<PartIndices>? _moving;

		private (Vector3? Value, bool Known) _center;

		public ImmutableArray<PartIndices> Faces
		{
			get
			{
				ImmutableArray<PartIndices> valueOrDefault = _faces.GetValueOrDefault();
				if (!_faces.HasValue)
				{
					valueOrDefault = ((Mode == MeshSelectMode.Face) ? Selected : FacesOfVertices());
					_faces = valueOrDefault;
					return valueOrDefault;
				}
				return valueOrDefault;
			}
		}

		public ImmutableArray<PartIndices> Vertices
		{
			get
			{
				ImmutableArray<PartIndices> valueOrDefault = _vertices.GetValueOrDefault();
				if (!_vertices.HasValue)
				{
					valueOrDefault = ((Mode == MeshSelectMode.Vertex) ? Selected : MeshSelection.VerticesOfFaces(Mesh, Selected));
					_vertices = valueOrDefault;
					return valueOrDefault;
				}
				return valueOrDefault;
			}
		}

		public ImmutableArray<PartIndices> Moving
		{
			get
			{
				ImmutableArray<PartIndices> valueOrDefault = _moving.GetValueOrDefault();
				if (!_moving.HasValue)
				{
					valueOrDefault = (Selected.IsDefaultOrEmpty ? ImmutableArray<PartIndices>.Empty : MeshSelection.Coincident(Mesh, Vertices));
					_moving = valueOrDefault;
					return valueOrDefault;
				}
				return valueOrDefault;
			}
		}

		public Vector3? Center
		{
			get
			{
				if (!_center.Known)
				{
					_center = (Value: MeshSelection.Center(Mesh, Vertices), Known: true);
				}
				return _center.Value;
			}
		}

		private ImmutableArray<PartIndices> FacesOfVertices()
		{
			HashSet<(int, int)> hashSet = MeshSelection.Flatten(Selected).ToHashSet();
			List<(int, int)> list = new List<(int, int)>();
			for (int i = 0; i < Mesh.Parts.Count; i++)
			{
				for (int j = 0; j < Mesh.Parts[i].TriangleCount; j++)
				{
					var (item, item2, item3) = Mesh.Parts[i].Triangle(j);
					if (hashSet.Contains((i, item)) && hashSet.Contains((i, item2)) && hashSet.Contains((i, item3)))
					{
						list.Add((i, j));
					}
				}
			}
			return MeshSelection.Group(list);
		}
	}

	private sealed record NavShown(NavTileKey Key, NavTile Tile, bool Changed);

	private sealed record NavTileShape(DebugTriangle[] Fills, DebugLine[] Outline, DebugLine[] Inner, DebugLine[] Links, int Triangles);

	private sealed record NavJob(NavTileKey Key, NavTile? Original, float MinimumUp, float MaximumUp, NavZone[] Zones, string Signature);

	private sealed record NavBakeResult(Dictionary<string, NavTileData?> Tiles, Dictionary<string, string> Unchanged, List<string> Errors, int Rebuilt, double Seconds);

	public enum OutlinerKind
	{
		Mesh,
		Light,
		Effect,
		Sound,
		Decal,
		Door,
		Entity,
		Occluder,
		Collision,
		Road,
		Elevator,
		Lane,
		GameEdit,
		GameDeleted,
		Game,
		GameLane,
		Interior,
		Zone,
		NativeInteraction,
		Npc,
		Workspot,
		Community,
		CrowdExclusion
	}

	public sealed record OutlinerItem(string Id, string Name, OutlinerKind Kind, string Detail, Vector3? Position);

	private sealed record PopulationActivityTarget(ScenePlacement Spot, string Record, string Appearance);

	public sealed record PopulationLink(string SourceId, int Entry, int Phase, int Period);

	private sealed record PuppetLoad(PuppetModel? Model, PuppetClip? Clip, NifAnimationOption? Option, NifAnimationOptions Options);

	public sealed record RoadSnapTarget(Vector3 Point, Vector3 Outward, string Label, string? RoadId, bool Start);

	public sealed record RoadCursor(Vector3 Point, RoadSnapTarget? Snap, bool Angled, bool Level, float Length, float? Grade, float? Radius, float HalfWidth);

	private sealed record RoadMeshes(RoadDefinition Road, ImmutableArray<(float From, float To)> Gaps, (ulong Key, MeshAsset Mesh, Vector3 Origin, ImmutableArray<Matrix4x4> Frames)[] Segments);

	private sealed class TerrainPreview
	{
		public int Generation = -1;

		public MeshAsset? Asset;

		public double BuiltAt = double.NegativeInfinity;

		public double TexturesAt = double.NegativeInfinity;

		public int TexturesGeneration = -1;

		public Bounds3 Bounds;
	}

	internal sealed record TerrainSurfaceState(TerrainCell Cell, ulong Mask, int[] Counts, Vector2[][] Positions);

	public sealed record TrafficDrawSettings(TrafficLaneFlags Kind, float Width, byte Speed, bool BothWays, bool AutoConnect);

	public sealed record TrafficLaneView(string Key, Vector3[] Outline, float Width, TrafficLaneFlags Flags, bool Deleted, bool Edited);

	public enum TrafficHandle
	{
		None,
		Lane,
		Point,
		End,
		Start,
		Link
	}

	public readonly record struct TrafficHover(TrafficHandle Kind, string? Lane, int Point = -1, string? Target = null);

	private enum DragKind
	{
		Point,
		Lane,
		End,
		Start
	}

	private sealed class TrafficDrag
	{
		public DragKind Kind;

		public string Lane = "";

		public int Point;

		public Vector2 Press;

		public Vector3 Anchor;

		public float StartZ;

		public Vector3 Ground;

		public string? Target;

		public float TargetStation;

		public bool Valid;

		public string Message = "";

		public float PlaneZ;

		public float Reach;

		public Vector3 Last;
	}

	public sealed record UvMaterialEntry(string Name, int[] Parts, int Faces);

	internal readonly record struct ZoneView(string Id, string Name, ZoneSettings Zone, PlacementTransform Transform, bool Game);

	private readonly Dictionary<string, (DateTime Written, AnimSource Source)> _animSources = new Dictionary<string, (DateTime, AnimSource)>(StringComparer.OrdinalIgnoreCase);

	private readonly object _animSourceGate = new object();

	private Task<List<LibraryItem>>? _apiCatalog;

	private Task<string[]>? _apiPaths;

	private readonly Dictionary<(string, string), Task<AssetFacts>> _assetFacts = new Dictionary<(string, string), Task<AssetFacts>>();

	private (long Key, Bounds3? Bounds)? _selectionBounds;

	private List<Bounds3>? _snapTargets;

	private Bounds3? _snapStart;

	public const string ClipboardFormat = "ncwe-clipboard";

	private EditLayer _layer;

	private const int MaximumCollisionLines = 250000;

	private const int MaximumOccluderLines = 60000;

	private readonly ConcurrentDictionary<(ulong Sector, ulong Hash), CollisionMeshData?> _cooked = new ConcurrentDictionary<(ulong, ulong), CollisionMeshData>();

	private readonly ConcurrentDictionary<(ulong, ulong), byte> _cookedPending = new ConcurrentDictionary<(ulong, ulong), byte>();

	private int _cookedVersion;

	private (int EyeX, int EyeY, int EyeZ, long Revision, long Selection, int Cooked, float Range, bool On, int Heading, long Display, long Roads) _collisionKey;

	private bool _collisionCapped;

	private bool _occluderCapped;

	private List<DebugLine> _collisionLines = new List<DebugLine>();

	private List<DebugLine> _collisionSpare = new List<DebugLine>();

	private List<DebugTriangle> _collisionFills = new List<DebugTriangle>();

	private long _xrayVersion;

	private long _fillVersion;

	private Task<(List<DebugLine> Lines, List<DebugTriangle> Fills, bool Capped)>? _collisionBuild;

	private (int EyeX, int EyeY, int EyeZ, long Revision, long Selection, int Cooked, float Range, bool On, int Heading, long Display, long Roads) _collisionBuildKey;

	private static readonly Vector4 SelectedCollision = new Vector4(1f, 0.9f, 0.25f, 1f);

	private static readonly Vector4 ProjectCollision = new Vector4(0.3f, 0.95f, 1f, 1f);

	private static readonly Vector4 DisabledCollision = new Vector4(0.45f, 0.45f, 0.5f, 1f);

	private const int MaximumCollisionFills = 150000;

	private static readonly ConditionalWeakTable<MeshAsset, RoadShapeSet> RoadShapeCache = new ConditionalWeakTable<MeshAsset, RoadShapeSet>();

	private (int EyeX, int EyeY, int EyeZ, long Revision, long Selection, int Assets, float Range, bool On, int Heading, long Display) _occluderKey;

	private (int EyeX, int EyeY, int EyeZ, long Revision, long Selection, int Assets, float Range, bool On, int Heading, long Display) _occluderBuildKey;

	private List<DebugLine> _occluderLines = new List<DebugLine>();

	private List<DebugTriangle> _occluderFills = new List<DebugTriangle>();

	private Task<(List<DebugLine> Lines, List<DebugTriangle> Fills, bool Capped)>? _occluderBuild;

	private readonly Dictionary<ulong, MeshAsset?> _occluderMeshes = new Dictionary<ulong, MeshAsset>();

	private readonly ConcurrentQueue<(ulong Hash, MeshAsset? Mesh)> _occluderArrivals = new ConcurrentQueue<(ulong, MeshAsset)>();

	private readonly HashSet<ulong> _occluderPending = new HashSet<ulong>();

	private int _occluderVersion;

	private readonly ConditionalWeakTable<SectorSnapshot, SourcePlacement[]> _sectorOccluders = new ConditionalWeakTable<SectorSnapshot, SourcePlacement[]>();

	private static readonly Vector3 LightDirection = Vector3.Normalize(new Vector3(0.35f, 0.45f, 0.82f));

	private const float FillAlpha = 0.2f;

	private const float ProjectFillAlpha = 0.28f;

	private const float FadedAlpha = 0.05f;

	private const float SelectedAlpha = 0.38f;

	private const float HoverAlpha = 0.32f;

	private static readonly Vector4 HoverOutline = new Vector4(1f, 1f, 1f, 1f);

	private static readonly ConditionalWeakTable<CollisionMeshData, ShapeMesh> CookedShapes = new ConditionalWeakTable<CollisionMeshData, ShapeMesh>();

	private static readonly ConditionalWeakTable<MeshAsset, ShapeMesh> OccluderShapes = new ConditionalWeakTable<MeshAsset, ShapeMesh>();

	private string? _hoverShape;

	private readonly D3DRenderer _renderer;

	private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();

	private readonly Dictionary<ulong, MeshAsset> _assets = new Dictionary<ulong, MeshAsset>();

	private readonly Dictionary<ulong, string> _assetErrors = new Dictionary<ulong, string>();

	private readonly HashSet<ulong> _streamedSectors = new HashSet<ulong>();

	private NeighborhoodStreamer? _streamer;

	private CachedStreamingSource? _source;

	private Task _streamStop = Task.CompletedTask;

	private long _streamRevision = -1L;

	private long _publishedRevision = -1L;

	private double _nextPlan;

	private double _nextPublish;

	private bool _sceneDirtyFlag = true;

	private bool _restDirty = true;

	private bool _restStale;

	private double _restBuiltAt = double.NegativeInfinity;

	private object? _restChanges;

	private readonly bool _restThrottle = PerfSwitches.On("rest-throttle");

	private ScenePlacement? _selected;

	private long _selectedRevision = -1L;

	private string? _selectedFor;

	private bool _showPlaceholders;

	public const int DistantSectorLimit = 160;

	private bool _distantCity = true;

	public const float VariantRange = 150f;

	private double _now;

	private int _assetErrorCount = -1;

	private Vector3 _plannedAt = new Vector3(float.NaN);

	private Vector3 _velocityPosition;

	private Vector3 _velocity;

	private double _velocityTime = double.NaN;

	private object? _plannedAdded;

	private object? _plannedElements;

	private long _plannedDoorVisuals = -1L;

	private readonly Dictionary<ulong, SectorRender> _sectorRender = new Dictionary<ulong, SectorRender>();

	private HashSet<ulong> _publishedDrawable = new HashSet<ulong>();

	private long _drawableVersion;

	private long _assetsVersion;

	private long _publishedAssetsVersion = -1L;

	private readonly bool _worldDelta = PerfSwitches.On("world-delta");

	private readonly bool _attachBudget = PerfSwitches.On("attach-budget");

	private int _attachWaiting;

	private static readonly int AttachSectors = ((int.TryParse(Environment.GetEnvironmentVariable("NCWE_ATTACH_SECTORS"), out var result) && result > 0) ? result : 8);

	private static readonly int AttachPlacements = ((int.TryParse(Environment.GetEnvironmentVariable("NCWE_ATTACH_PLACEMENTS"), out var result2) && result2 > 0) ? result2 : 12000);

	private readonly List<ulong> _assetsAdded = new List<ulong>();

	private readonly List<ulong> _assetsRemoved = new List<ulong>();

	private readonly List<ulong> _drawableCame = new List<ulong>();

	private readonly List<ulong> _drawableGone = new List<ulong>();

	private bool _drawableWhole = true;

	private HashSet<ulong> _streamedAssets = new HashSet<ulong>();

	private HashSet<ulong> _streamedSpare = new HashSet<ulong>();

	private double _assetsWholeAt = double.NegativeInfinity;

	private List<RenderGroupSet> _publishSpare = new List<RenderGroupSet>();

	private RenderGroupSet? _restSet;

	private object? _publishedEdits;

	private bool _publishedPlaceholders;

	private List<RenderGroupSet> _published = new List<RenderGroupSet>();

	private HashSet<string> _renderedSelection = new HashSet<string>();

	private bool _gridDirty = true;

	private double _gridBuilt = double.NegativeInfinity;

	private bool _previewWasActive;

	private RenderGroup? _restGroup;

	private IReadOnlySet<string> _publishedHidden = new HashSet<string>();

	private readonly Dictionary<ulong, SourcePlacement[]> _bendedBySector = new Dictionary<ulong, SourcePlacement[]>();

	private readonly Dictionary<string, (string TemplateFingerprint, MeshAsset Asset)> _bended = new Dictionary<string, (string, MeshAsset)>(StringComparer.Ordinal);

	private readonly Dictionary<string, (string TemplateFingerprint, Task<MeshAsset?> Task)> _bending = new Dictionary<string, (string, Task<MeshAsset>)>(StringComparer.Ordinal);

	private readonly HashSet<string> _bendedInAssets = new HashSet<string>(StringComparer.Ordinal);

	private volatile bool _bendArrived;

	private long _meshRevision = -1L;

	private const ulong FoliageTypeKey = 4299600956uL;

	private PlacementGrid _grid = new PlacementGrid();

	private readonly List<string> _selection = new List<string>();

	private readonly HashSet<string> _selectionSet = new HashSet<string>();

	private Dictionary<string, PlacementTransform>? _previews;

	private readonly List<(int Index, float Enter)> _pickBoxes = new List<(int, float)>();

	private string? _rebasedFile;

	private double _lastAutosave;

	private Task? _autosaving;

	private volatile string? _autosaveFailure;

	private CancellationTokenSource? _exportCancel;

	private readonly List<(Vector3 Center, float Radius)> _preflightDone = new List<(Vector3, float)>();

	private double _streamBusyAt;

	private double _preflightStarted = double.NegativeInfinity;

	private bool _preflightWholeCity;

	private double _memoryLoad;

	private double _memorySampled = double.NegativeInfinity;

	private readonly List<RenderDecalGroup> _decalGroups = new List<RenderDecalGroup>();

	private RenderDecalGroup? _restDecals;

	private object? _elementListOf;

	private AuthoredElement[] _elementList = Array.Empty<AuthoredElement>();

	private AuthoredElement[] _interiorList = Array.Empty<AuthoredElement>();

	public static readonly Vector4 CustomSoundColor = new Vector4(1f, 0.62f, 0.22f, 1f);

	private readonly Dictionary<(string Template, string Appearance), Task<EntityVisual?>> _doorVisuals = new Dictionary<(string, string), Task<EntityVisual>>();

	private long _doorVisualsVersion;

	private int _doorVisualsPending;

	private readonly Dictionary<(ulong Hash, string Appearance), Task<MeshAsset?>> _doorSurfaces = new Dictionary<(ulong, string), Task<MeshAsset>>();

	private readonly HashSet<(ulong, string)> _doorSurfacesReady = new HashSet<(ulong, string)>();

	private readonly HashSet<(ulong, string)> _doorSurfacesFresh = new HashSet<(ulong, string)>();

	private readonly bool _doorRebuildNarrow = PerfSwitches.On("door-rebuild");

	private readonly bool _evictUnderPressure = PerfSwitches.On("memory-pressure");

	private readonly HashSet<ulong> _doorRebuildQueue = new HashSet<ulong>();

	private double _nextDoorRebuild;

	private double _nextPressureCheck;

	private double _nextDoorSurfaceScan;

	private long _doorSurfacesVersion;

	private long _doorSurfacesBuilt;

	private const float DoorTextureRange = 60f;

	private const float PreviewLightRange = 150f;

	private readonly List<(float Distance, D3DRenderer.PreviewLight Light)> _lightScratch = new List<(float, D3DRenderer.PreviewLight)>();

	public const string ElevatorPrefix = "elevator:";

	private ElevatorDefinition? _elevatorPreview;

	private object? _plannedElevators;

	private (Vector3 Point, float Yaw)? _elevatorGhost;

	private readonly List<ElevatorLabel> _elevatorLabels = new List<ElevatorLabel>();

	private static readonly Vector4 ElevatorShaftColor = new Vector4(0.42f, 0.86f, 0.76f, 1f);

	private static readonly Vector4 ElevatorFloorColor = new Vector4(0.58f, 0.96f, 0.86f, 1f);

	private static readonly Vector4 ElevatorSelectedFloor = new Vector4(1f, 0.78f, 0.18f, 1f);

	private static readonly Vector4 ElevatorCable = new Vector4(1f, 0.5f, 0.15f, 1f);

	private const int MaximumEffects = 40;

	private const int MaximumParticles = 24000;

	private readonly Dictionary<string, PlayingEffect> _effects = new Dictionary<string, PlayingEffect>(StringComparer.Ordinal);

	private readonly List<ParticleBatch> _effectBatches = new List<ParticleBatch>();

	private readonly List<(float Distance, string Id, string Resource, Vector3 Position, Quaternion Rotation)> _effectCandidates = new List<(float, string, string, Vector3, Quaternion)>();

	private double _effectsScanned = -1.0;

	private PlayingEffect? _effectPreview;

	private readonly List<MarkerIcon> _icons = new List<MarkerIcon>();

	private const float DecalIconRange = 40f;

	private const int MaximumIcons = 2500;

	private const float MarqueeRange = 300f;

	public static readonly Vector4 InteriorColor = new Vector4(0.3f, 0.88f, 0.78f, 1f);

	public static readonly Vector3 DefaultInteriorSize = new Vector3(8f, 8f, 3.2f);

	private static readonly ShapeMesh InteriorBox = BoxMesh(new Vector3(0.5f));

	private readonly Dictionary<ulong, RoadProfile> _roadProfiles = new Dictionary<ulong, RoadProfile>();

	private readonly Dictionary<ulong, JunctionStyle?> _roadStyles = new Dictionary<ulong, JunctionStyle>();

	private readonly Dictionary<string, (ulong Key, MeshAsset Mesh, Vector3 Origin)> _junctionMeshes = new Dictionary<string, (ulong, MeshAsset, Vector3)>(StringComparer.Ordinal);

	private readonly Dictionary<JunctionStyle, SurfaceTexture?[]?> _junctionTextures = new Dictionary<JunctionStyle, SurfaceTexture[]>();

	public const string JunctionPrefix = "junction:";

	private List<SourcePlacement> _gameRoadPlacements = new List<SourcePlacement>();

	private (long Revision, int Sectors) _gameRoadPlacementsKey = (Revision: -1L, Sectors: -1);

	public const float MinHoldRadius = 25f;

	public const float MaxHoldRadius = 2000f;

	private ImmutableArray<StreamingDescriptor> _held = ImmutableArray<StreamingDescriptor>.Empty;

	private ImmutableArray<StreamingDescriptor> _lastDesired = ImmutableArray<StreamingDescriptor>.Empty;

	private bool _holdChanged;

	private double _nextHoldCheck;

	private MaterialStore? _materialBank;

	private ProjectMaterialSource? _projectMaterials;

	private MaterialTrial? _trial;

	private object? _trialOwner;

	private static readonly CustomMaterial Highlight = new CustomMaterial("highlight")
	{
		BaseColor = new Vector4(1f, 0.52f, 0.06f, 1f),
		Roughness = 0.45f
	};

	private readonly Dictionary<string, ulong> _dressedKeys = new Dictionary<string, ulong>(StringComparer.Ordinal);

	private Dictionary<ulong, MeshAsset> _dressedAssets = new Dictionary<ulong, MeshAsset>();

	private object? _dressedAdded;

	private object? _dressedMaterials;

	private object? _dressedTrial;

	private long _dressedMeshRevision = -1L;

	private bool _dressPending;

	private readonly Dictionary<ulong, Task<EditableSource>> _editSources = new Dictionary<ulong, Task<EditableSource>>();

	private readonly ConcurrentDictionary<ulong, MeshAsset> _customLooks = new ConcurrentDictionary<ulong, MeshAsset>();

	private readonly Dictionary<string, EditedState> _edited = new Dictionary<string, EditedState>(StringComparer.Ordinal);

	private readonly Dictionary<string, ulong> _editedKeys = new Dictionary<string, ulong>(StringComparer.Ordinal);

	private EditedMaterialSource? _editedMaterials;

	private object? _editedAdded;

	private bool _editsPending;

	private bool _editPreviewChanged;

	private long _editGeneration;

	private MeshSelectMode _meshSelectMode = MeshSelectMode.Face;

	private MeshEditTool _meshTool;

	private (string Id, MeshEditOp Op)? _meshEditPreview;

	private (Vector3 A, Vector3 B, Vector3 Normal, Vector3 X, Vector3 Y)? _meshCut;

	private SelectionFacts? _selectionFacts;

	private static readonly Vector4 MeshWire = new Vector4(0.35f, 0.85f, 1f, 0.55f);

	private static readonly Vector4 MeshSelectedFill = new Vector4(1f, 0.55f, 0.1f, 0.38f);

	private static readonly Vector4 MeshHoverFill = new Vector4(1f, 1f, 1f, 0.22f);

	private static readonly Vector4 MeshVertexColor = new Vector4(0.35f, 0.85f, 1f, 1f);

	private static readonly Vector4 MeshSelectedVertex = new Vector4(1f, 0.55f, 0.1f, 1f);

	private static readonly Vector4 MeshCutColor = new Vector4(1f, 0.25f, 0.3f, 1f);

	private (EditableMesh Mesh, Matrix4x4 Model)? _meshWireKey;

	private (EditableMesh Mesh, Matrix4x4 Model, ImmutableArray<PartIndices> Selected)? _meshFillKey;

	private readonly List<DebugLine> _meshWire = new List<DebugLine>();

	private readonly List<DebugTriangle> _meshFills = new List<DebugTriangle>();

	private const float NavigationLift = 0.12f;

	private const int MaximumNavigationLines = 400000;

	private readonly ConcurrentDictionary<(NavAgent Agent, int X, int Y), NavBlock> _navBlocks = new ConcurrentDictionary<(NavAgent, int, int), NavBlock>();

	private readonly ConcurrentDictionary<(NavAgent, int, int), byte> _navPending = new ConcurrentDictionary<(NavAgent, int, int), byte>();

	private int _navVersion;

	private static readonly ConditionalWeakTable<NavTileData, NavTile> NavDecoded = new ConditionalWeakTable<NavTileData, NavTile>();

	private static readonly ConditionalWeakTable<NavTile, NavTileShape> NavShapes = new ConditionalWeakTable<NavTile, NavTileShape>();

	private (int X, int Y, long Revision, int Loaded, float Range, NavAgent Agent, bool On, long Display) _navigationKey;

	private (int X, int Y, long Revision, int Loaded, float Range, NavAgent Agent, bool On, long Display) _navigationBuildKey;

	private List<DebugLine> _navigationLines = new List<DebugLine>();

	private List<DebugTriangle> _navigationFills = new List<DebugTriangle>();

	private NavShown[] _navShown = Array.Empty<NavShown>();

	private NavShown[] _navBuilding = Array.Empty<NavShown>();

	private bool _navigationDrawn;

	private Task<(List<DebugLine> Lines, List<DebugTriangle> Fills)>? _navigationBuild;

	private NavZone? _navZonePreview;

	private string? _hoverNavZone;

	private static readonly int[] BoxEdges = new int[24]
	{
		0, 1, 2, 3, 4, 5, 6, 7, 0, 2,
		1, 3, 4, 6, 5, 7, 0, 4, 1, 5,
		2, 6, 3, 7
	};

	private static readonly int[] BoxFaces = new int[36]
	{
		0, 1, 3, 0, 3, 2, 4, 6, 7, 4,
		7, 5, 0, 4, 5, 0, 5, 1, 2, 3,
		7, 2, 7, 6, 0, 2, 6, 0, 6, 4,
		1, 5, 7, 1, 7, 3
	};

	private readonly Dictionary<string, string> _navUnchanged = new Dictionary<string, string>(StringComparer.Ordinal);

	private readonly HashSet<string> _navForced = new HashSet<string>(StringComparer.Ordinal);

	private Task<NavBakeResult>? _navBake;

	private (long Revision, int Loaded, int Forced) _navChecked = (Revision: -1L, Loaded: -1, Forced: -1);

	private int _navForceVersion;

	private const float NoteBoxDefaultHeight = 3f;

	private readonly List<Vector3> _noteDraft = new List<Vector3>();

	private readonly List<string> _noteObjects = new List<string>();

	private Vector3? _noteHover;

	private long _noteLastClick;

	private Vector2 _noteLastPixel;

	private (long Revision, bool Traffic, List<OutlinerItem> Items)? _outlinerItems;

	private static readonly Vector4 SelectionLine = new Vector4(1f, 0.78f, 0.18f, 1f);

	private static readonly Vector4 PrimaryLine = new Vector4(1f, 0.9f, 0.45f, 1f);

	private static readonly Vector4 HoverLine = new Vector4(0.75f, 0.85f, 1f, 0.9f);

	private static readonly Vector4[] LevelLines = new Vector4[3]
	{
		new Vector4(0.35f, 0.65f, 1f, 1f),
		new Vector4(0.45f, 0.9f, 0.55f, 1f),
		new Vector4(0.9f, 0.6f, 0.3f, 1f)
	};

	private (long Selection, long Revision) _selectionCacheKey = (Selection: -1L, Revision: -1L);

	private IReadOnlyList<ScenePlacement> _selectionCache = Array.Empty<ScenePlacement>();

	private Dictionary<ulong, (Bounds3 Bounds, byte Level)>? _sectorBounds;

	private static readonly Bounds3 UnitBox = new Bounds3(new Vector3(-1f), new Vector3(1f));

	private const float MarkerRange = 150f;

	private (ulong Mesh, Matrix4x4 Model)? _hover;

	private (string Id, ulong Mesh, double Until)? _lineUpPending;

	private GameArchiveIndex? _populationLibraryIndex;

	private Task? _populationLibraryTask;

	private Dictionary<string, PopulationCharacter> _populationCharacters = new Dictionary<string, PopulationCharacter>(StringComparer.Ordinal);

	private (string? Id, int Entry, int Phase, int Period, string? Spot) _populationPreviewSelection;

	private long _populationObjectsRevision = -1L;

	private EditorDocument? _populationObjectsDocument;

	private ScenePlacement[] _populationObjects = Array.Empty<ScenePlacement>();

	private readonly Dictionary<CommunityPeriod, string[]> _populationActivityCache = new Dictionary<CommunityPeriod, string[]>();

	private string? _puppetChoice;

	private PuppetPose? _puppetPose;

	private PuppetClip? _puppetClip;

	private PuppetModel? _puppetModel;

	private Matrix4x4 _puppetTransform;

	private double _puppetTime = double.NaN;

	private (GameArchiveIndex? Index, string? Id, string? Settings, PuppetBody Body, string? Choice) _puppetKey;

	private CancellationTokenSource? _puppetCancellation;

	private readonly SemaphoreSlim _puppetWorker = new SemaphoreSlim(1, 1);

	private readonly List<Task<PuppetLoad>> _puppetTasks = new List<Task<PuppetLoad>>();

	private Task<PuppetLoad>? _puppetTask;

	private GameArchiveIndex? _puppetCacheIndex;

	private NifAnimationResolver? _puppetResolver;

	private readonly Dictionary<string, PuppetModel> _puppetModels = new Dictionary<string, PuppetModel>();

	private readonly Dictionary<string, PuppetClip> _puppetClips = new Dictionary<string, PuppetClip>();

	private Vector3? _roadFirstOutward;

	private string? _roadCreatedNow;

	private (double Time, Vector2 Pixel) _lastDrawClick = (Time: double.NegativeInfinity, Pixel: default);

	private (int From, int To) _ghostStretch;

	private List<RoadSnapTarget>? _roadSnapTargets;

	private (long Revision, int Sectors, object Roads, double At) _roadSnapTargetsKey;

	private (int Index, bool Inserted, Vector3 Start)? _roadDrag;

	private (RoadDefinition Road, List<(int Segment, Vector3 Point)> Samples)? _curveSamples;

	private readonly Dictionary<string, (RoadDefinition Road, float HalfWidth, bool Complete, TerrainShape Shape)> _roadShapes = new Dictionary<string, (RoadDefinition, float, bool, TerrainShape)>(StringComparer.Ordinal);

	private readonly Dictionary<string, (Junction Junction, RoadGround Ground, bool Complete, TerrainShape[] Shapes)> _junctionShapes = new Dictionary<string, (Junction, RoadGround, bool, TerrainShape[])>(StringComparer.Ordinal);

	private double _nextRoadShapes;

	private int _roadShapesBases = -1;

	private static readonly Vector4 RoadGentle = new Vector4(0.3f, 0.88f, 1f, 1f);

	private static readonly Vector4 RoadSteep = new Vector4(1f, 0.72f, 0.25f, 1f);

	private static readonly Vector4 RoadTooSteep = new Vector4(1f, 0.36f, 0.32f, 1f);

	private static readonly Vector4 RoadEdge = new Vector4(1f, 1f, 1f, 0.42f);

	private static readonly Vector4 RoadJoint = new Vector4(1f, 1f, 1f, 0.75f);

	private (RoadDefinition Road, Vector3[] Line)? _overlayLine;

	public const string RoadPrefix = "road:";

	private RoadDefinition? _roadPreview;

	private Vector3? _roadFirstPoint;

	public const string GhostRoadId = "r:~ghost";

	private RoadDefinition? _roadGhost;

	private RoadDefinition? _roadGhostShown;

	private object? _roadsGhostBuilt;

	private double _roadGhostShownAt;

	private readonly Dictionary<ulong, MeshAsset> _roadTemplates = new Dictionary<ulong, MeshAsset>();

	private readonly Dictionary<ulong, RoadRig?> _roadRigs = new Dictionary<ulong, RoadRig>();

	private readonly Dictionary<ulong, string> _roadTemplateErrors = new Dictionary<ulong, string>();

	private readonly HashSet<ulong> _roadTemplateLoading = new HashSet<ulong>();

	private readonly Dictionary<string, RoadMeshes> _roadMeshes = new Dictionary<string, RoadMeshes>(StringComparer.Ordinal);

	private object? _roadsBuiltFrom;

	private object? _roadsPreviewBuilt;

	private bool _roadsDirty = true;

	private long _roadGeneration;

	private Task<GameSounds?>? _gameSounds;

	private ArchiveTerrainSource? _terrainSource;

	private TerrainMaterialSource? _terrainMaterials;

	private bool _terrainStroke;

	private Vector2 _terrainLast;

	private object? _terrainCommitted;

	private volatile int _terrainBasesArrived;

	private double _nextTerrainPrefetch;

	private readonly HashSet<TerrainCell> _terrainFollowCells = new HashSet<TerrainCell>();

	private readonly HashSet<ulong> _terrainDirtySectors = new HashSet<ulong>();

	private double _nextTerrainFollow;

	private readonly Dictionary<TerrainCell, TerrainPreview> _terrainPreviews = new Dictionary<TerrainCell, TerrainPreview>();

	internal readonly ConcurrentDictionary<ulong, TerrainSurfaceState> TerrainSurfaces = new ConcurrentDictionary<ulong, TerrainSurfaceState>();

	internal readonly ConcurrentDictionary<ulong, MaskData> TerrainMasks = new ConcurrentDictionary<ulong, MaskData>();

	private Task<TrafficNetwork>? _trafficLoad;

	private readonly List<Vector3> _drawPoints = new List<Vector3>();

	private TrafficLaneState? _lanePreview;

	private const float SnapDistance = 3f;

	private TrafficLaneView[] _trafficVisible = Array.Empty<TrafficLaneView>();

	private Task<(List<DebugLine> Lines, List<DebugTriangle> Fills, TrafficLaneView[] Visible)>? _trafficBuild;

	private (int X, int Y, int Z, float Range, object? Edits, string? Selected, int Point, long Version, bool Roads, bool Pavements, bool Disabled, bool Network, bool Links, bool DeadEnds) _trafficKey;

	private (int X, int Y, int Z, float Range, object? Edits, string? Selected, int Point, long Version, bool Roads, bool Pavements, bool Disabled, bool Network, bool Links, bool DeadEnds) _trafficBuildKey;

	private long _trafficUpload;

	private List<DebugTriangle> _trafficFills = new List<DebugTriangle>();

	private List<DebugLine> _trafficLines = new List<DebugLine>();

	private bool _trafficAnnounced;

	private Vector3? _trafficCursor;

	private TrafficDrag? _drag;

	private (string Lane, double Time, Vector2 Pixel)? _lastLaneClick;

	private static readonly Vector4 OutColor = new Vector4(0.2f, 0.95f, 1f, 1f);

	private static readonly Vector4 InColor = new Vector4(1f, 0.3f, 0.85f, 1f);

	private static readonly Vector4 HoverColor = new Vector4(1f, 1f, 1f, 1f);

	private static readonly Vector4 BadColor = new Vector4(1f, 0.3f, 0.25f, 1f);

	private static readonly Vector4 GoodColor = new Vector4(0.35f, 1f, 0.45f, 1f);

	private int _uvChannel;

	private bool _uvSync;

	private (EditableMesh Mesh, ImmutableArray<PartIndices> Faces, int Channel, UvMap Map)? _uvMap;

	private (EditableMesh Mesh, ImmutableArray<PartIndices> Selected, MeshSelectMode Mode, bool Sync, string? Material, ImmutableArray<PartIndices> Faces)? _uvShown;

	private string? _uvMaterial;

	private (EditableMesh Mesh, MeshReference? Reference, EditableSource? Source, IReadOnlyList<UvMaterialEntry> Entries)? _uvMaterials;

	private (ulong Hash, string Appearance, Task<(MeshAsset? Mesh, MeshSurface? Surface)> Task)? _uvSurfaces;

	private readonly Dictionary<(ulong Mask, int Layers), Task<SurfaceTexture?>> _uvMasks = new Dictionary<(ulong, int), Task<SurfaceTexture>>();

	private readonly Dictionary<string, Task<SurfaceTexture?>> _uvOwnPictures = new Dictionary<string, Task<SurfaceTexture>>();

	private (ProjectOutliner Source, IReadOnlySet<string> Hidden, IReadOnlySet<string> Locked)? _flags;

	private HashSet<string>? _isolated;

	public static readonly Vector3 DefaultZoneSize = new Vector3(10f, 10f, 4f);

	private AuthoredElement[] _zoneList = Array.Empty<AuthoredElement>();

	private static readonly ConditionalWeakTable<ZoneSettings, ShapeMesh> ZoneShapes = new ConditionalWeakTable<ZoneSettings, ShapeMesh>();

	public AnimLibrary Animations { get; } = new AnimLibrary(Path.Combine(StudioSettings.StateDirectory, "Animations"));

	public PivotMode Pivot { get; set; }

	public EditLayer Layer
	{
		get
		{
			return _layer;
		}
		set
		{
			if (_layer != value)
			{
				_layer = value;
				LayerVersion++;
				_collisionKey = default;
				_occluderKey = default;
				_navigationKey = default;
			}
		}
	}

	public long LayerVersion { get; private set; }

	public bool ShowOccluders { get; set; }

	public float CollisionRange { get; set; } = 30f;

	public float OccluderRange { get; set; } = 80f;

	public bool CollisionXray { get; set; }

	public bool OccluderXray { get; set; } = true;

	public bool LayerXray
	{
		get
		{
			if (Layer != EditLayer.Occlusion)
			{
				if (Layer != EditLayer.Navigation)
				{
					return CollisionXray;
				}
				return NavigationXray;
			}
			return OccluderXray;
		}
		set
		{
			if (Layer == EditLayer.Occlusion)
			{
				OccluderXray = value;
			}
			else if (Layer == EditLayer.Navigation)
			{
				NavigationXray = value;
			}
			else
			{
				CollisionXray = value;
			}
		}
	}

	public bool FadeUnselected { get; set; } = true;

	public bool DimWorld { get; set; } = true;

	public bool ShowGameCollision { get; set; } = true;

	public bool ShowProjectCollision { get; set; } = true;

	public HashSet<string> HiddenCollisionPresets { get; } = new HashSet<string>(StringComparer.Ordinal);

	public HashSet<string> HiddenOccluderTypes { get; } = new HashSet<string>(StringComparer.Ordinal);

	public bool CollisionCapped => _collisionCapped;

	public bool OccluderCapped => _occluderCapped;

	public float MaxOccluderSize { get; set; }

	public long LayerDisplayVersion { get; set; }

	public string? HoverLabel { get; private set; }

	private bool _sceneDirty
	{
		get
		{
			return _sceneDirtyFlag;
		}
		set
		{
			_sceneDirtyFlag = value;
			if (value)
			{
				_restDirty = true;
			}
		}
	}

	public StudioSettings Settings { get; }

	public SceneCamera Camera { get; } = new SceneCamera();

	public GameArchiveIndex? Index { get; private set; }

	public StreamingCatalog? Catalog { get; private set; }

	public SectorSpatialIndex? Spatial { get; private set; }

	public EditorDocument Document { get; private set; } = new EditorDocument(ProjectData.Create(Loc.T("Untitled world")));

	public string? ProjectPath { get; private set; }

	public string Status { get; set; } = Loc.T("Ready");

	public string Error { get; set; } = "";

	public bool Busy { get; private set; }

	public bool Indexing { get; private set; }

	public bool Streaming => _streamer != null;

	public string? LastExportDirectory { get; private set; }

	public string? SelectedId { get; private set; }

	public IReadOnlyDictionary<ulong, MeshAsset> Assets => _assets;

	public IReadOnlyDictionary<ulong, string> AssetErrors => _assetErrors;

	public StreamingMetrics? StreamMetrics
	{
		get
		{
			StreamingMetrics streamingMetrics = _streamer?.Metrics;
			if ((object)streamingMetrics == null)
			{
				return null;
			}
			if (_attachWaiting <= 0)
			{
				return streamingMetrics;
			}
			return streamingMetrics with
			{
				PendingSectors = streamingMetrics.PendingSectors + _attachWaiting
			};
		}
	}

	public object? StreamerInspection => _streamer?.Inspect();

	public StreamingBudgets? Budgets => _streamer?.Budgets;

	public long CacheHits => _source?.CacheHits ?? 0;

	public object? SourceTimings => _source?.Timings;

	public IReadOnlyDictionary<(bool Mesh, ulong Hash), string> StreamErrors => _streamer?.Errors ?? new Dictionary<(bool, ulong), string>();

	public bool ShowPlaceholders
	{
		get
		{
			return _showPlaceholders;
		}
		set
		{
			_showPlaceholders = value;
			_sceneDirty = true;
		}
	}

	public ViewDistance Distance { get; private set; }

	public bool DistantCity
	{
		get
		{
			return _distantCity;
		}
		set
		{
			if (_distantCity != value)
			{
				_distantCity = value;
				_nextPlan = 0.0;
				_plannedAt = new Vector3(float.NaN);
				_renderer.ShowDistantProxies = value;
			}
		}
	}

	public VariantSelection Variants { get; private set; } = VariantSelection.Default;

	public long SceneRevision { get; private set; }

	public ScenePlacement? Selected
	{
		get
		{
			if (SelectedId == null)
			{
				return null;
			}
			if (_selectedFor != SelectedId || _selectedRevision != Document.Revision)
			{
				_selected = Document.TryGetObject(SelectedId);
				_selectedFor = SelectedId;
				_selectedRevision = Document.Revision;
			}
			return _selected;
		}
	}

	public double PlanMilliseconds { get; private set; }

	public double AdvanceMilliseconds { get; private set; }

	public double AttachMilliseconds { get; private set; }

	public double PublishMilliseconds { get; private set; }

	public PlacementGrid Grid
	{
		get
		{
			if (_gridDirty && (_now - _gridBuilt > 1.0 || _grid.Count == 0))
			{
				PlacementGrid placementGrid = new PlacementGrid();
				foreach (RenderPlacement item in _published.SelectMany((RenderGroupSet s) => s.Groups).SelectMany((RenderGroup g) => g.Items))
				{
					if (!item.Placeholder && item.TypeKey != 4299600956L && !LightGradient.IsMesh(item.MeshHash) && _assets.TryGetValue(item.MeshHash, out MeshAsset value))
					{
						placementGrid.Add(item.Id, value, item.Transform);
					}
				}
				_grid = placementGrid;
				_gridDirty = false;
				_gridBuilt = _now;
			}
			return _grid;
		}
	}

	public IReadOnlyList<string> SelectedIds => _selection;

	public IReadOnlyDictionary<string, PlacementTransform>? Previews => _previews;

	public PlacementTransform? Preview
	{
		get
		{
			if (SelectedId == null || _previews == null || !_previews.TryGetValue(SelectedId, out var value))
			{
				return null;
			}
			return value;
		}
	}

	public long SelectionVersion { get; private set; }

	internal bool PickFronts
	{
		get
		{
			if (_renderer.GameFaces)
			{
				return !_renderer.Wireframe;
			}
			return false;
		}
	}

	public ProjectRebase.Result? Rebased { get; private set; }

	public string RecoveryDirectory => Path.Combine(StudioSettings.StateDirectory, "Recovery");

	public IReadOnlyList<string> LastExportNotes { get; private set; } = Array.Empty<string>();

	public bool LastExportCancelled { get; private set; }

	public string? Open77ResourceFolder => Settings.Open77Resources.GetValueOrDefault(Document.Project.Id.ToString("N"));

	public bool ShutdownRequested => _shutdown.IsCancellationRequested;

	public PreflightWorker Preflight { get; } = new PreflightWorker();

	public CustomMeshLibrary CustomMeshes { get; } = new CustomMeshLibrary(Path.Combine(StudioSettings.StateDirectory, "CustomMeshes"));

	public CustomDecalLibrary CustomDecals { get; } = new CustomDecalLibrary(Path.Combine(StudioSettings.StateDirectory, "CustomDecals"));

	public ElementStamp? ArmedElement { get; private set; }

	public long ElementVersion { get; private set; }

	public IReadOnlyDictionary<string, AuthoredElement> Elements => Document.Project.Changes.Elements;

	private AuthoredElement[] ElementList
	{
		get
		{
			ImmutableDictionary<string, AuthoredElement> elements = Document.Project.Changes.Elements;
			if (elements != _elementListOf)
			{
				_elementListOf = elements;
				_elementList = elements.Values.ToArray();
				_interiorList = _elementList.Where((AuthoredElement e) => e.Properties.Kind == ElementKind.Interior).ToArray();
				_zoneList = _elementList.Where((AuthoredElement e) => e.Properties.Kind == ElementKind.Zone).ToArray();
			}
			return _elementList;
		}
	}

	public ElementProperties? SelectedElementProperties => Selected?.ElementProperties;

	public int QueuedDoorSectors => _doorRebuildQueue.Count;

	public int TexturedDoorMeshes => _doorSurfacesReady.Count;

	public int PendingDoorSurfaces
	{
		get
		{
			int num = 0;
			foreach (Task<MeshAsset> value in _doorSurfaces.Values)
			{
				if (!value.IsCompleted)
				{
					num++;
				}
			}
			return num;
		}
	}

	public int TexturedDoorInstances
	{
		get
		{
			HashSet<ulong> hashSet = new HashSet<ulong>();
			foreach (var (hash, appearance) in _doorSurfacesReady)
			{
				hashSet.Add(SurfacedKey(hash, appearance));
			}
			int num = 0;
			foreach (SectorRender value in _sectorRender.Values)
			{
				foreach (var (item, array2) in value.ByMesh)
				{
					if (hashSet.Contains(item))
					{
						num += array2.Length;
					}
				}
			}
			return num;
		}
	}

	public string? SelectedElevatorId { get; private set; }

	public int SelectedElevatorFloor { get; private set; } = -1;

	public long ElevatorVersion { get; private set; }

	public bool ElevatorMode { get; set; }

	public ElevatorStamp? ArmedElevator { get; private set; }

	public IReadOnlyDictionary<string, ElevatorDefinition> Elevators => Document.Elevators;

	public ElevatorDefinition? SelectedElevator
	{
		get
		{
			string selectedElevatorId = SelectedElevatorId;
			if (selectedElevatorId == null)
			{
				return null;
			}
			return ElevatorById(selectedElevatorId);
		}
	}

	public List<(string Id, int Floor, Vector2 Min, Vector2 Max)> ElevatorLabelRects { get; } = new List<(string, int, Vector2, Vector2)>();

	public bool PlayEffects
	{
		get
		{
			return Settings.PlayEffects;
		}
		set
		{
			Settings.PlayEffects = value;
		}
	}

	public float EffectRange { get; set; } = 70f;

	public Action<string, Vector3>? EffectSound { get; set; }

	public int EffectsPlaying => Enumerable.Count(_effects.Values, (PlayingEffect e) => e.Playback != null) + ((_effectPreview?.Playback != null) ? 1 : 0);

	public int EffectParticles { get; private set; }

	public string? EffectPreviewPath => _effectPreview?.Resource;

	public bool ElementsMode { get; set; }

	public IReadOnlyList<MarkerIcon> Icons => _icons;

	private float IconRange => Math.Clamp(Settings.IconRange, 10f, 500f);

	public bool ShowProjectIcons
	{
		get
		{
			return Settings.ShowProjectIcons;
		}
		set
		{
			Settings.ShowProjectIcons = value;
		}
	}

	public float ProjectIconRange
	{
		get
		{
			return Math.Clamp(Settings.ProjectIconRange, 2f, 1000f);
		}
		set
		{
			Settings.ProjectIconRange = Math.Clamp(value, 2f, 1000f);
		}
	}

	public bool ShowDoorIcons
	{
		get
		{
			return Settings.ShowDoorIcons;
		}
		set
		{
			Settings.ShowDoorIcons = value;
		}
	}

	public bool Importing { get; private set; }

	public ImportReport? LastImport { get; private set; }

	public float InteriorRange { get; set; } = 400f;

	public bool ShowInteriors { get; set; }

	public IEnumerable<AuthoredElement> InteriorZones
	{
		get
		{
			_ = ElementList;
			return _interiorList;
		}
	}

	private bool InteriorsShown
	{
		get
		{
			if (Layer != EditLayer.Interior)
			{
				return ShowInteriors;
			}
			return true;
		}
	}

	public JunctionPlan Junctions { get; private set; } = JunctionPlan.Empty;

	public int JunctionTextureCount
	{
		get
		{
			if (_junctionTextures.Count != 0)
			{
				return _junctionTextures.Values.Sum((SurfaceTexture[] t) => t?.Count((SurfaceTexture x) => (object)x != null) ?? 0);
			}
			return -1;
		}
	}

	public LoadingHold Hold { get; private set; }

	public Vector3 HoldCentre { get; private set; }

	public float HoldRadius { get; private set; }

	public int HeldSectors => _held.Length;

	public int HoldLeftOut { get; private set; }

	public bool HoldLoading { get; private set; }

	public bool HoldOutside { get; private set; }

	public MaterialStore MaterialBank
	{
		get
		{
			if (_materialBank != null)
			{
				return _materialBank;
			}
			_materialBank = new MaterialStore(Path.Combine(StudioSettings.StateDirectory, "Materials"));
			_materialBank.Changed += () =>
			{
				MaterialVersion++;
			};
			return _materialBank;
		}
	}

	public long MaterialVersion { get; private set; }

	public IMaterialSource? PreviewSource => _projectMaterials;

	public MaterialTrial? Trial => _trial;

	public IReadOnlyDictionary<string, ulong> DressedObjects => _dressedKeys;

	public string? MeshEditId { get; private set; }

	public bool MeshEditing => MeshEditId != null;

	public MeshSelectMode MeshSelectMode
	{
		get
		{
			return _meshSelectMode;
		}
		set
		{
			if (_meshSelectMode != value)
			{
				ConvertMeshSelection(value);
				_meshSelectMode = value;
				MeshEditVersion++;
			}
		}
	}

	public MeshEditTool MeshTool
	{
		get
		{
			return _meshTool;
		}
		set
		{
			_meshTool = value;
			_meshCut = null;
			MeshEditVersion++;
		}
	}

	public ImmutableArray<PartIndices> MeshSelected { get; private set; } = ImmutableArray<PartIndices>.Empty;

	public (int Part, int Index)? MeshHover { get; private set; }

	public long MeshEditVersion { get; private set; }

	public float CutDepth { get; set; } = 0.6f;

	public bool CutJambs { get; set; } = true;

	public float CutGrid { get; set; } = 0.05f;

	public EditableMesh? MeshEditResult
	{
		get
		{
			string meshEditId = MeshEditId;
			if (meshEditId == null)
			{
				return null;
			}
			return EditedMesh(meshEditId);
		}
	}

	public ImmutableArray<PartIndices> MeshSelectedFaces => Facts()?.Faces ?? MeshSelected;

	public ImmutableArray<PartIndices> MeshSelectedVertices
	{
		get
		{
			SelectionFacts selectionFacts = Facts();
			if (selectionFacts == null || MeshSelected.IsDefaultOrEmpty)
			{
				return ImmutableArray<PartIndices>.Empty;
			}
			return selectionFacts.Moving;
		}
	}

	public Vector3? MeshSelectionCenter
	{
		get
		{
			SelectionFacts selectionFacts = Facts();
			if (selectionFacts != null)
			{
				(Matrix4x4, Matrix4x4)? tuple = EditFrame();
				if (tuple.HasValue)
				{
					(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
					Vector3? center = selectionFacts.Center;
					if (center.HasValue)
					{
						Vector3 valueOrDefault2 = center.GetValueOrDefault();
						return Vector3.Transform(valueOrDefault2, valueOrDefault.Item1);
					}
					return null;
				}
			}
			return null;
		}
	}

	public bool MeshEditPreviewing
	{
		get
		{
			(string, MeshEditOp)? meshEditPreview = _meshEditPreview;
			return meshEditPreview.HasValue;
		}
	}

	public bool MeshEditStale
	{
		get
		{
			string meshEditId = MeshEditId;
			if (meshEditId != null && Document.Project.Changes.Added.TryGetValue(meshEditId, out AuthoredPlacement value))
			{
				MeshEditDefinition meshEdit = value.MeshEdit;
				if ((object)meshEdit != null)
				{
					if (_edited.TryGetValue(meshEditId, out EditedState value2))
					{
						return value2.Ops != (meshEdit.Ops.IsDefault ? ImmutableArray<MeshEditOp>.Empty : meshEdit.Ops);
					}
					return true;
				}
			}
			return false;
		}
	}

	public bool MeshCutting
	{
		get
		{
			(Vector3, Vector3, Vector3, Vector3, Vector3)? meshCut = _meshCut;
			return meshCut.HasValue;
		}
	}

	public (float Width, float Height)? MeshCutSize
	{
		get
		{
			(Vector3, Vector3, Vector3, Vector3, Vector3)? meshCut = _meshCut;
			if (meshCut.HasValue)
			{
				(Vector3, Vector3, Vector3, Vector3, Vector3) valueOrDefault = meshCut.GetValueOrDefault();
				return (MathF.Abs(Vector3.Dot(valueOrDefault.Item2 - valueOrDefault.Item1, valueOrDefault.Item4)), MathF.Abs(Vector3.Dot(valueOrDefault.Item2 - valueOrDefault.Item1, valueOrDefault.Item5)));
			}
			return null;
		}
	}

	public bool NifMode { get; set; }

	public bool ShowNavigation { get; set; }

	public NavAgent NavigationAgent { get; set; }

	public float NavigationRange { get; set; } = 60f;

	public bool NavigationXray { get; set; }

	public bool ShowNavigationTriangles { get; set; } = true;

	public long NavigationDisplayVersion { get; set; }

	public ConcurrentQueue<string> NavigationErrors { get; } = new ConcurrentQueue<string>();

	public int NavigationLoading => _navPending.Count;

	public int NavigationLinesDrawn => _renderer.StaticXrayLines(3);

	public (int Tiles, int Triangles, int Changed) NavigationStats { get; private set; }

	public string? SelectedNavZoneId { get; private set; }

	public NavZone? SelectedNavZone
	{
		get
		{
			string selectedNavZoneId = SelectedNavZoneId;
			if (selectedNavZoneId == null)
			{
				return null;
			}
			NavZone navZonePreview = _navZonePreview;
			if ((object)navZonePreview == null || !(navZonePreview.Id == selectedNavZoneId))
			{
				return Document.NavZones.GetValueOrDefault(selectedNavZoneId);
			}
			return navZonePreview;
		}
	}

	public long NavZoneVersion { get; private set; }

	public bool NavigationBusy => _navBake != null;

	public bool NavigationSettled
	{
		get
		{
			if (_navBake == null && _navPending.IsEmpty)
			{
				(long, int, int) navChecked = _navChecked;
				long revision = Document.Revision;
				int num = Volatile.Read(in _navVersion);
				int navForceVersion = _navForceVersion;
				if (navChecked.Item1 == revision && navChecked.Item2 == num)
				{
					return navChecked.Item3 == navForceVersion;
				}
				return false;
			}
			return false;
		}
	}

	public int NavigationWaiting { get; private set; }

	public string? NavigationError { get; private set; }

	public long NavigationBakeVersion { get; private set; }

	public NoteKind NoteKindChoice { get; set; }

	public IReadOnlyList<Vector3> NoteDraftPoints => _noteDraft;

	public string? SelectedNoteId { get; private set; }

	private bool NoteDraftActive
	{
		get
		{
			if (_noteDraft.Count <= 0 && _noteObjects.Count <= 0)
			{
				Vector3? noteHover = _noteHover;
				if (noteHover.HasValue)
				{
					return NoteKindChoice == NoteKind.Point;
				}
				return false;
			}
			return true;
		}
	}

	public ProjectOutliner Outliner => Document.Project.Changes.Outliner ?? ProjectOutliner.Empty;

	public string? ActiveFolder
	{
		get
		{
			string defaultFolder = Document.DefaultFolder;
			if (defaultFolder == null || !Outliner.Folders.ContainsKey(defaultFolder))
			{
				return null;
			}
			return defaultFolder;
		}
		set
		{
			Document.DefaultFolder = value;
		}
	}

	public long OutlinerVersion { get; set; }

	public bool ShowSectorBounds { get; set; }

	public bool ShowMarkers
	{
		get
		{
			return Settings.ShowMarkerIcons;
		}
		set
		{
			Settings.ShowMarkerIcons = value;
		}
	}

	public bool ShowCollision { get; set; }

	public bool ShowSelectionBounds { get; set; } = true;

	public string? HoverId { get; private set; }

	public ImmutableArray<NativeCrowdProfile> NativeCrowdProfiles { get; set; } = ImmutableArray<NativeCrowdProfile>.Empty;

	public PopulationCatalog? PopulationLibrary { get; private set; }

	public string PopulationLibraryError { get; private set; } = "";

	public bool PopulationMode { get; set; }

	public bool ShowPopulationLinks { get; set; } = true;

	public ElementKind? PopulationFilter { get; set; }

	public float PopulationMarkerRange { get; set; } = 60f;

	public PopulationLink? PopulationLinking { get; private set; }

	public bool PuppetEnabled { get; set; } = true;

	public PuppetBody PuppetBody { get; set; }

	public bool PuppetSkeletonVisible { get; set; }

	public bool PuppetXray { get; set; }

	public float PuppetOpacity { get; set; } = 1f;

	public PuppetPlayback PuppetPlayback { get; } = new PuppetPlayback();

	public NifAnimationOption[] PuppetOptions { get; private set; } = Array.Empty<NifAnimationOption>();

	public NifAnimationOption? PuppetOption { get; private set; }

	public string PuppetStatus { get; private set; } = "";

	public string[] PuppetDiagnostics { get; private set; } = Array.Empty<string>();

	public bool PuppetLoading
	{
		get
		{
			Task<PuppetLoad> puppetTask = _puppetTask;
			if (puppetTask != null)
			{
				return !puppetTask.IsCompleted;
			}
			return false;
		}
	}

	public long PuppetVersion { get; private set; }

	public double PuppetDuration { get; private set; }

	public bool PuppetReady
	{
		get
		{
			if (_puppetPose != null)
			{
				return (object)_puppetClip != null;
			}
			return false;
		}
	}

	public RoadCursor? RoadHover { get; private set; }

	public int RoadGhostPoints => _roadGhost?.Points.Length ?? 0;

	public int RoadHoverHandle { get; private set; } = -1;

	public (int Index, Vector3 Point)? RoadInsertHover { get; private set; }

	public bool RoadDragging
	{
		get
		{
			(int, bool, Vector3)? roadDrag = _roadDrag;
			return roadDrag.HasValue;
		}
	}

	public string? SelectedRoadId { get; private set; }

	public int SelectedRoadPoint { get; private set; } = -1;

	public MeshReference? RoadTemplate { get; set; }

	public RoadGround? NewRoadGround { get; set; } = new RoadGround();

	public bool RoadDrawing { get; private set; }

	public long RoadVersion { get; private set; }

	public IReadOnlyDictionary<string, RoadDefinition> Roads => Document.Project.Changes.Roads;

	public RoadDefinition? SelectedRoad
	{
		get
		{
			string selectedRoadId = SelectedRoadId;
			if (selectedRoadId == null)
			{
				return null;
			}
			return RoadById(selectedRoadId);
		}
	}

	public Vector3? FirstDrawnPoint => _roadFirstPoint;

	public bool CanRebuildSelectedAsRoad
	{
		get
		{
			ScenePlacement selected = Selected;
			if ((object)selected != null)
			{
				SourcePlacement original = selected.Original;
				if ((object)original != null && !selected.Deleted && !selected.SourceMismatch)
				{
					return !original.Deformation.IsDefaultOrEmpty;
				}
			}
			return false;
		}
	}

	public CustomSoundLibrary CustomSounds { get; } = new CustomSoundLibrary(Path.Combine(StudioSettings.StateDirectory, "CustomSounds"));

	public string GameSoundsError { get; private set; } = "";

	public GameSounds? GameSoundsReady
	{
		get
		{
			Task<GameSounds> gameSounds = _gameSounds;
			if (gameSounds == null || !gameSounds.IsCompletedSuccessfully)
			{
				return null;
			}
			return gameSounds.Result;
		}
	}

	public bool GameSoundsLoading
	{
		get
		{
			Task<GameSounds> gameSounds = _gameSounds;
			if (gameSounds != null)
			{
				return !gameSounds.IsCompleted;
			}
			return false;
		}
	}

	public int CustomSoundCount => Elements.Values.Count((AuthoredElement e) => e.Properties.Kind == ElementKind.CustomSound);

	public bool HasWorldChanges
	{
		get
		{
			ChangeSet changes = Document.Project.Changes;
			if (changes.Modified.Count <= 0 && changes.Added.Count <= 0 && changes.Roads.Count <= 0 && changes.Collisions.Count <= 0 && (changes.Traffic?.Count ?? 0) <= 0 && changes.CrowdProfiles.Count <= 0)
			{
				return changes.Elements.Values.Any((AuthoredElement e) => e.Properties.Kind != ElementKind.CustomSound);
			}
			return true;
		}
	}

	public TerrainSculptor? Terrain { get; private set; }

	public TerrainBrush TerrainBrush { get; set; } = new TerrainBrush(TerrainBrushKind.Raise, 8f, 3f);

	public bool TerrainMode { get; set; }

	public Vector3? TerrainCursor { get; private set; }

	public bool TerrainStroking => _terrainStroke;

	public int TerrainVersion => (Terrain?.Version ?? 0) + _terrainBasesArrived;

	public IReadOnlyList<string> TerrainLayerNames => _terrainSource?.LayerNames() ?? Array.Empty<string>();

	public bool TerrainObjectsFollow { get; set; } = true;

	public int LastTerrainFollowers { get; private set; }

	public TrafficNetwork? Traffic
	{
		get
		{
			Task<TrafficNetwork> trafficLoad = _trafficLoad;
			if (trafficLoad == null || !trafficLoad.IsCompletedSuccessfully)
			{
				return null;
			}
			return trafficLoad.Result;
		}
	}

	public string TrafficError
	{
		get
		{
			Task<TrafficNetwork> trafficLoad = _trafficLoad;
			if (trafficLoad == null || !trafficLoad.IsFaulted)
			{
				return "";
			}
			return trafficLoad.Exception.GetBaseException().Message;
		}
	}

	public bool TrafficLoading
	{
		get
		{
			Task<TrafficNetwork> trafficLoad = _trafficLoad;
			if (trafficLoad != null)
			{
				return !trafficLoad.IsCompleted;
			}
			return false;
		}
	}

	public bool ShowTrafficOverlay { get; set; }

	public bool TrafficMode { get; set; }

	public float TrafficRange
	{
		get
		{
			return Settings.TrafficRange;
		}
		set
		{
			Settings.TrafficRange = Math.Clamp(value, 20f, 1500f);
		}
	}

	public bool TrafficRoads { get; set; } = true;

	public bool TrafficPavements { get; set; } = true;

	public bool TrafficShowDisabled { get; set; } = true;

	public long TrafficVersion { get; private set; }

	public TrafficDrawSettings TrafficDraw { get; set; } = new TrafficDrawSettings(TrafficLaneFlags.FromRoadSpline | TrafficLaneFlags.Road, 3.5f, 15, BothWays: false, AutoConnect: true);

	public int TrafficShown { get; private set; }

	public string? SelectedLane { get; private set; }

	public int SelectedLanePoint { get; private set; } = -1;

	public bool TrafficDrawing { get; private set; }

	public IReadOnlyList<Vector3> TrafficDrawPoints => _drawPoints;

	public (string Lane, bool Incoming)? TrafficLinking { get; private set; }

	private ImmutableDictionary<string, TrafficLaneEdit> TrafficEdits => Document.Project.Changes.Traffic ?? ImmutableDictionary<string, TrafficLaneEdit>.Empty;

	public int TrafficEditCount => TrafficEdits.Count;

	public TrafficLaneState? SelectedLaneState
	{
		get
		{
			string selectedLane = SelectedLane;
			if (selectedLane == null)
			{
				return null;
			}
			return _lanePreview ?? Lane(selectedLane);
		}
	}

	public TrafficHover TrafficHovered { get; private set; }

	public (string From, string To)? HighlightedLink { get; set; }

	public bool TrafficShowLinks { get; set; } = true;

	public bool TrafficShowDeadEnds { get; set; }

	public bool TrafficDragging => _drag != null;

	private static float KnobPixels => 16f;

	public bool UvEditorOpen { get; set; }

	public int UvChannel
	{
		get
		{
			return _uvChannel;
		}
		set
		{
			if (_uvChannel != value)
			{
				_uvChannel = ((value == 1) ? 1 : 0);
				UvSelected.Clear();
				UvVersion++;
			}
		}
	}

	public bool UvSync
	{
		get
		{
			return _uvSync;
		}
		set
		{
			if (_uvSync != value)
			{
				_uvSync = value;
				UvVersion++;
			}
		}
	}

	public UvSelectMode UvSelectMode { get; set; }

	public UvPivot UvPivot { get; set; }

	public Vector2 UvCursor { get; set; } = new Vector2(0.5f, 0.5f);

	public HashSet<int> UvSelected { get; } = new HashSet<int>();

	public long UvVersion { get; private set; }

	public ImmutableArray<PartIndices> UvShownFaces
	{
		get
		{
			EditableMesh uvMesh = UvMesh;
			if (uvMesh == null)
			{
				return ImmutableArray<PartIndices>.Empty;
			}
			(EditableMesh, ImmutableArray<PartIndices>, MeshSelectMode, bool, string, ImmutableArray<PartIndices>)? uvShown = _uvShown;
			if (uvShown.HasValue)
			{
				(EditableMesh, ImmutableArray<PartIndices>, MeshSelectMode, bool, string, ImmutableArray<PartIndices>) valueOrDefault = uvShown.GetValueOrDefault();
				if (valueOrDefault.Item1 == uvMesh && valueOrDefault.Item2 == MeshSelected && valueOrDefault.Item3 == MeshSelectMode && valueOrDefault.Item4 == UvSync && valueOrDefault.Item5 == UvMaterial)
				{
					return valueOrDefault.Item6;
				}
			}
			ImmutableArray<PartIndices> immutableArray = ShownFaces(uvMesh);
			_uvShown = (uvMesh, MeshSelected, MeshSelectMode, UvSync, UvMaterial, immutableArray);
			return immutableArray;
		}
	}

	public string? UvMaterial
	{
		get
		{
			return _uvMaterial;
		}
		set
		{
			if (!(_uvMaterial == value))
			{
				_uvMaterial = value;
				UvSelected.Clear();
				UvVersion++;
			}
		}
	}

	public UvMap? UvMap
	{
		get
		{
			if (MeshEditStale)
			{
				UpdateMeshEdits();
			}
			EditableMesh uvMesh = UvMesh;
			if (uvMesh == null)
			{
				_uvMap = null;
				return null;
			}
			ImmutableArray<PartIndices> uvShownFaces = UvShownFaces;
			(EditableMesh, ImmutableArray<PartIndices>, int, UvMap)? uvMap = _uvMap;
			if (uvMap.HasValue)
			{
				(EditableMesh, ImmutableArray<PartIndices>, int, UvMap) valueOrDefault = uvMap.GetValueOrDefault();
				if (valueOrDefault.Item1 == uvMesh && valueOrDefault.Item3 == UvChannel && (valueOrDefault.Item2 == uvShownFaces || valueOrDefault.Item2.SequenceEqual(uvShownFaces, (PartIndices a, PartIndices b) => a.Part == b.Part && a.Indices.SequenceEqual(b.Indices))))
				{
					return valueOrDefault.Item4;
				}
			}
			long timestamp = Stopwatch.GetTimestamp();
			UvMap map = new UvMap(uvMesh, MeshSelection.Flatten(uvShownFaces), UvChannel);
			FrameProfile.Record("uv.map", Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
			uvMap = _uvMap;
			if (uvMap.HasValue)
			{
				(EditableMesh, ImmutableArray<PartIndices>, int, UvMap) valueOrDefault2 = uvMap.GetValueOrDefault();
				if (((ReadOnlySpan<UvMap.FaceRef>)valueOrDefault2.Item4.Faces.AsSpan()).SequenceEqual((ReadOnlySpan<UvMap.FaceRef>)map.Faces) && valueOrDefault2.Item3 == UvChannel)
				{
					UvSelected.RemoveWhere((int c) => c >= map.CornerCount);
					goto IL_015e;
				}
			}
			UvSelected.Clear();
			goto IL_015e;
			IL_015e:
			_uvMap = (uvMesh, uvShownFaces, UvChannel, map);
			UvVersion++;
			return map;
		}
	}

	public EditableMesh? UvMesh
	{
		get
		{
			string meshEditId = MeshEditId;
			if (meshEditId == null)
			{
				return null;
			}
			return EditedCommitted(meshEditId);
		}
	}

	public Vector2[]? UvPreview { get; private set; }

	public VfxLibrary Vfx { get; } = new VfxLibrary(Path.Combine(StudioSettings.StateDirectory, "Vfx"));

	public IReadOnlySet<string> HiddenIds => Flags().Hidden;

	public IReadOnlySet<string> LockedIds => Flags().Locked;

	public IReadOnlySet<string>? Isolated => _isolated;

	public long VisibilityVersion { get; private set; }

	public Func<string, string?>? RemoteLockOwner { get; set; }

	public float ZoneRange { get; set; } = 300f;

	public bool ShowZones { get; set; }

	public bool ShowGameRuleZones { get; set; } = true;

	public bool ShowGameSecurityZones { get; set; } = true;

	public bool ShowGameOtherZones { get; set; }

	public IEnumerable<AuthoredElement> ProjectZones
	{
		get
		{
			_ = ElementList;
			return _zoneList;
		}
	}

	private bool ZonesShown
	{
		get
		{
			if (Layer != EditLayer.Zone)
			{
				return ShowZones;
			}
			return true;
		}
	}

	public event Action? SceneChanged;

	public event Action<NoteKind, Vector3[], string[]>? NoteReady;

	public AnimSource? AnimationSource(AnimAsset asset, CancellationToken cancel = default(CancellationToken))
	{
		switch (asset.Kind)
		{
		case AnimSourceKind.Empty:
			return null;
		case AnimSourceKind.File:
		{
			string text = Animations.SourcePath(asset);
			DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(text);
			lock (_animSourceGate)
			{
				if (_animSources.TryGetValue(text, out (DateTime, AnimSource) value2) && value2.Item1 == lastWriteTimeUtc)
				{
					return value2.Item2;
				}
			}
			AnimSource animSource2 = AnimationImportWorker.Read(text, cancel);
			lock (_animSourceGate)
			{
				if (_animSources.Count > 16)
				{
					_animSources.Clear();
				}
				_animSources[text] = (lastWriteTimeUtc, animSource2);
				return animSource2;
			}
		}
		default:
		{
			GameArchiveIndex index = Index ?? throw new InvalidOperationException(Loc.T("Open the game first: its animations are read from it."));
			string key = asset.GameResource + "|" + asset.GameAnimation;
			lock (_animSourceGate)
			{
				if (_animSources.TryGetValue(key, out (DateTime, AnimSource) value))
				{
					return value.Item2;
				}
			}
			AnimSource animSource = GameAnimations.Read(index, asset.GameResource, asset.GameAnimation, cancel);
			lock (_animSourceGate)
			{
				if (_animSources.Count > 16)
				{
					_animSources.Clear();
				}
				_animSources[key] = (default, animSource);
				return animSource;
			}
		}
		}
	}

	public RigAnimation BuildAnimation(AnimAsset asset, AnimBody body, CancellationToken cancel = default(CancellationToken))
	{
		return AnimBuild.Build(asset, AnimationSource(asset, cancel), body, cancel);
	}

	public async Task<LocomotionPackageResult?> ExportLocomotionAsync(LocomotionGraph graph, string folder, IProgress<string>? progress = null)
	{
		if (!Busy)
		{
			GameArchiveIndex index = Index;
			if (index != null)
			{
				if (InsideGame(folder, index.GameDirectory))
				{
					Error = Loc.T("Choose an export folder outside the game installation.");
					return null;
				}
				if (graph.Clips.Length == 0)
				{
					Error = Loc.T("Add at least one animation to the package.");
					return null;
				}
				Busy = true;
				Error = "";
				using CancellationTokenSource cancel = (_exportCancel = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token));
				CancellationToken ct = cancel.Token;
				try
				{
					LocomotionPackageResult locomotionPackageResult = await Task.Run(() =>
					{
						Dictionary<string, (RigAnimation, RigAnimation)> dictionary = new Dictionary<string, (RigAnimation, RigAnimation)>(StringComparer.Ordinal);
						LocomotionClip[] clips = graph.Clips;
						foreach (LocomotionClip locomotionClip in clips)
						{
							AnimAsset animAsset = Animations.Get(locomotionClip.Animation) ?? throw new InvalidDataException(Loc.F("The clip {0} plays an animation that is not in your library.", locomotionClip.Id));
							progress?.Report(Loc.F("Building {0}…", animAsset.Name));
							dictionary[locomotionClip.Id] = (BuildAnimation(animAsset, AnimBody.Male, ct), BuildAnimation(animAsset, AnimBody.Female, ct));
						}
						RemovePreviousPackage(Path.Combine(folder, "open77_locomotion_" + graph.Id));
						return LocomotionPackage.Export(index, index.GameDirectory, graph, dictionary, folder, progress, ct);
					}, ct);
					LastExportDirectory = locomotionPackageResult.ResourceDirectory;
					Status = Loc.F("Open77 package {0} written to {1}", locomotionPackageResult.ResourceName, locomotionPackageResult.ResourceDirectory);
					return locomotionPackageResult;
				}
				catch (OperationCanceledException)
				{
					if (!_shutdown.IsCancellationRequested)
					{
						Status = Loc.T("Export cancelled");
					}
					return null;
				}
				catch (Exception ex2)
				{
					Error = ex2.Message;
					Status = Loc.T("Export failed");
					return null;
				}
				finally
				{
					_exportCancel = null;
					Busy = false;
				}
			}
		}
		Error = Loc.T("Open the game and wait for the current operation to finish.");
		return null;
	}

	public async Task<LocomotionCollectionResult?> ExportLocomotionCollectionAsync(string id, string name, IReadOnlyList<string> packages, string folder)
	{
		if (Busy)
		{
			Error = Loc.T("Wait for the current operation to finish.");
			return null;
		}
		GameArchiveIndex index = Index;
		if (index != null && InsideGame(folder, index.GameDirectory))
		{
			Error = Loc.T("Choose an export folder outside the game installation.");
			return null;
		}
		Busy = true;
		Error = "";
		CancellationTokenSource cancel = (_exportCancel = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token));
		try
		{
			try
			{
				string[] paths = packages.Select((string p) =>
				{
					if (Path.IsPathFullyQualified(p))
					{
						return p;
					}
					LocomotionStyle locomotionStyle = Animations.GetStyle(p) ?? throw new KeyNotFoundException("No saved package " + p + "; use a library id/name or an absolute exported resource path.");
					if (!locomotionStyle.Open77.LastExport.HasValue || locomotionStyle.Open77.LastStamp != locomotionStyle.Stamp(Animations.Get))
					{
						throw new InvalidOperationException("Export the current version of " + locomotionStyle.Name + " before grouping it.");
					}
					return locomotionStyle.Open77.LastResourceDirectory;
				}).ToArray();
				LocomotionCollectionResult locomotionCollectionResult = await Task.Run(() => LocomotionCollection.Export(id, name, paths, folder, cancel.Token), cancel.Token);
				LastExportDirectory = locomotionCollectionResult.ResourceDirectory;
				Status = Loc.F("Open77 collection {0} written to {1}", locomotionCollectionResult.ResourceName, locomotionCollectionResult.ResourceDirectory);
				return locomotionCollectionResult;
			}
			catch (OperationCanceledException)
			{
				if (!_shutdown.IsCancellationRequested)
				{
					Status = Loc.T("Export cancelled");
				}
				return null;
			}
			catch (Exception ex2)
			{
				Error = ex2.Message;
				Status = Loc.T("Export failed");
				return null;
			}
			finally
			{
				_exportCancel = null;
				Busy = false;
			}
		}
		finally
		{
			if (cancel != null)
			{
				((IDisposable)cancel).Dispose();
			}
		}
	}

	public async Task<PackageExport?> ExportPackageAsync(string styleId, string? folder = null, IProgress<string>? progress = null)
	{
		LocomotionStyle style = Animations.GetStyle(styleId);
		if ((object)style == null)
		{
			Error = Loc.T("The package is not in your library: save it first.");
			return null;
		}
		folder = (string.IsNullOrWhiteSpace(folder) ? style.Open77.ExportFolder : folder);
		if (string.IsNullOrWhiteSpace(folder))
		{
			Error = Loc.T("Choose where the package goes (an Open77 server's resources folder, for instance).");
			return null;
		}
		string[] array = style.Graph.Validate();
		if (array.Length != 0)
		{
			Error = Loc.F("The package is not valid yet: {0}", array[0]);
			return null;
		}
		string stamp = style.Stamp(Animations.Get);
		LocomotionPackageResult locomotionPackageResult = await ExportLocomotionAsync(style.Graph, folder, progress);
		if ((object)locomotionPackageResult == null)
		{
			return null;
		}
		string text = null;
		if (style.Open77.WriteExample)
		{
			try
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(locomotionPackageResult.ResourceDirectory, "package.json")));
				List<Open77Examples.Clip> clips = (from c in jsonDocument.RootElement.GetProperty("clips").EnumerateArray()
					select new Open77Examples.Clip(c.GetProperty("id").GetString() ?? "", style.Graph.Clips.FirstOrDefault((LocomotionClip x) => x.Id == c.GetProperty("id").GetString())?.Name ?? "", c.GetProperty("duration").GetDouble())).ToList();
				text = Open77Examples.WriteExampleResource(folder, locomotionPackageResult.ResourceName, style.Graph.Id, style.Graph.Name, clips, style.IsClipPackage);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is KeyNotFoundException) ? true : false)
			{
				Status = Loc.F("The package is written, but not its example resource: {0}", ex.Message);
			}
		}
		LocomotionStyle style2 = Animations.GetStyle(styleId);
		if ((object)style2 != null)
		{
			Animations.SaveStyle(style2 with
			{
				Open77 = style2.Open77 with
				{
					ExportFolder = folder,
					LastExport = DateTimeOffset.UtcNow,
					LastStamp = stamp,
					LastResourceDirectory = locomotionPackageResult.ResourceDirectory,
					LastRevision = locomotionPackageResult.Revision
				}
			});
		}
		Status = ((text == null) ? Loc.F("Open77 package {0} written to {1}", locomotionPackageResult.ResourceName, locomotionPackageResult.ResourceDirectory) : Loc.F("Open77 package {0} and its example resource written to {1}", locomotionPackageResult.ResourceName, folder));
		return new PackageExport(locomotionPackageResult, text);
	}

	public Task<LocomotionPackageResult?> ExportClipPackageAsync(string packageId, string packageName, IReadOnlyList<AnimAsset> assets, string folder, IProgress<string>? progress = null)
	{
		LocomotionClip[] clips = (from a in assets.DistinctBy((AnimAsset a) => a.Id)
			select new LocomotionClip(a.ClipId, a.Name, 1.0, a.Id)).ToArray();
		return ExportLocomotionAsync(LocomotionGraph.ClipsOnly(packageId, packageName, clips), folder, progress);
	}

	public async Task<IReadOnlyList<string>?> ExportAnimsAsync(AnimAsset asset, IReadOnlyList<AnimBody> bodies, string folder)
	{
		if (!Busy)
		{
			GameArchiveIndex index = Index;
			if (index != null)
			{
				if (InsideGame(folder, index.GameDirectory))
				{
					Error = Loc.T("Choose an export folder outside the game installation.");
					return null;
				}
				Busy = true;
				Error = "";
				using CancellationTokenSource cancel = (_exportCancel = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token));
				CancellationToken ct = cancel.Token;
				try
				{
					List<string> result = await Task.Run(() => (from body in bodies.Distinct()
						select LocomotionPackage.WriteAnims(index, BuildAnimation(asset, body, ct), asset.ClipId, Path.Combine(folder, CyberpunkRig.Load(body).Id))).ToList(), ct);
					LastExportDirectory = folder;
					Status = Loc.F("{0} written to {1}", asset.Name, folder);
					return result;
				}
				catch (OperationCanceledException)
				{
					if (!_shutdown.IsCancellationRequested)
					{
						Status = Loc.T("Export cancelled");
					}
					return null;
				}
				catch (Exception ex2)
				{
					Error = ex2.Message;
					Status = Loc.T("Export failed");
					return null;
				}
				finally
				{
					_exportCancel = null;
					Busy = false;
				}
			}
		}
		Error = Loc.T("Open the game and wait for the current operation to finish.");
		return null;
	}

	private static bool InsideGame(string folder, string game)
	{
		string text = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		string value = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		return text.StartsWith(value, StringComparison.OrdinalIgnoreCase);
	}

	private static void RemovePreviousPackage(string resource)
	{
		if (Directory.Exists(resource))
		{
			string path = Path.Combine(resource, "package.json");
			if (!File.Exists(path) || !File.ReadAllText(path).Contains("open77.locomotion-package/1", StringComparison.Ordinal))
			{
				throw new IOException(Loc.F("{0} already exists and is not a locomotion package: choose another folder.", resource));
			}
			Directory.Delete(resource, recursive: true);
		}
	}

	public (float Distance, string Id)? RaycastGame(Vector3 origin, Vector3 direction, float maximum, IReadOnlySet<string>? ignore = null, bool frontOnly = false)
	{
		if (!float.IsFinite(direction.LengthSquared()) || direction.LengthSquared() < 1E-12f)
		{
			throw new InvalidDataException("A ray needs a direction.");
		}
		Ray3 ray = new Ray3(Coordinates.GameToView(origin), Coordinates.GameToView(Vector3.Normalize(direction)));
		return Grid.RaycastHit(ray, maximum, null, null, ignore, frontOnly);
	}

	public (float Z, string Id)? GroundBelow(Vector3 point, float above = 2f, float depth = 600f, IReadOnlySet<string>? ignore = null)
	{
		(float, string)? tuple = RaycastGame(point + new Vector3(0f, 0f, above), -Vector3.UnitZ, above + depth, ignore);
		if (tuple.HasValue)
		{
			(float, string) valueOrDefault = tuple.GetValueOrDefault();
			return (point.Z + above - valueOrDefault.Item1, valueOrDefault.Item2);
		}
		return null;
	}

	public Bounds3? GameBounds(ScenePlacement item)
	{
		Bounds3? bounds = null;
		ImmutableArray<EntityPart>? immutableArray = item.Original?.EntityParts;
		ImmutableArray<EntityPart> immutableArray2;
		if (immutableArray.HasValue)
		{
			ImmutableArray<EntityPart> valueOrDefault = immutableArray.GetValueOrDefault();
			if (!valueOrDefault.IsDefaultOrEmpty)
			{
				immutableArray2 = valueOrDefault;
				goto IL_0064;
			}
		}
		AuthoredElement element = item.Element;
		immutableArray2 = (((object)element != null) ? ElementParts(element) : default(ImmutableArray<EntityPart>));
		goto IL_0064;
		IL_0064:
		ImmutableArray<EntityPart> immutableArray3 = immutableArray2;
		MeshAsset value2;
		if (!immutableArray3.IsDefaultOrEmpty)
		{
			Vector3 vector = new Vector3(float.PositiveInfinity);
			Vector3 vector2 = new Vector3(float.NegativeInfinity);
			foreach (EntityPart item2 in immutableArray3)
			{
				if (_assets.TryGetValue(item2.Mesh.Hash, out MeshAsset value))
				{
					Bounds3 bounds2 = item.Transform.Apply(item2.Local).TransformBounds(value.Bounds);
					vector = Vector3.Min(vector, bounds2.Min);
					vector2 = Vector3.Max(vector2, bounds2.Max);
				}
			}
			if (float.IsFinite(vector.X))
			{
				bounds = new Bounds3(vector, vector2);
			}
		}
		else if ((object)item.Mesh != null && _assets.TryGetValue(MeshKeyFor(item.Id, item.Mesh), out value2))
		{
			bounds = item.Transform.TransformBounds(value2.Bounds);
		}
		if (bounds.HasValue)
		{
			Bounds3 valueOrDefault2 = bounds.GetValueOrDefault();
			return GameBox(valueOrDefault2);
		}
		return null;
	}

	internal static Bounds3 GameBox(Bounds3 view)
	{
		Vector3 value = Coordinates.ViewToGame(view.Min);
		Vector3 value2 = Coordinates.ViewToGame(view.Max);
		return new Bounds3(Vector3.Min(value, value2), Vector3.Max(value, value2));
	}

	public Task<List<LibraryItem>> AssetCatalog()
	{
		Task<List<LibraryItem>>? task = _apiCatalog;
		if (task == null)
		{
			GameArchiveIndex index = Index;
			if (index == null)
			{
				throw new InvalidOperationException("Open the game first.");
			}
			task = (_apiCatalog = Task.Run(() => LibraryCatalog.Build(index)));
		}
		return task;
	}

	public Task<string[]> AllAssetPaths()
	{
		Task<string[]>? task = _apiPaths;
		if (task == null)
		{
			GameArchiveIndex index = Index;
			if (index == null)
			{
				throw new InvalidOperationException("Open the game first.");
			}
			task = (_apiPaths = Task.Run(() => (from p in index.AllPaths()
				where p.Contains('\\')
				select p).Order(StringComparer.OrdinalIgnoreCase).ToArray()));
		}
		return task;
	}

	public Task<AssetFacts> AssetFactsAsync(string path, string appearance = "")
	{
		GameArchiveIndex index = Index ?? throw new InvalidOperationException("Open the game first.");
		(string, string) key = (path.ToLowerInvariant(), appearance);
		if (_assetFacts.TryGetValue(key, out Task<AssetFacts> value) && !value.IsFaulted)
		{
			return value;
		}
		ulong hash = FNV1A64HashAlgorithm.HashString(path);
		if ((object)index.Find(hash) == null)
		{
			throw new FileNotFoundException("Not in the game archives: " + path);
		}
		Task<AssetFacts> task = Task.Run(async () =>
		{
			if (path.EndsWith(".ent", StringComparison.OrdinalIgnoreCase))
			{
				EntityVisual visual = index.ResolveEntity(hash, appearance);
				string look = visual?.Appearance ?? appearance;
				MeshAsset meshAsset = await index.ReadEntityMeshAsync(hash, look, surfaced: false, 0, _shutdown.Token);
				Bounds3 bounds = ((meshAsset.Parts.Length == 0) ? new Bounds3(Vector3.Zero, Vector3.Zero) : GameBox(meshAsset.Bounds));
				return new AssetFacts(path, ((object)visual?.Door != null) ? "door" : "entity", bounds.Min, bounds.Max, visual?.Appearances ?? ImmutableArray<string>.Empty, look, meshAsset.Parts.Length, meshAsset.TriangleCount, visual?.EntityClass ?? "", visual?.Door);
			}
			if (path.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".w2mesh", StringComparison.OrdinalIgnoreCase))
			{
				MeshAsset meshAsset2 = await index.LoadMeshAsync(hash, _shutdown.Token, long.MaxValue, 268435456L);
				Bounds3 bounds2 = GameBox(meshAsset2.Bounds);
				ImmutableArray<string> immutableArray = ImmutableArray<string>.Empty;
				try
				{
					immutableArray = (from a in index.DescribeMaterials(hash).Appearances
						select a.Name into n
						where n.Length > 0
						select n).ToImmutableArray();
				}
				catch (Exception)
				{
				}
				return new AssetFacts(path, "mesh", bounds2.Min, bounds2.Max, immutableArray, immutableArray.FirstOrDefault() ?? "default", meshAsset2.Parts.Length, meshAsset2.TriangleCount, "", null);
			}
			return new AssetFacts(path, Path.GetExtension(path).TrimStart('.'), Vector3.Zero, Vector3.Zero, ImmutableArray<string>.Empty, "", 0, 0, "", null);
		});
		_assetFacts[key] = task;
		return task;
	}

	public static string KindOf(ScenePlacement o)
	{
		if ((object)o.AuthoredCollision == null)
		{
			SourcePlacement? original = o.Original;
			if ((object)original == null || !original.IsCollisionActor)
			{
				SourcePlacement? original2 = o.Original;
				if ((object)original2 != null && original2.OccluderNode)
				{
					if (!o.Original.InstanceOffsets.IsDefaultOrEmpty)
					{
						return "occluder_instanced";
					}
					return "occluder";
				}
				ElementProperties elementProperties = o.ElementProperties;
				if ((object)elementProperties != null)
				{
					return elementProperties.Kind.ToString().ToLowerInvariant();
				}
				EntityInfo entityInfo = o.Original?.Entity;
				if ((object)entityInfo != null)
				{
					if (!entityInfo.IsDoor)
					{
						return "entity";
					}
					return "door";
				}
				SourcePlacement original3 = o.Original;
				if ((object)original3 != null)
				{
					if (original3.Source.NodeType == "worldInstancedMeshNode")
					{
						return "instanced_mesh";
					}
					if (ExportPreparation.IsBended(original3.Source.NodeType))
					{
						return "road_piece";
					}
					if (NodeFamilies.IsProxy(original3.Source.NodeType) || original3.ProxyOwner != 0L || original3.NearHideDistance > 0f)
					{
						return "proxy";
					}
					string nodeType = original3.Source.NodeType;
					if ((nodeType == "worldEntityNode" || nodeType == "worldDeviceNode") ? true : false)
					{
						return "entity";
					}
				}
				if (o.Id.StartsWith("r:", StringComparison.Ordinal))
				{
					return "road";
				}
				if ((object)o.Mesh == null)
				{
					return "other";
				}
				return "mesh";
			}
		}
		return "collision";
	}

	public (int Total, List<ScenePlacement> Items) QueryRegion(RegionQuery q, int limit)
	{
		Vector3? center = q.Center;
		Vector3 vector;
		if (!center.HasValue)
		{
			Vector3? min = q.Min;
			if (min.HasValue)
			{
				Vector3 valueOrDefault = min.GetValueOrDefault();
				min = q.Max;
				if (min.HasValue)
				{
					Vector3 valueOrDefault2 = min.GetValueOrDefault();
					vector = (valueOrDefault + valueOrDefault2) / 2f;
					goto IL_008e;
				}
			}
			vector = Coordinates.ViewToGame(Camera.Eye);
		}
		else
		{
			vector = center.GetValueOrDefault();
		}
		goto IL_008e;
		IL_008e:
		Vector3 center2 = vector;
		float r2 = q.Radius * q.Radius;
		List<ScenePlacement> list = new List<ScenePlacement>();
		foreach (ScenePlacement item in Document.Objects(q.IncludeDeleted))
		{
			if (Inside(item.Transform.Position) && Matches(item))
			{
				list.Add(item);
			}
		}
		IReadOnlySet<string>? kinds = q.Kinds;
		if (kinds != null && kinds.Contains("collision") && q.Game)
		{
			foreach (SectorSnapshot value in Document.ResidentSectors.Values)
			{
				foreach (CollisionActorRecord collisionActor in value.CollisionActors)
				{
					if (Inside(collisionActor.Transform.Position))
					{
						ScenePlacement scenePlacement = Document.TryGetObject(ActorId(value, collisionActor));
						if ((object)scenePlacement != null && Inside(scenePlacement.Transform.Position) && Matches(scenePlacement))
						{
							list.Add(scenePlacement);
						}
					}
				}
			}
		}
		list.Sort((ScenePlacement a, ScenePlacement b) => Vector3.DistanceSquared(a.Transform.Position, center2).CompareTo(Vector3.DistanceSquared(b.Transform.Position, center2)));
		return (Total: list.Count, Items: (list.Count > limit) ? list.GetRange(0, limit) : list);
		bool Inside(Vector3 p)
		{
			Vector3? min2 = q.Min;
			if (min2.HasValue)
			{
				Vector3 valueOrDefault3 = min2.GetValueOrDefault();
				min2 = q.Max;
				if (min2.HasValue)
				{
					Vector3 valueOrDefault4 = min2.GetValueOrDefault();
					if (p.X >= valueOrDefault3.X && p.Y >= valueOrDefault3.Y && p.Z >= valueOrDefault3.Z && p.X <= valueOrDefault4.X && p.Y <= valueOrDefault4.Y)
					{
						return p.Z <= valueOrDefault4.Z;
					}
					return false;
				}
			}
			return Vector3.DistanceSquared(p, center2) <= r2;
		}
		bool Matches(ScenePlacement o)
		{
			if (o.Deleted && !q.IncludeDeleted)
			{
				return false;
			}
			if (q.EditableOnly && !o.CanEdit)
			{
				return false;
			}
			if (((object)o.Original == null) ? (!q.Project) : (!q.Game))
			{
				return false;
			}
			IReadOnlySet<string> kinds2 = q.Kinds;
			if (kinds2 != null && kinds2.Count > 0 && !kinds2.Contains(KindOf(o)))
			{
				return false;
			}
			if (q.Terms.Length == 0)
			{
				return true;
			}
			string text = (o.Name + " " + (o.Mesh?.Path ?? o.ElementProperties?.Resource ?? "") + " " + o.Original?.Source.NodeType).ToLowerInvariant();
			return q.Terms.All(text.Contains);
		}
	}

	public IReadOnlyList<string>? AddBatch(IReadOnlyList<AuthoredPlacement> objects, IReadOnlyList<AuthoredElement> elements, IReadOnlyList<AuthoredCollision> collisions, string name, bool select = true, IReadOnlyCollection<ProjectMaterial>? materials = null)
	{
		IReadOnlyList<string> created = Array.Empty<string>();
		if (!Apply(() =>
		{
			created = Document.AddBatch(objects, elements, collisions, materials ?? Array.Empty<ProjectMaterial>(), name);
		}))
		{
			return null;
		}
		foreach (AuthoredElement element in elements)
		{
			ElementKind kind = element.Properties.Kind;
			if ((uint)(kind - 5) <= 1u)
			{
				DoorVisual(element.Properties.Resource, element.Properties.Appearance);
			}
		}
		if (elements.Count != 0)
		{
			ElementVersion++;
		}
		if (select && created.Count != 0)
		{
			SelectMany(created, recordHistory: false);
		}
		_nextPlan = 0.0;
		Status = ((created.Count == 1) ? Loc.T("1 object added.") : Loc.F("{0} objects added.", created.Count));
		return created;
	}

	public bool TransformBatch(IReadOnlyDictionary<string, PlacementTransform> transforms)
	{
		_previews = null;
		if (transforms.Count != 0 && !RefuseRemoteLocked(transforms.Keys))
		{
			return Apply(() =>
			{
				Document.TransformMany(transforms);
			});
		}
		return false;
	}

	public bool DeleteBatch(IEnumerable<string> ids)
	{
		string[] targets = ids.Distinct().ToArray();
		if (targets.Length == 0 || RefuseRemoteLocked(targets) || !Apply(() =>
		{
			Document.DeleteMany(targets);
		}))
		{
			return false;
		}
		if (targets.Any(_selectionSet.Contains))
		{
			Select(null, recordHistory: false);
		}
		return true;
	}

	public IReadOnlyList<string>? DuplicateBatch(IEnumerable<string> ids)
	{
		IReadOnlyList<string> created = Array.Empty<string>();
		string[] targets = ids.Distinct().ToArray();
		if (targets.Length == 0 || !Apply(() =>
		{
			created = Document.DuplicateMany(targets);
		}))
		{
			return null;
		}
		return created;
	}

	public bool ApplyDocument(Action action)
	{
		return Apply(action);
	}

	private bool RefuseRemoteLocked(IEnumerable<string> ids)
	{
		Func<string, string> remoteLockOwner = RemoteLockOwner;
		if (remoteLockOwner == null)
		{
			return false;
		}
		foreach (string id in ids)
		{
			string text = remoteLockOwner(id);
			if (text != null)
			{
				Error = Loc.F("{0} is editing {1}: wait until they select something else.", text, id);
				return true;
			}
		}
		return false;
	}

	public (Prefab Prefab, List<string> Skipped) CapturePrefab(IEnumerable<string> ids, string name, Vector3? pivot)
	{
		List<ScenePlacement> list = (from o in ids.Distinct().Select(Document.TryGetObject).OfType<ScenePlacement>()
			where !o.Deleted
			select o).ToList();
		if (list.Count == 0)
		{
			throw new InvalidOperationException("Nothing to capture: none of these objects is loaded.");
		}
		Vector3 at = pivot ?? new Vector3(list.Average((ScenePlacement o) => o.Transform.Position.X), list.Average((ScenePlacement o) => o.Transform.Position.Y), list.Min((ScenePlacement o) => o.Transform.Position.Z));
		Matrix4x4.Invert(Matrix4x4.CreateTranslation(at), out var inverse);
		List<PrefabItem> list2 = new List<PrefabItem>();
		List<string> list3 = new List<string>();
		foreach (ScenePlacement item in list)
		{
			PlacementTransform transform = Local(item.Transform);
			if (item.IsCollision)
			{
				ImmutableArray<CollisionShape> immutableArray = item.CollisionShapes;
				if ((object)item.Original != null)
				{
					ImmutableArray<int>? immutableArray2 = Document.Project.Changes.Modified.GetValueOrDefault(item.Id)?.DisabledShapes;
					if (immutableArray2.HasValue)
					{
						ImmutableArray<int> off = immutableArray2.GetValueOrDefault();
						if (!off.IsDefaultOrEmpty)
						{
							immutableArray = immutableArray.Where((CollisionShape _, int i) => !off.Contains(i)).ToImmutableArray();
						}
					}
				}
				ulong num = item.AuthoredCollision?.CookedSector ?? (item.Original?.Collision?.CookedSector).GetValueOrDefault();
				if (immutableArray.IsDefaultOrEmpty)
				{
					list3.Add(Loc.F("{0} (no shape)", item.Id));
					continue;
				}
				list2.Add(new PrefabItem("collision", item.Name, transform)
				{
					Shapes = immutableArray,
					CookedSector = (immutableArray.Any((CollisionShape s) => s.IsMesh) ? num : 0)
				});
				continue;
			}
			ElementProperties elementProperties = item.ElementProperties;
			if ((object)elementProperties != null)
			{
				if (elementProperties.Kind == ElementKind.Sound)
				{
					list3.Add(Loc.F("{0} (sound emitters stay with their game node)", item.Id));
				}
				else
				{
					list2.Add(new PrefabItem("element", item.Name, transform)
					{
						Element = elementProperties
					});
				}
				continue;
			}
			EntityInfo entityInfo = item.Original?.Entity;
			if ((object)entityInfo != null)
			{
				PrefabItem prefabItem = new PrefabItem("element", item.Name, transform);
				int kind = (entityInfo.IsDoor ? 5 : 6);
				prefabItem.Element = ElementProperties.Preset((ElementKind)kind) with
				{
					Resource = entityInfo.Template,
					Appearance = entityInfo.Appearance,
					Door = entityInfo.Door
				};
				list2.Add(prefabItem);
				continue;
			}
			PrefabItem prefabItem2;
			ImmutableArray<SlotMaterial> materials;
			if ((object)item.Mesh != null)
			{
				prefabItem2 = new PrefabItem("mesh", item.Name, transform)
				{
					Mesh = item.Mesh,
					Occluder = item.Added?.Occluder
				};
				ImmutableArray<SlotMaterial>? immutableArray3 = item.Added?.Materials;
				if (immutableArray3.HasValue)
				{
					ImmutableArray<SlotMaterial> valueOrDefault = immutableArray3.GetValueOrDefault();
					if (!valueOrDefault.IsDefaultOrEmpty)
					{
						materials = valueOrDefault;
						goto IL_0433;
					}
				}
				materials = ImmutableArray<SlotMaterial>.Empty;
				goto IL_0433;
			}
			list3.Add(item.Id + " (" + KindOf(item) + ")");
			continue;
			IL_0433:
			prefabItem2.Materials = materials;
			list2.Add(prefabItem2);
		}
		if (list2.Count == 0)
		{
			throw new InvalidOperationException("Nothing in this selection can be part of a prefab.");
		}
		ImmutableArray<ProjectMaterial> materials2 = (from id in (from s in list2.SelectMany((PrefabItem i) => i.Materials)
				select s.Material).Distinct(StringComparer.Ordinal)
			select Document.Materials.GetValueOrDefault(id)).OfType<ProjectMaterial>().ToImmutableArray();
		return (Prefab: new Prefab(1, name, list2.ToImmutableArray())
		{
			Materials = materials2
		}, Skipped: list3);
		PlacementTransform Local(PlacementTransform t)
		{
			try
			{
				return PlacementTransform.FromGameMatrix(t.GameMatrix * inverse);
			}
			catch (InvalidDataException)
			{
				return t with
				{
					Position = t.Position - at
				};
			}
		}
	}

	public IReadOnlyList<string>? PlacePrefab(Prefab prefab, PlacementTransform at, bool select = true)
	{
		return PlacePrefabs(prefab, new _003C_003Ez__ReadOnlySingleElementList<PlacementTransform>(at), Loc.F("Place prefab {0}", prefab.Name), select);
	}

	public IReadOnlyList<string>? PlacePrefabs(Prefab prefab, IReadOnlyList<PlacementTransform> places, string undoName, bool select = true)
	{
		List<AuthoredPlacement> list = new List<AuthoredPlacement>();
		List<AuthoredElement> list2 = new List<AuthoredElement>();
		List<AuthoredCollision> list3 = new List<AuthoredCollision>();
		ImmutableArray<ProjectMaterial> materials = (prefab.Materials.IsDefault ? ImmutableArray<ProjectMaterial>.Empty : prefab.Materials);
		HashSet<string> used = Elements.Values.Select((AuthoredElement e) => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		HashSet<string> used2 = Document.Project.Changes.Collisions.Values.Select((AuthoredCollision c) => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (PlacementTransform place in places)
		{
			foreach (PrefabItem item in prefab.Items)
			{
				PlacementTransform transform = place.Apply(item.Transform);
				switch (item.Kind)
				{
				case "mesh":
				{
					MeshReference mesh = item.Mesh;
					if ((object)mesh != null)
					{
						list.Add(new AuthoredPlacement(EditorDocument.NewObjectId(), item.Name, mesh, transform)
						{
							Occluder = item.Occluder,
							Materials = Worn(item.Materials)
						});
						continue;
					}
					break;
				}
				case "element":
				{
					ElementProperties element = item.Element;
					if ((object)element != null)
					{
						list2.Add(new AuthoredElement(AuthoredElement.NewId(), Unique(item.Name, used), element, transform));
						continue;
					}
					break;
				}
				case "collision":
					if (!item.Shapes.IsDefaultOrEmpty)
					{
						list3.Add(new AuthoredCollision(AuthoredCollision.NewId(), Unique(item.Name, used2), transform, item.Shapes)
						{
							CookedSector = item.CookedSector
						});
						continue;
					}
					break;
				}
				throw new InvalidDataException("Unknown prefab item: " + item.Kind);
			}
		}
		return AddBatch(list, list2, list3, undoName, select, materials);
		static string Unique(string name, HashSet<string> hashSet)
		{
			string text = name;
			int num = 2;
			while (hashSet.Contains(text))
			{
				text = $"{name} {num}";
				num++;
			}
			hashSet.Add(text);
			return text;
		}
		ImmutableArray<SlotMaterial> Worn(ImmutableArray<SlotMaterial> slots)
		{
			if (!slots.IsDefaultOrEmpty)
			{
				return ImmutableCollectionsMarshal.AsImmutableArray(slots.Where((SlotMaterial s) => Document.Materials.ContainsKey(s.Material) || materials.Any((ProjectMaterial m) => m.Id == s.Material)).ToArray());
			}
			return ImmutableArray<SlotMaterial>.Empty;
		}
	}

	public bool EditRoad(string id, Func<RoadDefinition, RoadDefinition> change, string name)
	{
		if (!Roads.TryGetValue(id, out RoadDefinition value))
		{
			Error = Loc.F("No such road: {0}", id);
			return false;
		}
		RoadDefinition roadDefinition = change(value);
		if (roadDefinition == value)
		{
			return true;
		}
		CommitRoad(roadDefinition, name);
		return Error.Length == 0;
	}

	public void SetCameraGame(Vector3 eye, float headingDegrees, float pitchDegrees)
	{
		Camera.Yaw = headingDegrees * (float)Math.PI / 180f;
		Camera.Pitch = (0f - Math.Clamp(pitchDegrees, -89.5f, 89.5f)) * (float)Math.PI / 180f;
		Camera.SetEye(Coordinates.GameToView(eye));
		_nextPlan = 0.0;
	}

	public (Vector3 Eye, float Heading, float Pitch, Vector3 Forward) CameraGame()
	{
		Vector3 item = Coordinates.ViewToGame(Camera.Forward);
		return (Eye: Coordinates.ViewToGame(Camera.Eye), Heading: Camera.Yaw * 180f / (float)Math.PI, Pitch: (0f - Camera.Pitch) * 180f / (float)Math.PI, Forward: item);
	}

	public static (float Heading, float Pitch) HeadingTowards(Vector3 from, Vector3 to)
	{
		Vector3 value = to - from;
		if (value.LengthSquared() < 1E-08f)
		{
			return (Heading: 0f, Pitch: 0f);
		}
		value = Vector3.Normalize(value);
		return (Heading: MathF.Atan2(0f - value.X, value.Y) * 180f / (float)Math.PI, Pitch: MathF.Asin(Math.Clamp(value.Z, -1f, 1f)) * 180f / (float)Math.PI);
	}

	private Bounds3? SelectionViewBounds()
	{
		long num = SelectionVersion * 1000003 + Document.Revision;
		(long, Bounds3?)? selectionBounds = _selectionBounds;
		if (selectionBounds.HasValue)
		{
			(long, Bounds3?) valueOrDefault = selectionBounds.GetValueOrDefault();
			if (valueOrDefault.Item1 == num)
			{
				return valueOrDefault.Item2;
			}
		}
		Bounds3? bounds = GroupBounds(_selection);
		Bounds3? bounds2;
		if (bounds.HasValue)
		{
			Bounds3 valueOrDefault2 = bounds.GetValueOrDefault();
			bounds2 = ToView(valueOrDefault2);
		}
		else
		{
			bounds2 = null;
		}
		Bounds3? bounds3 = bounds2;
		_selectionBounds = (num, bounds3);
		return bounds3;
	}

	private static Bounds3 ToView(Bounds3 game)
	{
		Vector3 value = Coordinates.GameToView(game.Min);
		Vector3 value2 = Coordinates.GameToView(game.Max);
		return new Bounds3(Vector3.Min(value, value2), Vector3.Max(value, value2));
	}

	public Matrix4x4? GizmoPivot(bool local)
	{
		ScenePlacement selected = Selected;
		if ((object)selected == null)
		{
			return null;
		}
		Matrix4x4 viewMatrix = (Preview ?? selected.Transform).ViewMatrix;
		if (Pivot != PivotMode.Active && _selection.Count >= 2)
		{
			Bounds3? bounds = SelectionViewBounds();
			if (bounds.HasValue)
			{
				Bounds3 valueOrDefault = bounds.GetValueOrDefault();
				Matrix4x4 matrix4x = Matrix4x4.Identity;
				if (local && Matrix4x4.Decompose(viewMatrix, out var _, out var rotation, out var _))
				{
					matrix4x = Matrix4x4.CreateFromQuaternion(rotation);
				}
				return matrix4x * Matrix4x4.CreateTranslation(valueOrDefault.Center);
			}
		}
		return viewMatrix;
	}

	public void PreviewPivot(Matrix4x4 start, Matrix4x4 now)
	{
		try
		{
			_previews = PivotTransforms(start, now, Pivot == PivotMode.Individual);
		}
		catch (InvalidDataException ex)
		{
			Error = ex.Message;
		}
	}

	private Dictionary<string, PlacementTransform> PivotTransforms(Matrix4x4 start, Matrix4x4 now, bool individual)
	{
		Dictionary<string, PlacementTransform> dictionary = new Dictionary<string, PlacementTransform>();
		if (!Matrix4x4.Invert(start, out var result))
		{
			return dictionary;
		}
		Matrix4x4 matrix4x = result * now;
		Matrix4x4.Decompose(start, out var scale, out var rotation, out var translation);
		Matrix4x4.Decompose(now, out var scale2, out rotation, out translation);
		Vector3 vector = new Vector3(scale2.X / Math.Max(scale.X, 1E-06f), scale2.Y / Math.Max(scale.Y, 1E-06f), scale2.Z / Math.Max(scale.Z, 1E-06f));
		Vector3 vector2 = now.Translation - start.Translation;
		foreach (ScenePlacement item in SelectedObjects())
		{
			if (item.CanEdit && !item.Deleted && !IsLocked(item.Id))
			{
				Matrix4x4 viewMatrix = item.Transform.ViewMatrix;
				Matrix4x4 matrix2;
				if (individual)
				{
					Matrix4x4 matrix = start;
					matrix.Translation = viewMatrix.Translation;
					Matrix4x4 matrix4x2 = now;
					matrix4x2.Translation = viewMatrix.Translation + vector2;
					Matrix4x4.Invert(matrix, out var result2);
					matrix2 = viewMatrix * result2 * matrix4x2;
				}
				else
				{
					matrix2 = viewMatrix * matrix4x;
				}
				try
				{
					dictionary[item.Id] = PlacementTransform.FromViewMatrix(matrix2);
				}
				catch (InvalidDataException)
				{
					Vector3 position = PlacementTransform.FromViewMatrix(Matrix4x4.CreateTranslation(matrix2.Translation)).Position;
					dictionary[item.Id] = item.Transform with
					{
						Position = position,
						Scale = item.Transform.Scale * vector
					};
				}
			}
		}
		return dictionary;
	}

	public void AlignSelection(int axis, AlignEdge edge)
	{
		ScenePlacement lead = Selected;
		if ((object)lead != null)
		{
			Bounds3? bounds = GameBounds(lead);
			if (bounds.HasValue)
			{
				Bounds3 valueOrDefault = bounds.GetValueOrDefault();
				ScenePlacement[] array = (from o in EditableSelection(Loc.T("aligned"))
					where o.Id != lead.Id
					select o).ToArray();
				if (array.Length == 0)
				{
					Status = Loc.T("Select at least two objects: the others line up with the last one selected.");
					return;
				}
				Dictionary<string, PlacementTransform> moves = new Dictionary<string, PlacementTransform>();
				ScenePlacement[] array2 = array;
				foreach (ScenePlacement scenePlacement in array2)
				{
					bounds = GameBounds(scenePlacement);
					if (bounds.HasValue)
					{
						Bounds3 valueOrDefault2 = bounds.GetValueOrDefault();
						float num2 = Edge(valueOrDefault) - Edge(valueOrDefault2);
						if (!(MathF.Abs(num2) < 1E-05f))
						{
							moves[scenePlacement.Id] = scenePlacement.Transform with
							{
								Position = scenePlacement.Transform.Position + Axis(axis) * num2
							};
						}
					}
				}
				if (moves.Count == 0)
				{
					Status = Loc.T("Already aligned.");
				}
				else if (Apply(() =>
				{
					Document.TransformMany(moves);
				}))
				{
					Status = Loc.F("Aligned {0} object{1} ({2} {3}) with {4}.", moves.Count, (moves.Count == 1) ? "" : "s", "XYZ"[axis], edge.ToString().ToLowerInvariant(), DisplayName(lead));
				}
				return;
			}
		}
		Status = Loc.T("Select the objects, the one to align to last.");
		float Edge(Bounds3 b)
		{
			return edge switch
			{
				AlignEdge.Min => Get(b.Min, axis), 
				AlignEdge.Max => Get(b.Max, axis), 
				_ => Get(b.Center, axis), 
			};
		}
	}

	public void DistributeSelection(int axis)
	{
		(ScenePlacement, Bounds3)[] array = (from x in (from o in EditableSelection(Loc.T("distributed"))
				select (Object: o, Box: GameBounds(o))).Where(((ScenePlacement Object, Bounds3? Box) x) =>
			{
				Bounds3? item3 = x.Box;
				return item3.HasValue;
			})
			select (Object: x.Object, Box: x.Box.Value) into x
			orderby Get(x.Box.Center, axis)
			select x).ToArray();
		if (array.Length < 3)
		{
			Status = Loc.T("Select at least three objects to distribute.");
			return;
		}
		float num = Get(array[^1].Item2.Max, axis) - Get(array[0].Item2.Min, axis);
		float num2 = array.Sum(((ScenePlacement Object, Bounds3 Box) x) => Get(x.Box.Size, axis));
		float num3 = (num - num2) / (float)(array.Length - 1);
		Dictionary<string, PlacementTransform> moves = new Dictionary<string, PlacementTransform>();
		float num4 = Get(array[0].Item2.Max, axis) + num3;
		for (int num5 = 1; num5 < array.Length - 1; num5++)
		{
			(ScenePlacement, Bounds3) tuple = array[num5];
			ScenePlacement item = tuple.Item1;
			Bounds3 item2 = tuple.Item2;
			float num6 = num4 - Get(item2.Min, axis);
			if (MathF.Abs(num6) > 1E-05f)
			{
				moves[item.Id] = item.Transform with
				{
					Position = item.Transform.Position + Axis(axis) * num6
				};
			}
			num4 += Get(item2.Size, axis) + num3;
		}
		if (moves.Count == 0)
		{
			Status = Loc.T("Already evenly spaced.");
		}
		else if (Apply(() =>
		{
			Document.TransformMany(moves);
		}))
		{
			Status = Loc.F("Distributed {0} objects along {1}: {2:0.###} m between them.", array.Length, "XYZ"[axis], num3);
		}
	}

	private static float Get(Vector3 v, int axis)
	{
		return axis switch
		{
			0 => v.X, 
			1 => v.Y, 
			_ => v.Z, 
		};
	}

	private static Vector3 Axis(int axis)
	{
		return axis switch
		{
			0 => Vector3.UnitX, 
			1 => Vector3.UnitY, 
			_ => Vector3.UnitZ, 
		};
	}

	public IReadOnlyList<string>? DuplicateSeries(int count, Vector3 offset, float yawStep)
	{
		ScenePlacement[] array = EditableSelection(Loc.T("copied")).ToArray();
		if (array.Length == 0)
		{
			Status = Loc.T("Select what to repeat first.");
			return null;
		}
		if ((count < 1 || count > 500) ? true : false)
		{
			Error = Loc.T("Between 1 and 500 copies.");
			return null;
		}
		try
		{
			Vector3 pivot = GroupPivot(array);
			(Prefab Prefab, List<string> Skipped) tuple = CapturePrefab(array.Select((ScenePlacement o) => o.Id), "Series", pivot);
			Prefab item = tuple.Prefab;
			List<string> item2 = tuple.Skipped;
			PlacementTransform[] places = (from i in Enumerable.Range(1, count)
				select new PlacementTransform(pivot + offset * i, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yawStep * (float)i * (float)Math.PI / 180f), Vector3.One)).ToArray();
			string defaultFolder = Outliner.FolderOf(SelectedId ?? array[0].Id);
			string defaultFolder2 = Document.DefaultFolder;
			Document.DefaultFolder = defaultFolder;
			IReadOnlyList<string> readOnlyList;
			try
			{
				readOnlyList = PlacePrefabs(item, places, Loc.F("Duplicate in series ×{0}", count));
			}
			finally
			{
				Document.DefaultFolder = defaultFolder2;
			}
			if (readOnlyList != null)
			{
				Status = Loc.F("{0} cop{1} made ({2} objects){3}", count, (count == 1) ? "y" : "ies", readOnlyList.Count, (item2.Count == 0) ? "." : Loc.F("; {0} left out.", item2.Count));
			}
			return readOnlyList;
		}
		catch (InvalidOperationException ex)
		{
			Error = ex.Message;
			return null;
		}
	}

	public Vector3? SelectionSize()
	{
		return GroupBounds(_selection)?.Size;
	}

	public void BeginObjectSnap()
	{
		_snapTargets = null;
		_snapStart = SelectionViewBounds();
		Bounds3? snapStart = _snapStart;
		if (!snapStart.HasValue)
		{
			return;
		}
		Bounds3 valueOrDefault = snapStart.GetValueOrDefault();
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (!renderedWorldCamera.HasValue)
		{
			return;
		}
		CameraFrame valueOrDefault2 = renderedWorldCamera.GetValueOrDefault();
		float num = valueOrDefault.Radius + 15f;
		List<Bounds3> list = new List<Bounds3>();
		foreach (DrawnPlacement drawnPlacement in _renderer.DrawnPlacements)
		{
			if (_selectionSet.Contains(drawnPlacement.Id) || !_assets.TryGetValue(drawnPlacement.MeshHash, out MeshAsset value))
			{
				continue;
			}
			Bounds3 item = Transformed(value.Bounds, drawnPlacement.RelativeModel, valueOrDefault2.Origin);
			if (!(item.Size.X > 80f) && !(item.Size.Y > 80f) && !(item.Size.Z > 80f) && !(Vector3.Distance(item.Center, valueOrDefault.Center) > num + item.Radius))
			{
				list.Add(item);
				if (list.Count > 4000)
				{
					break;
				}
			}
		}
		_snapTargets = list;
	}

	public void EndObjectSnap()
	{
		_snapTargets = null;
		_snapStart = null;
	}

	public Vector3 SnapMove(Vector3 move, float threshold)
	{
		List<Bounds3> snapTargets = _snapTargets;
		if (snapTargets != null && snapTargets.Count > 0)
		{
			Bounds3? snapStart = _snapStart;
			if (snapStart.HasValue)
			{
				Bounds3 valueOrDefault = snapStart.GetValueOrDefault();
				Vector3 vector = move;
				for (int i = 0; i < 3; i++)
				{
					if (MathF.Abs(Get(move, i)) < 0.0001f)
					{
						continue;
					}
					float num = Get(valueOrDefault.Min, i) + Get(move, i);
					float num2 = Get(valueOrDefault.Max, i) + Get(move, i);
					float num3 = threshold;
					float num4 = 0f;
					foreach (Bounds3 item in snapTargets)
					{
						bool flag = true;
						for (int j = 0; (j < 3) & flag; j++)
						{
							if (j != i && (Get(item.Max, j) < Get(valueOrDefault.Min, j) + Get(move, j) - threshold || Get(item.Min, j) > Get(valueOrDefault.Max, j) + Get(move, j) + threshold))
							{
								flag = false;
							}
						}
						if (!flag)
						{
							continue;
						}
						float num5 = Get(item.Min, i);
						float num6 = Get(item.Max, i);
						Span<float> span = stackalloc float[4]
						{
							num6 - num,
							num5 - num2,
							num5 - num,
							num6 - num2
						};
						for (int k = 0; k < span.Length; k++)
						{
							float num7 = span[k];
							if (MathF.Abs(num7) < num3)
							{
								num3 = MathF.Abs(num7);
								num4 = num7;
							}
						}
					}
					if (num3 < threshold)
					{
						vector = Set(vector, i, Get(move, i) + num4);
					}
				}
				return vector;
			}
		}
		return move;
	}

	private static Vector3 Set(Vector3 v, int axis, float value)
	{
		switch (axis)
		{
		case 0:
		{
			Vector3 result = v;
			result.X = value;
			return result;
		}
		case 1:
		{
			Vector3 result = v;
			result.Y = value;
			return result;
		}
		default:
		{
			Vector3 result = v;
			result.Z = value;
			return result;
		}
		}
	}

	private static Bounds3 Transformed(Bounds3 local, Matrix4x4 model, Vector3 origin)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		for (int i = 0; i < 8; i++)
		{
			Vector3 value = Vector3.Transform(new Vector3(((i & 1) == 0) ? local.Min.X : local.Max.X, ((i & 2) == 0) ? local.Min.Y : local.Max.Y, ((i & 4) == 0) ? local.Min.Z : local.Max.Z), model) + origin;
			vector = Vector3.Min(vector, value);
			vector2 = Vector3.Max(vector2, value);
		}
		return new Bounds3(vector, vector2);
	}

	public (Vector3 Point, bool Vertex)? SnapPoint(Vector2 pixel, Vector2 viewport, bool selected, float radius = 22f)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			IReadOnlyList<DrawnPlacement> drawnPlacements = _renderer.DrawnPlacements;
			List<DrawnPlacement> list = new List<DrawnPlacement>();
			Vector3? vector = null;
			if (selected)
			{
				foreach (DrawnPlacement item in drawnPlacements)
				{
					if (_selectionSet.Contains(item.Id))
					{
						list.Add(item);
					}
				}
			}
			else
			{
				Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
				float num = float.PositiveInfinity;
				DrawnPlacement? drawnPlacement = null;
				foreach (DrawnPlacement item2 in drawnPlacements)
				{
					if (_selectionSet.Contains(item2.Id) || !_assets.TryGetValue(item2.MeshHash, out MeshAsset value) || value.SourceHash != item2.MeshFingerprint)
					{
						continue;
					}
					float? num2 = ScenePicking.Intersect(ray, value, item2.RelativeModel, item2.LodMask);
					if (num2.HasValue)
					{
						float valueOrDefault2 = num2.GetValueOrDefault();
						if (valueOrDefault2 < num)
						{
							num = valueOrDefault2;
							drawnPlacement = item2;
						}
					}
				}
				if (!drawnPlacement.HasValue)
				{
					return null;
				}
				DrawnPlacement valueOrDefault3 = drawnPlacement.GetValueOrDefault();
				Vector3 vector2 = ray.Origin + ray.Direction * num;
				vector = vector2 + valueOrDefault.Origin;
				list.Add(valueOrDefault3);
				foreach (DrawnPlacement item3 in drawnPlacements)
				{
					if (list.Count > 24)
					{
						break;
					}
					if (!(item3.Id == valueOrDefault3.Id) && !_selectionSet.Contains(item3.Id) && _assets.TryGetValue(item3.MeshHash, out MeshAsset value2))
					{
						Bounds3 bounds = Transformed(value2.Bounds, item3.RelativeModel, Vector3.Zero);
						if (Vector3.DistanceSquared(Vector3.Clamp(vector2, bounds.Min, bounds.Max), vector2) < 0.25f && bounds.Radius < 40f)
						{
							list.Add(item3);
						}
					}
				}
			}
			Matrix4x4 matrix4x = valueOrDefault.View * valueOrDefault.Projection;
			float num3 = radius * radius;
			Vector3? vector3 = null;
			foreach (DrawnPlacement item4 in list)
			{
				if (!_assets.TryGetValue(item4.MeshHash, out MeshAsset value3))
				{
					continue;
				}
				Matrix4x4 matrix = item4.RelativeModel * matrix4x;
				MeshPart[] parts = value3.Parts;
				foreach (MeshPart meshPart in parts)
				{
					if (meshPart.LodMask != item4.LodMask && value3.LodMasks.Contains(item4.LodMask))
					{
						continue;
					}
					MeshVertex[] vertices = meshPart.Vertices;
					for (int j = 0; j < vertices.Length; j++)
					{
						MeshVertex meshVertex = vertices[j];
						Vector4 vector4 = Vector4.Transform(new Vector4(meshVertex.Position, 1f), matrix);
						if (!(vector4.W <= 0.01f))
						{
							float num4 = Vector2.DistanceSquared(new Vector2((vector4.X / vector4.W * 0.5f + 0.5f) * viewport.X, (0.5f - vector4.Y / vector4.W * 0.5f) * viewport.Y), pixel);
							if (num4 < num3)
							{
								num3 = num4;
								vector3 = Vector3.Transform(meshVertex.Position, item4.RelativeModel) + valueOrDefault.Origin;
							}
						}
					}
				}
			}
			if (vector3.HasValue)
			{
				Vector3 valueOrDefault4 = vector3.GetValueOrDefault();
				return (valueOrDefault4, true);
			}
			if (vector.HasValue)
			{
				Vector3 valueOrDefault5 = vector.GetValueOrDefault();
				return (valueOrDefault5, false);
			}
			return null;
		}
		return null;
	}

	public void PreviewMove(Vector3 viewOffset)
	{
		PreviewPivot(Matrix4x4.Identity, Matrix4x4.CreateTranslation(viewOffset));
	}

	public Vector2? ScreenOf(Vector3 view, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			return ProjectView(view, valueOrDefault, viewport);
		}
		return null;
	}

	private static Vector3 GroupPivot(IReadOnlyList<ScenePlacement> items)
	{
		return new Vector3(items.Average((ScenePlacement o) => o.Transform.Position.X), items.Average((ScenePlacement o) => o.Transform.Position.Y), items.Min((ScenePlacement o) => o.Transform.Position.Z));
	}

	public string? CopySelection()
	{
		ScenePlacement[] array = (from o in SelectedObjects()
			where !o.Deleted
			select o).ToArray();
		if (array.Length == 0)
		{
			Status = Loc.T("Select what to copy first.");
			return null;
		}
		try
		{
			Vector3 vector = GroupPivot(array);
			(Prefab Prefab, List<string> Skipped) tuple = CapturePrefab(array.Select((ScenePlacement o) => o.Id), "Clipboard", vector);
			Prefab item = tuple.Prefab;
			List<string> item2 = tuple.Skipped;
			Status = Loc.F("Copied {0} object{1}{2} · Ctrl+V pastes in place, Ctrl+Shift+V under the cursor.", item.Items.Length, (item.Items.Length == 1) ? "" : "s", (item2.Count == 0) ? "" : Loc.F(" ({0} left out: {1})", item2.Count, string.Join(", ", item2.Take(3))));
			return JsonSerializer.Serialize(new ClipboardContent("ncwe-clipboard", 1, vector, item), PrefabLibrary.Json);
		}
		catch (InvalidOperationException ex)
		{
			Error = ex.Message;
			return null;
		}
	}

	public static ClipboardContent? ParseClipboard(string? text)
	{
		if (string.IsNullOrWhiteSpace(text) || !text.Contains("ncwe-clipboard", StringComparison.Ordinal))
		{
			return null;
		}
		try
		{
			ClipboardContent clipboardContent = JsonSerializer.Deserialize<ClipboardContent>(text, PrefabLibrary.Json);
			object result;
			if ((object)clipboardContent != null && clipboardContent.Format == "ncwe-clipboard")
			{
				Prefab prefab = clipboardContent.Prefab;
				if ((object)prefab != null && prefab.Items.Length > 0)
				{
					result = clipboardContent;
					goto IL_0059;
				}
			}
			result = null;
			goto IL_0059;
			IL_0059:
			return (ClipboardContent?)result;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public IReadOnlyList<string>? Paste(ClipboardContent content, Vector3? at = null)
	{
		Vector3 position = at ?? content.Pivot;
		IReadOnlyList<string> readOnlyList = PlacePrefab(content.Prefab, PlacementTransform.Identity with
		{
			Position = position
		});
		if (readOnlyList != null)
		{
			Status = Loc.F("Pasted {0} object{1}{2}", readOnlyList.Count, (readOnlyList.Count == 1) ? "" : "s", (!at.HasValue) ? Loc.T(" in place (move them with the gizmo).") : Loc.T(" under the cursor."));
		}
		return readOnlyList;
	}

	internal HashSet<string>? SwapIsolation(HashSet<string>? isolated)
	{
		HashSet<string>? isolated2 = _isolated;
		_isolated = isolated;
		VisibilityVersion++;
		_sceneDirty = true;
		return isolated2;
	}

	public Bounds3? GroupBounds(IEnumerable<string> ids)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		foreach (string id in ids)
		{
			ScenePlacement scenePlacement = Document.TryGetObject(id);
			if ((object)scenePlacement != null)
			{
				Bounds3 bounds = GameBounds(scenePlacement) ?? new Bounds3(scenePlacement.Transform.Position - new Vector3(0.25f), scenePlacement.Transform.Position + new Vector3(0.25f));
				vector = Vector3.Min(vector, bounds.Min);
				vector2 = Vector3.Max(vector2, bounds.Max);
			}
		}
		if (!float.IsFinite(vector.X))
		{
			return null;
		}
		return new Bounds3(vector, vector2);
	}

	private CollisionMeshData? Cooked(ulong sector, ulong hash)
	{
		if (_cooked.TryGetValue((sector, hash), out CollisionMeshData value))
		{
			return value;
		}
		GameArchiveIndex index = Index;
		if (index == null || !_cookedPending.TryAdd((sector, hash), 0))
		{
			return null;
		}
		Task.Run(() =>
		{
			CollisionMeshData value2 = null;
			try
			{
				value2 = index.CollisionMesh(sector, hash);
			}
			catch (Exception)
			{
			}
			_cooked[(sector, hash)] = value2;
			Interlocked.Increment(ref _cookedVersion);
		});
		return null;
	}

	private static float Rank(Vector3 point, Vector3 eye, Vector3 forward)
	{
		Vector3 vector = point - eye;
		return vector.LengthSquared() * (float)((!(Vector3.Dot(vector, forward) < 0f)) ? 1 : 9);
	}

	private int Heading(bool capped)
	{
		if (!capped)
		{
			return -1;
		}
		Vector3 vector = Coordinates.ViewToGame(Camera.Eye + Camera.Forward) - Coordinates.ViewToGame(Camera.Eye);
		return (int)MathF.Floor((MathF.Atan2(vector.Y, vector.X) + (float)Math.PI) / ((float)Math.PI / 4f)) * 3 + ((vector.Z > 0.5f) ? 1 : ((vector.Z < -0.5f) ? 2 : 0));
	}

	private void BuildCollisionOverlay()
	{
		_renderer.SceneDim = ((DimWorld && Layer != EditLayer.Scene) ? 0.5f : 0f);
		bool flag = ShowCollision || Layer == EditLayer.Collision;
		if (!flag)
		{
			_collisionKey = default;
			_renderer.SetStaticXray(0, null, 0L);
			_renderer.SetStaticFill(1, null, 0L);
			return;
		}
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		(int, int, int, long, long, int, float, bool, int, long, long) tuple = ((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Y), (int)MathF.Floor(eye.Z), Document.Revision, SelectionVersion, Volatile.Read(in _cookedVersion), CollisionRange, flag, Heading(_collisionCapped), LayerDisplayVersion, RoadVersion);
		Task<(List<DebugLine>, List<DebugTriangle>, bool)> collisionBuild = _collisionBuild;
		if (collisionBuild != null && collisionBuild.IsCompleted)
		{
			_collisionBuild = null;
			if (collisionBuild.IsCompletedSuccessfully)
			{
				_collisionSpare = _collisionLines;
				(List<DebugLine>, List<DebugTriangle>, bool) result = collisionBuild.Result;
				_collisionLines = result.Item1;
				_collisionFills = result.Item2;
				_collisionCapped = result.Item3;
				_collisionKey = _collisionBuildKey;
				_collisionKey.Heading = Heading(_collisionCapped);
				_renderer.SetStaticXray(0, _collisionLines, ++_xrayVersion, CollisionXray);
				_renderer.SetStaticFill(1, _collisionFills, ++_fillVersion);
			}
		}
		(int, int, int, long, long, int, float, bool, int, long, long) tuple2 = tuple;
		(int, int, int, long, long, int, float, bool, int, long, long) collisionKey = _collisionKey;
		if ((tuple2.Item1 != collisionKey.Item1 || tuple2.Item2 != collisionKey.Item2 || tuple2.Item3 != collisionKey.Item3 || tuple2.Item4 != collisionKey.Item4 || tuple2.Item5 != collisionKey.Item5 || tuple2.Item6 != collisionKey.Item6 || tuple2.Item7 != collisionKey.Item7 || tuple2.Item8 != collisionKey.Item8 || tuple2.Item9 != collisionKey.Item9 || tuple2.Item10 != collisionKey.Item10 || tuple2.Item11 != collisionKey.Item11) && _collisionBuild == null)
		{
			SectorSnapshot[] sectors = Document.ResidentSectors.Values.ToArray();
			ChangeSet changes = Document.Project.Changes;
			HashSet<string> selected = new HashSet<string>(_selectionSet, StringComparer.Ordinal);
			Vector3 forward = Coordinates.ViewToGame(Camera.Eye + Camera.Forward) - eye;
			float range = CollisionRange;
			bool fade = FadeUnselected && Layer == EditLayer.Collision && selected.Count > 0;
			bool game = ShowGameCollision;
			bool project = ShowProjectCollision;
			HashSet<string> hidden = new HashSet<string>(HiddenCollisionPresets, StringComparer.Ordinal);
			_collisionBuildKey = tuple;
			List<DebugLine> target = _collisionSpare;
			_collisionSpare = new List<DebugLine>();
			(MeshAsset Mesh, Vector3 Origin, ImmutableArray<Matrix4x4> Frames)[] roads = _roadMeshes.Where((KeyValuePair<string, RoadMeshes> r) => IsShown(r.Key) && !r.Value.Road.IsCable).SelectMany((KeyValuePair<string, RoadMeshes> r) => r.Value.Segments.Select(((ulong Key, MeshAsset Mesh, Vector3 Origin, ImmutableArray<Matrix4x4> Frames) s) => (Mesh: s.Mesh, Origin: s.Origin, Frames: s.Frames))).ToArray();
			_collisionBuild = Task.Run(() => CollisionGeometry(target, sectors, changes, selected, eye, forward, range, fade, game, project, hidden, roads));
		}
		foreach (ScenePlacement item in CachedSelection())
		{
			if (item.IsCollision && !item.Deleted)
			{
				PlacementTransform actor = ((_previews != null && _previews.TryGetValue(item.Id, out var value)) ? value : item.Transform);
				ulong cookedSector = item.AuthoredCollision?.CookedSector ?? (item.Original?.Collision?.CookedSector).GetValueOrDefault();
				ImmutableArray<int> disabled = Document.Project.Changes.Modified.GetValueOrDefault(item.Id)?.DisabledShapes ?? ImmutableArray<int>.Empty;
				AddCollisionActor(_renderer.OverlayLines, _renderer.OverlayFills, actor, item.CollisionShapes, cookedSector, SelectedCollision, disabled, 0.38f, 1f, eye);
			}
		}
		if (Layer != EditLayer.Collision)
		{
			return;
		}
		string hoverShape = _hoverShape;
		if (hoverShape != null && !_selectionSet.Contains(hoverShape))
		{
			ScenePlacement scenePlacement = Document.TryGetObject(hoverShape);
			if ((object)scenePlacement != null && scenePlacement.IsCollision && !scenePlacement.Deleted)
			{
				ulong cookedSector2 = scenePlacement.AuthoredCollision?.CookedSector ?? (scenePlacement.Original?.Collision?.CookedSector).GetValueOrDefault();
				AddCollisionActor(_renderer.OverlayLines, _renderer.OverlayFills, scenePlacement.Transform, scenePlacement.CollisionShapes, cookedSector2, HoverOutline, ImmutableArray<int>.Empty, 0.32f, 1f, eye);
			}
		}
	}

	private (List<DebugLine> Lines, List<DebugTriangle> Fills, bool Capped) CollisionGeometry(List<DebugLine> lines, SectorSnapshot[] sectors, ChangeSet changes, HashSet<string> selected, Vector3 eye, Vector3 forward, float range, bool fade, bool showGame, bool showProject, HashSet<string> hidden, (MeshAsset Mesh, Vector3 Origin, ImmutableArray<Matrix4x4> Frames)[] roads)
	{
		lines.Clear();
		List<DebugTriangle> list = new List<DebugTriangle>(65536);
		float num = range * range;
		float alpha = (fade ? 0.05f : 0.2f);
		float alpha2 = (fade ? 0.05f : 0.28f);
		float lineDim = (fade ? 0.3f : 0.9f);
		if (showProject)
		{
			foreach (AuthoredCollision value2 in changes.Collisions.Values)
			{
				if (!selected.Contains(value2.Id) && Vector3.DistanceSquared(value2.Transform.Position, eye) <= num)
				{
					AddCollisionActor(lines, list, value2.Transform, value2.Shapes, value2.CookedSector, ProjectCollision, ImmutableArray<int>.Empty, alpha2, lineDim, eye, hidden);
				}
			}
		}
		if (showProject)
		{
			for (int i = 0; i < roads.Length; i++)
			{
				var (mesh, vector, frames) = roads[i];
				if (Vector3.DistanceSquared(vector, eye) <= num)
				{
					AddCollisionActor(lines, list, PlacementTransform.Identity with
					{
						Position = vector
					}, RoadShapes(mesh, frames), 0uL, ProjectCollision, ImmutableArray<int>.Empty, alpha2, lineDim, eye, hidden);
				}
			}
		}
		if (!showGame)
		{
			return (Lines: lines, Fills: list, Capped: false);
		}
		List<(float, SectorSnapshot, CollisionActorRecord)> list2 = new List<(float, SectorSnapshot, CollisionActorRecord)>();
		foreach (SectorSnapshot sectorSnapshot in sectors)
		{
			if (sectorSnapshot.CollisionActors.IsDefaultOrEmpty)
			{
				continue;
			}
			foreach (CollisionActorRecord collisionActor in sectorSnapshot.CollisionActors)
			{
				if (Vector3.DistanceSquared(collisionActor.Transform.Position, eye) <= num)
				{
					list2.Add((Rank(collisionActor.Transform.Position, eye, forward), sectorSnapshot, collisionActor));
				}
			}
		}
		list2.Sort(((float Rank, SectorSnapshot Sector, CollisionActorRecord Actor) a, (float Rank, SectorSnapshot Sector, CollisionActorRecord Actor) b) => a.Rank.CompareTo(b.Rank));
		foreach (var item3 in list2)
		{
			SectorSnapshot item = item3.Item2;
			CollisionActorRecord item2 = item3.Item3;
			if (lines.Count >= 250000)
			{
				return (Lines: lines, Fills: list, Capped: true);
			}
			string text = ActorId(item, item2);
			changes.Modified.TryGetValue(text, out PlacementEdit value);
			if (((object)value == null || !value.Deleted) && !selected.Contains(text))
			{
				AddCollisionActor(lines, (list.Count < 150000) ? list : null, value?.Transform ?? item2.Transform, item2.Shapes, item2.CookedSector, null, value?.DisabledShapes ?? ImmutableArray<int>.Empty, alpha, lineDim, eye, hidden);
			}
		}
		return (Lines: lines, Fills: list, Capped: false);
	}

	private static ImmutableArray<CollisionShape> RoadShapes(MeshAsset mesh, ImmutableArray<Matrix4x4> frames)
	{
		return RoadShapeCache.GetValue(mesh, (MeshAsset m) => new RoadShapeSet(RoadCollision.Shapes(m, frames))).Shapes;
	}

	internal static string ActorId(SectorSnapshot sector, CollisionActorRecord actor)
	{
		return $"s:{sector.Resource.Hash:x16}:{actor.NodeIndex}:{actor.PlacementIndex}:{actor.ActorIndex}";
	}

	private (Vector3 Origin, Vector3 Direction)? GameRay(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Vector3 vector = Coordinates.ViewToGame(ray.Origin + valueOrDefault.Origin);
			Vector3 value = Coordinates.ViewToGame(ray.Origin + valueOrDefault.Origin + ray.Direction) - vector;
			return (vector, Vector3.Normalize(value));
		}
		return null;
	}

	public string? PickCollision(Vector2 pixel, Vector2 viewport)
	{
		(Vector3, Vector3)? tuple = GameRay(pixel, viewport);
		if (tuple.HasValue)
		{
			(Vector3, Vector3) valueOrDefault = tuple.GetValueOrDefault();
			Vector3 item = valueOrDefault.Item1;
			Vector3 item2 = valueOrDefault.Item2;
			string result = null;
			float num = float.PositiveInfinity;
			float num2 = (CollisionRange + 20f) * (CollisionRange + 20f);
			ImmutableDictionary<string, PlacementEdit> modified = Document.Project.Changes.Modified;
			if (ShowGameCollision)
			{
				foreach (SectorSnapshot value2 in Document.ResidentSectors.Values)
				{
					foreach (CollisionActorRecord collisionActor in value2.CollisionActors)
					{
						if (Vector3.DistanceSquared(collisionActor.Transform.Position, item) > num2)
						{
							continue;
						}
						string text = ActorId(value2, collisionActor);
						modified.TryGetValue(text, out var value);
						if ((object)value != null && value.Deleted)
						{
							continue;
						}
						float? num3 = HitActor(item, item2, value?.Transform ?? collisionActor.Transform, collisionActor.Shapes, collisionActor.CookedSector);
						if (num3.HasValue)
						{
							float valueOrDefault2 = num3.GetValueOrDefault();
							if (valueOrDefault2 < num)
							{
								num = valueOrDefault2;
								result = text;
							}
						}
					}
				}
			}
			if (ShowProjectCollision)
			{
				foreach (AuthoredCollision value3 in Document.Project.Changes.Collisions.Values)
				{
					float? num3 = HitActor(item, item2, value3.Transform, value3.Shapes, value3.CookedSector);
					if (num3.HasValue)
					{
						float valueOrDefault3 = num3.GetValueOrDefault();
						if (valueOrDefault3 < num)
						{
							num = valueOrDefault3;
							result = value3.Id;
						}
					}
				}
			}
			return result;
		}
		return null;
	}

	private float? HitActor(Vector3 origin, Vector3 direction, PlacementTransform actor, ImmutableArray<CollisionShape> shapes, ulong cookedSector)
	{
		float? num = null;
		foreach (CollisionShape item in shapes)
		{
			if ((HiddenCollisionPresets.Count > 0 && HiddenCollisionPresets.Contains(PresetOf(item))) || !Matrix4x4.Invert(Matrix4x4.CreateFromQuaternion(item.Rotation) * Matrix4x4.CreateTranslation(item.Position) * actor.GameMatrix, out var result))
			{
				continue;
			}
			Vector3 o = Vector3.Transform(origin, result);
			Vector3 d = Vector3.TransformNormal(direction, result);
			float? num2;
			switch (item.Kind)
			{
			case CollisionShapeKind.Sphere:
				num2 = RaySphere(o, d, item.Size.X);
				break;
			case CollisionShapeKind.Box:
			case CollisionShapeKind.Capsule:
				num2 = RayBox(o, d, item.HalfExtents);
				break;
			default:
			{
				CollisionMeshData collisionMeshData = Cooked(cookedSector, item.MeshHash);
				num2 = (((object)collisionMeshData != null) ? RayMesh(o, d, collisionMeshData) : RayBox(o, d, new Vector3(0.25f)));
				break;
			}
			}
			float? num3 = num2;
			if (num3.HasValue)
			{
				float valueOrDefault = num3.GetValueOrDefault();
				if (!num.HasValue || valueOrDefault < num)
				{
					num = valueOrDefault;
				}
			}
		}
		return num;
	}

	private static float? RayBox(Vector3 o, Vector3 d, Vector3 half)
	{
		float num = 0f;
		float num2 = float.PositiveInfinity;
		for (int i = 0; i < 3; i++)
		{
			float num3 = o[i];
			float num4 = d[i];
			if (MathF.Abs(num4) < 1E-10f)
			{
				if (num3 < 0f - half[i] || num3 > half[i])
				{
					return null;
				}
				continue;
			}
			float x = (0f - half[i] - num3) / num4;
			float y = (half[i] - num3) / num4;
			num = MathF.Max(num, MathF.Min(x, y));
			num2 = MathF.Min(num2, MathF.Max(x, y));
			if (num2 < num)
			{
				return null;
			}
		}
		if (!(num > 0f))
		{
			return null;
		}
		return num;
	}

	private static float? RaySphere(Vector3 o, Vector3 d, float r)
	{
		float num = Vector3.Dot(d, d);
		float num2 = 2f * Vector3.Dot(o, d);
		float num3 = Vector3.Dot(o, o) - r * r;
		float num4 = num2 * num2 - 4f * num * num3;
		if (num4 < 0f)
		{
			return null;
		}
		float num5 = (0f - num2 - MathF.Sqrt(num4)) / (2f * num);
		if (!(num5 > 0f))
		{
			return null;
		}
		return num5;
	}

	private static float? RayMesh(Vector3 o, Vector3 d, CollisionMeshData mesh)
	{
		float num = float.PositiveInfinity;
		Vector3[] vertices = mesh.Vertices;
		int[] indices = mesh.Indices;
		for (int i = 0; i + 2 < indices.Length; i += 3)
		{
			Vector3 vector = vertices[indices[i]];
			Vector3 vector2 = vertices[indices[i + 1]] - vector;
			Vector3 vector3 = vertices[indices[i + 2]] - vector;
			Vector3 vector4 = Vector3.Cross(d, vector3);
			float num2 = Vector3.Dot(vector2, vector4);
			if (MathF.Abs(num2) < 1E-09f)
			{
				continue;
			}
			Vector3 vector5 = o - vector;
			float num3 = Vector3.Dot(vector5, vector4) / num2;
			if (num3 < 0f || num3 > 1f)
			{
				continue;
			}
			Vector3 vector6 = Vector3.Cross(vector5, vector2);
			float num4 = Vector3.Dot(d, vector6) / num2;
			if (!(num4 < 0f) && !(num3 + num4 > 1f))
			{
				float num5 = Vector3.Dot(vector3, vector6) / num2;
				if (num5 >= 0f && num5 < num)
				{
					num = num5;
				}
			}
		}
		if (!float.IsFinite(num))
		{
			return null;
		}
		return num;
	}

	private List<string> CollisionInRectangle(Vector2 min, Vector2 max, CameraFrame frame, Vector2 viewport)
	{
		List<string> list = new List<string>();
		Vector3 value = Coordinates.ViewToGame(Camera.Eye);
		float num = CollisionRange * CollisionRange;
		ImmutableDictionary<string, PlacementEdit> modified = Document.Project.Changes.Modified;
		foreach (SectorSnapshot value3 in Document.ResidentSectors.Values)
		{
			foreach (CollisionActorRecord collisionActor in value3.CollisionActors)
			{
				if (!(Vector3.DistanceSquared(collisionActor.Transform.Position, value) > num))
				{
					string text = ActorId(value3, collisionActor);
					modified.TryGetValue(text, out var value2);
					if (((object)value2 == null || !value2.Deleted) && Inside((value2?.Transform ?? collisionActor.Transform).Position))
					{
						list.Add(text);
					}
				}
			}
		}
		foreach (AuthoredCollision value4 in Document.Project.Changes.Collisions.Values)
		{
			if (Inside(value4.Transform.Position))
			{
				list.Add(value4.Id);
			}
		}
		return list;
		bool Inside(Vector3 game)
		{
			Vector2? vector = ProjectView(Coordinates.GameToView(game), frame, viewport);
			if (vector.HasValue)
			{
				Vector2 valueOrDefault = vector.GetValueOrDefault();
				if (valueOrDefault.X >= min.X && valueOrDefault.Y >= min.Y && valueOrDefault.X <= max.X)
				{
					return valueOrDefault.Y <= max.Y;
				}
			}
			return false;
		}
	}

	public string? AddCollisionAt(CollisionShapeKind kind, Vector3 gamePosition)
	{
		CollisionShape collisionShape = kind switch
		{
			CollisionShapeKind.Sphere => new CollisionShape(kind, Vector3.Zero, Quaternion.Identity, new Vector3(0.5f, 0f, 0f)), 
			CollisionShapeKind.Capsule => new CollisionShape(kind, Vector3.Zero, Quaternion.Identity, new Vector3(0.4f, 0.6f, 0f)), 
			_ => CollisionShape.Box(new Vector3(0.5f)), 
		};
		Quaternion rotation = ((kind == CollisionShapeKind.Capsule) ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)Math.PI / 2f) : Quaternion.Identity);
		float z = ((kind == CollisionShapeKind.Capsule) ? 1f : 0.5f);
		AuthoredCollision collision = new AuthoredCollision(AuthoredCollision.NewId(), UniqueCollisionName(Loc.F("{0} collision", kind)), PlacementTransform.Identity with
		{
			Position = gamePosition + new Vector3(0f, 0f, z),
			Rotation = rotation
		}, ImmutableCollectionsMarshal.AsImmutableArray(new CollisionShape[1] { collisionShape }));
		string id = null;
		if (Apply(() =>
		{
			id = Document.AddCollision(collision);
		}))
		{
			Select(id, recordHistory: false);
			Status = Loc.F("{0} added. Move it with the gizmo; edit its shapes in the Collision tab.", collision.Name);
		}
		return id;
	}

	private string UniqueCollisionName(string name)
	{
		HashSet<string> hashSet = Document.Project.Changes.Collisions.Values.Select((AuthoredCollision c) => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (!hashSet.Contains(name))
		{
			return name;
		}
		int num = 2;
		while (hashSet.Contains($"{name} {num}"))
		{
			num++;
		}
		return $"{name} {num}";
	}

	public int FitCollisionToSelection()
	{
		List<AuthoredCollision> list = new List<AuthoredCollision>();
		foreach (ScenePlacement item in SelectedObjects())
		{
			if (!item.Deleted && !item.IsCollision && (object)item.Mesh != null && _assets.TryGetValue(MeshKeyFor(item.Id, item.Mesh), out MeshAsset value))
			{
				Vector3 value2 = Coordinates.ViewToGame(value.Bounds.Min);
				Vector3 value3 = Coordinates.ViewToGame(value.Bounds.Max);
				Vector3 vector = Vector3.Min(value2, value3);
				Vector3 vector2 = Vector3.Max(value2, value3);
				Vector3 halfExtents = Vector3.Max((vector2 - vector) / 2f, new Vector3(0.02f));
				list.Add(new AuthoredCollision(AuthoredCollision.NewId(), UniqueCollisionName(Loc.F("{0} collision", item.Name)), item.Transform, ImmutableCollectionsMarshal.AsImmutableArray(new CollisionShape[1] { CollisionShape.Box(halfExtents, (vector2 + vector) / 2f) }))
				{
					AttachedTo = item.Id
				});
			}
		}
		if (list.Count == 0)
		{
			Status = Loc.T("Select meshes (loaded) to fit a collision box to them.");
			return 0;
		}
		List<string> ids = new List<string>();
		foreach (AuthoredCollision collision in list)
		{
			Apply(() =>
			{
				ids.Add(Document.AddCollision(collision, Loc.T("Fit collision")));
			});
		}
		SelectMany(ids, recordHistory: false);
		Status = ((ids.Count == 1) ? Loc.T("Collision box fitted; it follows its mesh.") : Loc.F("{0} collision boxes fitted; each follows its mesh.", ids.Count));
		return ids.Count;
	}

	public string? MakeCollisionEditable(string id)
	{
		string created = null;
		if (Apply(() =>
		{
			created = Document.ReplaceCollisionWithCopy(id);
		}))
		{
			Select(created, recordHistory: false);
			Status = Loc.T("This collision is now a project collision: resize, reshape and restyle it (Ctrl+Z restores the game one).");
		}
		return created;
	}

	public void SetCollisionShapeEnabled(string id, int shape, bool enabled)
	{
		ImmutableArray<int> immutableArray = Document.Project.Changes.Modified.GetValueOrDefault(id)?.DisabledShapes ?? ImmutableArray<int>.Empty;
		IEnumerable<int> next = (enabled ? immutableArray.Where((int s) => s != shape) : immutableArray.Append(shape));
		if (Apply(() =>
		{
			Document.SetDisabledShapes(id, next);
		}))
		{
			Status = (enabled ? Loc.T("Shape switched back on.") : Loc.T("Shape switched off (it no longer blocks anything in the game)."));
		}
	}

	public bool UpdateCollision(AuthoredCollision collision, string name = "Edit collision")
	{
		name = Loc.T(name);
		try
		{
			collision = collision.Validated();
		}
		catch (InvalidDataException ex)
		{
			Error = ex.Message;
			return false;
		}
		return Apply(() =>
		{
			Document.UpdateCollision(collision, name);
		});
	}

	public static Vector4 OccluderColor(string type)
	{
		return type switch
		{
			"Exterior" => new Vector4(1f, 0.3f, 0.85f, 1f), 
			"MajorInterior" => new Vector4(0.45f, 0.55f, 1f, 1f), 
			"MinorInterior" => new Vector4(0.35f, 0.85f, 1f, 1f), 
			"Detail" => new Vector4(0.45f, 1f, 0.55f, 1f), 
			"None" => new Vector4(0.5f, 0.5f, 0.55f, 1f), 
			_ => new Vector4(0.75f, 0.45f, 1f, 1f), 
		};
	}

	private MeshAsset? OccluderMesh(ulong hash)
	{
		if (_assets.TryGetValue(hash, out MeshAsset value))
		{
			return value;
		}
		if (_occluderMeshes.TryGetValue(hash, out MeshAsset value2))
		{
			return value2;
		}
		GameArchiveIndex index = Index;
		if (index == null || !_occluderPending.Add(hash))
		{
			return null;
		}
		Task.Run(async () =>
		{
			MeshAsset asset = null;
			try
			{
				asset = await index.ReadMeshConcurrentAsync(hash, _shutdown.Token, long.MaxValue, 268435456L);
			}
			catch (Exception)
			{
			}
			_occluderArrivals.Enqueue((hash, asset));
		});
		return null;
	}

	private void BuildOccluderOverlay()
	{
		bool flag = false;
		(ulong, MeshAsset) result;
		while (_occluderArrivals.TryDequeue(out result))
		{
			_occluderMeshes[result.Item1] = result.Item2;
			_occluderPending.Remove(result.Item1);
			flag = true;
		}
		if (flag)
		{
			_occluderVersion++;
		}
		bool flag2 = ShowOccluders || Layer == EditLayer.Occlusion;
		if (!flag2)
		{
			_occluderKey = default;
			_renderer.SetStaticXray(1, null, 0L);
			_renderer.SetStaticFill(2, null, 0L);
			return;
		}
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		(int, int, int, long, long, int, float, bool, int, long) tuple = ((int)MathF.Floor(eye.X / 2f), (int)MathF.Floor(eye.Y / 2f), (int)MathF.Floor(eye.Z / 2f), Document.Revision, SelectionVersion, _occluderVersion + _assets.Count, OccluderRange, flag2, Heading(_occluderCapped), LayerDisplayVersion);
		Task<(List<DebugLine>, List<DebugTriangle>, bool)> occluderBuild = _occluderBuild;
		if (occluderBuild != null && occluderBuild.IsCompleted)
		{
			_occluderBuild = null;
			if (occluderBuild.IsCompletedSuccessfully)
			{
				(List<DebugLine>, List<DebugTriangle>, bool) result2 = occluderBuild.Result;
				_occluderLines = result2.Item1;
				_occluderFills = result2.Item2;
				_occluderCapped = result2.Item3;
				_occluderKey = _occluderBuildKey;
				_occluderKey.Heading = Heading(_occluderCapped);
				_renderer.SetStaticXray(1, _occluderLines, ++_xrayVersion, OccluderXray);
				_renderer.SetStaticFill(2, _occluderFills, ++_fillVersion);
			}
		}
		(int, int, int, long, long, int, float, bool, int, long) tuple2 = tuple;
		(int, int, int, long, long, int, float, bool, int, long) occluderKey = _occluderKey;
		if ((tuple2.Item1 != occluderKey.Item1 || tuple2.Item2 != occluderKey.Item2 || tuple2.Item3 != occluderKey.Item3 || tuple2.Item4 != occluderKey.Item4 || tuple2.Item5 != occluderKey.Item5 || tuple2.Item6 != occluderKey.Item6 || tuple2.Item7 != occluderKey.Item7 || tuple2.Item8 != occluderKey.Item8 || tuple2.Item9 != occluderKey.Item9 || tuple2.Item10 != occluderKey.Item10) && _occluderBuild == null)
		{
			float num = OccluderRange * OccluderRange;
			Vector3 forward = Coordinates.ViewToGame(Camera.Eye + Camera.Forward) - eye;
			List<(float Rank, ShapeMesh Mesh, PlacementTransform Instance, Vector4 Color)> candidates = new List<(float, ShapeMesh, PlacementTransform, Vector4)>();
			foreach (ScenePlacement item4 in OccluderObjects())
			{
				if (_selectionSet.Contains(item4.Id))
				{
					continue;
				}
				string text = OccluderType(item4);
				if (HiddenOccluderTypes.Contains(text))
				{
					continue;
				}
				MeshAsset meshAsset = OccluderMesh(OccluderMeshHash(item4));
				if ((object)meshAsset == null)
				{
					continue;
				}
				ShapeMesh shapeMesh = OccluderShape(meshAsset);
				foreach (PlacementTransform item5 in OccluderInstances(item4))
				{
					if (Vector3.DistanceSquared(item5.Position, eye) <= num && (MaxOccluderSize <= 0f || OccluderSize(shapeMesh, item5) <= MaxOccluderSize))
					{
						candidates.Add((Rank(item5.Position, eye, forward), shapeMesh, item5, OccluderColor(text)));
					}
				}
			}
			bool fade = FadeUnselected && Layer == EditLayer.Occlusion && _selectionSet.Count > 0;
			_occluderBuildKey = tuple;
			_occluderBuild = Task.Run(() =>
			{
				candidates.Sort(((float Rank, ShapeMesh Mesh, PlacementTransform Instance, Vector4 Color) a, (float Rank, ShapeMesh Mesh, PlacementTransform Instance, Vector4 Color) b) => a.Rank.CompareTo(b.Rank));
				List<DebugLine> list = new List<DebugLine>();
				List<DebugTriangle> list2 = new List<DebugTriangle>();
				foreach (var item6 in candidates)
				{
					ShapeMesh item = item6.Mesh;
					PlacementTransform item2 = item6.Instance;
					Vector4 item3 = item6.Color;
					if (list.Count >= 60000)
					{
						return (lines: list, fills: list2, true);
					}
					AddShape(list, list2, item, item2.GameMatrix, Dimmed(item3, fade ? 0.3f : 0.9f), item3, fade ? 0.05f : 0.2f, eye);
				}
				return (lines: list, fills: list2, false);
			});
		}
		foreach (ScenePlacement item7 in CachedSelection())
		{
			if (!item7.Deleted && IsOccluder(item7))
			{
				AddOccluder((_previews != null && _previews.TryGetValue(item7.Id, out var value)) ? (item7 with
				{
					Transform = value
				}) : item7, SelectedCollision, 0.38f, eye);
			}
		}
		if (Layer != EditLayer.Occlusion)
		{
			return;
		}
		string hoverShape = _hoverShape;
		if (hoverShape != null && !_selectionSet.Contains(hoverShape))
		{
			ScenePlacement scenePlacement = Document.TryGetObject(hoverShape);
			if ((object)scenePlacement != null && !scenePlacement.Deleted && IsOccluder(scenePlacement))
			{
				AddOccluder(scenePlacement, HoverOutline, 0.32f, eye);
			}
		}
	}

	private void AddOccluder(ScenePlacement item, Vector4 color, float alpha, Vector3 eye)
	{
		MeshAsset meshAsset = OccluderMesh(OccluderMeshHash(item));
		if ((object)meshAsset == null)
		{
			return;
		}
		ShapeMesh mesh = OccluderShape(meshAsset);
		foreach (PlacementTransform item2 in OccluderInstances(item))
		{
			AddShape(_renderer.OverlayLines, _renderer.OverlayFills, mesh, item2.GameMatrix, color, color, alpha, eye);
		}
	}

	private static bool IsOccluder(ScenePlacement item)
	{
		SourcePlacement? original = item.Original;
		if ((object)original == null || !original.OccluderNode)
		{
			AuthoredElement? element = item.Element;
			if ((object)element == null)
			{
				return false;
			}
			return element.Properties.Kind == ElementKind.Occluder;
		}
		return true;
	}

	private IEnumerable<ScenePlacement> OccluderObjects()
	{
		ImmutableDictionary<string, PlacementEdit> modified = Document.Project.Changes.Modified;
		foreach (SectorSnapshot value3 in Document.ResidentSectors.Values)
		{
			SourcePlacement[] value = _sectorOccluders.GetValue(value3, (SectorSnapshot x) => x.Placements.Where((SourcePlacement p) => p.OccluderNode).ToArray());
			foreach (SourcePlacement sourcePlacement in value)
			{
				modified.TryGetValue(sourcePlacement.Id, out PlacementEdit value2);
				if ((object)value2 == null || !value2.Deleted)
				{
					yield return new ScenePlacement(sourcePlacement.Id, sourcePlacement.Name, sourcePlacement.Mesh, value2?.Transform ?? sourcePlacement.Transform, sourcePlacement, Deleted: false, SourceMismatch: false, sourcePlacement.Diagnostic);
				}
			}
		}
		foreach (AuthoredElement value4 in Document.Project.Changes.Elements.Values)
		{
			if (value4.Properties.Kind == ElementKind.Occluder)
			{
				yield return new ScenePlacement(value4.Id, value4.Name, null, value4.Transform, null, Deleted: false, SourceMismatch: false, null)
				{
					Element = value4
				};
			}
		}
	}

	private ulong OccluderMeshHash(ScenePlacement item)
	{
		MeshReference? mesh = item.Mesh;
		if ((object)mesh == null)
		{
			AuthoredElement element = item.Element;
			if ((object)element == null)
			{
				return 0uL;
			}
			return FNV1A64HashAlgorithm.HashString(element.Properties.Resource);
		}
		return mesh.Hash;
	}

	private string OccluderType(ScenePlacement item)
	{
		return item.Element?.Properties.OccluderType ?? item.Original?.Occluder?.Type ?? item.Original?.Element?.OccluderType ?? "Default";
	}

	private static IEnumerable<PlacementTransform> OccluderInstances(ScenePlacement item)
	{
		ImmutableArray<PlacementTransform>? immutableArray = item.Original?.InstanceOffsets;
		if (immutableArray.HasValue)
		{
			ImmutableArray<PlacementTransform> valueOrDefault = immutableArray.GetValueOrDefault();
			if (!valueOrDefault.IsDefaultOrEmpty)
			{
				return valueOrDefault.Select((PlacementTransform o) => item.Transform.Apply(o));
			}
		}
		return new _003C_003Ez__ReadOnlySingleElementList<PlacementTransform>(item.Transform);
	}

	public string? PickOccluder(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Vector3 value = Coordinates.ViewToGame(Camera.Eye);
			float num = OccluderRange * OccluderRange;
			string result = null;
			float num2 = float.PositiveInfinity;
			{
				foreach (ScenePlacement item in OccluderObjects())
				{
					if (HiddenOccluderTypes.Contains(OccluderType(item)))
					{
						continue;
					}
					MeshAsset meshAsset = OccluderMesh(OccluderMeshHash(item));
					if ((object)meshAsset == null)
					{
						continue;
					}
					foreach (PlacementTransform item2 in OccluderInstances(item))
					{
						if (Vector3.DistanceSquared(item2.Position, value) > num || (MaxOccluderSize > 0f && OccluderSize(OccluderShape(meshAsset), item2) > MaxOccluderSize))
						{
							continue;
						}
						Matrix4x4 model = item2.ViewMatrix * Matrix4x4.CreateTranslation(-valueOrDefault.Origin);
						float? num3 = ScenePicking.Intersect(ray, meshAsset, model);
						if (num3.HasValue)
						{
							float valueOrDefault2 = num3.GetValueOrDefault();
							if (valueOrDefault2 < num2)
							{
								num2 = valueOrDefault2;
								result = item.Id;
							}
						}
					}
				}
				return result;
			}
		}
		return null;
	}

	private List<string> OccludersInRectangle(Vector2 min, Vector2 max, CameraFrame frame, Vector2 viewport)
	{
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		float range2 = OccluderRange * OccluderRange;
		return (from o in OccluderObjects()
			where OccluderInstances(o).Any((PlacementTransform i) =>
			{
				if (Vector3.DistanceSquared(i.Position, eye) <= range2)
				{
					Vector2? vector = ProjectView(Coordinates.GameToView(i.Position), frame, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault = vector.GetValueOrDefault();
						if (valueOrDefault.X >= min.X && valueOrDefault.Y >= min.Y && valueOrDefault.X <= max.X)
						{
							return valueOrDefault.Y <= max.Y;
						}
					}
				}
				return false;
			})
			select o.Id).ToList();
	}

	public string? AddOccluderAt(bool plane, Vector3 gamePosition)
	{
		ElementProperties properties = ElementProperties.Preset(ElementKind.Occluder) with
		{
			Resource = (plane ? ElementProperties.PlaneOccluder : ElementProperties.BoxOccluder)
		};
		Vector3 scale = (plane ? new Vector3(4f, 1f, 3f) : new Vector3(4f, 4f, 3f));
		AuthoredElement element = new AuthoredElement(AuthoredElement.NewId(), UniqueName(plane ? Loc.T("Plane occluder") : Loc.T("Box occluder")), properties, PlacementTransform.Identity with
		{
			Position = gamePosition + new Vector3(0f, 0f, plane ? 1.5f : 1.5f),
			Scale = scale
		});
		string id = null;
		if (Apply(() =>
		{
			id = Document.AddElement(element);
		}))
		{
			Select(id, recordHistory: false);
			ElementVersion++;
			Status = Loc.F("{0} added: scale it to the volume it should hide things behind.", element.Name);
		}
		return id;
	}

	public string? SetMeshOccluder(MeshOccluder occluder)
	{
		string id = SelectedId;
		if (id == null)
		{
			return null;
		}
		string result = null;
		if (Apply(() =>
		{
			result = Document.SetOccluder(id, occluder);
		}))
		{
			if (result != id)
			{
				Select(result, recordHistory: false);
			}
			Status = Loc.F("Mesh occlusion: {0}{1}", occluder.Type, (result != id) ? Loc.T(" (the game mesh is now a project copy of its node; Ctrl+Z restores it).") : ".");
		}
		return result;
	}

	public int ExpandInstancedOccluder(string id)
	{
		ScenePlacement item = Document.TryGetObject(id);
		if ((object)item != null)
		{
			SourcePlacement original = item.Original;
			if ((object)original != null && original.OccluderNode && !original.InstanceOffsets.IsDefaultOrEmpty && !item.Deleted)
			{
				string resource = original.Mesh?.Path ?? "";
				MeshOccluder settings = original.Occluder ?? new MeshOccluder("Default");
				AuthoredElement[] elements = original.InstanceOffsets.Select((PlacementTransform offset, int i) => new AuthoredElement(AuthoredElement.NewId(), $"{original.Name} {i + 1}", ElementProperties.Preset(ElementKind.Occluder) with
				{
					Resource = resource,
					OccluderType = settings.Type,
					AutohideScale = settings.AutohideScale
				}, item.Transform.Apply(offset))).ToArray();
				IReadOnlyList<string> created = Array.Empty<string>();
				if (Apply(() =>
				{
					created = Document.ReplaceWithElements(id, elements);
				}))
				{
					SelectMany(created, recordHistory: false);
					ElementVersion++;
					Status = Loc.F("{0} occluders created from the instanced node (Ctrl+Z restores it).", created.Count);
				}
				return created.Count;
			}
		}
		return 0;
	}

	private static Vector4 Shaded(Vector4 color, Vector3 a, Vector3 b, Vector3 c, float alpha)
	{
		Vector3 value = Vector3.Cross(b - a, c - a);
		float num = ((value.LengthSquared() < 1E-12f) ? 0.75f : (0.5f + 0.5f * MathF.Abs(Vector3.Dot(Vector3.Normalize(value), LightDirection))));
		return new Vector4(color.X * num, color.Y * num, color.Z * num, alpha);
	}

	private static Vector4 Dimmed(Vector4 color, float factor)
	{
		Vector4 result = color;
		result.W = color.W * factor;
		return result;
	}

	private static int[] FeatureEdges(Vector3[] vertices, int[] triangles)
	{
		Dictionary<long, (Vector3, int, bool)> dictionary = new Dictionary<long, (Vector3, int, bool)>();
		Dictionary<(int, int, int), int> dictionary2 = new Dictionary<(int, int, int), int>();
		int[] array = new int[vertices.Length];
		for (int i = 0; i < vertices.Length; i++)
		{
			Vector3 vector = vertices[i];
			(int, int, int) key = ((int)MathF.Round(vector.X * 1000f), (int)MathF.Round(vector.Y * 1000f), (int)MathF.Round(vector.Z * 1000f));
			if (!dictionary2.TryGetValue(key, out var value))
			{
				value = (dictionary2[key] = i);
			}
			array[i] = value;
		}
		for (int j = 0; j + 2 < triangles.Length; j += 3)
		{
			Vector3 vector2 = vertices[triangles[j]];
			Vector3 vector3 = vertices[triangles[j + 1]];
			Vector3 value2 = Vector3.Cross(vector2: vertices[triangles[j + 2]] - vector2, vector1: vector3 - vector2);
			if (value2.LengthSquared() < 1E-14f)
			{
				continue;
			}
			value2 = Vector3.Normalize(value2);
			for (int k = 0; k < 3; k++)
			{
				int num2 = array[triangles[j + k]];
				int num3 = array[triangles[j + (k + 1) % 3]];
				if (num2 != num3)
				{
					long key2 = ((num2 < num3) ? (((long)num2 << 32) | (uint)num3) : (((long)num3 << 32) | (uint)num2));
					if (dictionary.TryGetValue(key2, out var value3))
					{
						dictionary[key2] = (value3.Item1, value3.Item2 + 1, value3.Item3 || MathF.Abs(Vector3.Dot(value3.Item1, value2)) < 0.9f);
					}
					else
					{
						dictionary[key2] = (value2, 1, false);
					}
				}
			}
		}
		List<int> list = new List<int>();
		foreach (var (num5, tuple2) in dictionary)
		{
			if (tuple2.Item2 == 1 || tuple2.Item3)
			{
				list.Add((int)(num5 >> 32));
				list.Add((int)(num5 & 0xFFFFFFFFu));
			}
		}
		return list.ToArray();
	}

	private static ShapeMesh Cooked(CollisionMeshData mesh)
	{
		return CookedShapes.GetValue(mesh, (CollisionMeshData m) => new ShapeMesh(m.Vertices, m.Indices, FeatureEdges(m.Vertices, m.Indices)));
	}

	private static ShapeMesh BoxMesh(Vector3 h)
	{
		Vector3[] array = new Vector3[8];
		for (int i = 0; i < 8; i++)
		{
			array[i] = new Vector3(((i & 1) == 0) ? (0f - h.X) : h.X, ((i & 2) == 0) ? (0f - h.Y) : h.Y, ((i & 4) == 0) ? (0f - h.Z) : h.Z);
		}
		int[] triangles = new int[36]
		{
			0, 1, 3, 0, 3, 2, 4, 6, 7, 4,
			7, 5, 0, 4, 5, 0, 5, 1, 2, 3,
			7, 2, 7, 6, 0, 2, 6, 0, 6, 4,
			1, 5, 7, 1, 7, 3
		};
		int[] edges = new int[24]
		{
			0, 1, 2, 3, 4, 5, 6, 7, 0, 2,
			1, 3, 4, 6, 5, 7, 0, 4, 1, 5,
			2, 6, 3, 7
		};
		return new ShapeMesh(array, triangles, edges);
	}

	private static ShapeMesh RoundMesh(float r, float h)
	{
		List<Vector3> list = new List<Vector3>();
		List<int> list2 = new List<int>();
		List<int> list3 = new List<int>();
		List<(float, float)> list4 = new List<(float, float)>();
		for (int i = 0; i <= 5; i++)
		{
			float x = -(float)Math.PI / 2f + (float)i * (float)Math.PI / 2f / 5f;
			list4.Add((0f - h + r * MathF.Sin(x), r * MathF.Cos(x)));
		}
		for (int j = 0; j <= 5; j++)
		{
			float x2 = (float)j * (float)Math.PI / 2f / 5f;
			list4.Add((h + r * MathF.Sin(x2), r * MathF.Cos(x2)));
		}
		foreach (var item3 in list4)
		{
			float item = item3.Item1;
			float item2 = item3.Item2;
			for (int k = 0; k < 16; k++)
			{
				float x3 = (float)k * ((float)Math.PI * 2f) / 16f;
				list.Add(new Vector3(item, item2 * MathF.Cos(x3), item2 * MathF.Sin(x3)));
			}
		}
		for (int l = 0; l + 1 < list4.Count; l++)
		{
			for (int m = 0; m < 16; m++)
			{
				int num = l * 16 + m;
				int num2 = l * 16 + (m + 1) % 16;
				int num3 = (l + 1) * 16 + m;
				int num4 = (l + 1) * 16 + (m + 1) % 16;
				list2.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6] { num, num2, num4, num, num4, num3 }));
			}
		}
		int[] array = new int[2] { 5, 6 };
		foreach (int num5 in array)
		{
			for (int num6 = 0; num6 < 16; num6++)
			{
				list3.Add(num5 * 16 + num6);
				list3.Add(num5 * 16 + (num6 + 1) % 16);
			}
		}
		array = new int[4] { 0, 4, 8, 12 };
		foreach (int num7 in array)
		{
			for (int num8 = 0; num8 + 1 < list4.Count; num8++)
			{
				list3.Add(num8 * 16 + num7);
				list3.Add((num8 + 1) * 16 + num7);
			}
		}
		return new ShapeMesh(list.ToArray(), list2.ToArray(), list3.ToArray());
	}

	private ShapeMesh? ShapeGeometry(CollisionShape shape, ulong cookedSector)
	{
		switch (shape.Kind)
		{
		case CollisionShapeKind.Box:
			return BoxMesh(shape.Size);
		case CollisionShapeKind.Sphere:
			return RoundMesh(shape.Size.X, 0f);
		case CollisionShapeKind.Capsule:
			return RoundMesh(shape.Size.X, shape.Size.Y);
		default:
		{
			CollisionMeshData collisionMeshData = Cooked(cookedSector, shape.MeshHash);
			return ((object)collisionMeshData != null) ? Cooked(collisionMeshData) : null;
		}
		}
	}

	private static void AddShape(List<DebugLine> lines, List<DebugTriangle>? fills, ShapeMesh mesh, Matrix4x4 model, Vector4 lineColor, Vector4 fillColor, float alpha, Vector3 eye)
	{
		Vector3[] array = new Vector3[mesh.Vertices.Length];
		Vector3 value = new Vector3(float.MaxValue);
		Vector3 value2 = new Vector3(float.MinValue);
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = Vector3.Transform(mesh.Vertices[i], model);
			value = Vector3.Min(value, array[i]);
			value2 = Vector3.Max(value2, array[i]);
		}
		for (int j = 0; j + 1 < mesh.Edges.Length; j += 2)
		{
			lines.Add(new DebugLine(Coordinates.GameToView(array[mesh.Edges[j]]), Coordinates.GameToView(array[mesh.Edges[j + 1]]), lineColor));
		}
		if (fills != null && !(alpha <= 0f) && (!(eye.X > value.X - 0.3f) || !(eye.Y > value.Y - 0.3f) || !(eye.Z > value.Z - 0.3f) || !(eye.X < value2.X + 0.3f) || !(eye.Y < value2.Y + 0.3f) || !(eye.Z < value2.Z + 0.3f)))
		{
			for (int k = 0; k + 2 < mesh.Triangles.Length; k += 3)
			{
				Vector3 vector = array[mesh.Triangles[k]];
				Vector3 vector2 = array[mesh.Triangles[k + 1]];
				Vector3 vector3 = array[mesh.Triangles[k + 2]];
				fills.Add(new DebugTriangle(Coordinates.GameToView(vector), Coordinates.GameToView(vector2), Coordinates.GameToView(vector3), Shaded(fillColor, vector, vector2, vector3, alpha)));
			}
		}
	}

	internal static string PresetOf(CollisionShape shape)
	{
		if (shape.Preset.Length <= 0)
		{
			return "World Static";
		}
		return shape.Preset;
	}

	private void AddCollisionActor(List<DebugLine> lines, List<DebugTriangle>? fills, PlacementTransform actor, ImmutableArray<CollisionShape> shapes, ulong cookedSector, Vector4? color, ImmutableArray<int> disabled, float alpha, float lineDim, Vector3 eye, IReadOnlySet<string>? hidden = null)
	{
		Matrix4x4 gameMatrix = actor.GameMatrix;
		for (int i = 0; i < shapes.Length; i++)
		{
			CollisionShape collisionShape = shapes[i];
			if (hidden != null && hidden.Count > 0 && hidden.Contains(PresetOf(collisionShape)))
			{
				continue;
			}
			bool flag = !disabled.IsDefaultOrEmpty && disabled.Contains(i);
			Vector4 vector = (flag ? DisabledCollision : (color ?? CollisionPresets.Color(collisionShape.Preset)));
			Matrix4x4 matrix4x = Matrix4x4.CreateFromQuaternion(collisionShape.Rotation) * Matrix4x4.CreateTranslation(collisionShape.Position) * gameMatrix;
			ShapeMesh shapeMesh = ShapeGeometry(collisionShape, cookedSector);
			if ((object)shapeMesh == null)
			{
				Vector3 vector2 = Vector3.Transform(Vector3.Zero, matrix4x);
				Vector3[] array = new Vector3[3]
				{
					Vector3.UnitX,
					Vector3.UnitY,
					Vector3.UnitZ
				};
				foreach (Vector3 vector3 in array)
				{
					lines.Add(new DebugLine(Coordinates.GameToView(vector2 - vector3 * 0.25f), Coordinates.GameToView(vector2 + vector3 * 0.25f), vector));
				}
			}
			else
			{
				AddShape(lines, fills, shapeMesh, matrix4x, Dimmed(vector, lineDim), vector, flag ? 0f : alpha, eye);
			}
		}
	}

	private static ShapeMesh OccluderShape(MeshAsset mesh)
	{
		return OccluderShapes.GetValue(mesh, (MeshAsset m) =>
		{
			uint lod = m.LodMasks.FirstOrDefault(1u);
			List<Vector3> list = new List<Vector3>();
			List<int> list2 = new List<int>();
			foreach (MeshPart item in m.Parts.Where((MeshPart p) => p.LodMask == lod))
			{
				int count = list.Count;
				MeshVertex[] vertices = item.Vertices;
				foreach (MeshVertex meshVertex in vertices)
				{
					list.Add(Coordinates.ViewToGame(meshVertex.Position));
				}
				uint[] indices = item.Indices;
				foreach (uint num2 in indices)
				{
					list2.Add((int)num2 + count);
				}
			}
			Vector3[] vertices2 = list.ToArray();
			int[] triangles = list2.ToArray();
			return new ShapeMesh(vertices2, triangles, FeatureEdges(vertices2, triangles));
		});
	}

	private static float OccluderSize(ShapeMesh mesh, PlacementTransform instance)
	{
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		Matrix4x4 gameMatrix = instance.GameMatrix;
		Vector3[] vertices = mesh.Vertices;
		for (int i = 0; i < vertices.Length; i++)
		{
			Vector3 value = Vector3.Transform(vertices[i], gameMatrix);
			vector = Vector3.Min(vector, value);
			vector2 = Vector3.Max(vector2, value);
		}
		Vector3 vector3 = vector2 - vector;
		return MathF.Max(vector3.X, MathF.Max(vector3.Y, vector3.Z));
	}

	private void UpdateLayerHover(Vector2? pixel, Vector2 viewport)
	{
		object hoverShape;
		if (pixel.HasValue)
		{
			Vector2 valueOrDefault = pixel.GetValueOrDefault();
			hoverShape = ((Layer == EditLayer.Collision) ? PickCollision(valueOrDefault, viewport) : PickOccluder(valueOrDefault, viewport));
		}
		else
		{
			hoverShape = null;
		}
		string text = (_hoverShape = (string?)hoverShape);
		object hoverLabel;
		if (text != null)
		{
			ScenePlacement scenePlacement = Document.TryGetObject(text);
			hoverLabel = (((object)scenePlacement != null) ? Describe(scenePlacement) : null);
		}
		else
		{
			hoverLabel = null;
		}
		HoverLabel = (string?)hoverLabel;
	}

	private string Describe(ScenePlacement item)
	{
		if (item.IsCollision)
		{
			ImmutableArray<CollisionShape> collisionShapes = item.CollisionShapes;
			string value = (collisionShapes.IsDefaultOrEmpty ? "" : (ShapeText(collisionShapes[0]) + ((collisionShapes.Length > 1) ? Loc.F(" + {0} shape{1}", collisionShapes.Length - 1, (collisionShapes.Length == 2) ? "" : "s") : "")));
			string value2;
			if (collisionShapes.IsDefaultOrEmpty)
			{
				value2 = "";
			}
			else
			{
				value2 = ((collisionShapes[0].Preset.Length > 0) ? collisionShapes[0].Preset : Loc.T("default preset"));
			}
			string value3;
			if (collisionShapes.IsDefaultOrEmpty)
			{
				value3 = "";
			}
			else
			{
				value3 = ((collisionShapes[0].Material.Length > 0) ? collisionShapes[0].Material.Replace(".physmat", "") : Loc.T("default material"));
			}
			return $"{(((object)item.AuthoredCollision != null) ? Loc.T("Project collision") : Loc.T("Game collision"))} · {item.Name}\n{value}\n{value2} · {value3}";
		}
		string value4 = OccluderType(item);
		MeshAsset mesh = OccluderMesh(OccluderMeshHash(item));
		string value5 = (((object)mesh != null) ? $" · {(from i in OccluderInstances(item)
			select OccluderSize(OccluderShape(mesh), i)).DefaultIfEmpty().Max():0.#} m" : "");
		SourcePlacement? original = item.Original;
		int num = (((object)original == null || original.InstanceOffsets.IsDefaultOrEmpty) ? 1 : item.Original.InstanceOffsets.Length);
		return $"{(((object)item.Element != null) ? Loc.T("Project occluder") : Loc.T("Game occluder"))} · {item.Name}\n{value4}{value5}" + ((num > 1) ? Loc.F(" · {0} boxes in one node", num) : "");
	}

	private static string ShapeText(CollisionShape shape)
	{
		return shape.Kind switch
		{
			CollisionShapeKind.Box => Loc.F("Box {0:0.##} × {1:0.##} × {2:0.##} m", shape.Size.X * 2f, shape.Size.Y * 2f, shape.Size.Z * 2f), 
			CollisionShapeKind.Sphere => Loc.F("Sphere Ø {0:0.##} m", shape.Size.X * 2f), 
			CollisionShapeKind.Capsule => Loc.F("Capsule Ø {0:0.##} m × {1:0.##} m", shape.Size.X * 2f, (shape.Size.Y + shape.Size.X) * 2f), 
			CollisionShapeKind.ConvexMesh => Loc.T("Convex mesh"), 
			_ => Loc.T("Triangle mesh"), 
		};
	}

	public void SetVariants(VariantSelection selection)
	{
		if (Variants.SameAs(selection))
		{
			return;
		}
		Variants = selection;
		Settings.AllVariants = selection.All;
		Settings.ShownVariants = selection.Names.Order(StringComparer.OrdinalIgnoreCase).ToList();
		Settings.Save();
		if (_streamer != null && _streamer.SetVariants(selection))
		{
			ulong[] array = _streamedSectors.Where((ulong h) => !_streamer.Sectors.ContainsKey(h)).ToArray();
			foreach (ulong num2 in array)
			{
				Document.Evict(num2);
				_streamedSectors.Remove(num2);
				_bendedBySector.Remove(num2);
			}
			_sceneDirty = true;
			_streamRevision = -1L;
			_nextPlan = 0.0;
		}
	}

	public IReadOnlyList<NearbyVariant> NearbyVariants(float radius = 150f)
	{
		if (_streamer != null)
		{
			return NeighborhoodPolicy.Nearby(_streamer.OffByDefault, Coordinates.ViewToGame(Camera.Eye), radius);
		}
		return Array.Empty<NearbyVariant>();
	}

	public StudioSession(D3DRenderer renderer, StudioSettings settings)
	{
		_renderer = renderer;
		Settings = settings;
		Distance = settings.ViewDistance;
		Variants = VariantSelection.Of(settings.AllVariants, settings.ShownVariants);
		if (App.Arguments.Contains("--no-preflight"))
		{
			Settings.Preflight = false;
		}
		Camera.SetFlying(flying: true);
		Camera.FieldOfView = settings.FieldOfView;
		CameraBookmark bookmark = settings.Camera ?? new CameraBookmark(Loc.T("Start"), -1174f, -1200f, 40f, 0.7f, 0.15f);
		GoTo(bookmark);
		_assets[0uL] = SyntheticMesh.Cube();
		_renderer.SetWorld(_assets);
	}

	private void SetStatus(string status)
	{
		Status = status;
	}

	public async Task OpenGameAsync(string path)
	{
		if (Busy || _shutdown.IsCancellationRequested)
		{
			return;
		}
		StudioSession studioSession = this;
		bool busy = (Indexing = true);
		studioSession.Busy = busy;
		Error = "";
		GameArchiveIndex candidate = null;
		try
		{
			await StopStreamingAsync();
			candidate = new GameArchiveIndex(path, includeExpansion: true);
			await candidate.BuildAsync(new Progress<string>(SetStatus), _shutdown.Token);
			_shutdown.Token.ThrowIfCancellationRequested();
			ArchiveResource archiveResource = candidate.Worlds.SingleOrDefault((ArchiveResource w) => w.Path.EndsWith("\\03_night_city.streamingworld", StringComparison.OrdinalIgnoreCase)) ?? throw new NotSupportedException("The Night City streaming world is absent from this archive profile.");
			StreamingCatalog streamingCatalog = await candidate.LoadWorldCatalogCachedAsync(archiveResource.Hash, new SnapshotCache(Path.Combine(StudioSettings.StateDirectory, "Cache", "Catalog-v1")), new Progress<string>(SetStatus), _shutdown.Token);
			_renderer.MaterialSource = null;
			_renderer.ResetMaterials();
			StopPuppets();
			Index?.Dispose();
			Index = candidate;
			candidate = null;
			Index.Custom = CustomMeshes;
			Index.Decals = CustomDecals;
			Index.Vfx = new VfxLibrarySource(Vfx);
			string text = Path.Combine(StudioSettings.StateDirectory, "Cache");
			Index.SurfaceCache = new SurfaceDiskCache(Path.Combine(text, "Surfaces"), Math.Clamp(DiskCacheBudget(text) / 4, 1073741824L, 6442450944L));
			Index.TextureCache = new TextureDiskCache(Path.Combine(text, "Textures"), Math.Clamp(DiskCacheBudget(text), 4294967296L, 25769803776L));
			_renderer.MaterialSource = DressedMaterials(EditedMaterials(TerrainMaterials(new ArchiveMaterialSource(Index))));
			GameArchiveIndex particleIndex = Index;
			_renderer.ParticleMeshSource = async (ulong hash) => ((object)particleIndex.Find(hash) != null) ? (await particleIndex.ReadMeshConcurrentAsync(hash, default, 67108864L, 268435456L)) : null;
			_effects.Clear();
			_effectPreview = null;
			ResetTerrain();
			ResetNavigation();
			Catalog = streamingCatalog;
			Spatial = new SectorSpatialIndex(streamingCatalog.Descriptors);
			Hold = LoadingHold.Follow;
			_held = ImmutableArray<StreamingDescriptor>.Empty;
			_lastDesired = ImmutableArray<StreamingDescriptor>.Empty;
			StudioSession studioSession2 = this;
			busy = (HoldOutside = false);
			studioSession2.HoldLoading = busy;
			HoldLeftOut = 0;
			Settings.Game = path;
			Settings.Save();
			Indexing = false;
			StartStreaming();
			Status = Loc.F("{0:N0} meshes · {1:N0} streaming sectors", Index.Meshes.Length, Spatial.Count);
			SceneChanged?.Invoke();
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			Error = ex2.Message;
			Status = Loc.T("The installation could not be opened.");
		}
		finally
		{
			candidate?.Dispose();
			StudioSession studioSession3 = this;
			busy = (Indexing = false);
			studioSession3.Busy = busy;
		}
	}

	private static (float Radius, int Sectors) Preset(ViewDistance distance)
	{
		(int, int) tuple = distance switch
		{
			ViewDistance.Near => (40, 2048), 
			ViewDistance.Far => (250, 2048), 
			_ => (120, 2048), 
		};
		return (Radius: tuple.Item1, Sectors: tuple.Item2);
	}

	public void SetViewDistance(ViewDistance distance)
	{
		if (distance != Distance || _streamer == null)
		{
			Distance = distance;
			Settings.ViewDistance = distance;
			Settings.Save();
			if (Index != null && !Busy)
			{
				RestartStreamingAsync();
			}
		}
	}

	private async Task RestartStreamingAsync()
	{
		await StopStreamingAsync();
		StartStreaming();
	}

	private void StartStreaming()
	{
		if (Index != null && Spatial != null && _streamer == null)
		{
			int item = Preset(Distance).Sectors;
			StreamingBudgets streamingBudgets = MachineBudgets(item);
			streamingBudgets = streamingBudgets with
			{
				GpuBytes = streamingBudgets.GpuBytes - _assets[0uL].CpuBytes - 589824,
				CpuBytes = streamingBudgets.CpuBytes - 589824
			};
			string text = Path.Combine(StudioSettings.StateDirectory, "Cache");
			_source = new CachedStreamingSource(Index, Path.Combine(text, "Meshes-v1"), DiskCacheBudget(text), Path.Combine(text, "Sectors-v1"), concurrent: true, Math.Clamp(Environment.ProcessorCount / 3, 2, 8));
			_streamer = new NeighborhoodStreamer(_source, streamingBudgets);
			_streamer.SetVariants(Variants);
			_streamRevision = -1L;
			_nextPlan = 0.0;
		}
	}

	private StreamingBudgets MachineBudgets(int sectors)
	{
		long totalAvailableMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
		long gpuBytes = Math.Clamp((long)(_renderer.DedicatedVideoMemory / 2), 1073741824L, 8589934592L);
		long num = Math.Clamp(totalAvailableMemoryBytes / 5, 3221225472L, 6442450944L);
		if (Distance == ViewDistance.Far)
		{
			num = Math.Min(num + 1073741824, Math.Max(num, totalAvailableMemoryBytes / 4));
		}
		int maximumWorkers = Math.Clamp(Environment.ProcessorCount - 4, 4, 24);
		return new StreamingBudgets(num, gpuBytes, 536870912L, 100663296L, 100663296L, 67108864L, sectors, 2048, maximumWorkers);
	}

	private static long DiskCacheBudget(string folder)
	{
		try
		{
			return Math.Clamp(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace / 100 * 15, 4294967296L, 25769803776L);
		}
		catch (Exception ex) when ((ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException) ? true : false)
		{
			return 4294967296L;
		}
	}

	private Task StopStreamingAsync()
	{
		if (_streamer == null)
		{
			return _streamStop;
		}
		NeighborhoodStreamer streamer = _streamer;
		_streamer = null;
		_source = null;
		InlineArray2<Task> buffer = default;
		buffer[0] = _streamStop;
		buffer[1] = streamer.StopAsync();
		_streamStop = Task.WhenAll(buffer);
		foreach (ulong streamedSector in _streamedSectors)
		{
			Document.Evict(streamedSector);
		}
		_streamedSectors.Clear();
		_assets.Clear();
		_assetErrors.Clear();
		_assets[0uL] = SyntheticMesh.Cube();
		_bendedInAssets.Clear();
		_bending.Clear();
		_meshRevision = -1L;
		_roadMeshes.Clear();
		_roadsDirty = true;
		foreach (TerrainPreview value in _terrainPreviews.Values)
		{
			value.Generation = -1;
			value.Asset = null;
		}
		_terrainPreviews.Clear();
		TerrainSurfaces.Clear();
		SetWorldAssets();
		_sceneDirty = true;
		return _streamStop;
	}

	public void Tick(double now)
	{
		_now = now;
		TrackVelocity(now);
		Stopwatch stopwatch = Stopwatch.StartNew();
		Vector3 vector;
		bool flag3;
		bool num;
		if (_streamer != null && !_shutdown.IsCancellationRequested)
		{
			vector = Coordinates.ViewToGame(Camera.Eye);
			bool flag = !(Vector3.DistanceSquared(vector, _plannedAt) < 36f);
			bool flag2 = Document.Project.Changes.Added != _plannedAdded || Document.Project.Changes.Elements != _plannedElements || _doorVisualsVersion != _plannedDoorVisuals || Document.Project.Changes.Elevators != _plannedElevators;
			flag3 = Hold != LoadingHold.Follow;
			if (!flag3)
			{
				if (!((flag && now >= _nextPlan) | flag2))
				{
					num = now >= _nextPlan + 2.0;
					goto IL_0127;
				}
			}
			else if (!flag2 && !_holdChanged)
			{
				num = now >= _nextPlan + 2.0;
				goto IL_0127;
			}
			goto IL_012c;
		}
		goto IL_0895;
		IL_012c:
		(float Radius, int Sectors) tuple = Preset(Distance);
		float item = tuple.Radius;
		int item2 = tuple.Sectors;
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		ImmutableArray<StreamingDescriptor> immutableArray = _held;
		if (!flag3)
		{
			immutableArray = NeighborhoodPolicy.ChooseRuntime(Spatial, vector, item, item2, _streamer.Sectors.Keys.ToHashSet());
			Vector3 vector2 = _velocity * 1.5f;
			if (vector2.Length() > 300f)
			{
				vector2 = Vector3.Normalize(vector2) * 300f;
			}
			if (_velocity.Length() > 4f && immutableArray.Length < item2)
			{
				immutableArray = immutableArray.Concat(NeighborhoodPolicy.ChooseRuntime(Spatial, vector + vector2, item, item2)).DistinctBy((StreamingDescriptor d) => d.Sector.Hash).Take(item2)
					.ToImmutableArray();
			}
		}
		_lastDesired = immutableArray;
		_holdChanged = false;
		FrameProfile.Record("plan.choose", stopwatch2.Elapsed.TotalMilliseconds);
		ImmutableDictionary<string, AuthoredPlacement> added = Document.Project.Changes.Added;
		_streamer.SetDesired(immutableArray, flag3 ? HoldCentre : vector, added.Values.Select((AuthoredPlacement a) => new ScenePlacement(a.Id, a.Name, a.Mesh, a.Transform, null, Deleted: false, SourceMismatch: false, null)).Concat(DoorElementMeshes()).Concat(ElevatorMeshes())
			.ToArray());
		_plannedAt = vector;
		_plannedAdded = added;
		_plannedElements = Document.Project.Changes.Elements;
		_plannedDoorVisuals = _doorVisualsVersion;
		_plannedElevators = Document.Project.Changes.Elevators;
		_nextPlan = now + 0.25;
		PlanMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
		FrameProfile.Record("plan", PlanMilliseconds);
		goto IL_035a;
		IL_0127:
		if (num)
		{
			goto IL_012c;
		}
		goto IL_035a;
		IL_035a:
		stopwatch.Restart();
		_streamer.Advance();
		AdvanceMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
		FrameProfile.Record("advance", AdvanceMilliseconds);
		RequestDoorSurfaces(now);
		if (_doorRebuildQueue.Count != 0 && now >= _nextDoorRebuild)
		{
			bool restDirty = _restDirty;
			_sceneDirty = true;
			_restDirty = restDirty;
			_nextDoorRebuild = now + 0.1;
		}
		if (now >= _nextPressureCheck)
		{
			_nextPressureCheck = now + 1.0;
			_streamer.MemoryPressure = _evictUnderPressure && SystemMemory.Load() >= 0.88;
		}
		if ((_streamer.Revision != _streamRevision || _bendArrived) && now >= _nextPublish)
		{
			stopwatch.Restart();
			_bendArrived = false;
			int num2 = 0;
			int num3 = 0;
			ulong[] array = _streamedSectors.Where((ulong h) => !_streamer.Sectors.ContainsKey(h)).ToArray();
			foreach (ulong num5 in array)
			{
				if (_attachBudget && num2 >= AttachSectors)
				{
					num3++;
					continue;
				}
				Document.Evict(num5);
				_streamedSectors.Remove(num5);
				num2++;
			}
			int num6 = 0;
			int num7 = 0;
			int num8 = 0;
			ulong key;
			foreach (KeyValuePair<ulong, SectorSnapshot> sector in _streamer.Sectors)
			{
				sector.Deconstruct(out key, out var value);
				ulong num9 = key;
				SectorSnapshot sectorSnapshot = value;
				if (!_streamedSectors.Contains(num9) || !Document.ResidentSectors.ContainsKey(num9))
				{
					if (_attachBudget && num6 > 0 && (num6 >= AttachSectors || num7 >= AttachPlacements))
					{
						num8++;
						continue;
					}
					_streamedSectors.Add(num9);
					Document.Attach(sectorSnapshot, remember: false);
					num6++;
					num7 += sectorSnapshot.Placements.Length;
				}
			}
			_attachWaiting = num8;
			Stopwatch stopwatch3 = Stopwatch.StartNew();
			bool flag4 = _streamer.MeshRevision != _meshRevision;
			bool flag5 = false;
			if (flag4)
			{
				flag5 = !PerfSwitches.On("asset-diff") || now >= _assetsWholeAt + 20.0 || !SyncStreamedAssets();
				if (flag5)
				{
					FrameProfile.Record("att.n.whole", 1.0);
					_assets.Clear();
					_assets[0uL] = SyntheticMesh.Cube();
					_bendedInAssets.Clear();
					_streamedAssets.Clear();
					foreach (KeyValuePair<ulong, MeshAsset> drawableMesh in _streamer.DrawableMeshes)
					{
						drawableMesh.Deconstruct(out key, out var value2);
						ulong num10 = key;
						MeshAsset value3 = value2;
						_assets.Add(num10, value3);
						_streamedAssets.Add(num10);
					}
					_assetsWholeAt = now;
				}
				_meshRevision = _streamer.MeshRevision;
			}
			FrameProfile.Record("att.assets", stopwatch3.Elapsed.TotalMilliseconds);
			stopwatch3.Restart();
			bool flag6 = AddBendedAssets() | AddRoadAssets() | AddDoorSurfaceAssets() | AddTerrainAssets() | AddEditedAssets() | AddDressedAssets();
			FrameProfile.Record("att.bend", stopwatch3.Elapsed.TotalMilliseconds);
			stopwatch3.Restart();
			if ((_worldDelta & flag4) && !flag5 && !flag6)
			{
				SetWorldAssetsDelta();
			}
			else if (flag4 | flag6)
			{
				SetWorldAssets();
			}
			bool restDirty2 = _restDirty;
			_sceneDirty = true;
			_restDirty = restDirty2;
			FrameProfile.Record("att.setworld", stopwatch3.Elapsed.TotalMilliseconds);
			_streamRevision = ((num8 + num3 > 0) ? (-1) : _streamer.Revision);
			_nextPublish = now + ((num8 + num3 > 0) ? 0.03 : 0.2);
			AttachMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
			FrameProfile.Record("attach", AttachMilliseconds);
		}
		if (_streamer.Errors.Count != _assetErrorCount)
		{
			_assetErrors.Clear();
			foreach (var (tuple3, value4) in _streamer.Errors)
			{
				if (tuple3.Item1)
				{
					_assetErrors[tuple3.Item2] = value4;
				}
			}
			_assetErrorCount = _streamer.Errors.Count;
		}
		goto IL_0895;
		IL_0895:
		LineUpPending();
		UpdateHold(now);
		AutoPreflight(now);
		UpdateRoadAssets(now);
		UpdateTerrain(now);
		UpdateNavigation(now);
		UpdateElevators();
		UpdateMeshEdits();
		UpdateMaterialDressing();
		EnsurePopulationVisuals();
		UpdatePuppet(now);
		if (_restStale && now >= _restBuiltAt + 0.5)
		{
			_restStale = false;
			_sceneDirty = true;
		}
		stopwatch.Restart();
		if (PublishInstances())
		{
			PublishMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
			FrameProfile.Record("publish", PublishMilliseconds);
		}
		BuildOverlays();
		AutosaveIfNeeded(now);
	}

	private void TrackVelocity(double now)
	{
		Vector3 vector = Coordinates.ViewToGame(Camera.Eye);
		if (!double.IsNaN(_velocityTime) && now > _velocityTime)
		{
			float num = (float)(now - _velocityTime);
			Vector3 vector2 = vector - _velocityPosition;
			if (vector2.Length() > 60f || num > 0.5f)
			{
				_velocity = Vector3.Zero;
			}
			else
			{
				_velocity = Vector3.Lerp(_velocity, vector2 / num, 1f - MathF.Exp((0f - num) / 0.3f));
			}
		}
		_velocityPosition = vector;
		_velocityTime = now;
	}

	private void SetWorldAssets()
	{
		_renderer.SetWorld(_assets);
		_assetsVersion++;
		_drawableWhole = true;
		_drawableCame.Clear();
		_drawableGone.Clear();
	}

	private void SetWorldAssetsDelta()
	{
		if (_assetsAdded.Count != 0 || _assetsRemoved.Count != 0)
		{
			_renderer.UpdateWorld(_assets, _assetsRemoved, _assetsAdded);
			_assetsVersion++;
			_drawableCame.AddRange(_assetsAdded);
			_drawableGone.AddRange(_assetsRemoved);
		}
	}

	private bool SyncStreamedAssets()
	{
		HashSet<ulong> streamedSpare = _streamedSpare;
		streamedSpare.Clear();
		_assetsAdded.Clear();
		_assetsRemoved.Clear();
		foreach (var (num2, meshAsset2) in _streamer.DrawableMeshes)
		{
			streamedSpare.Add(num2);
			if (_assets.TryGetValue(num2, out MeshAsset value))
			{
				if ((object)value != meshAsset2)
				{
					return false;
				}
			}
			else
			{
				_assets.Add(num2, meshAsset2);
				_assetsAdded.Add(num2);
			}
		}
		foreach (ulong streamedAsset in _streamedAssets)
		{
			if (!streamedSpare.Contains(streamedAsset) && _assets.Remove(streamedAsset))
			{
				_assetsRemoved.Add(streamedAsset);
			}
		}
		_streamedSpare = _streamedAssets;
		_streamedAssets = streamedSpare;
		return true;
	}

	private static ulong? SectorOf(string? id)
	{
		if (id == null || id.Length <= 19 || id[0] != 's' || id[1] != ':' || !ulong.TryParse(id.AsSpan(2, 16), NumberStyles.HexNumber, null, out var result))
		{
			return null;
		}
		return result;
	}

	private bool PublishInstances()
	{
		if (!_sceneDirty && _publishedRevision == Document.Revision && _previews == null && !_previewWasActive)
		{
			return false;
		}
		_previewWasActive = _previews != null;
		long allocatedBytesForCurrentThread = GC.GetAllocatedBytesForCurrentThread();
		bool flag = _sceneDirty || _publishedRevision != Document.Revision;
		ImmutableDictionary<string, PlacementEdit> edits = Document.Project.Changes.Modified;
		ulong key;
		string key2;
		PlacementEdit value;
		HashSet<(ulong, string)> fresh;
		if (flag)
		{
			if (_assetsVersion != _publishedAssetsVersion)
			{
				HashSet<ulong> hashSet;
				HashSet<ulong> hashSet3;
				if (_drawableWhole)
				{
					HashSet<ulong> drawable = _assets.Keys.ToHashSet();
					hashSet = _publishedDrawable.Where((ulong h) => !drawable.Contains(h)).ToHashSet();
					HashSet<ulong> hashSet2 = new HashSet<ulong>();
					foreach (ulong item2 in hashSet)
					{
						key = item2;
						hashSet2.Add(key);
					}
					hashSet3 = hashSet2;
					hashSet3.UnionWith(drawable.Where((ulong h) => !_publishedDrawable.Contains(h)));
					_publishedDrawable = drawable;
				}
				else
				{
					hashSet = new HashSet<ulong>();
					hashSet3 = new HashSet<ulong>();
					foreach (ulong item3 in _drawableGone)
					{
						if (!_assets.ContainsKey(item3) && _publishedDrawable.Remove(item3))
						{
							hashSet.Add(item3);
							hashSet3.Add(item3);
						}
					}
					foreach (ulong item4 in _drawableCame)
					{
						if (_assets.ContainsKey(item4) && _publishedDrawable.Add(item4))
						{
							hashSet3.Add(item4);
						}
					}
				}
				_drawableWhole = false;
				_drawableCame.Clear();
				_drawableGone.Clear();
				if (hashSet.Count != 0)
				{
					foreach (SectorRender value9 in _sectorRender.Values)
					{
						foreach (ulong item5 in hashSet)
						{
							value9.Groups.Remove(item5);
						}
					}
				}
				long drawableVersion = _drawableVersion;
				_publishedAssetsVersion = _assetsVersion;
				if (hashSet3.Count != 0)
				{
					_drawableVersion++;
					foreach (SectorRender value10 in _sectorRender.Values)
					{
						if (value10.DrawnVersion != drawableVersion)
						{
							continue;
						}
						bool flag2 = false;
						foreach (ulong key6 in value10.ByMesh.Keys)
						{
							if (hashSet3.Contains(key6))
							{
								flag2 = true;
								break;
							}
						}
						if (!flag2)
						{
							value10.DrawnVersion = _drawableVersion;
						}
					}
				}
			}
			HashSet<ulong> hashSet4 = new HashSet<ulong>();
			hashSet4.UnionWith(_terrainDirtySectors);
			_terrainDirtySectors.Clear();
			if (edits != _publishedEdits)
			{
				IReadOnlyDictionary<string, PlacementEdit> readOnlyDictionary = _publishedEdits as IReadOnlyDictionary<string, PlacementEdit>;
				foreach (KeyValuePair<string, PlacementEdit> item6 in edits)
				{
					item6.Deconstruct(out key2, out value);
					string text = key2;
					PlacementEdit placementEdit = value;
					if (readOnlyDictionary != null && readOnlyDictionary.TryGetValue(text, out var value2))
					{
						if ((object)value2 == placementEdit)
						{
							continue;
						}
						if (value2.Deleted == placementEdit.Deleted)
						{
							SourcePlacement sourcePlacement = Document.PlacementOf(text);
							if ((object)sourcePlacement != null && (object)sourcePlacement.Marker == null)
							{
								continue;
							}
						}
					}
					hashSet4.Add(placementEdit.Source.Sector.Hash);
				}
				if (readOnlyDictionary != null)
				{
					foreach (KeyValuePair<string, PlacementEdit> item7 in readOnlyDictionary)
					{
						item7.Deconstruct(out key2, out value);
						string key3 = key2;
						PlacementEdit placementEdit2 = value;
						if (!edits.ContainsKey(key3))
						{
							hashSet4.Add(placementEdit2.Source.Sector.Hash);
						}
					}
				}
			}
			if (!_renderedSelection.SetEquals(_selectionSet))
			{
				foreach (string item8 in _renderedSelection.Concat(_selectionSet))
				{
					ulong? num = SectorOf(item8);
					if (num.HasValue)
					{
						ulong valueOrDefault = num.GetValueOrDefault();
						hashSet4.Add(valueOrDefault);
					}
				}
				_renderedSelection = _selectionSet.ToHashSet();
			}
			IReadOnlySet<string> hiddenNow = HiddenIds;
			if (hiddenNow != _publishedHidden)
			{
				foreach (string item9 in hiddenNow)
				{
					if (!_publishedHidden.Contains(item9))
					{
						ulong? num = SectorOf(item9);
						if (num.HasValue)
						{
							ulong valueOrDefault2 = num.GetValueOrDefault();
							hashSet4.Add(valueOrDefault2);
						}
					}
				}
				foreach (string item10 in _publishedHidden)
				{
					if (!hiddenNow.Contains(item10))
					{
						ulong? num = SectorOf(item10);
						if (num.HasValue)
						{
							ulong valueOrDefault3 = num.GetValueOrDefault();
							hashSet4.Add(valueOrDefault3);
						}
					}
				}
				_publishedHidden = hiddenNow;
			}
			if (_publishedPlaceholders != _showPlaceholders)
			{
				_sectorRender.Clear();
			}
			if (_doorSurfacesBuilt != _doorSurfacesVersion)
			{
				fresh = _doorSurfacesFresh;
				KeyValuePair<ulong, SectorRender>[] array = _sectorRender.Where((KeyValuePair<ulong, SectorRender> e) => Affected(e.Value)).ToArray();
				foreach (KeyValuePair<ulong, SectorRender> keyValuePair in array)
				{
					keyValuePair.Deconstruct(out key, out var _);
					ulong num3 = key;
					if (_doorRebuildNarrow)
					{
						_doorRebuildQueue.Add(num3);
					}
					else
					{
						_sectorRender.Remove(num3);
					}
				}
				fresh.Clear();
				_doorSurfacesBuilt = _doorSurfacesVersion;
			}
			ulong[] array2;
			if (_doorRebuildQueue.Count != 0)
			{
				int num4 = 0;
				array2 = _doorRebuildQueue.ToArray();
				foreach (ulong num5 in array2)
				{
					_doorRebuildQueue.Remove(num5);
					if (_sectorRender.Remove(num5) && ++num4 >= 3)
					{
						break;
					}
				}
			}
			array2 = _sectorRender.Keys.Where((ulong h) => !Document.ResidentSectors.ContainsKey(h)).ToArray();
			foreach (ulong key4 in array2)
			{
				_sectorRender.Remove(key4);
			}
			Stopwatch stopwatch = Stopwatch.StartNew();
			List<(ulong Hash, SectorSnapshot Sector)> toBuild = new List<(ulong, SectorSnapshot)>();
			foreach (KeyValuePair<ulong, SectorSnapshot> residentSector in Document.ResidentSectors)
			{
				residentSector.Deconstruct(out key, out var value4);
				ulong num6 = key;
				SectorSnapshot sectorSnapshot = value4;
				if (!_sectorRender.TryGetValue(num6, out SectorRender value5) || (object)value5.Sector != sectorSnapshot || hashSet4.Contains(num6))
				{
					toBuild.Add((num6, sectorSnapshot));
				}
			}
			SectorRender[] built = new SectorRender[toBuild.Count];
			UiParallel.For(toBuild.Count, (int i) =>
			{
				built[i] = BuildSector(toBuild[i].Sector, edits, hiddenNow, _sectorRender.GetValueOrDefault(toBuild[i].Hash));
			});
			for (int num7 = 0; num7 < built.Length; num7++)
			{
				_sectorRender[toBuild[num7].Hash] = built[num7];
			}
			FrameProfile.Record("pub.build", stopwatch.Elapsed.TotalMilliseconds);
			if (toBuild.Count != 0)
			{
				FrameProfile.Record("pub.n.sectors", toBuild.Count);
			}
			if (hashSet4.Count != 0)
			{
				FrameProfile.Record("pub.n.dirty", hashSet4.Count);
			}
			_publishedEdits = edits;
			_publishedPlaceholders = _showPlaceholders;
		}
		List<RenderGroupSet> publishSpare = _publishSpare;
		publishSpare.Clear();
		HashSet<string> isolated = _isolated;
		int num8 = 0;
		int num9 = 0;
		int num10 = 0;
		if (isolated == null)
		{
			foreach (SectorRender value11 in _sectorRender.Values)
			{
				if (value11.DrawnVersion != _drawableVersion)
				{
					List<RenderGroup> list = new List<RenderGroup>(value11.ByMesh.Count);
					foreach (KeyValuePair<ulong, RenderPlacement[]> item11 in value11.ByMesh)
					{
						item11.Deconstruct(out key, out var value6);
						ulong key5 = key;
						RenderPlacement[] items = value6;
						if (_assets.ContainsKey(key5))
						{
							if (!value11.Groups.TryGetValue(key5, out RenderGroup value7))
							{
								value7 = (value11.Groups[key5] = new RenderGroup(items));
								num9++;
							}
							list.Add(value7);
						}
					}
					value11.Drawn = list.ToArray();
					value11.DrawnVersion = _drawableVersion;
					value11.Set = null;
					num8++;
				}
				bool flag3 = _showPlaceholders && value11.Placeholders.Length != 0;
				if (value11.Set == null || value11.SetPlaceholders != flag3)
				{
					num10++;
					RenderGroup[] groups;
					if (!flag3)
					{
						groups = value11.Drawn;
					}
					else
					{
						RenderGroup[] drawn = value11.Drawn;
						int num2 = 0;
						RenderGroup[] array3 = new RenderGroup[1 + drawn.Length];
						ReadOnlySpan<RenderGroup> readOnlySpan = new ReadOnlySpan<RenderGroup>(drawn);
						readOnlySpan.CopyTo(new Span<RenderGroup>(array3).Slice(num2, readOnlySpan.Length));
						num2 += readOnlySpan.Length;
						int num11 = num2;
						SectorRender value3 = value11;
						array3[num11] = value3.PlaceholderGroup ?? (value3.PlaceholderGroup = new RenderGroup(value11.Placeholders));
						groups = array3;
					}
					value11.Set = new RenderGroupSet(groups);
					value11.SetPlaceholders = flag3;
				}
				publishSpare.Add(value11.Set);
			}
		}
		bool flag4 = _restGroup == null || (flag && (!_restThrottle || _restDirty || Document.Project.Changes != _restChanges || _now >= _restBuiltAt + 0.5));
		if (flag && !flag4)
		{
			_restStale = true;
		}
		if (flag4)
		{
			_restDirty = false;
			_restStale = false;
			_restBuiltAt = _now;
			_restChanges = Document.Project.Changes;
			FrameProfile.Record("pub.n.rest", 1.0);
			List<RenderPlacement> list2 = new List<RenderPlacement>();
			if (isolated != null)
			{
				foreach (string item12 in isolated)
				{
					if (!edits.ContainsKey(item12) && !_selectionSet.Contains(item12) && IsShown(item12))
					{
						SourcePlacement sourcePlacement2 = Document.TryGetObject(item12)?.Original;
						if ((object)sourcePlacement2 != null && !sourcePlacement2.OccluderNode && ((object)sourcePlacement2.Marker == null || !sourcePlacement2.EntityParts.IsDefaultOrEmpty))
						{
							AddInstance(list2, item12, sourcePlacement2.Mesh, sourcePlacement2.Transform, selected: false, sourcePlacement2.InstanceOffsets, sourcePlacement2.EntityParts);
						}
					}
				}
			}
			foreach (KeyValuePair<string, PlacementEdit> item13 in edits)
			{
				item13.Deconstruct(out key2, out value);
				string text2 = key2;
				PlacementEdit placementEdit3 = value;
				if (!placementEdit3.Deleted && !_selectionSet.Contains(text2) && IsShown(text2) && Document.ResidentSectors.ContainsKey(placementEdit3.Source.Sector.Hash))
				{
					SourcePlacement sourcePlacement3 = Document.PlacementOf(text2);
					if ((object)sourcePlacement3 != null && !sourcePlacement3.OccluderNode && ((object)sourcePlacement3.Marker == null || !sourcePlacement3.EntityParts.IsDefaultOrEmpty))
					{
						AddInstance(list2, text2, sourcePlacement3.Mesh, placementEdit3.Transform ?? sourcePlacement3.Transform, selected: false, sourcePlacement3.InstanceOffsets, sourcePlacement3.EntityParts);
					}
				}
			}
			foreach (AuthoredPlacement value12 in Document.Project.Changes.Added.Values)
			{
				if (!_selectionSet.Contains(value12.Id) && IsShown(value12.Id))
				{
					AddInstance(list2, value12.Id, value12.Mesh, value12.Transform, selected: false);
				}
			}
			foreach (AuthoredElement value13 in Document.Project.Changes.Elements.Values)
			{
				ElementKind kind = value13.Properties.Kind;
				bool flag5 = (((uint)(kind - 5) <= 1u || kind == ElementKind.NpcSpawner) ? true : false);
				if (flag5 && !_selectionSet.Contains(value13.Id) && IsShown(value13.Id))
				{
					ImmutableArray<EntityPart> immutableArray = ElementParts(value13);
					if (!immutableArray.IsDefaultOrEmpty)
					{
						string id = value13.Id;
						PlacementTransform transform = value13.Transform;
						ImmutableArray<EntityPart> parts = immutableArray;
						AddInstance(list2, id, null, transform, selected: false, default, parts);
					}
				}
			}
			_restGroup = new RenderGroup(list2.ToArray());
			_restSet = new RenderGroupSet(new RenderGroup[1] { _restGroup });
		}
		publishSpare.Add(_restSet);
		List<RenderPlacement> list3 = new List<RenderPlacement>();
		foreach (ScenePlacement item14 in CachedSelection())
		{
			if (item14.Deleted || !IsShown(item14.Id))
			{
				continue;
			}
			SourcePlacement? original = item14.Original;
			if ((object)original != null && original.OccluderNode)
			{
				continue;
			}
			bool num12;
			if ((object)item14.Original != null)
			{
				if ((object)item14.Original.Marker != null)
				{
					num12 = !item14.Original.EntityParts.IsDefaultOrEmpty;
					goto IL_10b5;
				}
			}
			else if ((object)item14.Element != null)
			{
				num12 = !ElementParts(item14.Element).IsDefaultOrEmpty;
				goto IL_10b5;
			}
			goto IL_10ba;
			IL_10ba:
			string id2 = item14.Id;
			MeshReference? mesh = item14.Mesh;
			PlacementTransform transform2 = ((_previews != null && _previews.TryGetValue(item14.Id, out var value8)) ? value8 : item14.Transform);
			bool selected = item14.Id != MeshEditId;
			ImmutableArray<PlacementTransform> offsets = item14.Original?.InstanceOffsets ?? default(ImmutableArray<PlacementTransform>);
			SourcePlacement? original2 = item14.Original;
			ImmutableArray<EntityPart> parts2;
			if ((object)original2 == null)
			{
				AuthoredElement element = item14.Element;
				parts2 = (((object)element != null) ? ElementParts(element) : default(ImmutableArray<EntityPart>));
			}
			else
			{
				parts2 = original2.EntityParts;
			}
			AddInstance(list3, id2, mesh, transform2, selected, offsets, parts2);
			continue;
			IL_10b5:
			if (!num12)
			{
				continue;
			}
			goto IL_10ba;
		}
		AddRoadInstances(list3);
		AddElevatorInstances(list3);
		publishSpare.Add(new RenderGroupSet(new RenderGroup[1]
		{
			new RenderGroup(list3.ToArray())
		}));
		if (num8 != 0)
		{
			FrameProfile.Record("pub.n.redrawn", num8);
		}
		if (num9 != 0)
		{
			FrameProfile.Record("pub.n.groups", num9);
		}
		if (num10 != 0)
		{
			FrameProfile.Record("pub.n.sets", num10);
		}
		Stopwatch stopwatch2 = Stopwatch.StartNew();
		_renderer.SetWorldSets(publishSpare);
		PublishDecals(flag);
		FrameProfile.Record("pub.groups", stopwatch2.Elapsed.TotalMilliseconds);
		FrameProfile.Record("pub.mb", (double)(GC.GetAllocatedBytesForCurrentThread() - allocatedBytesForCurrentThread) / 1048576.0);
		_publishSpare = _published;
		_published = publishSpare;
		if (flag)
		{
			_gridDirty = true;
		}
		_sceneDirty = false;
		_publishedRevision = Document.Revision;
		if (flag)
		{
			SceneRevision++;
			SceneChanged?.Invoke();
		}
		return true;
		bool Affected(SectorRender entry)
		{
			bool flag6 = false;
			MarkerEntry[] markers = entry.Markers;
			foreach (MarkerEntry markerEntry in markers)
			{
				if (markerEntry.Marker.Kind == "Door")
				{
					flag6 = true;
					break;
				}
			}
			if (!flag6 || !_doorRebuildNarrow)
			{
				return flag6;
			}
			foreach (var item15 in fresh)
			{
				ulong item = item15.Item1;
				if (entry.ByMesh.ContainsKey(item))
				{
					return true;
				}
			}
			return false;
		}
	}

	private static ulong BendedKey(string id)
	{
		ulong num = 14695981039346656037uL;
		foreach (char c in id)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num | 0x8000000000000000uL;
	}

	private bool AddBendedAssets()
	{
		bool result = false;
		ulong[] array = _bendedBySector.Keys.Where((ulong k) => !_streamer.Sectors.ContainsKey(k)).ToArray();
		foreach (ulong key in array)
		{
			_bendedBySector.Remove(key);
		}
		HashSet<string> live = new HashSet<string>(StringComparer.Ordinal);
		foreach (var (key2, sectorSnapshot2) in _streamer.Sectors)
		{
			if (!_bendedBySector.TryGetValue(key2, out SourcePlacement[] value))
			{
				value = (_bendedBySector[key2] = sectorSnapshot2.Placements.Where((SourcePlacement p) => !p.Deformation.IsDefaultOrEmpty && (object)p.Mesh != null).ToArray());
			}
			SourcePlacement[] array3 = value;
			foreach (SourcePlacement sourcePlacement in array3)
			{
				if (!_assets.TryGetValue(sourcePlacement.Mesh.Hash, out MeshAsset value2))
				{
					continue;
				}
				live.Add(sourcePlacement.Id);
				ulong num3 = BendedKey(sourcePlacement.Id);
				_renderer.AliasSurface(num3, sourcePlacement.Mesh.Hash);
				if (_bended.TryGetValue(sourcePlacement.Id, out (string, MeshAsset) value3) && value3.Item1 == value2.SourceHash)
				{
					if (_bendedInAssets.Add(sourcePlacement.Id))
					{
						_assets[num3] = value3.Item2;
						result = true;
					}
					continue;
				}
				if (_bending.TryGetValue(sourcePlacement.Id, out (string, Task<MeshAsset>) value4) && value4.Item1 == value2.SourceHash)
				{
					if (value4.Item2.IsCompleted)
					{
						_bending.Remove(sourcePlacement.Id);
						MeshAsset result2 = value4.Item2.Result;
						if ((object)result2 != null)
						{
							_bended[sourcePlacement.Id] = (value2.SourceHash, result2);
							_assets[num3] = result2;
							_bendedInAssets.Add(sourcePlacement.Id);
							result = true;
						}
					}
					continue;
				}
				ImmutableArray<Matrix4x4> frames = sourcePlacement.Deformation;
				string name = sourcePlacement.Name;
				MeshAsset source = value2;
				_bending[sourcePlacement.Id] = (value2.SourceHash, Task.Run(() =>
				{
					try
					{
						return CableBending.IsCable(source.ResourcePath) ? CableBending.Deform(source, frames, name) : RoadBending.Deform(source, frames, name, RoadBending.AxisOf(source.ResourcePath));
					}
					catch (Exception ex) when ((ex is ArgumentException || ex is InvalidDataException) ? true : false)
					{
						return (MeshAsset)null;
					}
					finally
					{
						_bendArrived = true;
					}
				}));
			}
		}
		string[] array4 = _bended.Keys.Where((string k) => !live.Contains(k)).ToArray();
		foreach (string key3 in array4)
		{
			_bended.Remove(key3);
		}
		array4 = _bending.Keys.Where((string k) => !live.Contains(k)).ToArray();
		foreach (string key4 in array4)
		{
			_bending.Remove(key4);
		}
		array4 = _bendedInAssets.Where((string k) => !live.Contains(k)).ToArray();
		foreach (string text in array4)
		{
			_bendedInAssets.Remove(text);
			_assets.Remove(BendedKey(text));
			result = true;
		}
		return result;
	}

	private SectorRender BuildSector(SectorSnapshot sector, IReadOnlyDictionary<string, PlacementEdit> edits, IReadOnlySet<string> hidden, SectorRender? previous = null)
	{
		SectorRender sectorRender = BuildSector(sector, edits, hidden);
		if (previous == null)
		{
			return sectorRender;
		}
		KeyValuePair<ulong, RenderPlacement[]>[] array = sectorRender.ByMesh.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			var (key, array3) = array[i];
			if (previous.ByMesh.TryGetValue(key, out RenderPlacement[] value) && previous.Groups.TryGetValue(key, out RenderGroup value2) && value2.Items == value && ((ReadOnlySpan<RenderPlacement>)array3.AsSpan()).SequenceEqual((ReadOnlySpan<RenderPlacement>)value))
			{
				sectorRender.ByMesh[key] = value;
				sectorRender.Groups[key] = value2;
			}
		}
		RenderGroup placeholderGroup = previous.PlaceholderGroup;
		if (placeholderGroup != null && ((ReadOnlySpan<RenderPlacement>)sectorRender.Placeholders.AsSpan()).SequenceEqual((ReadOnlySpan<RenderPlacement>)previous.Placeholders))
		{
			sectorRender.Placeholders = previous.Placeholders;
			sectorRender.PlaceholderGroup = placeholderGroup;
		}
		RenderDecalGroup decals = previous.Decals;
		if (decals != null)
		{
			RenderDecalGroup decals2 = sectorRender.Decals;
			if (decals2 != null && ((ReadOnlySpan<RenderDecal>)decals2.Items.AsSpan()).SequenceEqual((ReadOnlySpan<RenderDecal>)decals.Items))
			{
				sectorRender.Decals = decals;
			}
		}
		return sectorRender;
	}

	private SectorRender BuildSector(SectorSnapshot sector, IReadOnlyDictionary<string, PlacementEdit> edits, IReadOnlySet<string> hidden)
	{
		Dictionary<ulong, List<RenderPlacement>> dictionary = new Dictionary<ulong, List<RenderPlacement>>();
		List<RenderPlacement> list = new List<RenderPlacement>();
		List<MarkerEntry> list2 = new List<MarkerEntry>();
		List<RenderDecal> list3 = null;
		HashSet<TerrainCell> hashSet = null;
		TerrainSculptor terrain = Terrain;
		foreach (SourcePlacement placement in sector.Placements)
		{
			if (hidden.Count != 0 && hidden.Contains(placement.Id))
			{
				continue;
			}
			DebugMarker marker = placement.Marker;
			if ((object)marker != null)
			{
				PlacementTransform placementTransform = placement.Transform;
				if (edits.TryGetValue(placement.Id, out PlacementEdit value))
				{
					if (value.Deleted)
					{
						continue;
					}
					placementTransform = value.Transform ?? placementTransform;
				}
				string id = placement.Id;
				Vector3 position = Coordinates.GameToView(placementTransform.Position);
				bool canEdit = placement.CanEdit;
				ElementProperties? element = placement.Element;
				Quaternion rotation = placementTransform.Rotation;
				ElementProperties? element2 = placement.Element;
				list2.Add(new MarkerEntry(id, position, marker, canEdit, element, rotation, ((object)element2 != null && element2.Kind == ElementKind.Zone) ? placementTransform.Scale : default(Vector3)));
				DecalInfo decal = placement.Decal;
				if ((object)decal != null && !_selectionSet.Contains(placement.Id))
				{
					(list3 ?? (list3 = new List<RenderDecal>())).Add(GameDecal(placement, decal, placementTransform, selected: false));
				}
				if (placement.EntityParts.IsDefaultOrEmpty)
				{
					continue;
				}
			}
			if (edits.ContainsKey(placement.Id) || _selectionSet.Contains(placement.Id) || placement.OccluderNode)
			{
				continue;
			}
			if (!placement.EntityParts.IsDefaultOrEmpty)
			{
				ulong typeKey = TypeKey(placement.Source.NodeType);
				bool flag = placement.Entity?.IsDoor ?? false;
				foreach (EntityPart entityPart in placement.EntityParts)
				{
					ulong num = (flag ? DoorPartKey(entityPart.Mesh) : entityPart.Mesh.Hash);
					if (!dictionary.TryGetValue(num, out var value2))
					{
						value2 = (dictionary[num] = new List<RenderPlacement>());
					}
					value2.Add(new RenderPlacement(placement.Id, num, placement.Transform.Apply(entityPart.Local).ViewMatrix, Selected: false, Placeholder: false, 0f, entityPart.Mesh.Appearance, typeKey, placement.MaxStreamingDistance));
				}
				continue;
			}
			PlacementTransform placementTransform2 = placement.Transform;
			if (placement.Source.NodeType == "worldFoliageNode")
			{
				TerrainCell terrainCell = TerrainCell.At(new Vector2(placementTransform2.Position.X, placementTransform2.Position.Y));
				(hashSet ?? (hashSet = new HashSet<TerrainCell>())).Add(terrainCell);
				if (terrain?.Effective(terrainCell) != null)
				{
					TerrainFollow.Follow? follow = terrain.OnEditedGround(placementTransform2.Position, 2.5f, 1f);
					if (follow.HasValue)
					{
						TerrainFollow.Follow valueOrDefault = follow.GetValueOrDefault();
						if (valueOrDefault.Gone)
						{
							continue;
						}
						placementTransform2 = placementTransform2 with
						{
							Position = placementTransform2.Position + new Vector3(0f, 0f, valueOrDefault.Delta)
						};
					}
				}
			}
			if ((object)placement.Mesh != null)
			{
				ulong num2 = (placement.Deformation.IsDefaultOrEmpty ? placement.Mesh.Hash : BendedKey(placement.Id));
				if (!dictionary.TryGetValue(num2, out var value3))
				{
					value3 = (dictionary[num2] = new List<RenderPlacement>());
				}
				ulong typeKey2 = TypeKey(placement.Source.NodeType);
				bool flag2 = placement.Source.NodeType == "worldRoadProxyMeshNode";
				if (placement.InstanceOffsets.IsDefaultOrEmpty)
				{
					value3.Add(new RenderPlacement(placement.Id, num2, placementTransform2.ViewMatrix, Selected: false, Placeholder: false, flag2 ? 0f : placement.NearHideDistance, placement.Mesh.Appearance, typeKey2, placement.MaxStreamingDistance, flag2 || placement.Source.NodeType == "worldTerrainMeshNode", NodeFamilies.IsProxy(placement.Source.NodeType)));
				}
				else
				{
					foreach (PlacementTransform instanceOffset in placement.InstanceOffsets)
					{
						value3.Add(new RenderPlacement(placement.Id, num2, placement.Transform.Apply(instanceOffset).ViewMatrix, Selected: false, Placeholder: false, 0f, placement.Mesh.Appearance, typeKey2, placement.MaxStreamingDistance));
					}
				}
			}
			if ((object)placement.Mesh == null || !_assets.ContainsKey(placement.Mesh.Hash))
			{
				list.Add(Placeholder(placement.Id, placement.Transform, selected: false));
			}
		}
		return new SectorRender
		{
			Sector = sector,
			ByMesh = dictionary.ToDictionary((KeyValuePair<ulong, List<RenderPlacement>> e) => e.Key, (KeyValuePair<ulong, List<RenderPlacement>> e) => e.Value.ToArray()),
			Placeholders = list.ToArray(),
			Markers = list2.ToArray(),
			FoliageCells = hashSet,
			Decals = ((list3 == null) ? null : new RenderDecalGroup(list3.ToArray()))
		};
	}

	internal ulong MeshKeyFor(string id, MeshReference mesh)
	{
		if (!_dressedKeys.TryGetValue(id, out var value) || !_assets.ContainsKey(value))
		{
			if (!_editedKeys.TryGetValue(id, out var value2) || !_assets.ContainsKey(value2))
			{
				if (!_bended.ContainsKey(id) && !_bending.ContainsKey(id))
				{
					return mesh.Hash;
				}
				return BendedKey(id);
			}
			return value2;
		}
		return value;
	}

	private void AddInstance(List<RenderPlacement> instances, string id, MeshReference? mesh, PlacementTransform transform, bool selected, ImmutableArray<PlacementTransform> offsets = default(ImmutableArray<PlacementTransform>), ImmutableArray<EntityPart> parts = default(ImmutableArray<EntityPart>))
	{
		if (selected && Untinted(id))
		{
			selected = false;
		}
		if (!parts.IsDefaultOrEmpty)
		{
			foreach (EntityPart item in parts)
			{
				ulong num = DoorPartKey(item.Mesh);
				if (_assets.ContainsKey(num))
				{
					instances.Add(new RenderPlacement(id, num, transform.Apply(item.Local).ViewMatrix, selected, Placeholder: false, 0f, item.Mesh.Appearance, 0uL));
				}
			}
		}
		else if ((object)mesh != null && _assets.ContainsKey(MeshKeyFor(id, mesh)))
		{
			if (offsets.IsDefaultOrEmpty)
			{
				instances.Add(new RenderPlacement(id, MeshKeyFor(id, mesh), transform.ViewMatrix, selected, Placeholder: false, 0f, mesh.Appearance, 0uL, 0f, Ground: false, NodeFamilies.IsProxy(Document.TryGetObject(id)?.Original?.Source.NodeType)));
				return;
			}
			foreach (PlacementTransform item2 in offsets)
			{
				instances.Add(new RenderPlacement(id, MeshKeyFor(id, mesh), transform.Apply(item2).ViewMatrix, selected, Placeholder: false, 0f, mesh.Appearance, 0uL));
			}
		}
		else if (_showPlaceholders || (selected && (object)mesh != null))
		{
			instances.Add(Placeholder(id, transform, selected));
		}
	}

	private static ulong TypeKey(string t)
	{
		ulong num;
		if (t != null)
		{
			int length = t.Length;
			if (length <= 22)
			{
				if (length != 16)
				{
					if (length != 19)
					{
						if (length == 22)
						{
							char c = t[5];
							if (c != 'A')
							{
								if (c != 'I' || !(t == "worldInstancedMeshNode"))
								{
									goto IL_012d;
								}
								num = 3393736uL;
							}
							else
							{
								if (!(t == "worldAdvertisementNode"))
								{
									goto IL_012d;
								}
								num = 15782460uL;
							}
							goto IL_014a;
						}
					}
					else
					{
						char c = t[5];
						if (c != 'S')
						{
							if (c == 'W' && t == "worldWaterPatchNode")
							{
								num = 7255295uL;
								goto IL_014a;
							}
						}
						else if (t == "worldStaticMeshNode")
						{
							goto IL_00f7;
						}
					}
				}
				else if (t == "worldFoliageNode")
				{
					num = 4633660uL;
					goto IL_014a;
				}
			}
			else if (length != 25)
			{
				if (length != 28)
				{
					if (length == 34 && t == "worldInstancedDestructibleMeshNode")
					{
						goto IL_0109;
					}
				}
				else if (t == "worldPhysicalDestructionNode")
				{
					goto IL_0109;
				}
			}
			else if (t == "worldCookedStaticMeshNode")
			{
				goto IL_00f7;
			}
		}
		goto IL_012d;
		IL_012d:
		num = (ulong)((!t.Contains("Proxy")) ? 13138130 : 9211020);
		goto IL_014a;
		IL_014a:
		return 0x100000000L | num;
		IL_00f7:
		num = 5934320uL;
		goto IL_014a;
		IL_0109:
		num = 15764531uL;
		goto IL_014a;
	}

	private static RenderPlacement Placeholder(string id, PlacementTransform transform, bool selected)
	{
		return new RenderPlacement(id, 0uL, Matrix4x4.CreateScale(0.25f) * Matrix4x4.CreateTranslation(Coordinates.GameToView(transform.Position)), selected, Placeholder: true, 0f, null, 0uL);
	}

	public void GoTo(CameraBookmark bookmark)
	{
		Camera.Yaw = bookmark.Yaw;
		Camera.Pitch = bookmark.Pitch;
		Camera.SetEye(Coordinates.GameToView(new Vector3(bookmark.X, bookmark.Y, bookmark.Z)));
		_nextPlan = 0.0;
	}

	public CameraBookmark CurrentView(string name)
	{
		Vector3 vector = Coordinates.ViewToGame(Camera.Eye);
		return new CameraBookmark(name, vector.X, vector.Y, vector.Z, Camera.Yaw, Camera.Pitch);
	}

	public void FrameSelection()
	{
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator != null)
		{
			if (SelectedElevatorFloor >= 0)
			{
				GoToElevatorFloor(SelectedElevatorFloor);
			}
			else
			{
				FrameElevator(selectedElevator);
			}
			return;
		}
		ScenePlacement selected = Selected;
		if ((object)selected != null)
		{
			Bounds3? bounds = EntityBounds(selected, Preview ?? selected.Transform);
			if (bounds.HasValue)
			{
				Bounds3 valueOrDefault = bounds.GetValueOrDefault();
				Camera.Frame(valueOrDefault);
				goto IL_0133;
			}
		}
		if ((object)selected?.Mesh != null && _assets.TryGetValue(MeshKeyFor(selected.Id, selected.Mesh), out MeshAsset value))
		{
			Camera.Frame((Preview ?? selected.Transform).TransformBounds(value.Bounds));
		}
		else if ((object)selected != null)
		{
			Vector3 vector = Coordinates.GameToView(selected.Transform.Position);
			Camera.Frame(new Bounds3(vector - new Vector3(2f), vector + new Vector3(2f)));
		}
		goto IL_0133;
		IL_0133:
		_nextPlan = 0.0;
	}

	internal Bounds3? EntityBounds(ScenePlacement item, PlacementTransform transform)
	{
		ImmutableArray<EntityPart> immutableArray = item.Original?.EntityParts ?? default(ImmutableArray<EntityPart>);
		if (immutableArray.IsDefaultOrEmpty)
		{
			return null;
		}
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		foreach (EntityPart item2 in immutableArray)
		{
			if (_assets.TryGetValue(item2.Mesh.Hash, out MeshAsset value))
			{
				Bounds3 bounds = transform.Apply(item2.Local).TransformBounds(value.Bounds);
				vector = Vector3.Min(vector, bounds.Min);
				vector2 = Vector3.Max(vector2, bounds.Max);
			}
		}
		if (!float.IsFinite(vector.X))
		{
			return null;
		}
		return new Bounds3(vector, vector2);
	}

	public bool IsSelected(string id)
	{
		return _selectionSet.Contains(id);
	}

	public void Select(string? id, bool recordHistory = true)
	{
		if (TryPopulationLink(id))
		{
			return;
		}
		bool num;
		if (id != null)
		{
			if (_selection.Count != 1)
			{
				goto IL_003d;
			}
			num = SelectedId == id;
		}
		else
		{
			num = _selection.Count == 0;
		}
		if (num)
		{
			return;
		}
		goto IL_003d;
		IL_003d:
		_selection.Clear();
		_selectionSet.Clear();
		if (id != null)
		{
			_selection.Add(id);
			_selectionSet.Add(id);
		}
		SelectionChanged(id, recordHistory);
	}

	public void SelectMany(IEnumerable<string> ids, bool recordHistory = true)
	{
		string[] array = ids.Where((string id) => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();
		if (!_selection.SequenceEqual(array))
		{
			_selection.Clear();
			_selectionSet.Clear();
			string[] array2 = array;
			foreach (string item in array2)
			{
				_selectionSet.Add(item);
				_selection.Add(item);
			}
			SelectionChanged(_selection.LastOrDefault(), recordHistory);
		}
	}

	public void ToggleSelect(string id)
	{
		if (_selectionSet.Remove(id))
		{
			_selection.Remove(id);
		}
		else
		{
			_selectionSet.Add(id);
			_selection.Add(id);
		}
		SelectionChanged(_selection.LastOrDefault());
	}

	private void SelectionChanged(string? primary, bool recordHistory = true, bool syncDocument = true)
	{
		if (syncDocument)
		{
			Document.Select(_selection, recordHistory);
		}
		SelectedId = primary;
		_previews = null;
		_sceneDirty = true;
		SelectionVersion++;
		if (primary != null && SelectedLane != null)
		{
			SelectLane(null);
		}
		if (primary != null && SelectedElevatorId != null)
		{
			SelectedElevatorId = null;
			SelectedElevatorFloor = -1;
			_elevatorPreview = null;
			ElevatorVersion++;
		}
	}

	public IReadOnlyList<ScenePlacement> SelectedObjects()
	{
		if (_selection.Count == 0)
		{
			return Array.Empty<ScenePlacement>();
		}
		if (_selection.Count == 1)
		{
			ScenePlacement selected = Selected;
			if ((object)selected == null)
			{
				return Array.Empty<ScenePlacement>();
			}
			return new _003C_003Ez__ReadOnlySingleElementList<ScenePlacement>(selected);
		}
		return _selection.Select(Document.TryGetObject).OfType<ScenePlacement>().ToArray();
	}

	private Dictionary<string, PlacementTransform> Propagate(PlacementTransform primary)
	{
		Dictionary<string, PlacementTransform> dictionary = new Dictionary<string, PlacementTransform>();
		ScenePlacement selected = Selected;
		if ((object)selected == null)
		{
			return dictionary;
		}
		dictionary[selected.Id] = primary;
		if (IsLocked(selected.Id))
		{
			dictionary.Clear();
			Status = LockedMessage(selected.Id);
			return dictionary;
		}
		if (_selection.Count == 1)
		{
			return dictionary;
		}
		Matrix4x4.Invert(selected.Transform.ViewMatrix, out var result);
		Matrix4x4 matrix4x = result * primary.ViewMatrix;
		Vector3 vector = new Vector3(primary.Scale.X / selected.Transform.Scale.X, primary.Scale.Y / selected.Transform.Scale.Y, primary.Scale.Z / selected.Transform.Scale.Z);
		foreach (ScenePlacement item in SelectedObjects())
		{
			if (!(item.Id == selected.Id) && item.CanEdit && !item.Deleted && !IsLocked(item.Id))
			{
				try
				{
					dictionary[item.Id] = PlacementTransform.FromViewMatrix(item.Transform.ViewMatrix * matrix4x);
				}
				catch (InvalidDataException)
				{
					dictionary[item.Id] = item.Transform with
					{
						Scale = item.Transform.Scale * vector
					};
				}
			}
		}
		return dictionary;
	}

	public void PreviewTransform(PlacementTransform transform)
	{
		try
		{
			_previews = Propagate(transform.Validated());
		}
		catch (InvalidDataException ex)
		{
			Error = ex.Message;
		}
	}

	public void CommitPreview()
	{
		Dictionary<string, PlacementTransform> previews = _previews;
		if (previews != null && previews.Count > 0)
		{
			Apply(() =>
			{
				Document.TransformMany(previews);
			});
		}
		_previews = null;
		_sceneDirty = true;
	}

	public void CancelPreview()
	{
		_previews = null;
		_sceneDirty = true;
	}

	public void SetTransform(PlacementTransform transform)
	{
		if (SelectedId == null)
		{
			return;
		}
		_previews = null;
		try
		{
			Dictionary<string, PlacementTransform> all = Propagate(transform.Validated());
			Apply(() =>
			{
				Document.TransformMany(all);
			});
		}
		catch (InvalidDataException ex)
		{
			Error = ex.Message;
		}
	}

	public void DeleteSelected()
	{
		if ((object)SelectedElevator != null)
		{
			DeleteSelectedElevator();
			return;
		}
		string[] targets = (from o in EditableSelection(Loc.T("removed"))
			select o.Id).ToArray();
		if (targets.Length != 0 && Apply(() =>
		{
			Document.DeleteMany(targets);
		}))
		{
			Select(null, recordHistory: false);
		}
	}

	public void DuplicateSelected()
	{
		if ((object)SelectedElevator != null)
		{
			DuplicateSelectedElevator();
			return;
		}
		string[] targets = (from o in SelectedObjects()
			where o.CanEdit && !o.Deleted
			select o.Id).ToArray();
		IReadOnlyList<string> created = Array.Empty<string>();
		if (targets.Length != 0 && Apply(() =>
		{
			created = Document.DuplicateMany(targets);
		}))
		{
			SelectMany(created, recordHistory: false);
		}
	}

	public void ResetSelected()
	{
		Dictionary<string, PlacementTransform> targets = EditableSelection(Loc.T("reset")).ToDictionary((ScenePlacement o) => o.Id, (ScenePlacement o) => o.Original?.Transform ?? (PlacementTransform.Identity with
		{
			Position = o.Transform.Position
		}));
		if (targets.Count != 0)
		{
			Apply(() =>
			{
				Document.TransformMany(targets);
			});
		}
	}

	public void DropSelectedToGround()
	{
		if ((object)SelectedElevator != null)
		{
			SnapElevatorToGround();
			return;
		}
		Dictionary<string, PlacementTransform> moves = new Dictionary<string, PlacementTransform>();
		foreach (ScenePlacement item in from o in EditableSelection(Loc.T("dropped"))
			where (object)o.Mesh != null
			select o)
		{
			if (_assets.TryGetValue(item.Mesh.Hash, out MeshAsset value))
			{
				Bounds3 bounds = item.Transform.TransformBounds(value.Bounds);
				Vector3 origin = new Vector3(bounds.Center.X, bounds.Min.Y + 0.05f, bounds.Center.Z);
				float? num = Grid.Raycast(new Ray3(origin, -Vector3.UnitY), 500f, item.Id);
				if (num.HasValue)
				{
					float valueOrDefault = num.GetValueOrDefault();
					float z = valueOrDefault - 0.05f;
					moves[item.Id] = item.Transform with
					{
						Position = item.Transform.Position - new Vector3(0f, 0f, z)
					};
				}
			}
		}
		if (moves.Count == 0)
		{
			Status = Loc.T("No surface found below the selection.");
			return;
		}
		Apply(() =>
		{
			Document.TransformMany(moves);
		});
		Status = ((moves.Count == 1) ? Loc.T("Dropped to the ground.") : Loc.F("Dropped {0} objects to the ground.", moves.Count));
	}

	public void Undo()
	{
		Document.Undo();
		RestoreHistorySelection();
	}

	public void Redo()
	{
		Document.Redo();
		RestoreHistorySelection();
	}

	private void RestoreHistorySelection()
	{
		_selection.Clear();
		_selectionSet.Clear();
		foreach (string item in Document.Selection)
		{
			_selection.Add(item);
			_selectionSet.Add(item);
		}
		SelectionChanged(_selection.LastOrDefault(), recordHistory: true, syncDocument: false);
		_elevatorPreview = null;
		ElevatorVersion++;
	}

	public void AddMesh(ArchiveResource resource, Vector3 gamePosition, bool lineUp = false)
	{
		PlacementTransform transform = PlacementTransform.Identity with
		{
			Position = gamePosition
		};
		string text = null;
		bool flag = false;
		if (lineUp && Settings.AlignPlaced)
		{
			if (!_assets.ContainsKey(resource.Hash))
			{
				flag = true;
			}
			else
			{
				(PlacementTransform, string)? tuple = LinedUp(resource.Hash, transform);
				if (tuple.HasValue)
				{
					(transform, text) = tuple.GetValueOrDefault();
				}
			}
		}
		string id = null;
		if (Apply(() =>
		{
			id = Document.Add(new MeshReference(resource.Hash, resource.Path), transform, CustomMeshes.ByHash(resource.Hash)?.Name);
		}))
		{
			Select(id, recordHistory: false);
			_nextPlan = 0.0;
			Status = ((text != null && text.Length > 0) ? Loc.F("Added {0}, lined up with {1} (hold Alt to place freely).", Path.GetFileName(resource.Path), text) : Loc.F("Added {0}; its geometry streams in like the rest of the world.", Path.GetFileName(resource.Path)));
			_lineUpPending = (flag ? new (string, ulong, double)?((id, resource.Hash, _now + 15.0)) : (((string, ulong, double)?)null));
		}
	}

	private bool Apply(Action action)
	{
		try
		{
			action();
			Error = "";
			_sceneDirty = true;
			return true;
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is InvalidDataException) ? true : false)
		{
			Error = ex.Message;
			return false;
		}
	}

	public string? Pick(Vector2 pixel, Vector2 viewport, bool additive = false, bool decals = false)
	{
		if (Layer == EditLayer.Navigation)
		{
			SelectNavZone(PickNavZone(pixel, viewport));
			return SelectedNavZoneId;
		}
		EditLayer layer = Layer;
		if ((uint)(layer - 4) <= 1u)
		{
			string text = ((Layer == EditLayer.Zone) ? PickZone(pixel, viewport) : PickInterior(pixel, viewport));
			if (SelectedRoadId != null)
			{
				SelectRoad(null);
			}
			if (additive)
			{
				if (text != null)
				{
					ToggleSelect(text);
				}
			}
			else
			{
				Select(text);
			}
			return text;
		}
		if (Layer != EditLayer.Scene)
		{
			string text2 = ((Layer == EditLayer.Collision) ? PickCollision(pixel, viewport) : (PickOccluder(pixel, viewport) ?? HitTest(pixel, viewport)));
			if (SelectedRoadId != null)
			{
				SelectRoad(null);
			}
			if (additive)
			{
				if (text2 != null)
				{
					ToggleSelect(text2);
				}
			}
			else
			{
				Select(text2);
			}
			return text2;
		}
		if (PopulationMode)
		{
			string text3 = IconAt(pixel)?.Id;
			if (SelectedRoadId != null)
			{
				SelectRoad(null);
			}
			if (SelectedElevatorId != null)
			{
				SelectElevator(null);
			}
			if ((object)PopulationLinking != null || !additive)
			{
				Select(text3);
			}
			else if (text3 != null)
			{
				ToggleSelect(text3);
			}
			return text3;
		}
		string text4 = IconAt(pixel)?.Id ?? (decals ? DecalAt(pixel, viewport) : null) ?? HitTest(pixel, viewport, decals);
		string text5 = RoadIdOf(text4);
		if (text5 != null)
		{
			SelectRoad(text5);
			return text4;
		}
		if (SelectedRoadId != null)
		{
			SelectRoad(null);
		}
		if (!additive)
		{
			(string, int)? tuple = ElevatorFloorAt(pixel, viewport);
			(string, int)? tuple2;
			if (tuple.HasValue)
			{
				(string, int) valueOrDefault = tuple.GetValueOrDefault();
				tuple2 = (valueOrDefault.Item1, valueOrDefault.Item2);
			}
			else
			{
				string text6 = ElevatorIdOf(text4);
				tuple2 = ((text6 != null) ? new (string, int)?((text6, ElevatorFloorOf(text4))) : (((string, int)?)null));
			}
			(string, int)? tuple3 = tuple2;
			if (tuple3.HasValue)
			{
				(string, int) valueOrDefault2 = tuple3.GetValueOrDefault();
				SelectElevator(valueOrDefault2.Item1, valueOrDefault2.Item2);
				return text4;
			}
		}
		if (SelectedElevatorId != null && !additive)
		{
			SelectElevator(null);
		}
		if (additive)
		{
			if (text4 != null)
			{
				ToggleSelect(text4);
			}
		}
		else
		{
			Select(text4);
		}
		return text4;
	}

	public IEnumerable<(string Id, string Mesh, float Distance)> HitAll(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (!renderedWorldCamera.HasValue)
		{
			yield break;
		}
		CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
		Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
		List<(string, string, float)> list = new List<(string, string, float)>();
		foreach (DrawnPlacement drawnPlacement in _renderer.DrawnPlacements)
		{
			if (_assets.TryGetValue(drawnPlacement.MeshHash, out MeshAsset value) && !(value.SourceHash != drawnPlacement.MeshFingerprint))
			{
				float? num = ScenePicking.Intersect(ray, value, drawnPlacement.RelativeModel, drawnPlacement.LodMask, PickFronts);
				if (num.HasValue)
				{
					float valueOrDefault2 = num.GetValueOrDefault();
					list.Add((drawnPlacement.Id, value.ResourcePath, valueOrDefault2));
				}
			}
		}
		foreach (var item in list.OrderBy(((string, string, float) h) => h.Item3))
		{
			yield return item;
		}
	}

	public string? HitTest(Vector2 pixel, Vector2 viewport, bool lights = false)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			IReadOnlySet<string> locked = LockedIds;
			return NearestDrawn(ray, valueOrDefault, (DrawnPlacement item) => locked.Count == 0 || !locked.Contains(item.Id), lights)?.Item.Id;
		}
		return null;
	}

	internal (DrawnPlacement Item, float Distance)? NearestDrawn(Ray3 ray, CameraFrame frame, Func<DrawnPlacement, bool>? accept = null, bool lights = false)
	{
		bool through = !lights && _renderer.Shading == SceneShading.Material;
		Stopwatch stopwatch = Stopwatch.StartNew();
		int visibleCount = _renderer.VisibleCount;
		_pickBoxes.Clear();
		for (int i = 0; i < visibleCount; i++)
		{
			InstanceBounds instanceBounds = _renderer.VisibleBounds(i);
			if (instanceBounds.Extents == Vector3.Zero && instanceBounds.Center == Vector3.Zero)
			{
				_pickBoxes.Add((i, 0f));
				continue;
			}
			float? num = ScenePicking.Enter(ray, instanceBounds.Center - frame.Origin, instanceBounds.Extents);
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				_pickBoxes.Add((i, valueOrDefault));
			}
		}
		FrameProfile.Record("pick.boxes", stopwatch.Elapsed.TotalMilliseconds);
		stopwatch.Restart();
		int exact = 0;
		bool fronts = PickFronts;
		(int, float)? tuple = ScenePicking.Nearest(_pickBoxes, (int index) =>
		{
			DrawnPlacement? drawnPlacement2 = _renderer.VisibleAt(index);
			if (drawnPlacement2.HasValue)
			{
				DrawnPlacement valueOrDefault5 = drawnPlacement2.GetValueOrDefault();
				if (accept == null || accept(valueOrDefault5))
				{
					if (through && LightGradient.IsMesh(valueOrDefault5.MeshHash))
					{
						return (float?)null;
					}
					if (!_assets.TryGetValue(valueOrDefault5.MeshHash, out MeshAsset value) || value.SourceHash != valueOrDefault5.MeshFingerprint)
					{
						return (float?)null;
					}
					exact++;
					return ScenePicking.Intersect(ray, value, valueOrDefault5.RelativeModel, valueOrDefault5.LodMask, fronts);
				}
			}
			return (float?)null;
		});
		FrameProfile.Record("pick.exact", stopwatch.Elapsed.TotalMilliseconds);
		FrameProfile.Record("pick.tests", exact);
		if (tuple.HasValue)
		{
			(int, float) valueOrDefault2 = tuple.GetValueOrDefault();
			if (_renderer.DrawDistance > 0f && valueOrDefault2.Item2 > _renderer.DrawDistance)
			{
				return null;
			}
		}
		if (tuple.HasValue)
		{
			(int, float) valueOrDefault3 = tuple.GetValueOrDefault();
			DrawnPlacement? drawnPlacement = _renderer.VisibleAt(valueOrDefault3.Item1);
			if (drawnPlacement.HasValue)
			{
				DrawnPlacement valueOrDefault4 = drawnPlacement.GetValueOrDefault();
				return (valueOrDefault4, valueOrDefault3.Item2);
			}
		}
		return null;
	}

	public Vector3 PlacementPoint(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Ray3 ray2 = new Ray3(ray.Origin + valueOrDefault.Origin, ray.Direction);
			float maximum = ((_renderer.DrawDistance > 0f) ? MathF.Min(400f, _renderer.DrawDistance) : 400f);
			float? num = Grid.Raycast(ray2, maximum, null, null, PickFronts);
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				return Coordinates.ViewToGame(ray2.Origin + ray2.Direction * valueOrDefault2);
			}
		}
		return Coordinates.ViewToGame(Camera.Eye + Camera.Forward * 8f);
	}

	public void NewProject()
	{
		TryAutosave();
		SectorSnapshot[] array = Document.ResidentSectors.Values.ToArray();
		Document = new EditorDocument(ProjectData.Create(Loc.T("Untitled world")));
		SectorSnapshot[] array2 = array;
		foreach (SectorSnapshot sector in array2)
		{
			Document.Attach(sector, remember: false);
		}
		ProjectPath = null;
		Select(null, recordHistory: false);
		_sceneDirty = true;
		Error = "";
		ResetNavigationProject();
		Status = Loc.T("New world project. Edits are stored separately from the game files.");
	}

	public void SaveProject(string path)
	{
		string rebasedFile = _rebasedFile;
		if (rebasedFile != null && string.Equals(Path.GetFullPath(path), rebasedFile, StringComparison.OrdinalIgnoreCase) && File.Exists(rebasedFile))
		{
			string text = Path.Combine(Path.GetDirectoryName(rebasedFile), Path.GetFileNameWithoutExtension(rebasedFile) + ".before-game-update" + Path.GetExtension(rebasedFile));
			if (!File.Exists(text))
			{
				File.Copy(rebasedFile, text);
			}
			_rebasedFile = null;
		}
		ProjectStorage.WriteAtomic(path, Document.Project);
		Document.MarkSaved();
		ProjectPath = Path.GetFullPath(path);
		Settings.RememberProject(ProjectPath, Document.Project.Name);
		Status = Loc.F("Project saved: {0}", Path.GetFileName(path));
	}

	public async Task OpenProjectAsync(string path)
	{
		if (Busy)
		{
			return;
		}
		Busy = true;
		Error = "";
		try
		{
			ProjectData project = await Task.Run(() => ProjectStorage.Read(path));
			await ShowProjectAsync(project, Path.GetFullPath(path));
			Settings.RememberProject(ProjectPath, project.Name);
			Status = Loc.F("Project opened: {0}", Path.GetFileName(path));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			Error = ex2.Message;
		}
		finally
		{
			Busy = false;
		}
	}

	public ProjectRebase.Result? TakeRebased()
	{
		ProjectRebase.Result? rebased = Rebased;
		Rebased = null;
		return rebased;
	}

	public async Task<bool> OpenProjectDataAsync(ProjectData project, string status)
	{
		if (Busy)
		{
			return false;
		}
		Busy = true;
		Error = "";
		try
		{
			await ShowProjectAsync(project, null);
			Status = status;
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (Exception ex2)
		{
			Error = ex2.Message;
			return false;
		}
		finally
		{
			Busy = false;
		}
	}

	private async Task ShowProjectAsync(ProjectData project, string? path)
	{
		if (Index == null && (project.Sources.Count != 0 || project.Changes.Added.Count != 0))
		{
			throw new InvalidOperationException("Open the game's archives before reopening this world project.");
		}
		TryAutosave();
		List<SectorSnapshot> restored = new List<SectorSnapshot>();
		Dictionary<ulong, SectorSnapshot?> installed = new Dictionary<ulong, SectorSnapshot>();
		foreach (ResourceIdentity source in project.Sources.Values)
		{
			if (Document.ResidentSectors.TryGetValue(source.Hash, out SectorSnapshot value))
			{
				installed[source.Hash] = value;
				continue;
			}
			Status = Loc.F("Restoring sector {0}", source.Path);
			try
			{
				SectorSnapshot sectorSnapshot = await Index.LoadSectorAsync(source.Hash, _shutdown.Token, 268435456L);
				restored.Add(sectorSnapshot);
				installed[source.Hash] = sectorSnapshot;
			}
			catch (FileNotFoundException)
			{
				installed[source.Hash] = null;
			}
		}
		ProjectData saved = project;
		Rebased = null;
		_rebasedFile = null;
		if (ProjectRebase.Outdated(project, (ulong h) => installed.GetValueOrDefault(h)?.Resource).Count != 0)
		{
			Status = Loc.T("Moving the project's edits to the installed version of the game…");
			SnapshotBaselines baselines = await Task.Run(() => new SnapshotBaselines(Path.Combine(StudioSettings.StateDirectory, "Cache", "Sectors-v1")));
			ProjectRebase.Result result = await Task.Run(() => ProjectRebase.Rebase(saved, (ulong h) => installed.GetValueOrDefault(h), baselines.Find));
			project = result.Project;
			Rebased = result;
			_rebasedFile = path;
		}
		EditorDocument editorDocument = BuildDocument(project);
		foreach (SectorSnapshot item in restored)
		{
			editorDocument.Attach(item);
		}
		editorDocument.MarkSaved(saved);
		ReplaceDocument(editorDocument, path);
		Vector3[] array = project.Changes.Added.Values.Select((AuthoredPlacement a) => a.Transform.Position).Concat(project.Changes.Modified.Values.Select((PlacementEdit m) => m.Transform?.Position).OfType<Vector3>()).ToArray();
		if (array.Length != 0)
		{
			Vector3 p = array.Aggregate(Vector3.Zero, (Vector3 a, Vector3 b) => a + b) / array.Length;
			Camera.Frame(new Bounds3(Coordinates.GameToView(p) - new Vector3(20f), Coordinates.GameToView(p) + new Vector3(20f)));
		}
	}

	public EditorDocument BuildDocument(ProjectData project)
	{
		EditorDocument editorDocument = new EditorDocument(project);
		foreach (SectorSnapshot value in Document.ResidentSectors.Values)
		{
			editorDocument.Attach(value, remember: false);
		}
		return editorDocument;
	}

	public void ReplaceDocument(EditorDocument document, string? path)
	{
		Document = document;
		ProjectPath = path;
		Select(null, recordHistory: false);
		_sceneDirty = true;
		_nextPlan = 0.0;
		_previews = null;
		_elevatorPreview = null;
		ElevatorVersion++;
		ResetNavigationProject();
		_streamRevision = -1L;
	}

	public async Task RestoreSourcesAsync(IEnumerable<ulong> hashes)
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			return;
		}
		EditorDocument document = Document;
		ulong[] array = (from h in hashes.Distinct()
			where !document.ResidentSectors.ContainsKey(h)
			select h).ToArray();
		foreach (ulong hash in array)
		{
			try
			{
				SectorSnapshot sector = await index.LoadSectorAsync(hash, _shutdown.Token, 268435456L);
				if (document == Document && !document.ResidentSectors.ContainsKey(hash))
				{
					document.Attach(sector);
					_sceneDirty = true;
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is InvalidDataException || ex2 is KeyNotFoundException || ex2 is InvalidOperationException) ? true : false)
			{
				Error = Loc.F("A sector of the project could not be loaded: {0}", ex2.Message);
			}
		}
	}

	private void AutosaveIfNeeded(double now)
	{
		string autosaveFailure = _autosaveFailure;
		if (autosaveFailure != null)
		{
			_autosaveFailure = null;
			Error = Loc.F("Autosave failed: {0}", autosaveFailure);
		}
		if (now - _lastAutosave < 30.0 || Busy)
		{
			return;
		}
		Task autosaving = _autosaving;
		if (autosaving != null && !autosaving.IsCompleted)
		{
			return;
		}
		_lastAutosave = now;
		if (!Document.IsDirty)
		{
			return;
		}
		ProjectData project = Document.Project;
		string path = Path.Combine(RecoveryDirectory, $"{project.Id:N}.ncwe.json");
		_autosaving = Task.Run(() =>
		{
			try
			{
				ProjectStorage.WriteAtomic(path, project);
			}
			catch (Exception ex)
			{
				_autosaveFailure = ex.Message;
			}
		});
	}

	public void TryAutosave()
	{
		if (!Document.IsDirty)
		{
			return;
		}
		Task autosaving = _autosaving;
		if (autosaving != null && !autosaving.IsCompleted)
		{
			return;
		}
		try
		{
			ProjectStorage.WriteAtomic(Path.Combine(RecoveryDirectory, $"{Document.Project.Id:N}.ncwe.json"), Document.Project);
		}
		catch (Exception ex)
		{
			Error = Loc.F("Autosave failed: {0}", ex.Message);
		}
	}

	public void CancelExport()
	{
		_exportCancel?.Cancel();
	}

	private IProgress<string> ExportStatus()
	{
		return new Progress<string>((string message) =>
		{
			if (Busy)
			{
				SetStatus(message);
			}
		});
	}

	public async Task<ExportResult?> ExportAsync(string folder, IProgress<ExportProgress>? stages = null, ExportTracker? tracker = null)
	{
		if (Busy || Index == null)
		{
			Error = Loc.T("Open the game and wait for the current operation to finish.");
			return null;
		}
		if (!HasWorldChanges && CustomSoundCount > 0)
		{
			Error = Loc.T("This project only has custom sounds: Open77 plays them, so they are exported with File ▸ Export for Open77 (an ArchiveXL mod cannot carry new sounds).");
			return null;
		}
		int collision = 0;
		try
		{
			collision = Document.DeleteOrphanCollision();
			if (collision > 0)
			{
				_sceneDirty = true;
			}
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is InvalidDataException) ? true : false)
		{
			Error = ex.Message;
		}
		Busy = true;
		Error = "";
		LastExportCancelled = false;
		using CancellationTokenSource cancel = (_exportCancel = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token));
		try
		{
			if (tracker == null)
			{
				tracker = ModExporter.Plan(Document.Project, Index, stages, ExportStatus());
			}
			ExportResult exportResult = await ModExporter.ExportAsync(Document.Project, Index, folder, null, cancel.Token, tracker);
			LastExportDirectory = exportResult.Directory;
			int customSoundCount = CustomSoundCount;
			string text = ((collision > 0) ? Loc.F(" · the collision of deleted meshes was added ({0} actor{1}, Ctrl+Z to undo)", collision, (collision == 1) ? "" : "s") : "");
			string text2 = ((customSoundCount > 0) ? Loc.F(" · {0} custom sound{1} Open77-only (not in this mod)", customSoundCount, (customSoundCount == 1) ? Loc.T(" is") : Loc.T("s are")) : "");
			StudioSession studioSession = this;
			List<string> list = new List<string>();
			list.AddRange(from n in new string[2] { text, text2 }
				where n.Length > 0
				select n.TrimStart(new char[2] { ' ', '·' }));
			studioSession.LastExportNotes = new _003C_003Ez__ReadOnlyList<string>(list);
			Status = Loc.F("Exported {0} moves, {1} deletions and {2} additions to {3}{4}{5}", exportResult.Manifest.Transformed, exportResult.Manifest.Deleted, exportResult.Manifest.Added, exportResult.Directory, text, text2);
			return exportResult;
		}
		catch (OperationCanceledException)
		{
			LastExportCancelled = true;
			if (!_shutdown.IsCancellationRequested)
			{
				Status = Loc.T("Export cancelled");
			}
			return null;
		}
		catch (Exception ex3)
		{
			Error = ex3.Message;
			Status = Loc.T("Export failed");
			return null;
		}
		finally
		{
			_exportCancel = null;
			Busy = false;
		}
	}

	public async Task<ExportResult?> ExportLibraryEffectsAsync(IReadOnlyCollection<string> ids, string folder, string name)
	{
		if (Busy || Index == null)
		{
			Error = Loc.T("Open the game and wait for the current operation to finish.");
			return null;
		}
		if (ids.Count == 0)
		{
			Error = Loc.T("Choose at least one effect.");
			return null;
		}
		Busy = true;
		Error = "";
		using CancellationTokenSource cancel = (_exportCancel = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token));
		try
		{
			Guid id = new Guid(MD5.HashData(Encoding.UTF8.GetBytes("ncwe-vfx-package/" + name)));
			ExportResult exportResult = await ModExporter.ExportAsync(ProjectData.Create(name) with
			{
				Id = id
			}, Index, folder, ExportStatus(), cancel.Token, null, ids);
			LastExportDirectory = exportResult.Directory;
			Status = Loc.F("Exported {0} effects to {1}", ids.Count, exportResult.Directory);
			return exportResult;
		}
		catch (OperationCanceledException)
		{
			if (!_shutdown.IsCancellationRequested)
			{
				Status = Loc.T("Export cancelled");
			}
			return null;
		}
		catch (Exception ex2)
		{
			Error = ex2.Message;
			Status = Loc.T("Export failed");
			return null;
		}
		finally
		{
			_exportCancel = null;
			Busy = false;
		}
	}

	public async Task<Open77ResourceReport?> ExportOpen77Async(string resourceFolder, IProgress<ExportProgress>? stages = null)
	{
		if (!Open77ResourceExporter.IsResourceName(Path.GetFileName(Path.GetFullPath(resourceFolder).TrimEnd(Path.DirectorySeparatorChar))))
		{
			Error = Loc.F("Open77 resource folders are named in lowercase letters, digits, _ or - (the folder name is the resource name): \"{0}\".", Path.GetFileName(resourceFolder));
			return null;
		}
		Open77SoundSet sounds;
		try
		{
			sounds = SoundsForOpen77();
		}
		catch (InvalidDataException ex)
		{
			Error = ex.Message;
			Status = Loc.T("Open77 export failed");
			return null;
		}
		string staging = Path.Combine(StudioSettings.StateDirectory, "Open77Exports");
		ExportResult export = null;
		bool flag = HasWorldChanges || sounds.IsEmpty;
		ExportTracker tracker = ((flag && Index != null) ? ModExporter.Plan(Document.Project, Index, stages, ExportStatus()) : new ExportTracker(stages, ExportStatus()));
		tracker.Append("open77", "Packaging the Open77 resource", 1.5);
		if (flag)
		{
			ExportResult exportResult = await ExportAsync(staging, stages, tracker);
			if ((object)exportResult == null)
			{
				return null;
			}
			export = exportResult;
		}
		try
		{
			tracker.Begin("open77", 0, Path.GetFileName(resourceFolder));
			Open77ResourceReport open77ResourceReport = await Task.Run(() => ((object)export != null) ? Open77ResourceExporter.Write(export, resourceFolder, sounds) : Open77ResourceExporter.WriteSoundsOnly(resourceFolder, sounds, Document.Project.Name, Document.Project.Id));
			tracker.Next();
			Settings.Open77Resources[Document.Project.Id.ToString("N")] = open77ResourceReport.ResourceDirectory;
			Settings.Save();
			Status = (((object)export == null) ? Loc.F("Open77 resource {0} {1}: {2} custom sound{3}, nothing to preload. Restart the server (new scripts need it).", open77ResourceReport.ResourceName, open77ResourceReport.Version, open77ResourceReport.Sounds, (open77ResourceReport.Sounds == 1) ? "" : "s") : Loc.F("Open77 resource {0} {1}: {2} ({3:N0} bytes){4}. Restart the server, then launch the game from the launcher.", open77ResourceReport.ResourceName, open77ResourceReport.Version, open77ResourceReport.PackagePath, open77ResourceReport.PackageBytes, (open77ResourceReport.Sounds > 0) ? Loc.F(", {0} custom sound{1}", open77ResourceReport.Sounds, (open77ResourceReport.Sounds == 1) ? "" : "s") : ""));
			Error = "";
			if ((object)export != null)
			{
				PruneStaging(staging, export.Directory);
			}
			return open77ResourceReport;
		}
		catch (Exception ex2) when ((ex2 is InvalidDataException || ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
		{
			Error = ex2.Message;
			Status = Loc.T("Open77 export failed");
			return null;
		}
	}

	private static void PruneStaging(string staging, string keep)
	{
		try
		{
			foreach (DirectoryInfo item in (from d in new DirectoryInfo(staging).EnumerateDirectories("ncwe-*")
				orderby d.CreationTimeUtc descending
				select d).Skip(5))
			{
				if (!string.Equals(item.FullName, keep, StringComparison.OrdinalIgnoreCase))
				{
					item.Delete(recursive: true);
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	public WorldBuilderReport? ExportWorldBuilder(string folder)
	{
		if (Index == null)
		{
			Error = Loc.T("Open the game first.");
			return null;
		}
		AuthoredPlacement authoredPlacement = Document.Project.Changes.Added.Values.FirstOrDefault((AuthoredPlacement a) => CustomMeshes.Has(a.Mesh.Hash));
		if ((object)authoredPlacement != null)
		{
			Error = Loc.F("\"{0}\" is a custom mesh: World Builder cannot carry it. Export an ArchiveXL mod or an Open77 resource instead.", authoredPlacement.Name);
			return null;
		}
		int customSoundCount = CustomSoundCount;
		try
		{
			GameArchiveIndex index = Index;
			WorldBuilderReport worldBuilderReport = WorldBuilderExporter.Write(Document.Project, folder, index.GameDirectory, (MeshReference m) => (object)index.Find(m.Hash) != null);
			Status = Loc.F("World Builder file written: {0} ({1} objects{2}{3}", worldBuilderReport.JsonPath, worldBuilderReport.ExportedNodes, (worldBuilderReport.SkippedTransforms + worldBuilderReport.SkippedDeletions > 0) ? Loc.F(", {0} vanilla edits not representable)", worldBuilderReport.SkippedTransforms + worldBuilderReport.SkippedDeletions) : ")", (customSoundCount > 0) ? Loc.F(" · {0} custom sound{1} Open77-only (not included)", customSoundCount, (customSoundCount == 1) ? Loc.T(" is") : Loc.T("s are")) : "");
			Error = "";
			return worldBuilderReport;
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException) ? true : false)
		{
			Error = ex.Message;
			return null;
		}
	}

	public async Task<IReadOnlyList<string>> ValidateAsync()
	{
		if (Index == null)
		{
			return new _003C_003Ez__ReadOnlySingleElementList<string>("Open the game first.");
		}
		Dictionary<ulong, SectorSnapshot> fresh = new Dictionary<ulong, SectorSnapshot>();
		foreach (ResourceIdentity value in Document.Project.Sources.Values)
		{
			Dictionary<ulong, SectorSnapshot> dictionary = fresh;
			ulong hash = value.Hash;
			dictionary[hash] = await Index.LoadSectorAsync(value.Hash, _shutdown.Token, 268435456L);
		}
		return ExportPreparation.Validate(Document.Project, fresh);
	}

	public async Task InstallLastExportAsync()
	{
		if (Busy || Index == null || LastExportDirectory == null)
		{
			return;
		}
		Busy = true;
		Error = "";
		Status = Loc.T("Revalidating the export before installation...");
		try
		{
			string text = await ModInstallation.InstallAsync(LastExportDirectory, Index, Path.Combine(StudioSettings.StateDirectory, "InstalledMods"), _shutdown.Token);
			Status = Loc.F("Mod installed. Start the game to see your changes. Receipt: {0}", text);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			Error = ex2.Message;
		}
		finally
		{
			Busy = false;
		}
	}

	public void RemoveMod(string receipt)
	{
		if (Index == null || Busy)
		{
			Error = Loc.T("Wait for the game archives to be indexed.");
			return;
		}
		try
		{
			ModInstallation.Uninstall(receipt, Index.GameDirectory);
			Status = Loc.T("Removed the verified files of this NCWE mod.");
			Error = "";
		}
		catch (Exception ex)
		{
			Error = ex.Message;
		}
	}

	public async Task ShutdownAsync()
	{
		TryAutosave();
		Settings.Camera = CurrentView(Loc.T("Last position"));
		Settings.Save();
		_shutdown.Cancel();
		await StopStreamingAsync();
		while (Busy)
		{
			await Task.Delay(20);
		}
	}

	private static float PreflightRadius(ViewDistance distance)
	{
		return distance switch
		{
			ViewDistance.Near => 400, 
			ViewDistance.Far => 1200, 
			_ => 700, 
		};
	}

	private void AutoPreflight(double now)
	{
		if (Index == null || _streamer == null || Settings.Game == null)
		{
			return;
		}
		if (Preflight.Completed)
		{
			Vector3 center = Preflight.Center;
			if (!_preflightDone.Contains((center, Preflight.Radius)))
			{
				_preflightDone.Add((center, Preflight.Radius));
				_preflightWholeCity = false;
			}
		}
		if (!Settings.Preflight)
		{
			return;
		}
		if (Hold != LoadingHold.Follow)
		{
			if (Preflight.Running && !_preflightWholeCity)
			{
				Preflight.Stop();
				_preflightStarted = now;
			}
			return;
		}
		double num = MemoryLoad();
		if (Preflight.Running && num > 0.93)
		{
			Preflight.Stop();
			_preflightStarted = now;
		}
		else
		{
			if (_preflightWholeCity)
			{
				return;
			}
			if (_streamer.HasActiveWork || _renderer.PendingWorldUploads > 0 || num > 0.82)
			{
				_streamBusyAt = now;
			}
			else
			{
				if (now - _streamBusyAt < 2.0)
				{
					return;
				}
				Vector3 position = Coordinates.ViewToGame(Camera.Eye);
				float radius = PreflightRadius(Distance);
				if (Preflight.Running)
				{
					if (Vector3.Distance(position, Preflight.Center) > radius * 0.6f && now - _preflightStarted > 10.0)
					{
						StartPreflight(position, radius, now);
					}
				}
				else if (!_preflightDone.Any(((Vector3 Center, float Radius) d) => Vector3.Distance(position, d.Center) + radius * 0.5f <= d.Radius) && !(now - _preflightStarted < 5.0))
				{
					StartPreflight(position, radius, now);
				}
			}
		}
	}

	private double MemoryLoad()
	{
		if (_now - _memorySampled < 1.0)
		{
			return _memoryLoad;
		}
		_memorySampled = _now;
		return _memoryLoad = SystemMemory.Load();
	}

	private void StartPreflight(Vector3 center, float radius, double now)
	{
		string folder = Path.Combine(StudioSettings.StateDirectory, "Cache");
		try
		{
			Preflight.Start(Settings.Game, StudioSettings.StateDirectory, center, radius, Math.Clamp(Environment.ProcessorCount / 3, 2, 8), DiskCacheBudget(folder));
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception || ex is IOException) ? true : false)
		{
			Error = Loc.F("Preflight: {0}", ex.Message);
		}
		_preflightStarted = now;
	}

	public void PrepareWholeCity()
	{
		if (Index != null && Settings.Game != null)
		{
			_preflightWholeCity = true;
			StartPreflight(Coordinates.ViewToGame(Camera.Eye), 20000f, _now);
			Status = Loc.T("Preparing the cache for the whole city in the background…");
		}
	}

	public void Dispose()
	{
		StopPuppets();
		Preflight.Dispose();
		Index?.Dispose();
		_shutdown.Dispose();
		GameSoundsReady?.Dispose();
	}

	public void CustomMeshChanged(ulong hash)
	{
		_streamer?.Invalidate(hash);
		if (_editSources.Remove(hash))
		{
			_customLooks.TryRemove(hash, out MeshAsset _);
			foreach (EditedState value2 in _edited.Values)
			{
				if (value2.SourceHash == hash)
				{
					value2.Asset = null;
					value2.Committed = null;
				}
			}
			_editedAdded = null;
		}
		_sceneDirty = true;
		_nextPlan = 0.0;
	}

	public int CustomMeshUses(ulong hash)
	{
		return Document.Project.Changes.Added.Values.Count((AuthoredPlacement a) => a.Mesh.Hash == hash);
	}

	public bool IsCustomMesh(ulong hash)
	{
		return CustomMeshes.Has(hash);
	}

	public static ElementStamp DecalStamp(CustomDecalInfo info)
	{
		return new ElementStamp(info.Name, ElementProperties.Preset(ElementKind.Decal) with
		{
			Resource = info.MaterialPath
		})
		{
			Scale = info.PlacedScale
		};
	}

	public void CustomDecalChanged(string id)
	{
		_renderer.ForgetDecalMaterial(CustomMeshInfo.Fnv1a64(CustomDecalPaths.Material(id)));
		ElementVersion++;
	}

	public int CustomDecalUses(string id)
	{
		return Elements.Values.Count((AuthoredElement e) => e.Properties.Kind == ElementKind.Decal && string.Equals(CustomDecalPaths.IdOf(e.Properties.Resource), id, StringComparison.OrdinalIgnoreCase));
	}

	public CustomDecalInfo? CustomDecalOf(ElementProperties? p)
	{
		if ((object)p == null || p.Kind != ElementKind.Decal)
		{
			return null;
		}
		return CustomDecals.ByMaterialPath(p.Resource);
	}

	public bool IsMissingDecal(ElementProperties p)
	{
		if (p.Kind == ElementKind.Decal)
		{
			string text = CustomDecalPaths.IdOf(p.Resource);
			if (text != null)
			{
				return (object)CustomDecals.Get(text) == null;
			}
		}
		return false;
	}

	public string? PlaceDecalAt(CustomDecalInfo info, Vector2 pixel, Vector2 viewport)
	{
		ElementStamp stamp = DecalStamp(info);
		(Vector3, Vector3)? tuple = SurfaceUnder(pixel, viewport);
		if (tuple.HasValue)
		{
			(Vector3, Vector3) valueOrDefault = tuple.GetValueOrDefault();
			return AddElementAt(stamp, valueOrDefault.Item1, valueOrDefault.Item2);
		}
		return AddElementAt(stamp, PlacementPoint(pixel, viewport));
	}

	private static RenderDecal GameDecal(SourcePlacement placement, DecalInfo info, PlacementTransform at, bool selected)
	{
		return new RenderDecal(placement.Id, info.Material, at.BoxViewMatrix, placement.Element?.Alpha ?? 1f, placement.Element?.Color ?? Vector3.One, info.FlipHorizontal, info.FlipVertical, info.HideDistance, info.Order, selected, info.Stretch)
		{
			NormalThreshold = info.NormalThreshold,
			Objects = info.Objects,
			ObjectType = info.ObjectType
		};
	}

	private RenderDecal ElementDecal(AuthoredElement element, PlacementTransform at, bool selected)
	{
		DecalInfo decalInfo = (element.Replaces.IsDefaultOrEmpty ? null : Document.PlacementOf(element.Replaces[0])?.Decal);
		return new RenderDecal(element.Id, GameArchiveIndex.ResourceHash(element.Properties.Resource), at.BoxViewMatrix, element.Properties.Alpha, element.Properties.Color, decalInfo?.FlipHorizontal ?? false, decalInfo?.FlipVertical ?? false, decalInfo?.HideDistance ?? DecalDistances.AutoHide(at.Scale), decalInfo?.Order ?? 0, selected, decalInfo?.Stretch ?? false)
		{
			NormalThreshold = (decalInfo?.NormalThreshold ?? 1f),
			Objects = (decalInfo?.Objects ?? DecalObjects.Static),
			ObjectType = (decalInfo?.ObjectType ?? 0)
		};
	}

	public string? DecalAt(Vector2 pixel, Vector2 viewport)
	{
		if (_renderer.ShowDecals && _renderer.GameMaterials)
		{
			CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
			if (renderedWorldCamera.HasValue)
			{
				CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
				Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
				(DrawnPlacement, float)? tuple = NearestDrawn(ray, valueOrDefault);
				if (tuple.HasValue)
				{
					(DrawnPlacement, float) valueOrDefault2 = tuple.GetValueOrDefault();
					Vector3 vector = ray.Origin + ray.Direction * valueOrDefault2.Item2 + valueOrDefault.Origin;
					Vector3 eye = Camera.Eye;
					float decalRange = _renderer.DecalRange;
					IReadOnlySet<string> lockedIds = LockedIds;
					(string, int, float)? tuple2 = null;
					foreach (RenderDecalGroup decalGroup in _decalGroups)
					{
						RenderDecal[] items = decalGroup.Items;
						foreach (RenderDecal renderDecal in items)
						{
							Matrix4x4 transform = renderDecal.Transform;
							Vector3 translation = transform.Translation;
							float num = new Vector3(transform.M11, transform.M12, transform.M13).Length();
							float num2 = new Vector3(transform.M21, transform.M22, transform.M23).Length();
							float num3 = new Vector3(transform.M31, transform.M32, transform.M33).Length();
							float num4 = (num + num2 + num3) * 0.5f;
							if (Vector3.DistanceSquared(vector, translation) > num4 * num4 || renderDecal.Objects == DecalObjects.Dynamic || (renderDecal.Objects == DecalObjects.OfType && MeshAsset.IsDynamicObject(renderDecal.ObjectType)) || (renderDecal.NormalThreshold >= 0f && num3 > 1E-05f && Vector3.Dot(-ray.Direction, new Vector3(transform.M31, transform.M32, transform.M33) / num3) < -0.05f) || Vector3.Distance(eye, translation) - num4 > ((renderDecal.HideDistance > 0f) ? MathF.Min(decalRange, renderDecal.HideDistance) : decalRange) || !Matrix4x4.Invert(transform, out var result))
							{
								continue;
							}
							Vector3 vector2 = Vector3.Transform(vector, result);
							if (!(MathF.Abs(vector2.X) > 0.5f) && !(MathF.Abs(vector2.Y) > 0.5f) && !(MathF.Abs(vector2.Z) > 0.5f + 0.02f / MathF.Max(num3, 0.001f)) && !lockedIds.Contains(renderDecal.Id))
							{
								float num5 = num * num2;
								if (!tuple2.HasValue || renderDecal.Order > tuple2.Value.Item2 || (renderDecal.Order == tuple2.Value.Item2 && num5 < tuple2.Value.Item3))
								{
									tuple2 = (renderDecal.Id, renderDecal.Order, num5);
								}
							}
						}
					}
					return tuple2?.Item1;
				}
				return null;
			}
		}
		return null;
	}

	private void PublishDecals(bool structural)
	{
		_decalGroups.Clear();
		if (_isolated == null)
		{
			foreach (SectorRender value2 in _sectorRender.Values)
			{
				RenderDecalGroup decals = value2.Decals;
				if (decals != null)
				{
					_decalGroups.Add(decals);
				}
			}
		}
		if (structural || _restDecals == null)
		{
			List<RenderDecal> list = new List<RenderDecal>();
			foreach (AuthoredElement value3 in Document.Project.Changes.Elements.Values)
			{
				if (value3.Properties.Kind == ElementKind.Decal && !_selectionSet.Contains(value3.Id) && IsShown(value3.Id))
				{
					list.Add(ElementDecal(value3, value3.Transform, selected: false));
				}
			}
			_restDecals = new RenderDecalGroup(list.ToArray());
		}
		_decalGroups.Add(_restDecals);
		List<RenderDecal> list2 = null;
		foreach (ScenePlacement item in CachedSelection())
		{
			if (item.Deleted || !IsShown(item.Id))
			{
				continue;
			}
			PlacementTransform at = ((_previews != null && _previews.TryGetValue(item.Id, out var value)) ? value : item.Transform);
			AuthoredElement element = item.Element;
			if ((object)element != null)
			{
				ElementProperties properties = element.Properties;
				if ((object)properties != null && properties.Kind == ElementKind.Decal)
				{
					(list2 ?? (list2 = new List<RenderDecal>())).Add(ElementDecal(element, at, selected: true));
					continue;
				}
			}
			SourcePlacement original = item.Original;
			if ((object)original != null)
			{
				DecalInfo decal = original.Decal;
				if ((object)decal != null)
				{
					(list2 ?? (list2 = new List<RenderDecal>())).Add(GameDecal(original, decal, at, selected: true));
				}
			}
		}
		if (list2 != null)
		{
			_decalGroups.Add(new RenderDecalGroup(list2.ToArray()));
		}
		_renderer.SetDecals(_decalGroups);
	}

	public void ArmElement(ElementStamp? stamp)
	{
		ArmedElement = stamp;
		ElementVersion++;
		Status = (((object)stamp == null) ? "" : Loc.F("Click in the world to place {0}. Esc to stop.", stamp.Name));
	}

	public string? PlaceElement(Vector2 pixel, Vector2 viewport)
	{
		ElementStamp armedElement = ArmedElement;
		if ((object)armedElement == null)
		{
			return null;
		}
		(Vector3, Vector3)? tuple = ((armedElement.Properties.Kind == ElementKind.Decal) ? SurfaceUnder(pixel, viewport) : (((Vector3, Vector3)?)null));
		string? text;
		if (tuple.HasValue)
		{
			(Vector3, Vector3) valueOrDefault = tuple.GetValueOrDefault();
			text = AddElementAt(armedElement, valueOrDefault.Item1, valueOrDefault.Item2);
		}
		else
		{
			text = AddElementAt(armedElement, PlacementPoint(pixel, viewport));
		}
		string text2 = text;
		if (text2 != null)
		{
			Status = Loc.F("{0} placed. Click again for another, Esc to stop.", armedElement.Name);
		}
		return text2;
	}

	public string? AddElementAt(ElementStamp stamp, Vector3 point, Vector3? normal = null)
	{
		NifPlacementHelper nifHelper = stamp.NifHelper;
		if ((object)nifHelper != null)
		{
			return PlaceNifHelper(nifHelper, new PlacementTransform(point, Quaternion.Identity, Vector3.One));
		}
		bool flag = (object)stamp.Template == null;
		ElementKind kind;
		if (flag)
		{
			kind = stamp.Properties.Kind;
			bool flag2 = (uint)(kind - 5) <= 1u;
			flag = flag2;
		}
		if (flag)
		{
			ElevatorType elevatorType = ElevatorTypes.FindByTemplate(stamp.Properties.Resource);
			if ((object)elevatorType != null)
			{
				string? text = CreateElevator(point, elevatorType, stamp.Properties.Appearance);
				if (text != null)
				{
					Status = Loc.T("Elevator placed with two floors: click on each level of the building where it stops (Elevators tool, 9), or set the floors in the Inspector.");
				}
				return text;
			}
		}
		float num;
		switch (stamp.Properties.Kind)
		{
		case ElementKind.Light:
			num = 0.5f;
			break;
		case ElementKind.Decal:
			num = 0.02f;
			break;
		case ElementKind.Door:
		case ElementKind.Entity:
		case ElementKind.NativeInteraction:
		case ElementKind.Workspot:
		case ElementKind.NpcSpawner:
		case ElementKind.Community:
		case ElementKind.CrowdExclusion:
			num = 0f;
			break;
		default:
			num = 0.2f;
			break;
		}
		float num2 = num;
		kind = stamp.Properties.Kind;
		flag = (uint)(kind - 5) <= 1u;
		if (flag && (object)stamp.Template == null)
		{
			EntityVisual entityVisual = DoorVisual(stamp.Properties.Resource, stamp.Properties.Appearance);
			if ((object)entityVisual != null)
			{
				stamp = stamp with
				{
					Properties = stamp.Properties with
					{
						Appearance = entityVisual.Appearance,
						Door = ((stamp.Properties.Kind == ElementKind.Door) ? (entityVisual.Door ?? stamp.Properties.Door) : null)
					}
				};
			}
		}
		bool flag3 = stamp.Properties.Kind == ElementKind.Decal;
		PlacementTransform identity = PlacementTransform.Identity;
		Vector3 vector;
		if (flag3 && normal.HasValue)
		{
			Vector3 valueOrDefault = normal.GetValueOrDefault();
			vector = valueOrDefault * num2;
		}
		else
		{
			vector = new Vector3(0f, 0f, num2);
		}
		identity.Position = point + vector;
		Quaternion rotation;
		if (stamp.Properties.LightType != LightKind.Spot || stamp.Properties.Kind != ElementKind.Light)
		{
			if (flag3 && normal.HasValue)
			{
				Vector3 valueOrDefault2 = normal.GetValueOrDefault();
				rotation = DecalRotation(valueOrDefault2, Coordinates.ViewToGame(Camera.Forward));
			}
			else
			{
				rotation = Quaternion.Identity;
			}
		}
		else
		{
			rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -(float)Math.PI / 2f);
		}
		identity.Rotation = rotation;
		identity.Scale = stamp.Scale ?? ((stamp.Properties.Kind == ElementKind.Decal) ? new Vector3(1f, 1f, 0.2f) : ((stamp.Properties.Kind == ElementKind.ReflectionProbe) ? new Vector3(5f) : Vector3.One));
		PlacementTransform transform = identity;
		string id = null;
		if (Apply(() =>
		{
			id = Document.AddElement(new AuthoredElement(AuthoredElement.NewId(), UniqueName(stamp.Name), stamp.Properties, transform)
			{
				Template = stamp.Template
			});
		}))
		{
			Select(id, recordHistory: false);
			ElementVersion++;
			Status = Loc.F("{0} placed.", stamp.Name);
		}
		return id;
	}

	private (Vector3 Point, Vector3 Normal)? SurfaceUnder(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		CameraFrame frame;
		if (renderedWorldCamera.HasValue)
		{
			frame = renderedWorldCamera.GetValueOrDefault();
			(Vector3, float)? tuple = Cast(pixel);
			if (tuple.HasValue)
			{
				(Vector3, float) valueOrDefault = tuple.GetValueOrDefault();
				tuple = Cast(pixel + new Vector2(3f, 0f));
				if (tuple.HasValue)
				{
					(Vector3, float) valueOrDefault2 = tuple.GetValueOrDefault();
					tuple = Cast(pixel + new Vector2(0f, 3f));
					if (tuple.HasValue)
					{
						(Vector3, float) valueOrDefault3 = tuple.GetValueOrDefault();
						float num = MathF.Max(0.05f, valueOrDefault.Item2 * 0.03f);
						if (Vector3.Distance(valueOrDefault2.Item1, valueOrDefault.Item1) > num || Vector3.Distance(valueOrDefault3.Item1, valueOrDefault.Item1) > num)
						{
							return null;
						}
						Vector3 value = Vector3.Cross(valueOrDefault2.Item1 - valueOrDefault.Item1, valueOrDefault3.Item1 - valueOrDefault.Item1);
						if (value.LengthSquared() < 1E-14f)
						{
							return null;
						}
						value = Vector3.Normalize(value);
						if (Vector3.Dot(value, valueOrDefault.Item1 - Camera.Eye) > 0f)
						{
							value = -value;
						}
						return (Coordinates.ViewToGame(valueOrDefault.Item1), Coordinates.ViewToGame(value));
					}
				}
			}
			return null;
		}
		return null;
		(Vector3 Point, float Distance)? Cast(Vector2 at)
		{
			Ray3 ray = ScenePicking.ViewRay(at, viewport, frame.View, frame.Projection);
			Ray3 ray2 = new Ray3(ray.Origin + frame.Origin, ray.Direction);
			(DrawnPlacement, float)? tuple2 = NearestDrawn(ray, frame);
			if (tuple2.HasValue)
			{
				(DrawnPlacement, float) valueOrDefault4 = tuple2.GetValueOrDefault();
				return (ray2.Origin + ray2.Direction * valueOrDefault4.Item2, valueOrDefault4.Item2);
			}
			float? num2 = Grid.Raycast(ray2, 400f, null, null, PickFronts);
			if (!num2.HasValue)
			{
				return null;
			}
			float valueOrDefault5 = num2.GetValueOrDefault();
			return (ray2.Origin + ray2.Direction * valueOrDefault5, valueOrDefault5);
		}
	}

	internal static Quaternion DecalRotation(Vector3 normal, Vector3 viewForward)
	{
		Vector3 vector = Vector3.Normalize(normal);
		Vector3 vector2 = ((MathF.Abs(vector.Z) < 0.9f) ? Vector3.UnitZ : viewForward);
		Vector3 value = vector2 - vector * Vector3.Dot(vector2, vector);
		if (value.LengthSquared() < 1E-06f)
		{
			value = Vector3.UnitY - vector * vector.Y;
		}
		value = Vector3.Normalize(value);
		Vector3 vector3 = Vector3.Cross(value, vector);
		return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(vector3.X, vector3.Y, vector3.Z, 0f, value.X, value.Y, value.Z, 0f, vector.X, vector.Y, vector.Z, 0f, 0f, 0f, 0f, 1f)));
	}

	private string UniqueName(string name)
	{
		HashSet<string> hashSet = Elements.Values.Select((AuthoredElement e) => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (!hashSet.Contains(name))
		{
			return name;
		}
		int num = 2;
		while (hashSet.Contains($"{name} {num}"))
		{
			num++;
		}
		return $"{name} {num}";
	}

	public bool UpdateSelectedElement(ElementProperties properties, string name = "Edit element")
	{
		name = Loc.T(name);
		ScenePlacement selected = Selected;
		if ((object)selected == null || (object)selected.ElementProperties == null || !selected.CanEdit || selected.Deleted)
		{
			return false;
		}
		try
		{
			properties = properties.Validated();
		}
		catch (InvalidDataException ex)
		{
			Error = ex.Message;
			return false;
		}
		AuthoredElement element = selected.Element;
		if ((object)element != null)
		{
			if (Apply(() =>
			{
				Document.UpdateElement(element with
				{
					Properties = properties
				}, name);
			}))
			{
				return Touch();
			}
			return false;
		}
		string created = null;
		if (!Apply(() =>
		{
			created = Document.ReplaceWithElement(selected.Id, properties);
		}))
		{
			return false;
		}
		Select(created, recordHistory: false);
		Status = Loc.T("The game element is now a project element that replaces it (Ctrl+Z restores the original).");
		return Touch();
		bool Touch()
		{
			long elementVersion = ElementVersion;
			ElementVersion = elementVersion + 1;
			return true;
		}
	}

	public void RenameSelectedElement(string name)
	{
		AuthoredElement element = Selected?.Element;
		if ((object)element != null && name.Trim().Length > 0 && name.Trim() != element.Name)
		{
			Apply(() =>
			{
				Document.UpdateElement(element with
				{
					Name = name.Trim()
				}, Loc.T("Rename element"));
			});
		}
	}

	public IReadOnlyList<(string Name, SourcePlacement Placement)> SoundTemplates()
	{
		return (from g in Document.ResidentSectors.Values.SelectMany((SectorSnapshot s) => s.Placements).Where((SourcePlacement p) =>
			{
				ElementProperties element = p.Element;
				return (object)element != null && element.Kind == ElementKind.Sound && p.CanEdit;
			}).GroupBy((SourcePlacement p) => SoundName(p.Name), StringComparer.OrdinalIgnoreCase)
			select (Key: g.Key, g.First())).OrderBy(((string Key, SourcePlacement) e) => e.Key, StringComparer.OrdinalIgnoreCase).ToArray();
	}

	private static string SoundName(string name)
	{
		return Regex.Replace(name.Trim(new char[2] { '{', '}' }), "[}]?(_\\d+)?$", "").Trim(new char[2] { '{', '}' });
	}

	private static string IconKind(ElementKind kind)
	{
		switch (kind)
		{
		case ElementKind.NativeInteraction:
			return "Interaction";
		case ElementKind.Workspot:
			return "Interaction";
		case ElementKind.NpcSpawner:
			return "Npc";
		case ElementKind.Community:
			return "Community";
		case ElementKind.CrowdExclusion:
			return "Zone";
		case ElementKind.ReflectionProbe:
			return "Light";
		case ElementKind.Light:
			return "Light";
		case ElementKind.Sound:
		case ElementKind.CustomSound:
		case ElementKind.Interior:
			return "Sound";
		case ElementKind.Decal:
			return "Decal";
		case ElementKind.Door:
			return "Door";
		case ElementKind.Entity:
			return "Entity";
		case ElementKind.Zone:
			return "Zone";
		default:
			return "Effect";
		}
	}

	private void AddElementIcons(CameraFrame frame, Vector2 viewport)
	{
		Vector3 eye = Camera.Eye;
		bool flag = ShowProjectIcons || ElementsMode;
		float projectIconRange = ProjectIconRange;
		AuthoredElement[] elementList = ElementList;
		foreach (AuthoredElement authoredElement in elementList)
		{
			if (authoredElement.Properties.Kind == ElementKind.Occluder || !IsShown(authoredElement.Id))
			{
				continue;
			}
			bool flag2 = _selectionSet.Contains(authoredElement.Id);
			if (!flag && !flag2 && (!NifMode || authoredElement.Properties.Kind != ElementKind.NativeInteraction))
			{
				continue;
			}
			PlacementTransform placementTransform = ((flag2 && _previews != null && _previews.TryGetValue(authoredElement.Id, out var value)) ? value : authoredElement.Transform);
			Vector3 p;
			if (authoredElement.Properties.Kind != ElementKind.Interior)
			{
				ZoneSettings zone = authoredElement.Properties.Zone;
				p = (((object)zone != null) ? Vector3.Transform(zone.Centre, placementTransform.GameMatrix) : placementTransform.Position);
			}
			else
			{
				p = Vector3.Transform(new Vector3(0f, 0f, 0.5f), placementTransform.GameMatrix);
			}
			Vector3 vector = Coordinates.GameToView(p);
			float num = Vector3.Distance(vector, eye);
			if (num > projectIconRange && !flag2)
			{
				continue;
			}
			Vector2? vector2 = ProjectView(vector, frame, viewport);
			if (vector2.HasValue)
			{
				Vector2 valueOrDefault = vector2.GetValueOrDefault();
				if (!(valueOrDefault.X < -20f) && !(valueOrDefault.Y < -20f) && !(valueOrDefault.X > viewport.X + 20f) && !(valueOrDefault.Y > viewport.Y + 20f))
				{
					ElementProperties properties = authoredElement.Properties;
					Vector4 color = properties.Kind switch
					{
						ElementKind.Light => new Vector4(properties.DisplayColor, 1f), 
						ElementKind.Sound => new Vector4(0.35f, 0.75f, 1f, 1f), 
						ElementKind.Decal => new Vector4(0.78f, 0.82f, 0.58f, 1f), 
						ElementKind.CustomSound => IsMissingSound(properties) ? new Vector4(1f, 0.32f, 0.3f, 1f) : CustomSoundColor, 
						ElementKind.Door => DoorIconColor(properties.Door), 
						ElementKind.Entity => new Vector4(0.55f, 0.85f, 0.75f, 1f), 
						ElementKind.Interior => InteriorColor, 
						ElementKind.Zone => properties.Zone?.Color ?? new Vector4(0.74f, 0.56f, 1f, 1f), 
						_ => new Vector4(1f, 0.45f, 0.85f, 1f), 
					};
					float alpha = (flag2 ? 1f : Math.Clamp((projectIconRange - num) / (projectIconRange * 0.3f), 0f, 1f));
					List<MarkerIcon> icons = _icons;
					MarkerIcon item = new MarkerIcon(authoredElement.Id, valueOrDefault, (num < 12f) ? 12f : 10.5f, color, IconKind(properties.Kind), flag2, Editable: true, alpha, num)
					{
						Authored = true
					};
					icons.Add(item);
				}
			}
		}
	}

	private void BuildElementOverlay()
	{
		BuildPopulationOverlay();
		int count = _selection.Count;
		if ((count > 64 || count == 0) ? true : false)
		{
			return;
		}
		foreach (ScenePlacement item in CachedSelection())
		{
			ElementProperties elementProperties = item.ElementProperties;
			if ((object)elementProperties == null || item.Deleted)
			{
				continue;
			}
			PlacementTransform placementTransform = ((_previews != null && _previews.TryGetValue(item.Id, out var value)) ? value : item.Transform);
			Vector3 vector = Coordinates.GameToView(placementTransform.Position);
			Vector4 vector2 = new Vector4(elementProperties.DisplayColor, 0.8f);
			NifInteraction interaction = elementProperties.Interaction;
			if ((object)interaction != null)
			{
				Vector4 vector3 = new Vector4(0.25f, 0.9f, 0.75f, 1f);
				Vector3 vector4 = Coordinates.GameToView(placementTransform.Position + Vector3.Transform(interaction.IconOffset, placementTransform.Rotation));
				Vector3 vector5 = Coordinates.GameToView(placementTransform.Position + Vector3.Transform(Vector3.UnitY * 0.8f, placementTransform.Rotation));
				_renderer.OverlayLines.Add(new DebugLine(vector, vector5, vector3));
				float[] array = new float[2] { -0.16f, 0.16f };
				foreach (float x in array)
				{
					_renderer.OverlayLines.Add(new DebugLine(vector5, Coordinates.GameToView(placementTransform.Position + Vector3.Transform(new Vector3(x, 0.55f, 0f), placementTransform.Rotation)), vector3));
				}
				List<DebugLine> overlayLines = _renderer.OverlayLines;
				Vector4 color = vector3;
				color.W = 0.5f;
				overlayLines.Add(new DebugLine(vector, vector4, color));
				List<DebugLine> overlayLines2 = _renderer.OverlayLines;
				color = vector3;
				color.W = 0.45f;
				AddRadius(overlayLines2, vector4, new DebugMarker("NIF", color, interaction.InteractionRange));
				continue;
			}
			if (elementProperties.Kind == ElementKind.ReflectionProbe)
			{
				Vector4 vector6 = new Vector4(0.35f, 0.85f, 1f, 1f);
				D3DRenderer.AddBox(_renderer.OverlayLines, new Bounds3(new Vector3(-1f), new Vector3(1f)), placementTransform.ViewMatrix, vector6);
				Vector3 value2 = Coordinates.GameToView((elementProperties.Probe ?? new ReflectionProbeSettings()).EdgeScale);
				value2 = Vector3.Abs(value2);
				List<DebugLine> overlayLines3 = _renderer.OverlayLines;
				Bounds3 local = new Bounds3(-value2, value2);
				Matrix4x4 viewMatrix = placementTransform.ViewMatrix;
				Vector4 color = vector6;
				color.W = 0.45f;
				D3DRenderer.AddBox(overlayLines3, local, viewMatrix, color);
				continue;
			}
			if (elementProperties.Kind == ElementKind.Decal)
			{
				List<DebugLine> overlayLines4 = _renderer.OverlayLines;
				Bounds3 local2 = new Bounds3(new Vector3(-0.5f), new Vector3(0.5f));
				Matrix4x4 viewMatrix2 = placementTransform.ViewMatrix;
				Vector4 color = vector2;
				color.W = 1f;
				D3DRenderer.AddBox(overlayLines4, local2, viewMatrix2, color);
				continue;
			}
			if (elementProperties.Kind == ElementKind.CustomSound)
			{
				List<DebugLine> overlayLines5 = _renderer.OverlayLines;
				Vector4 color = CustomSoundColor;
				color.W = 0.8f;
				AddRadius(overlayLines5, vector, new DebugMarker("Sound", color, elementProperties.Radius));
				SoundSettings audio = elementProperties.Audio;
				if ((object)audio != null && audio.MinDistance > 0.05f)
				{
					List<DebugLine> overlayLines6 = _renderer.OverlayLines;
					color = CustomSoundColor;
					color.W = 0.45f;
					AddRadius(overlayLines6, vector, new DebugMarker("Sound", color, audio.MinDistance));
				}
				continue;
			}
			ElementKind kind = elementProperties.Kind;
			if ((kind != ElementKind.Light && kind != ElementKind.Sound) || 1 == 0)
			{
				continue;
			}
			if ((object)item.Element != null)
			{
				AddRadius(_renderer.OverlayLines, vector, new DebugMarker(IconKind(elementProperties.Kind), vector2, elementProperties.Radius));
			}
			if (elementProperties.Kind == ElementKind.Light && elementProperties.LightType == LightKind.Spot)
			{
				Matrix4x4 matrix = Matrix4x4.CreateFromQuaternion(placementTransform.Rotation);
				Vector3 vector7 = Vector3.TransformNormal(Vector3.UnitY, matrix);
				Vector3 vector8 = Vector3.TransformNormal(Vector3.UnitX, matrix);
				Vector3 vector9 = Vector3.Cross(vector7, vector8);
				float x2 = elementProperties.OuterAngle * (float)Math.PI / 360f;
				float num = Math.Min(elementProperties.Radius, 30f);
				for (int i = 0; i < 12; i++)
				{
					float x3 = (float)i * ((float)Math.PI * 2f) / 12f;
					Vector3 vector10 = Vector3.Normalize(vector7 * MathF.Cos(x2) + (vector8 * MathF.Cos(x3) + vector9 * MathF.Sin(x3)) * MathF.Sin(x2));
					_renderer.OverlayLines.Add(new DebugLine(vector, Coordinates.GameToView(placementTransform.Position + vector10 * num), vector2));
				}
			}
		}
	}

	public static Vector4 DoorIconColor(DoorSettings? door)
	{
		if ((object)door == null || door.Decorative)
		{
			return new Vector4(0.62f, 0.64f, 0.7f, 1f);
		}
		return door.InitialState switch
		{
			"LOCKED" => new Vector4(1f, 0.62f, 0.2f, 1f), 
			"SEALED" => new Vector4(1f, 0.32f, 0.3f, 1f), 
			"OPENED" => new Vector4(0.4f, 0.9f, 0.5f, 1f), 
			_ => new Vector4(0.88f, 0.9f, 0.95f, 1f), 
		};
	}

	public EntityVisual? DoorVisual(string template, string appearance)
	{
		GameArchiveIndex index = Index;
		if (index == null || template.Length == 0)
		{
			return null;
		}
		(string, string) key = (template, appearance);
		if (!_doorVisuals.TryGetValue(key, out Task<EntityVisual> value))
		{
			ulong hash = FNV1A64HashAlgorithm.HashString(template);
			value = (_doorVisuals[key] = Task.Run(() => index.ResolveEntity(hash, appearance)));
			_doorVisualsPending++;
		}
		if (!value.IsCompletedSuccessfully)
		{
			return null;
		}
		return value.Result;
	}

	private void PollDoorVisuals()
	{
		if (_doorVisualsPending != 0)
		{
			int num = Enumerable.Count(_doorVisuals.Values, (Task<EntityVisual> t) => !t.IsCompleted);
			if (num != _doorVisualsPending)
			{
				_doorVisualsPending = num;
				_doorVisualsVersion++;
				_sceneDirty = true;
				ElementVersion++;
			}
		}
	}

	private ImmutableArray<EntityPart> ElementParts(AuthoredElement element)
	{
		ElementProperties properties = element.Properties;
		ElementKind kind = properties.Kind;
		object obj;
		if ((uint)(kind - 5) > 1u)
		{
			NpcSpawnSettings npc = properties.Npc;
			obj = (((object)npc == null) ? null : PopulationCharacter(npc.CharacterRecord)?.Template);
		}
		else
		{
			obj = properties.Resource;
		}
		string text = (string)obj;
		if (text != null)
		{
			EntityVisual entityVisual = DoorVisual(text, properties.Appearance);
			if ((object)entityVisual != null)
			{
				return entityVisual.Parts;
			}
		}
		return default;
	}

	private IEnumerable<ScenePlacement> DoorElementMeshes()
	{
		foreach (AuthoredElement element in Elements.Values)
		{
			ImmutableArray<EntityPart> parts = ElementParts(element);
			if (!parts.IsDefaultOrEmpty)
			{
				for (int i = 0; i < parts.Length; i++)
				{
					yield return new ScenePlacement($"{element.Id}#{i}", element.Name, parts[i].Mesh, element.Transform.Apply(parts[i].Local), null, Deleted: false, SourceMismatch: false, null);
				}
			}
		}
	}

	internal static ulong SurfacedKey(ulong hash, string appearance)
	{
		ulong num = hash ^ 0x2000000000000000L;
		foreach (char c in appearance)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num | 0x2000000000000000L;
	}

	private ulong DoorPartKey(MeshReference mesh)
	{
		if (!_doorSurfacesReady.Contains((mesh.Hash, mesh.Appearance)))
		{
			return mesh.Hash;
		}
		return SurfacedKey(mesh.Hash, mesh.Appearance);
	}

	private void RequestDoorSurfaces(double now)
	{
		if (now < _nextDoorSurfaceScan)
		{
			return;
		}
		GameArchiveIndex index = Index;
		if (index == null)
		{
			return;
		}
		_nextDoorSurfaceScan = now + 1.0;
		Vector3 eye = Camera.Eye;
		HashSet<(ulong, string)> hashSet = new HashSet<(ulong, string)>();
		foreach (SectorRender value in _sectorRender.Values)
		{
			MarkerEntry[] markers = value.Markers;
			for (int i = 0; i < markers.Length; i++)
			{
				MarkerEntry markerEntry = markers[i];
				if (!(markerEntry.Marker.Kind == "Door") || !(Vector3.DistanceSquared(markerEntry.Position, eye) < 3600f))
				{
					continue;
				}
				ImmutableArray<EntityPart>? immutableArray = Document.TryGetObject(markerEntry.Id)?.Original?.EntityParts;
				if (!immutableArray.HasValue)
				{
					continue;
				}
				ImmutableArray<EntityPart> valueOrDefault = immutableArray.GetValueOrDefault();
				if (!valueOrDefault.IsDefaultOrEmpty)
				{
					foreach (EntityPart item in valueOrDefault)
					{
						hashSet.Add((item.Mesh.Hash, item.Mesh.Appearance));
					}
				}
			}
		}
		foreach (AuthoredElement value2 in Elements.Values)
		{
			ImmutableArray<EntityPart> immutableArray2 = ElementParts(value2);
			foreach (EntityPart item2 in (!immutableArray2.IsDefaultOrEmpty) ? immutableArray2 : ImmutableArray<EntityPart>.Empty)
			{
				hashSet.Add((item2.Mesh.Hash, item2.Mesh.Appearance));
			}
		}
		foreach (EntityPart item3 in ElevatorSurfaceParts())
		{
			hashSet.Add((item3.Mesh.Hash, item3.Mesh.Appearance));
		}
		foreach (var item4 in hashSet)
		{
			if (_doorSurfaces.ContainsKey(item4) || _doorSurfaces.Count > 600)
			{
				continue;
			}
			var (hash, look) = item4;
			_doorSurfaces[item4] = Task.Run(async () =>
			{
				try
				{
					return await index.ReadSurfacedMeshAsync(hash, 512, _shutdown.Token, look);
				}
				catch (Exception)
				{
					return (MeshAsset)null;
				}
				finally
				{
					_bendArrived = true;
				}
			});
		}
	}

	private bool AddDoorSurfaceAssets()
	{
		bool result = false;
		foreach (var (tuple2, task2) in _doorSurfaces)
		{
			ulong item = tuple2.Item1;
			string item2 = tuple2.Item2;
			Task<MeshAsset> task3 = task2;
			if (!task3.IsCompletedSuccessfully)
			{
				continue;
			}
			MeshAsset result2 = task3.Result;
			if ((object)result2 == null || result2.PartTextures == null)
			{
				continue;
			}
			ulong key = SurfacedKey(item, item2);
			if (!_assets.ContainsKey(key))
			{
				_assets[key] = result2 with
				{
					SourceHash = result2.SourceHash + "+surfaced:" + item2
				};
				if (_doorSurfacesReady.Add((item, item2)))
				{
					_doorSurfacesVersion++;
					_doorSurfacesFresh.Add((item, item2));
				}
				result = true;
			}
		}
		return result;
	}

	private void BuildDoorOverlay()
	{
		int count = _selection.Count;
		if ((count > 32 || count == 0) ? true : false)
		{
			return;
		}
		foreach (ScenePlacement item in CachedSelection())
		{
			ElementProperties elementProperties = item.ElementProperties;
			if ((object)elementProperties == null || elementProperties.Kind != ElementKind.Door)
			{
				continue;
			}
			DoorSettings door = elementProperties.Door;
			if ((object)door == null || item.Deleted)
			{
				continue;
			}
			SourcePlacement? original = item.Original;
			ImmutableArray<EntityPart> immutableArray;
			if ((object)original == null)
			{
				AuthoredElement element = item.Element;
				immutableArray = (((object)element != null) ? ElementParts(element) : default(ImmutableArray<EntityPart>));
			}
			else
			{
				immutableArray = original.EntityParts;
			}
			ImmutableArray<EntityPart> immutableArray2 = immutableArray;
			if (immutableArray2.IsDefaultOrEmpty)
			{
				continue;
			}
			PlacementTransform t = ((_previews != null && _previews.TryGetValue(item.Id, out var value)) ? value : item.Transform);
			Vector3 value2 = new Vector3(float.PositiveInfinity);
			Vector3 value3 = new Vector3(float.NegativeInfinity);
			foreach (EntityPart item2 in immutableArray2)
			{
				if (_assets.TryGetValue(item2.Mesh.Hash, out MeshAsset value4))
				{
					Bounds3 bounds = item2.Local.TransformBounds(value4.Bounds);
					Vector3 value5 = Coordinates.ViewToGame(bounds.Min);
					Vector3 value6 = Coordinates.ViewToGame(bounds.Max);
					value2 = Vector3.Min(value2, Vector3.Min(value5, value6));
					value3 = Vector3.Max(value3, Vector3.Max(value5, value6));
				}
			}
			if (!float.IsFinite(value2.X))
			{
				continue;
			}
			Vector4 vector = DoorIconColor(door);
			vector.W = 1f;
			Vector4 color = vector;
			float num = value3.X - value2.X;
			float z = value2.Z + 0.05f;
			float z2 = (value2.Z + value3.Z) / 2f;
			if (door.Decorative)
			{
				Line(new Vector3(value2.X, 0f, z), new Vector3(value3.X, 0f, value3.Z));
				Line(new Vector3(value3.X, 0f, z), new Vector3(value2.X, 0f, value3.Z));
				continue;
			}
			switch (door.Opening)
			{
			case "SLIDING_HORIZONTALLY":
				Arrow(new Vector3((value2.X + value3.X) / 2f, 0f, z2), new Vector3(value2.X - num * 0.4f, 0f, z2));
				break;
			case "SLIDING_VERTICALLY":
				Arrow(new Vector3((value2.X + value3.X) / 2f, 0f, z2), new Vector3((value2.X + value3.X) / 2f, 0f, value3.Z + (value3.Z - value2.Z) * 0.4f));
				break;
			case "HINGED_SIDE_ONE":
				Arc(new Vector3(value2.X, 0f, z), num, 0f, (float)Math.PI / 2f);
				Line(new Vector3(value2.X, 0f, z), new Vector3(value2.X, num, z));
				break;
			case "HINGED_SIDE_TWO":
				Arc(new Vector3(value2.X, 0f, z), num, 0f, -(float)Math.PI / 2f);
				Line(new Vector3(value2.X, 0f, z), new Vector3(value2.X, 0f - num, z));
				break;
			case "GATE":
				Arc(new Vector3(value2.X, 0f, z), num / 2f, 0f, (float)Math.PI / 2f);
				Arc(new Vector3(value3.X, 0f, z), num / 2f, (float)Math.PI, (float)Math.PI / 2f);
				break;
			default:
				Arc(new Vector3(value2.X, 0f, z), num, -(float)Math.PI / 2f, (float)Math.PI / 2f);
				break;
			}
			void Arc(Vector3 hinge, float radius, float from, float to)
			{
				for (int i = 0; i < 16; i++)
				{
					float x = from + (to - from) * (float)i / 16f;
					float x2 = from + (to - from) * (float)(i + 1) / 16f;
					Line(hinge + new Vector3(MathF.Cos(x), MathF.Sin(x), 0f) * radius, hinge + new Vector3(MathF.Cos(x2), MathF.Sin(x2), 0f) * radius);
				}
			}
			void Arrow(Vector3 from, Vector3 to)
			{
				Line(from, to);
				Vector3 vector2 = Vector3.Normalize(to - from);
				Vector3 vector3 = ((Vector3.Cross(vector2, Vector3.UnitY).LengthSquared() > 0.01f) ? Vector3.Normalize(Vector3.Cross(vector2, Vector3.UnitY)) : Vector3.UnitX);
				Line(to, to - vector2 * 0.25f + vector3 * 0.15f);
				Line(to, to - vector2 * 0.25f - vector3 * 0.15f);
			}
			void Line(Vector3 a, Vector3 b)
			{
				_renderer.OverlayLines.Add(new DebugLine(World(a), World(b), color));
			}
			Vector3 World(Vector3 local)
			{
				return Coordinates.GameToView(t.Position + Vector3.Transform(local * t.Scale, t.Rotation));
			}
		}
	}

	public void UpdatePreviewLights()
	{
		if (!_renderer.NightPreview)
		{
			return;
		}
		_lightScratch.Clear();
		Vector3 eye = Camera.Eye;
		foreach (AuthoredElement value4 in Elements.Values)
		{
			if (value4.Properties.Kind == ElementKind.Light)
			{
				PlacementTransform placementTransform = ((_previews != null && _previews.TryGetValue(value4.Id, out var value)) ? value : value4.Transform);
				Add(placementTransform.Position, placementTransform.Rotation, value4.Properties);
			}
		}
		foreach (SectorRender value5 in _sectorRender.Values)
		{
			MarkerEntry[] markers = value5.Markers;
			for (int i = 0; i < markers.Length; i++)
			{
				MarkerEntry markerEntry = markers[i];
				ElementProperties properties = markerEntry.Properties;
				if ((object)properties != null && properties.Kind == ElementKind.Light)
				{
					Vector3 gamePosition = Coordinates.ViewToGame(markerEntry.Position);
					Quaternion rotation = markerEntry.Rotation;
					if (_previews != null && _previews.TryGetValue(markerEntry.Id, out var value2))
					{
						gamePosition = value2.Position;
						rotation = value2.Rotation;
					}
					Add(gamePosition, rotation, properties);
				}
			}
		}
		foreach (PlayingEffect value6 in _effects.Values)
		{
			FxPlayback playback = value6.Playback;
			if (playback == null)
			{
				continue;
			}
			List<FxLightState> lights = playback.Lights;
			if (lights == null || lights.Count <= 0)
			{
				continue;
			}
			foreach (FxLightState light in playback.Lights)
			{
				Vector3 vector = Coordinates.GameToView(value6.Position + Vector3.Transform(light.Offset, value6.Rotation));
				float num = Vector3.Distance(vector, eye);
				if (!(num - light.Radius > 150f))
				{
					_lightScratch.Add((num, new D3DRenderer.PreviewLight
					{
						Position = vector,
						Radius = light.Radius,
						Color = light.Color * (light.Intensity / 45f),
						Direction = Vector3.UnitY,
						CosOuter = -1f,
						CosInner = 1f
					}));
				}
			}
		}
		_lightScratch.Sort(((float Distance, D3DRenderer.PreviewLight Light) a, (float Distance, D3DRenderer.PreviewLight Light) b) => a.Distance.CompareTo(b.Distance));
		_renderer.SetPreviewLights((from l in _lightScratch.Take(256)
			select l.Light).ToArray());
		void Add(Vector3 p2, Quaternion quaternion, ElementProperties p)
		{
			Vector3 vector2 = Coordinates.GameToView(p2);
			float num2 = Vector3.Distance(vector2, eye);
			if (!(num2 - p.Radius > 150f))
			{
				Vector3 value3 = Coordinates.GameToView(Vector3.Transform(Vector3.UnitY, (quaternion == default(Quaternion)) ? Quaternion.Identity : quaternion));
				_lightScratch.Add((num2, new D3DRenderer.PreviewLight
				{
					Position = vector2,
					Radius = p.Radius,
					Color = p.DisplayColor * (p.Intensity / 45f),
					Spot = ((p.LightType == LightKind.Spot) ? 1 : 0),
					Direction = Vector3.Normalize(value3),
					CosOuter = MathF.Cos(Math.Min(p.OuterAngle, 179f) * (float)Math.PI / 360f),
					CosInner = MathF.Cos(Math.Min(p.InnerAngle, 179f) * (float)Math.PI / 360f)
				}));
			}
		}
	}

	private ElevatorDefinition? ElevatorById(string id)
	{
		if (!(_elevatorPreview?.Id == id))
		{
			return Elevators.GetValueOrDefault(id);
		}
		return _elevatorPreview;
	}

	public static string? ElevatorIdOf(string? placementId)
	{
		if (placementId == null || !placementId.StartsWith("elevator:", StringComparison.Ordinal))
		{
			return null;
		}
		string[] array = placementId.Substring("elevator:".Length).Split(':');
		if (array.Length < 2)
		{
			return null;
		}
		return array[0] + ":" + array[1];
	}

	public static int ElevatorFloorOf(string? placementId)
	{
		if (ElevatorIdOf(placementId) == null || !int.TryParse(placementId.Substring(placementId.LastIndexOf(':') + 1), out var result))
		{
			return -1;
		}
		return result;
	}

	private int ShownFloor(ElevatorDefinition e)
	{
		if (!(e.Id == SelectedElevatorId) || SelectedElevatorFloor < 0 || SelectedElevatorFloor >= e.Floors.Length)
		{
			return Math.Clamp(e.StartFloor, 0, e.Floors.Length - 1);
		}
		return SelectedElevatorFloor;
	}

	public static string FloorHeightText(ElevatorDefinition e, int floor)
	{
		if (floor != 0)
		{
			return $"+{e.Floors[floor].Height:0.0} m";
		}
		return "0.0 m";
	}

	private IEnumerable<ElevatorPiece> ElevatorPieces(ElevatorDefinition e)
	{
		ElevatorType type = e.TypeInfo;
		string style = ElevatorTypes.Style(type, e.CabinAppearance);
		EntityVisual entityVisual = DoorVisual(type.Template, e.CabinAppearance);
		if ((object)entityVisual != null)
		{
			ImmutableArray<EntityPart> moving = entityVisual.Parts.Where((EntityPart p) => p.Moving).ToImmutableArray();
			ImmutableArray<EntityPart> parts = entityVisual.Parts.Where((EntityPart p) => !p.Moving).ToImmutableArray();
			if (!parts.IsEmpty)
			{
				yield return new ElevatorPiece("elevator:" + e.Id + ":frame:-1", -1, parts, ElevatorLayout.Cabin(e, Math.Clamp(e.StartFloor, 0, e.Floors.Length - 1)));
			}
			if (!moving.IsEmpty)
			{
				yield return new ElevatorPiece("elevator:" + e.Id + ":cabin:-1", -1, moving, ElevatorLayout.Cabin(e, ShownFloor(e)));
			}
		}
		EntityVisual panel = DoorVisual("base\\gameplay\\devices\\elevators\\terminals\\elevator_floor_terminal_1.ent", ElevatorTypes.PanelAppearance(style));
		EntityVisual door = (type.HasLandingDoor ? DoorVisual(type.LandingDoor, ElevatorTypes.LandingDoorLook(type, style)) : null);
		for (int i = 0; i < e.Floors.Length; i++)
		{
			if ((object)panel != null)
			{
				yield return new ElevatorPiece($"{"elevator:"}{e.Id}:panel:{i}", i, panel.Parts, ElevatorLayout.Panel(e, i));
			}
			if ((object)door != null)
			{
				PlacementTransform? placementTransform = ElevatorLayout.LandingDoor(e, i);
				if (placementTransform.HasValue)
				{
					PlacementTransform valueOrDefault = placementTransform.GetValueOrDefault();
					yield return new ElevatorPiece($"{"elevator:"}{e.Id}:door:{i}", i, door.Parts, valueOrDefault);
				}
			}
		}
	}

	private IEnumerable<ScenePlacement> ElevatorMeshes()
	{
		foreach (ElevatorDefinition e in Elevators.Values)
		{
			foreach (ElevatorPiece piece in ElevatorPieces(e))
			{
				for (int i = 0; i < piece.Parts.Length; i++)
				{
					yield return new ScenePlacement($"{piece.Id}#{i}", e.Name, piece.Parts[i].Mesh, piece.Transform.Apply(piece.Parts[i].Local), null, Deleted: false, SourceMismatch: false, null);
				}
			}
		}
	}

	private IEnumerable<EntityPart> ElevatorSurfaceParts()
	{
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		foreach (ElevatorDefinition value in Elevators.Values)
		{
			Bounds3 bounds = ElevatorLayout.Bounds(value);
			if (Vector3.DistanceSquared(Vector3.Clamp(eye, bounds.Min, bounds.Max), eye) > 14400f)
			{
				continue;
			}
			foreach (ElevatorPiece item in ElevatorPieces(value))
			{
				foreach (EntityPart part in item.Parts)
				{
					yield return part;
				}
			}
		}
	}

	private void AddElevatorInstances(List<RenderPlacement> instances)
	{
		foreach (ElevatorDefinition value in Elevators.Values)
		{
			if (!IsShown(value.Id))
			{
				continue;
			}
			ElevatorDefinition elevatorDefinition = ElevatorById(value.Id) ?? value;
			bool flag = elevatorDefinition.Id == SelectedElevatorId;
			foreach (ElevatorPiece item in ElevatorPieces(elevatorDefinition))
			{
				string id = item.Id;
				PlacementTransform transform = item.Transform;
				bool selected = flag && (SelectedElevatorFloor < 0 || item.Floor == SelectedElevatorFloor || item.Id.Contains(":cabin:", StringComparison.Ordinal));
				ImmutableArray<EntityPart> parts = item.Parts;
				AddInstance(instances, id, null, transform, selected, default, parts);
			}
		}
	}

	private void UpdateElevators()
	{
		string selectedElevatorId = SelectedElevatorId;
		if (selectedElevatorId != null && !Elevators.ContainsKey(selectedElevatorId))
		{
			SelectedElevatorId = null;
			SelectedElevatorFloor = -1;
			_elevatorPreview = null;
			ElevatorVersion++;
			_sceneDirty = true;
		}
		else
		{
			ElevatorDefinition selectedElevator = SelectedElevator;
			if ((object)selectedElevator != null && SelectedElevatorFloor >= selectedElevator.Floors.Length)
			{
				SelectedElevatorFloor = -1;
				ElevatorVersion++;
			}
		}
	}

	public void SelectElevator(string? id, int floor = -1)
	{
		if (id != null && !Elevators.ContainsKey(id))
		{
			id = null;
		}
		ElevatorDefinition elevatorDefinition = ((id == null) ? null : Elevators[id]);
		SelectedElevatorId = id;
		_elevatorPreview = null;
		SelectedElevatorFloor = (((object)elevatorDefinition != null && floor >= 0 && floor < elevatorDefinition.Floors.Length) ? floor : (-1));
		if (id != null)
		{
			if (SelectedRoadId != null)
			{
				SelectRoad(null);
			}
			if (_selection.Count > 0)
			{
				Select(null);
			}
		}
		_sceneDirty = true;
		ElevatorVersion++;
	}

	public void SelectElevatorFloor(int floor)
	{
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator != null)
		{
			SelectedElevatorFloor = ((floor >= 0 && floor < selectedElevator.Floors.Length) ? floor : (-1));
			_sceneDirty = true;
			ElevatorVersion++;
		}
	}

	public (string Id, int Floor)? ElevatorFloorAt(Vector2 pixel, Vector2 viewport)
	{
		foreach (var (item, item2, vector, vector2) in ElevatorLabelRects)
		{
			if (pixel.X >= vector.X && pixel.X <= vector2.X && pixel.Y >= vector.Y && pixel.Y <= vector2.Y)
			{
				return (item, item2);
			}
		}
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator != null)
		{
			CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
			if (renderedWorldCamera.HasValue)
			{
				CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
				(string, int)? result = null;
				float num = 14f;
				for (int i = 0; i < selectedElevator.Floors.Length; i++)
				{
					Vector2? vector3 = Project(FloorHandle(selectedElevator, i), valueOrDefault, viewport);
					if (vector3.HasValue)
					{
						Vector2 valueOrDefault2 = vector3.GetValueOrDefault();
						if (Vector2.Distance(valueOrDefault2, pixel) < num)
						{
							result = (selectedElevator.Id, i);
							num = Vector2.Distance(valueOrDefault2, pixel);
						}
					}
				}
				return result;
			}
		}
		return null;
	}

	private static Vector3 FloorHandle(ElevatorDefinition e, int floor)
	{
		return ElevatorLayout.World(e, new Vector3(e.TypeInfo.DoorCenter, e.TypeInfo.FrontY - 0.06f, e.Floors[floor].Height + 0.05f));
	}

	public IReadOnlyList<ElevatorLabel> ElevatorLabels(Vector2 viewport)
	{
		_elevatorLabels.Clear();
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			if (Elevators.Count != 0)
			{
				Vector3 value = Coordinates.ViewToGame(Camera.Eye);
				foreach (ElevatorDefinition value2 in Elevators.Values)
				{
					if (!IsShown(value2.Id))
					{
						continue;
					}
					ElevatorDefinition elevatorDefinition = ElevatorById(value2.Id) ?? value2;
					ElevatorType typeInfo = elevatorDefinition.TypeInfo;
					if (elevatorDefinition.Id == SelectedElevatorId)
					{
						for (int num = elevatorDefinition.Floors.Length - 1; num >= 0; num--)
						{
							Vector2? vector = Project(ElevatorLayout.World(elevatorDefinition, new Vector3(typeInfo.Max.X + 0.06f + 0.3f, typeInfo.FrontY, elevatorDefinition.Floors[num].Height + 0.15f)), valueOrDefault, viewport);
							if (vector.HasValue)
							{
								Vector2 valueOrDefault2 = vector.GetValueOrDefault();
								_elevatorLabels.Add(new ElevatorLabel(valueOrDefault2, $"{num}  {elevatorDefinition.Floors[num].Name}", FloorHeightText(elevatorDefinition, num) + ((num == elevatorDefinition.StartFloor) ? Loc.T(" · cabin waits here") : ""), elevatorDefinition.Id, num, num == SelectedElevatorFloor, Title: false));
							}
						}
					}
					else
					{
						if (!ElevatorMode)
						{
							continue;
						}
						float item = ElevatorLayout.Extent(elevatorDefinition).Top;
						Vector3 vector2 = ElevatorLayout.World(elevatorDefinition, new Vector3(0f, 0f, item + 0.5f));
						if (Vector3.Distance(vector2, value) < 300f)
						{
							Vector2? vector = Project(vector2, valueOrDefault, viewport);
							if (vector.HasValue)
							{
								Vector2 valueOrDefault3 = vector.GetValueOrDefault();
								_elevatorLabels.Add(new ElevatorLabel(valueOrDefault3, elevatorDefinition.Name, Loc.F("{0} floors", elevatorDefinition.Floors.Length), elevatorDefinition.Id, -1, Selected: false, Title: true));
							}
						}
					}
				}
				return _elevatorLabels;
			}
		}
		return _elevatorLabels;
	}

	public void ArmElevator(ElevatorStamp? stamp)
	{
		ArmedElevator = stamp;
		_elevatorGhost = null;
		ElevatorVersion++;
		Status = (((object)stamp == null) ? "" : Loc.F("Click on the ground where the {0} goes: its doors face you. Esc to stop.", stamp.Type.Name.ToLowerInvariant()));
	}

	public void UpdateElevatorGhost(Vector2? pixel, Vector2 viewport)
	{
		(Vector3 Point, float Yaw)? elevatorGhost = _elevatorGhost;
		_elevatorGhost = null;
		if ((object)ArmedElevator != null && pixel.HasValue)
		{
			Vector2 valueOrDefault = pixel.GetValueOrDefault();
			Vector3 vector = ElevatorGroundPoint(valueOrDefault, viewport);
			_elevatorGhost = (vector, FacingCameraYaw(vector));
		}
		(Vector3, float)? tuple = elevatorGhost;
		(Vector3, float)? elevatorGhost2 = _elevatorGhost;
		bool hasValue = tuple.HasValue;
		if (hasValue == elevatorGhost2.HasValue)
		{
			if (!hasValue)
			{
				return;
			}
			(Vector3, float) valueOrDefault2 = tuple.GetValueOrDefault();
			(Vector3, float) valueOrDefault3 = elevatorGhost2.GetValueOrDefault();
			if (!(valueOrDefault2.Item1 != valueOrDefault3.Item1) && valueOrDefault2.Item2 == valueOrDefault3.Item2)
			{
				return;
			}
		}
		_sceneDirty = true;
	}

	public string? CreateElevator(Vector3 point, ElevatorType type, string appearance = "", float? yaw = null, IReadOnlyList<ElevatorFloor>? floors = null, string? name = null)
	{
		string id = EditorDocument.NewElevatorId();
		string text = name?.Trim();
		ElevatorDefinition start = new ElevatorDefinition(id, (text != null && text.Length > 0) ? text : UniqueElevatorName(type.Name), type.Key, point, yaw ?? FacingCameraYaw(point), ImmutableCollectionsMarshal.AsImmutableArray(new ElevatorFloor[2]
		{
			new ElevatorFloor(0f, ElevatorDefinition.DefaultFloorName(0)),
			new ElevatorFloor(4f, ElevatorDefinition.DefaultFloorName(1))
		}))
		{
			Appearance = ((appearance == type.DefaultAppearance) ? "" : appearance)
		};
		if (floors != null && floors.Count >= 2)
		{
			start = start.WithFloors(floors, 0);
		}
		string id2 = null;
		if (!Apply(() =>
		{
			id2 = Document.AddElevator(start);
		}))
		{
			return null;
		}
		SelectElevator(id2);
		_nextPlan = 0.0;
		return id2;
	}

	public static ElevatorType? CabinTypeOf(AuthoredElement? element)
	{
		ElementKind? elementKind = element?.Properties.Kind;
		bool flag;
		if (elementKind.HasValue)
		{
			ElementKind valueOrDefault = elementKind.GetValueOrDefault();
			if ((uint)(valueOrDefault - 5) <= 1u)
			{
				flag = true;
				goto IL_003c;
			}
		}
		flag = false;
		goto IL_003c;
		IL_003c:
		if (!flag)
		{
			return null;
		}
		return ElevatorTypes.FindByTemplate(element.Properties.Resource);
	}

	public string? ConvertToElevator(string elementId)
	{
		if (Elements.TryGetValue(elementId, out AuthoredElement element))
		{
			ElevatorType type = CabinTypeOf(element);
			if ((object)type != null)
			{
				string id = null;
				if (!Apply(() =>
				{
					id = Document.ReplaceElementWithElevator(elementId, ElevatorTypes.FromCabin(EditorDocument.NewElevatorId(), UniqueElevatorName(type.Name), type, element.Transform, element.Properties.Appearance));
				}))
				{
					return null;
				}
				SelectElevator(id);
				_nextPlan = 0.0;
				Status = Loc.T("It is now a working elevator with two floors. Click on each level of the building where it stops (Elevators tool, 9), or set the floors in the Inspector.");
				return id;
			}
		}
		return null;
	}

	private string UniqueElevatorName(string name)
	{
		HashSet<string> hashSet = Elevators.Values.Select((ElevatorDefinition e) => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (!hashSet.Contains(name))
		{
			return name;
		}
		int num = 2;
		while (hashSet.Contains($"{name} {num}"))
		{
			num++;
		}
		return $"{name} {num}";
	}

	private float FacingCameraYaw(Vector3 point)
	{
		Vector3 vector = Coordinates.ViewToGame(Camera.Eye);
		Vector2 vector2 = new Vector2(vector.X - point.X, vector.Y - point.Y);
		if (vector2.LengthSquared() < 0.0001f)
		{
			return 0f;
		}
		return MathF.Round(MathF.Atan2(vector2.X, 0f - vector2.Y) * 180f / (float)Math.PI / 15f) * 15f;
	}

	public Vector3 ElevatorGroundPoint(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Ray3 ray2 = new Ray3(ray.Origin + valueOrDefault.Origin, ray.Direction);
			float? num = Grid.Raycast(ray2, 1500f, null, "elevator:");
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				return Coordinates.ViewToGame(ray2.Origin + ray2.Direction * valueOrDefault2);
			}
		}
		return Coordinates.ViewToGame(Camera.Eye + Camera.Forward * 20f);
	}

	public void ElevatorClick(Vector2 pixel, Vector2 viewport)
	{
		ElevatorStamp armedElevator = ArmedElevator;
		if ((object)armedElevator != null)
		{
			if (CreateElevator(ElevatorGroundPoint(pixel, viewport), armedElevator.Type, armedElevator.Appearance) != null)
			{
				ArmedElevator = null;
				_elevatorGhost = null;
				ElevatorVersion++;
				Status = Loc.T("Elevator placed with two floors. Click on each level of the building where it should stop (a floor is added at that height), or set the floors in the Inspector.");
			}
			return;
		}
		(string, int)? tuple = ElevatorFloorAt(pixel, viewport);
		if (tuple.HasValue)
		{
			(string, int) valueOrDefault = tuple.GetValueOrDefault();
			SelectElevator(valueOrDefault.Item1, valueOrDefault.Item2);
			return;
		}
		string placementId = HitTest(pixel, viewport);
		string text = ElevatorIdOf(placementId);
		if (text != null)
		{
			SelectElevator(text, ElevatorFloorOf(placementId));
			return;
		}
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator != null)
		{
			Vector3 vector = ElevatorGroundPoint(pixel, viewport);
			if (Vector2.Distance(new Vector2(vector.X, vector.Y), new Vector2(selectedElevator.Position.X, selectedElevator.Position.Y)) > 30f)
			{
				SelectElevator(null);
				Status = Loc.T("Click a level of the building near the elevator to add a floor there; farther away, the elevator is deselected.");
			}
			else
			{
				AddElevatorFloorAt(vector.Z);
			}
		}
		else
		{
			Status = Loc.T("Choose an elevator type in Add ▸ Elevators, then click on the ground. Click an elevator to edit it.");
		}
	}

	private bool CommitElevator(ElevatorDefinition e, string name)
	{
		_elevatorPreview = null;
		bool result = Apply(() =>
		{
			Document.UpdateElevator(e, name);
		});
		ElevatorVersion++;
		_sceneDirty = true;
		return result;
	}

	private bool EditElevator(Func<ElevatorDefinition, ElevatorDefinition> change, string name)
	{
		string selectedElevatorId = SelectedElevatorId;
		if (selectedElevatorId != null && Elevators.TryGetValue(selectedElevatorId, out ElevatorDefinition value))
		{
			return CommitElevator(change(value), name);
		}
		return false;
	}

	public bool AddElevatorFloorAt(float worldZ, string? name = null)
	{
		string selectedElevatorId = SelectedElevatorId;
		if (selectedElevatorId == null || !Elevators.TryGetValue(selectedElevatorId, out ElevatorDefinition value))
		{
			return false;
		}
		float num = MathF.Round((worldZ - value.Position.Z) / 0.05f) * 0.05f;
		int num2 = 0;
		for (int i = 1; i < value.Floors.Length; i++)
		{
			if (MathF.Abs(value.Floors[i].Height - num) < MathF.Abs(value.Floors[num2].Height - num))
			{
				num2 = i;
			}
		}
		float num3 = MathF.Abs(value.Floors[num2].Height - num);
		if (num3 < 2.5f)
		{
			SelectElevatorFloor(num2);
			Status = ((num3 < 0.3f) ? Loc.F("“{0}” is already there: selected.", value.Floors[num2].Name) : Loc.F("“{0}” is {1:0.0} m from there (floors are at least {2:0.0} m apart): selected, drag its gizmo to adjust it.", value.Floors[num2].Name, num3, 2.5f));
			return false;
		}
		if (value.Floors.Length >= 40)
		{
			Status = Loc.F("An elevator serves {0} floors at most.", 40);
			return false;
		}
		ImmutableArray<ElevatorFloor> floors = value.Floors;
		string text = name?.Trim();
		ImmutableArray<ElevatorFloor> immutableArray = floors.Add(new ElevatorFloor(num, (text != null && text.Length > 0) ? text : Loc.T("Floor 1")));
		ElevatorDefinition elevatorDefinition = value.WithFloors(immutableArray, value.StartFloor, out int[] order);
		if (!CommitElevator(elevatorDefinition, Loc.T("Add floor")))
		{
			return false;
		}
		SelectedElevatorFloor = order[^1];
		Status = Loc.F("“{0}” added, {1}. Click another level for more.", elevatorDefinition.Floors[order[^1]].Name, FloorHeightText(elevatorDefinition, order[^1]));
		return true;
	}

	public void AddElevatorFloor(bool above)
	{
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator != null)
		{
			float num;
			if (selectedElevator.Floors.Length < 2)
			{
				num = 4f;
			}
			else if (!above)
			{
				num = selectedElevator.Floors[1].Height - selectedElevator.Floors[0].Height;
			}
			else
			{
				ImmutableArray<ElevatorFloor> floors = selectedElevator.Floors;
				float height = floors[floors.Length - 1].Height;
				ImmutableArray<ElevatorFloor> floors2 = selectedElevator.Floors;
				num = height - floors2[floors2.Length - 2].Height;
			}
			float val = num;
			val = Math.Max(val, 2.5f);
			float z = selectedElevator.Position.Z;
			float num2;
			if (!above)
			{
				num2 = selectedElevator.Floors[0].Height - val;
			}
			else
			{
				ImmutableArray<ElevatorFloor> floors = selectedElevator.Floors;
				num2 = floors[floors.Length - 1].Height + val;
			}
			AddElevatorFloorAt(z + num2);
		}
	}

	public void SetElevatorFloor(int index, float? height = null, string? name = null, bool? door = null)
	{
		string selectedElevatorId = SelectedElevatorId;
		if (selectedElevatorId == null || !Elevators.TryGetValue(selectedElevatorId, out ElevatorDefinition value) || index < 0 || index >= value.Floors.Length)
		{
			return;
		}
		ElevatorFloor elevatorFloor = value.Floors[index];
		ElevatorFloor elevatorFloor2 = elevatorFloor with
		{
			Height = (height ?? elevatorFloor.Height)
		};
		string text = name?.Trim();
		elevatorFloor2.Name = ((text != null && text.Length > 0) ? text : elevatorFloor.Name);
		elevatorFloor2.Door = door ?? elevatorFloor.Door;
		ElevatorFloor elevatorFloor3 = elevatorFloor2;
		if (!(elevatorFloor3 == elevatorFloor))
		{
			ElevatorDefinition e = value.WithFloors(value.Floors.SetItem(index, elevatorFloor3), value.StartFloor, out int[] order);
			string name2;
			if (height.HasValue)
			{
				name2 = Loc.T("Move floor");
			}
			else
			{
				name2 = ((name != null) ? Loc.T("Rename floor") : Loc.T("Floor door"));
			}
			if (CommitElevator(e, name2))
			{
				SelectedElevatorFloor = order[index];
			}
		}
	}

	public void RemoveElevatorFloor(int index)
	{
		string selectedElevatorId = SelectedElevatorId;
		if (selectedElevatorId == null || !Elevators.TryGetValue(selectedElevatorId, out ElevatorDefinition value) || index < 0 || index >= value.Floors.Length)
		{
			return;
		}
		if (value.Floors.Length <= 2)
		{
			Status = Loc.T("An elevator needs two floors: delete the elevator instead.");
			return;
		}
		int start = ((value.StartFloor != index) ? ((value.StartFloor > index) ? (value.StartFloor - 1) : value.StartFloor) : 0);
		if (CommitElevator(value.WithFloors(value.Floors.RemoveAt(index), start), Loc.T("Delete floor")))
		{
			SelectedElevatorFloor = -1;
			Status = Loc.F("“{0}” removed.", value.Floors[index].Name);
		}
	}

	public void SetElevatorFloors(int count, float spacing)
	{
		string selectedElevatorId = SelectedElevatorId;
		if (selectedElevatorId == null || !Elevators.TryGetValue(selectedElevatorId, out ElevatorDefinition e))
		{
			return;
		}
		if (count < 2 || count > 40)
		{
			Error = Loc.F("Between 2 and {0} floors.", 40);
			return;
		}
		if (!(spacing >= 2.5f) || spacing * (float)(count - 1) > 600f)
		{
			Error = Loc.F("Floors are at least {0:0.0} m apart (and {1:0} m in all).", 2.5f, 600f);
			return;
		}
		ElevatorFloor[] floors = Enumerable.Range(0, count).Select((int i) =>
		{
			if (i >= e.Floors.Length)
			{
				return new ElevatorFloor((float)i * spacing, ElevatorDefinition.DefaultFloorName(i));
			}
			ImmutableArray<ElevatorFloor> floors2 = e.Floors;
			return floors2[i] with
			{
				Height = (float)i * spacing
			};
		}).ToArray();
		if (CommitElevator(e.WithFloors(floors, Math.Min(e.StartFloor, count - 1)), Loc.T("Set floors")))
		{
			SelectedElevatorFloor = -1;
			Status = Loc.F("{0} floors, {1:0.0#} m apart.", count, spacing);
		}
	}

	public void ReplaceElevatorFloors(IReadOnlyList<ElevatorFloor> floors)
	{
		if (floors.Count < 2)
		{
			Error = Loc.T("An elevator needs at least two floors.");
		}
		else if (EditElevator((ElevatorDefinition e) => e.WithFloors(floors, Math.Min(e.StartFloor, floors.Count - 1)), Loc.T("Set floors")))
		{
			SelectedElevatorFloor = -1;
		}
	}

	public void SetElevatorType(string key)
	{
		ElevatorType elevatorType = ElevatorTypes.Find(key);
		if ((object)elevatorType != null)
		{
			EditElevator((ElevatorDefinition e) => (!(e.Type == key)) ? (e with
			{
				Type = key,
				Appearance = ""
			}) : e, Loc.T("Change elevator type"));
			Status = (elevatorType.HasLandingDoor ? Loc.F("{0}: landing doors on every floor.", elevatorType.Name) : Loc.F("{0}: an open cabin, no landing doors.", elevatorType.Name));
		}
	}

	public void SetElevatorAppearance(string appearance)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			Appearance = ((appearance == e.TypeInfo.DefaultAppearance) ? "" : appearance)
		}, Loc.T("Change elevator look"));
	}

	public void SetElevatorSpeed(float speed)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			Speed = speed
		}, Loc.T("Elevator speed"));
	}

	public void SetElevatorStartFloor(int floor)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			StartFloor = floor
		}, Loc.T("Elevator starting floor"));
	}

	public void SetElevatorPanelSide(bool left)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			PanelOnLeft = left
		}, Loc.T("Call panel side"));
	}

	public void SetElevatorShaft(bool shaft)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			Shaft = shaft
		}, shaft ? Loc.T("Shaft walls on") : Loc.T("Shaft walls off"));
	}

	public void SetElevatorYaw(float yaw)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			Yaw = yaw
		}, Loc.T("Turn elevator"));
	}

	public void RotateElevator(float degrees)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			Yaw = e.Yaw + degrees
		}, Loc.T("Turn elevator"));
	}

	public void SetElevatorPosition(Vector3 position)
	{
		EditElevator((ElevatorDefinition e) => e with
		{
			Position = position
		}, Loc.T("Move elevator"));
	}

	public void RenameElevator(string name)
	{
		if (name.Trim().Length > 0)
		{
			EditElevator((ElevatorDefinition e) => e with
			{
				Name = name.Trim()
			}, Loc.T("Rename elevator"));
		}
	}

	public void DeleteSelectedElevator()
	{
		string id = SelectedElevatorId;
		if (id != null && Apply(() =>
		{
			Document.DeleteElevator(id);
		}))
		{
			SelectElevator(null);
			Status = Loc.T("Elevator deleted (Ctrl+Z brings it back).");
		}
	}

	public string? DuplicateSelectedElevator()
	{
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator == null)
		{
			return null;
		}
		ElevatorType typeInfo = selectedElevator.TypeInfo;
		ElevatorDefinition copy = selectedElevator with
		{
			Id = EditorDocument.NewElevatorId(),
			Name = UniqueElevatorName(selectedElevator.Name),
			Position = ElevatorLayout.World(selectedElevator, new Vector3(typeInfo.Max.X - typeInfo.Min.X + 1f, 0f, 0f))
		};
		string id = null;
		if (!Apply(() =>
		{
			id = Document.AddElevator(copy);
		}))
		{
			return null;
		}
		SelectElevator(id);
		return id;
	}

	public void SnapElevatorToGround()
	{
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator == null)
		{
			return;
		}
		float? num = Grid.Ground(Coordinates.GameToView(selectedElevator.Position), 2f, 600f, "elevator:");
		if (num.HasValue)
		{
			float ground = num.GetValueOrDefault();
			EditElevator((ElevatorDefinition x) =>
			{
				ElevatorDefinition elevatorDefinition = x with { };
				Vector3 position = x.Position;
				position.Z = ground;
				elevatorDefinition.Position = position;
				return elevatorDefinition;
			}, Loc.T("Elevator to ground"));
		}
		else
		{
			Status = Loc.T("No surface found below the elevator.");
		}
	}

	public Matrix4x4? ElevatorGizmo(bool floor)
	{
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator == null || IsLocked(selectedElevator.Id))
		{
			return null;
		}
		return new PlacementTransform((floor && SelectedElevatorFloor >= 0 && SelectedElevatorFloor < selectedElevator.Floors.Length) ? ElevatorLayout.World(selectedElevator, new Vector3(0f, 0f, selectedElevator.Floors[SelectedElevatorFloor].Height)) : selectedElevator.Position, ElevatorLayout.Rotation(selectedElevator), Vector3.One).ViewMatrix;
	}

	public void PreviewElevatorGizmo(Matrix4x4 view, bool floor)
	{
		string selectedElevatorId = SelectedElevatorId;
		if (selectedElevatorId != null && Elevators.TryGetValue(selectedElevatorId, out ElevatorDefinition value))
		{
			PlacementTransform placementTransform;
			try
			{
				placementTransform = PlacementTransform.FromViewMatrix(view);
			}
			catch (InvalidDataException)
			{
				return;
			}
			if (floor && SelectedElevatorFloor >= 0 && SelectedElevatorFloor < value.Floors.Length)
			{
				int selectedElevatorFloor = SelectedElevatorFloor;
				float min = ((selectedElevatorFloor > 0) ? (value.Floors[selectedElevatorFloor - 1].Height + 2.5f) : (-300f));
				float max = ((selectedElevatorFloor < value.Floors.Length - 1) ? (value.Floors[selectedElevatorFloor + 1].Height - 2.5f) : 300f);
				float height = Math.Clamp(placementTransform.Position.Z - value.Position.Z, min, max);
				ElevatorDefinition elevatorDefinition = value with { };
				ImmutableArray<ElevatorFloor> floors = value.Floors;
				ImmutableArray<ElevatorFloor> floors2 = value.Floors;
				elevatorDefinition.Floors = floors.SetItem(selectedElevatorFloor, floors2[selectedElevatorFloor] with
				{
					Height = height
				});
				_elevatorPreview = elevatorDefinition;
			}
			else
			{
				Vector3 vector = Vector3.Transform(Vector3.UnitY, placementTransform.Rotation);
				float yaw = MathF.Atan2(0f - vector.X, vector.Y) * 180f / (float)Math.PI;
				_elevatorPreview = value with
				{
					Position = placementTransform.Position,
					Yaw = yaw
				};
			}
			_sceneDirty = true;
		}
	}

	public void CommitElevatorPreview()
	{
		ElevatorDefinition elevatorPreview = _elevatorPreview;
		if ((object)elevatorPreview != null)
		{
			int selectedElevatorFloor = SelectedElevatorFloor;
			ElevatorDefinition e = elevatorPreview.WithFloors(elevatorPreview.Floors, elevatorPreview.StartFloor, out int[] order);
			if (CommitElevator(e, (selectedElevatorFloor >= 0) ? Loc.T("Move floor") : Loc.T("Move elevator")) && selectedElevatorFloor >= 0 && selectedElevatorFloor < order.Length)
			{
				SelectedElevatorFloor = order[selectedElevatorFloor];
			}
		}
	}

	public void CancelElevatorPreview()
	{
		_elevatorPreview = null;
		_sceneDirty = true;
	}

	public void FrameElevator(ElevatorDefinition e)
	{
		(float Bottom, float Top) tuple = ElevatorLayout.Extent(e);
		float item = tuple.Bottom;
		float item2 = tuple.Top;
		float num = item2 - item;
		Vector3 vector = ElevatorLayout.World(e, new Vector3(0f, -1f, 0f)) - e.Position;
		Vector3 vector2 = e.Position + new Vector3(0f, 0f, (item + item2) / 2f);
		float num2 = Math.Clamp(num * 1.1f + 6f, 12f, 500f);
		LookFrom(vector2 + vector * num2 + new Vector3(0f, 0f, num * 0.15f), vector2, e.Name);
	}

	public void GoToElevatorFloor(int floor)
	{
		ElevatorDefinition selectedElevator = SelectedElevator;
		if ((object)selectedElevator != null && floor >= 0 && floor < selectedElevator.Floors.Length)
		{
			SelectElevatorFloor(floor);
			float height = selectedElevator.Floors[floor].Height;
			float frontY = selectedElevator.TypeInfo.FrontY;
			LookFrom(ElevatorLayout.World(selectedElevator, new Vector3(0f, frontY - 6f, height + 1.7f)), ElevatorLayout.World(selectedElevator, new Vector3(0f, frontY, height + 1.3f)), selectedElevator.Floors[floor].Name);
		}
	}

	private void LookFrom(Vector3 eye, Vector3 target, string name)
	{
		Vector3 value = Coordinates.GameToView(target) - Coordinates.GameToView(eye);
		if (!(value.LengthSquared() < 1E-06f))
		{
			value = Vector3.Normalize(value);
			float pitch = Math.Clamp(MathF.Asin(Math.Clamp(0f - value.Y, -1f, 1f)), -1.5f, 1.5f);
			float yaw = MathF.Atan2(0f - value.X, 0f - value.Z);
			GoTo(new CameraBookmark(name, eye.X, eye.Y, eye.Z, yaw, pitch));
		}
	}

	private void BuildElevatorOverlay()
	{
		(Vector3, float)? elevatorGhost = _elevatorGhost;
		if (elevatorGhost.HasValue)
		{
			(Vector3, float) valueOrDefault = elevatorGhost.GetValueOrDefault();
			ElevatorStamp armedElevator = ArmedElevator;
			if ((object)armedElevator != null)
			{
				ElevatorDefinition e = new ElevatorDefinition("l:ghost", "ghost", armedElevator.Type.Key, valueOrDefault.Item1, valueOrDefault.Item2, ImmutableCollectionsMarshal.AsImmutableArray(new ElevatorFloor[2]
				{
					new ElevatorFloor(0f, "0"),
					new ElevatorFloor(4f, "1")
				}));
				DrawElevatorFrame(e, ElevatorSelectedFloor, 1f, -1, arrows: true);
			}
		}
		foreach (ElevatorDefinition value in Elevators.Values)
		{
			if (!IsShown(value.Id))
			{
				continue;
			}
			ElevatorDefinition elevatorDefinition = ElevatorById(value.Id) ?? value;
			bool flag = elevatorDefinition.Id == SelectedElevatorId;
			if (flag || ElevatorMode)
			{
				DrawElevatorFrame(elevatorDefinition, flag ? ElevatorFloorColor : ElevatorShaftColor, flag ? 1f : 0.45f, flag ? SelectedElevatorFloor : (-2), flag);
				if (flag && elevatorDefinition.Shaft)
				{
					List<DebugLine> overlayLines = _renderer.OverlayLines;
					PlacementTransform actor = new PlacementTransform(elevatorDefinition.Position, ElevatorLayout.Rotation(elevatorDefinition), Vector3.One);
					ImmutableArray<CollisionShape> shapes = ElevatorLayout.ShaftShapes(elevatorDefinition);
					long cookedSector = 0L;
					Vector4 elevatorShaftColor = ElevatorShaftColor;
					elevatorShaftColor.W = 0.5f;
					AddCollisionActor(overlayLines, null, actor, shapes, (ulong)cookedSector, elevatorShaftColor, default, 0f, 0.45f, Camera.Eye);
				}
			}
		}
	}

	private void DrawElevatorFrame(ElevatorDefinition e, Vector4 color, float alpha, int selectedFloor, bool arrows)
	{
		ElevatorType typeInfo = e.TypeInfo;
		(float Bottom, float Top) tuple = ElevatorLayout.Extent(e);
		float item = tuple.Bottom;
		float item2 = tuple.Top;
		float num = 0.06f;
		float x0 = typeInfo.Min.X - num;
		float x1 = typeInfo.Max.X + num;
		float y0 = typeInfo.Min.Y - num;
		float y1 = typeInfo.Max.Y + num;
		Vector4 vector = color;
		vector.W = 0.55f * alpha;
		Vector4 c = vector;
		(float, float)[] array = new (float, float)[4]
		{
			(x0, y0),
			(x1, y0),
			(x1, y1),
			(x0, y1)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (x2, y2) = array[i];
			Line(V(x2, y2, item), V(x2, y2, item2), c);
		}
		Rectangle(item, c);
		Rectangle(item2, c);
		vector = ElevatorCable;
		vector.W = Math.Min(1f, alpha + 0.2f);
		Vector4 c2 = vector;
		float[] array2 = new float[2] { -0.035f, 0.035f };
		foreach (float x3 in array2)
		{
			Line(V(x3, 0f, e.Floors[0].Height), V(x3, 0f, item2), c2);
		}
		Line(V(-0.25f, 0f, item2), V(0.25f, 0f, item2), c2);
		Line(V(0f, -0.25f, item2), V(0f, 0.25f, item2), c2);
		foreach (ElevatorFloor floor in e.Floors)
		{
			Line(V(-0.3f, 0f, floor.Height + 1.2f), V(0.3f, 0f, floor.Height + 1.2f), c2);
		}
		for (int j = 0; j < e.Floors.Length; j++)
		{
			float num2 = e.Floors[j].Height + 0.03f;
			bool flag = j == selectedFloor;
			Vector4 vector2;
			if (!flag)
			{
				vector = color;
				vector.W = alpha;
				vector2 = vector;
			}
			else
			{
				vector2 = ElevatorSelectedFloor;
			}
			Vector4 vector3 = vector2;
			Rectangle(num2, vector3);
			vector = vector3;
			vector.W = vector3.W * (flag ? 0.9f : 0.55f);
			Vector4 c3 = vector;
			for (float num3 = x0 - y1 + 0.4f; num3 < x1 - y0; num3 += 0.4f)
			{
				float num4 = Math.Max(x0, y0 + num3);
				float num5 = Math.Min(x1, y1 + num3);
				if (num5 > num4)
				{
					Line(V(num4, num4 - num3, num2), V(num5, num5 - num3, num2), c3);
				}
			}
			if (flag)
			{
				Rectangle(num2 + 0.04f, vector3);
				vector = vector3;
				vector.W = 0.2f;
				Vector4 color2 = vector;
				_renderer.OverlayFills.Add(new DebugTriangle(V(x0, y0, num2), V(x1, y0, num2), V(x1, y1, num2), color2));
				_renderer.OverlayFills.Add(new DebugTriangle(V(x0, y0, num2), V(x1, y1, num2), V(x0, y1, num2), color2));
			}
			if (arrows)
			{
				float num6 = Math.Min(typeInfo.DoorWidth / 2f, (x1 - x0) / 2f);
				float doorCenter = typeInfo.DoorCenter;
				Line(V(doorCenter - num6, y0, num2), V(doorCenter + num6, y0, num2), vector3);
				Line(V(doorCenter, y0, num2), V(doorCenter, y0 - 1.2f, num2), vector3);
				Line(V(doorCenter, y0 - 1.2f, num2), V(doorCenter - 0.25f, y0 - 0.9f, num2), vector3);
				Line(V(doorCenter, y0 - 1.2f, num2), V(doorCenter + 0.25f, y0 - 0.9f, num2), vector3);
			}
		}
		void Line(Vector3 a, Vector3 b, Vector4 color3)
		{
			_renderer.OverlayLines.Add(new DebugLine(a, b, color3));
		}
		void Rectangle(float z, Vector4 c4)
		{
			Line(V(x0, y0, z), V(x1, y0, z), c4);
			Line(V(x1, y0, z), V(x1, y1, z), c4);
			Line(V(x1, y1, z), V(x0, y1, z), c4);
			Line(V(x0, y1, z), V(x0, y0, z), c4);
		}
		Vector3 V(float x4, float y3, float z)
		{
			return Coordinates.GameToView(ElevatorLayout.World(e, new Vector3(x4, y3, z)));
		}
	}

	private static uint SeedOf(string id)
	{
		uint num = 2166136261u;
		foreach (char c in id)
		{
			num ^= c;
			num *= 16777619;
		}
		return num | 1;
	}

	private Task<object?> LoadEffect(string resource)
	{
		GameArchiveIndex index = Index;
		return Task.Run(() =>
		{
			if (index == null)
			{
				return (object?)null;
			}
			if (resource.EndsWith(".effect", StringComparison.OrdinalIgnoreCase))
			{
				FxEffect fxEffect = index.ReadEffect(resource);
				if (fxEffect != null)
				{
					FxEffectParticles[] particles = fxEffect.Particles;
					foreach (FxEffectParticles fxEffectParticles in particles)
					{
						index.ReadParticleSystem(fxEffectParticles.System);
					}
				}
				return fxEffect;
			}
			return index.ReadParticleSystem(resource);
		});
	}

	public void PreviewEffect(string? resource, Vector3? gamePosition = null)
	{
		if (string.IsNullOrEmpty(resource) || Index == null)
		{
			_effectPreview = null;
			return;
		}
		Vector3 vector = Coordinates.ViewToGame(Camera.Forward);
		Vector3 position = gamePosition ?? (Coordinates.ViewToGame(Camera.Eye) + vector * 6f - new Vector3(0f, 0f, 0.8f));
		_effectPreview = new PlayingEffect
		{
			Id = "preview",
			Resource = resource,
			Load = LoadEffect(resource),
			Position = position,
			Wanted = true,
			HideDistance = 1000000f
		};
	}

	public void RestartEffect(string id)
	{
		if (_effects.TryGetValue(id, out PlayingEffect value))
		{
			value.Playback?.Restart();
			value.Batches.Clear();
		}
	}

	public void UpdateEffects(float dt, double now)
	{
		if (!PlayEffects || Index == null)
		{
			if (_effects.Count > 0 || _effectBatches.Count > 0)
			{
				_effects.Clear();
				_effectBatches.Clear();
			}
			if (_effectPreview == null)
			{
				_renderer.Particles = Array.Empty<ParticleBatch>();
				EffectParticles = 0;
				return;
			}
		}
		Vector3 eye = Camera.Eye;
		Vector3 eye2 = Coordinates.ViewToGame(eye);
		if (PlayEffects && now - _effectsScanned > 0.25)
		{
			_effectsScanned = now;
			ScanEffects(eye);
		}
		_effectBatches.Clear();
		int particles = 0;
		foreach (PlayingEffect value in _effects.Values)
		{
			StepEffect(value, dt, eye2, ref particles);
		}
		PlayingEffect effectPreview = _effectPreview;
		if (effectPreview != null)
		{
			StepEffect(effectPreview, dt, eye2, ref particles);
		}
		EffectParticles = particles;
		_renderer.Particles = _effectBatches;
	}

	private void ScanEffects(Vector3 eyeView)
	{
		_effectCandidates.Clear();
		float num = ((_renderer.DrawDistance > 0f) ? MathF.Min(EffectRange, _renderer.DrawDistance) : EffectRange);
		ImmutableDictionary<string, PlacementEdit> modified = Document.Project.Changes.Modified;
		foreach (SectorRender value5 in _sectorRender.Values)
		{
			MarkerEntry[] markers = value5.Markers;
			for (int num2 = 0; num2 < markers.Length; num2++)
			{
				MarkerEntry markerEntry = markers[num2];
				ElementProperties properties = markerEntry.Properties;
				bool flag;
				if ((object)properties != null)
				{
					ElementKind kind = properties.Kind;
					if ((uint)(kind - 1) <= 1u)
					{
						string resource = properties.Resource;
						if (resource != null && resource.Length > 0)
						{
							flag = true;
							goto IL_00c5;
						}
					}
				}
				flag = false;
				goto IL_00c5;
				IL_00c5:
				if (flag)
				{
					Vector3 vector = markerEntry.Position;
					Quaternion rotation = markerEntry.Rotation;
					if (_previews != null && _previews.TryGetValue(markerEntry.Id, out var value))
					{
						vector = Coordinates.GameToView(value.Position);
						rotation = value.Rotation;
					}
					float num3 = Vector3.Distance(vector, eyeView);
					if (!(num3 > num) && IsShown(markerEntry.Id) && (!modified.TryGetValue(markerEntry.Id, out var value2) || !value2.Deleted))
					{
						_effectCandidates.Add((num3, markerEntry.Id, properties.Resource, Coordinates.ViewToGame(vector), rotation));
					}
				}
			}
		}
		foreach (AuthoredElement value6 in Elements.Values)
		{
			ElementProperties properties2 = value6.Properties;
			bool flag;
			if ((object)properties2 != null)
			{
				ElementKind kind = properties2.Kind;
				if ((uint)(kind - 1) <= 1u)
				{
					string resource = properties2.Resource;
					if (resource != null && resource.Length > 0)
					{
						flag = true;
						goto IL_01fd;
					}
				}
			}
			flag = false;
			goto IL_01fd;
			IL_01fd:
			if (flag && IsShown(value6.Id))
			{
				PlacementTransform placementTransform = ((_previews != null && _previews.TryGetValue(value6.Id, out var value3)) ? value3 : value6.Transform);
				float num4 = Vector3.Distance(Coordinates.GameToView(placementTransform.Position), eyeView);
				if (!(num4 > num))
				{
					_effectCandidates.Add((num4, value6.Id, properties2.Resource, placementTransform.Position, placementTransform.Rotation));
				}
			}
		}
		_effectCandidates.Sort(((float Distance, string Id, string Resource, Vector3 Position, Quaternion Rotation) a, (float Distance, string Id, string Resource, Vector3 Position, Quaternion Rotation) b) => a.Distance.CompareTo(b.Distance));
		foreach (PlayingEffect value7 in _effects.Values)
		{
			value7.Wanted = false;
		}
		int num5 = 0;
		foreach (var (num6, text, text2, position, quaternion) in _effectCandidates)
		{
			if (num5 >= 40)
			{
				break;
			}
			if (_effects.TryGetValue(text, out PlayingEffect value4) && value4.Resource != text2)
			{
				_effects.Remove(text);
				value4 = null;
			}
			if (value4 == null)
			{
				Dictionary<string, PlayingEffect> effects = _effects;
				PlayingEffect playingEffect = new PlayingEffect
				{
					Id = text,
					Resource = text2,
					Load = LoadEffect(text2)
				};
				value4 = playingEffect;
				effects[text] = playingEffect;
			}
			if (!value4.Failed && !(num6 > value4.HideDistance))
			{
				value4.Wanted = true;
				value4.Position = position;
				value4.Rotation = ((quaternion == default(Quaternion)) ? Quaternion.Identity : quaternion);
				num5++;
			}
		}
		foreach (string item in (from e in _effects
			where !e.Value.Wanted
			select e.Key).ToList())
		{
			_effects.Remove(item);
		}
	}

	private void StepEffect(PlayingEffect playing, float dt, Vector3 eye, ref int particles)
	{
		if (playing.Playback == null)
		{
			if (!playing.Load.IsCompleted)
			{
				return;
			}
			GameArchiveIndex index = Index;
			object obj = (playing.Load.IsCompletedSuccessfully ? playing.Load.Result : null);
			if (!(obj is FxSystem fxSystem))
			{
				if (!(obj is FxEffect fxEffect) || fxEffect.Particles.Length == 0 || index == null)
				{
					goto IL_0106;
				}
				playing.Playback = new FxPlayback(fxEffect, (string path) => index.ReadParticleSystem(path), SeedOf(playing.Id));
				playing.HideDistance = MathF.Max(8f, fxEffect.Particles.Max((FxEffectParticles p) => index.ReadParticleSystem(p.System)?.AutoHideDistance ?? 0f));
			}
			else
			{
				if (fxSystem.Emitters.Length == 0)
				{
					goto IL_0106;
				}
				playing.Playback = new FxPlayback(fxSystem, SeedOf(playing.Id));
				playing.HideDistance = MathF.Max(fxSystem.AutoHideDistance, 8f);
			}
			if (playing == _effectPreview)
			{
				playing.HideDistance = 1000000f;
			}
		}
		Matrix4x4 toWorld = Matrix4x4.CreateFromQuaternion(playing.Rotation) * Matrix4x4.CreateTranslation(playing.Position);
		Vector3 at = playing.Position;
		FxPlayback? playback = playing.Playback;
		Matrix4x4 toWorld2 = toWorld;
		Action<string, Vector3> sound = EffectSound;
		playback.Step(dt, toWorld2, eye, (sound != null) ? ((Action<string>)((string name) =>
		{
			sound(name, at);
		})) : null);
		FxBatches.Collect(playing.Playback, playing.Batches, in toWorld, _effectBatches, ref particles, 24000);
		return;
		IL_0106:
		playing.Failed = true;
	}

	public object EffectsState()
	{
		return new
		{
			on = PlayEffects,
			range = EffectRange,
			playing = EffectsPlaying,
			loading = Enumerable.Count(_effects.Values, (PlayingEffect e) => e.Playback == null && !e.Failed),
			unreadable = Enumerable.Count(_effects.Values, (PlayingEffect e) => e.Failed),
			particles = EffectParticles,
			preview = _effectPreview?.Resource,
			effects = (from e in (from e in _effects.Values
					where e.Playback != null
					orderby Vector3.Distance(e.Position, Coordinates.ViewToGame(Camera.Eye))
					select e).Take(24)
				select new
				{
					id = e.Id,
					resource = e.Resource,
					particles = e.Playback.ParticleCount,
					time = e.Playback.Time,
					position = new float[3]
					{
						e.Position.X,
						e.Position.Y,
						e.Position.Z
					},
					drawn = (from b in e.Batches.Values
						where _effectBatches.Contains(b)
						select $"{b.Emitter.Name}:{b.Emitter.Drawer}/{b.Emitter.Material.Shader}x{b.Count}").ToArray()
				}).ToArray(),
			renderer = _renderer.ParticleDiagnostic()
		};
	}

	public void UpdateIcons(CameraFrame frame, Vector2 viewport)
	{
		_icons.Clear();
		PollDoorVisuals();
		if (Layer != EditLayer.Scene)
		{
			return;
		}
		if (PopulationMode)
		{
			AddPopulationIcons(frame, viewport);
		}
		else
		{
			AddElementIcons(frame, viewport);
			if (ShowMarkers || ShowDoorIcons || ElementsMode)
			{
				AddGameIcons(frame, viewport);
			}
		}
		_icons.Sort((MarkerIcon a, MarkerIcon b) => b.Depth.CompareTo(a.Depth));
		if (_icons.Count > 2500)
		{
			_icons.RemoveRange(0, _icons.Count - 2500);
		}
	}

	private void AddPopulationIcons(CameraFrame frame, Vector2 viewport)
	{
		float num = Math.Clamp(PopulationMarkerRange, 10f, 150f);
		ScenePlacement[] array = PopulationSceneObjects();
		foreach (ScenePlacement scenePlacement in array)
		{
			if (!MatchesPopulationFilter(scenePlacement.ElementProperties.Kind) || !IsShown(scenePlacement.Id))
			{
				continue;
			}
			bool flag = IsSelected(scenePlacement.Id);
			Vector3 vector = Coordinates.GameToView((_previews?.GetValueOrDefault(scenePlacement.Id) ?? scenePlacement.Transform).Position);
			float num2 = Vector3.Distance(vector, Camera.Eye);
			if (num2 > num && !flag)
			{
				continue;
			}
			Vector2? vector2 = ProjectView(vector, frame, viewport);
			if (vector2.HasValue)
			{
				Vector2 valueOrDefault = vector2.GetValueOrDefault();
				if (!(valueOrDefault.X < 0f) && !(valueOrDefault.Y < 0f) && !(valueOrDefault.X > viewport.X) && !(valueOrDefault.Y > viewport.Y))
				{
					float alpha = (flag ? 1f : Math.Clamp((num - num2) / (num * 0.3f), 0.35f, 1f));
					ElementKind kind = scenePlacement.ElementProperties.Kind;
					List<MarkerIcon> icons = _icons;
					MarkerIcon item = new MarkerIcon(scenePlacement.Id, valueOrDefault, (num2 < 12f) ? 12f : 10.5f, PopulationColor(kind), IconKind(kind), flag, scenePlacement.CanEdit, alpha, num2)
					{
						Authored = ((object)scenePlacement.Element != null)
					};
					icons.Add(item);
				}
			}
		}
	}

	private void AddGameIcons(CameraFrame frame, Vector2 viewport)
	{
		Vector3 eye = Camera.Eye;
		foreach (SectorRender value2 in _sectorRender.Values)
		{
			MarkerEntry[] markers = value2.Markers;
			for (int i = 0; i < markers.Length; i++)
			{
				MarkerEntry markerEntry = markers[i];
				string kind = markerEntry.Marker.Kind;
				bool flag = ((kind == "Collision" || kind == "Zone") ? true : false);
				if (flag || (_isolated != null && !_isolated.Contains(markerEntry.Id)))
				{
					continue;
				}
				bool flag2 = markerEntry.Marker.Kind == "Door";
				if (!ElementsMode && !(flag2 ? ShowDoorIcons : ShowMarkers))
				{
					continue;
				}
				bool flag3 = _selectionSet.Contains(markerEntry.Id);
				Vector3 vector = ((flag3 && _previews != null && _previews.TryGetValue(markerEntry.Id, out var value)) ? Coordinates.GameToView(value.Position) : markerEntry.Position);
				float num = ((markerEntry.Marker.Kind == "Decal") ? Math.Min(40f, IconRange * 0.6f) : IconRange);
				float num2 = Vector3.Distance(vector, eye);
				if (num2 > num && !flag3)
				{
					continue;
				}
				Vector2? vector2 = ProjectView(vector, frame, viewport);
				if (vector2.HasValue)
				{
					Vector2 valueOrDefault = vector2.GetValueOrDefault();
					if (!(valueOrDefault.X < -20f) && !(valueOrDefault.Y < -20f) && !(valueOrDefault.X > viewport.X + 20f) && !(valueOrDefault.Y > viewport.Y + 20f))
					{
						float alpha = (flag3 ? 1f : Math.Clamp((num - num2) / (num * 0.3f), 0f, 1f));
						float radius = (float)((markerEntry.Marker.Kind == "Decal") ? 7 : 10) * ((num2 < 12f) ? 1.2f : 1f);
						_icons.Add(new MarkerIcon(markerEntry.Id, valueOrDefault, radius, markerEntry.Marker.Color, markerEntry.Marker.Kind, flag3, markerEntry.Editable, alpha, num2));
					}
				}
			}
		}
	}

	private static Vector2? ProjectView(Vector3 view, CameraFrame frame, Vector2 viewport)
	{
		Vector4 vector = Vector4.Transform(new Vector4(view - frame.Origin, 1f), frame.ViewProjection);
		if (vector.W <= 0.05f)
		{
			return null;
		}
		return new Vector2((vector.X / vector.W * 0.5f + 0.5f) * viewport.X, (0.5f - vector.Y / vector.W * 0.5f) * viewport.Y);
	}

	public MarkerIcon? IconAt(Vector2 pixel)
	{
		MarkerIcon? result = null;
		foreach (MarkerIcon icon in _icons)
		{
			if (Vector2.Distance(icon.Screen, pixel) <= icon.Radius + 3f && (!result.HasValue || icon.Depth < result.Value.Depth) && !IsLocked(icon.Id))
			{
				result = icon;
			}
		}
		return result;
	}

	public int SelectInRectangle(Vector2 a, Vector2 b, Vector2 viewport, bool additive)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		Vector2 min;
		Vector2 max;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			min = Vector2.Min(a, b);
			max = Vector2.Max(a, b);
			if (Layer == EditLayer.Navigation)
			{
				return 0;
			}
			if (Layer == EditLayer.Interior)
			{
				List<string> list = InteriorsInRectangle(min, max, valueOrDefault, viewport);
				IEnumerable<string> ids;
				if (!additive)
				{
					IEnumerable<string> enumerable = list;
					ids = enumerable;
				}
				else
				{
					IEnumerable<string> enumerable = _selection.Concat(list).ToArray();
					ids = enumerable;
				}
				SelectMany(ids);
				Status = ((list.Count == 0) ? Loc.T("No interior zone in the rectangle.") : Loc.F("{0} interior zone{1} selected · Move/Rotate/Scale tools, Del, Ctrl+D", _selection.Count, (_selection.Count == 1) ? "" : "s"));
				return list.Count;
			}
			if (Layer == EditLayer.Zone)
			{
				List<string> list2 = ZonesInRectangle(min, max, valueOrDefault, viewport);
				IEnumerable<string> ids2;
				if (!additive)
				{
					IEnumerable<string> enumerable = list2;
					ids2 = enumerable;
				}
				else
				{
					IEnumerable<string> enumerable = _selection.Concat(list2).ToArray();
					ids2 = enumerable;
				}
				SelectMany(ids2);
				Status = ((list2.Count == 0) ? Loc.T("No zone in the rectangle.") : Loc.F("{0} zone{1} selected · Move/Rotate/Scale tools, Del, Ctrl+D", _selection.Count, (_selection.Count == 1) ? "" : "s"));
				return list2.Count;
			}
			if (Layer != EditLayer.Scene)
			{
				List<string> list3 = ((Layer == EditLayer.Collision) ? CollisionInRectangle(min, max, valueOrDefault, viewport) : OccludersInRectangle(min, max, valueOrDefault, viewport));
				if (SelectedRoadId != null)
				{
					SelectRoad(null);
				}
				IEnumerable<string> ids3;
				if (!additive)
				{
					IEnumerable<string> enumerable = list3;
					ids3 = enumerable;
				}
				else
				{
					IEnumerable<string> enumerable = _selection.Concat(list3).ToArray();
					ids3 = enumerable;
				}
				SelectMany(ids3);
				Status = ((list3.Count == 0) ? Loc.F("No {0} in the rectangle.", (Layer == EditLayer.Collision) ? Loc.T("collision") : Loc.T("occluder")) : Loc.F("{0} {1} object{2} selected · Move/Rotate tools, Del, Ctrl+D", _selection.Count, (Layer == EditLayer.Collision) ? Loc.T("collision") : Loc.T("occluder"), (_selection.Count == 1) ? "" : "s"));
				return list3.Count;
			}
			if (PopulationMode)
			{
				if ((object)PopulationLinking != null)
				{
					return 0;
				}
				string[] array = (from i in _icons
					where Inside(i.Screen) && i.Editable && !IsLocked(i.Id)
					select i.Id).ToArray();
				if (SelectedRoadId != null)
				{
					SelectRoad(null);
				}
				SelectMany(additive ? _selection.Concat(array).ToArray() : array);
				return array.Length;
			}
			MarqueeOccluders occluders = new MarqueeOccluders(_renderer.DrawnPlacements, _assets, valueOrDefault, viewport, min, max, PickFronts);
			Matrix4x4.Invert(valueOrDefault.View, out var result);
			Vector3 translation = result.Translation;
			Dictionary<string, (int, float)> dictionary = new Dictionary<string, (int, float)>(StringComparer.Ordinal);
			for (int num = 0; num < occluders.Count; num++)
			{
				DrawnPlacement drawnPlacement = occluders.Item(num);
				if (drawnPlacement.Id.StartsWith("road:", StringComparison.Ordinal))
				{
					continue;
				}
				Vector3 vector = Vector3.Transform(occluders.Mesh(num).Bounds.Center, drawnPlacement.RelativeModel);
				Vector2? vector2 = ProjectRelative(vector, valueOrDefault, viewport);
				if (!vector2.HasValue)
				{
					continue;
				}
				Vector2 valueOrDefault2 = vector2.GetValueOrDefault();
				if (Inside(valueOrDefault2))
				{
					float num2 = Vector3.Distance(vector, translation);
					if (!(num2 > 300f) && (!dictionary.TryGetValue(drawnPlacement.Id, out var value) || num2 < value.Item2))
					{
						dictionary[drawnPlacement.Id] = (num, num2);
					}
				}
			}
			MarkerIcon[] icons = _icons.Where((MarkerIcon icon) => Inside(icon.Screen) && icon.Depth <= 300f).ToArray();
			KeyValuePair<string, (int Index, float Distance)>[] placementList = dictionary.ToArray();
			bool[] visiblePlacements = new bool[placementList.Length];
			bool[] visibleIcons = new bool[icons.Length];
			Parallel.For(0, placementList.Length, (int k) =>
			{
				visiblePlacements[k] = occluders.PlacementVisible(placementList[k].Value.Index, min, max);
			});
			Parallel.For(0, icons.Length, (int k) =>
			{
				visibleIcons[k] = icons[k].Selected || occluders.PointVisible(icons[k].Screen, icons[k].Depth, Math.Max(1f, icons[k].Depth * 0.04f));
			});
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			int num3 = 0;
			for (int num4 = 0; num4 < placementList.Length; num4++)
			{
				if (visiblePlacements[num4])
				{
					hashSet.Add(placementList[num4].Key);
				}
				else
				{
					num3++;
				}
			}
			for (int num5 = 0; num5 < icons.Length; num5++)
			{
				if (visibleIcons[num5])
				{
					hashSet.Add(icons[num5].Id);
				}
				else
				{
					num3++;
				}
			}
			hashSet.RemoveWhere(IsLocked);
			int num6 = 0;
			List<string> list4 = new List<string>();
			foreach (string item in hashSet)
			{
				ScenePlacement scenePlacement = Document.TryGetObject(item);
				if ((object)scenePlacement != null && scenePlacement.CanEdit && !scenePlacement.Deleted)
				{
					list4.Add(item);
				}
				else
				{
					num6++;
				}
			}
			if (SelectedRoadId != null)
			{
				SelectRoad(null);
			}
			IEnumerable<string> ids4;
			if (!additive)
			{
				IEnumerable<string> enumerable = list4;
				ids4 = enumerable;
			}
			else
			{
				IEnumerable<string> enumerable = _selection.Concat(list4).ToArray();
				ids4 = enumerable;
			}
			SelectMany(ids4);
			string text = ((num6 > 0) ? Loc.F(" · {0} read-only skipped", num6) : "") + ((num3 > 0) ? Loc.F(" · {0} hidden behind others ignored", num3) : "");
			Status = ((list4.Count == 0) ? (((num6 > 0) ? Loc.F("Nothing editable in the rectangle ({0} read-only objects).", num6) : Loc.T("Nothing visible in the rectangle.")) + ((num3 > 0) ? Loc.F(" {0} hidden objects ignored.", num3) : "")) : Loc.F("{0} object{1} selected{2} · Move/Rotate tools, Del, Ctrl+D", _selection.Count, (_selection.Count == 1) ? "" : "s", text));
			return list4.Count;
		}
		return 0;
		bool Inside(Vector2 p)
		{
			if (p.X >= min.X && p.Y >= min.Y && p.X <= max.X)
			{
				return p.Y <= max.Y;
			}
			return false;
		}
	}

	private static Vector2? ProjectRelative(Vector3 relative, CameraFrame frame, Vector2 viewport)
	{
		Vector4 vector = Vector4.Transform(new Vector4(relative, 1f), frame.ViewProjection);
		if (vector.W <= 0.0001f)
		{
			return null;
		}
		return new Vector2((vector.X / vector.W * 0.5f + 0.5f) * viewport.X, (0.5f - vector.Y / vector.W * 0.5f) * viewport.Y);
	}

	public async Task<ImportReport?> ImportWorldAsync(string path, bool select = true)
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			Error = Loc.T("Open the game first.");
			return null;
		}
		if (Importing)
		{
			Error = Loc.T("An import is already running.");
			return null;
		}
		Importing = true;
		Error = "";
		Status = Loc.F("Reading {0}…", Path.GetFileName(Path.TrimEndingDirectorySeparator(path)));
		try
		{
			return await ApplyImportAsync(await Task.Run(() => WorldImportFiles.Read(index, path)), select);
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is NotSupportedException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidOperationException || ex is FormatException || ex is ArgumentException || ex is KeyNotFoundException || ex is InvalidCastException || ex is OverflowException || ex is IndexOutOfRangeException) ? true : false)
		{
			Error = Loc.F("Import failed: {0}", ex.Message);
			return null;
		}
		finally
		{
			Importing = false;
		}
	}

	public async Task<ImportReport?> ApplyImportAsync(WorldImport import, bool select = true)
	{
		GameArchiveIndex index = Index ?? throw new InvalidOperationException("Open the game first.");
		List<AuthoredPlacement> objects = new List<AuthoredPlacement>();
		List<AuthoredElement> elements = new List<AuthoredElement>();
		List<AuthoredCollision> collisions = new List<AuthoredCollision>();
		Dictionary<string, ImmutableArray<string>> folders = new Dictionary<string, ImmutableArray<string>>(StringComparer.Ordinal);
		HashSet<string> hidden = new HashSet<string>(StringComparer.Ordinal);
		SortedDictionary<string, int> missing = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		SortedDictionary<string, int> skipped = new SortedDictionary<string, int>(import.Skipped, StringComparer.Ordinal);
		List<string> notes = new List<string>(import.Notes);
		int meshes = 0;
		int entities = 0;
		int lights = 0;
		int decals = 0;
		int effects = 0;
		int occluders = 0;
		HashSet<string> elementNames = Elements.Values.Select((AuthoredElement e) => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		HashSet<string> used = Document.Project.Changes.Collisions.Values.Select((AuthoredCollision c) => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (ImportedObject item in import.Objects)
		{
			PlacementTransform transform;
			try
			{
				transform = item.Transform.Validated();
			}
			catch (InvalidDataException)
			{
				skipped["objects with an invalid position"] = skipped.GetValueOrDefault("objects with an invalid position") + 1;
				continue;
			}
			ImportedObject importedObject = item with
			{
				Transform = transform
			};
			switch (item.Kind)
			{
			case ImportedKind.Mesh:
			{
				string text3 = Held(item.Resource);
				if (text3 == null)
				{
					Leave(item.Resource);
					break;
				}
				AuthoredPlacement authoredPlacement = new AuthoredPlacement(EditorDocument.NewObjectId(), string.IsNullOrWhiteSpace(item.Name) ? Path.GetFileNameWithoutExtension(text3) : item.Name, new MeshReference(CustomMeshInfo.Fnv1a64(text3), text3, string.IsNullOrEmpty(item.Appearance) ? "default" : item.Appearance), transform)
				{
					Occluder = item.Occluder,
					NodeReference = item.NodeReference
				};
				objects.Add(authoredPlacement);
				Place(authoredPlacement.Id, importedObject);
				meshes++;
				break;
			}
			case ImportedKind.Entity:
			{
				string text5 = Held(item.Resource);
				if (text5 == null)
				{
					Leave(item.Resource);
					break;
				}
				ImportedObject importedObject2 = importedObject;
				ElementProperties properties = item.Properties;
				ElementProperties properties2;
				if ((object)properties != null && properties.Kind == ElementKind.Door)
				{
					properties2 = properties with
					{
						Resource = text5
					};
				}
				else
				{
					ElementProperties elementProperties = new ElementProperties(ElementKind.Entity)
					{
						Resource = text5
					};
					ElementProperties elementProperties2 = elementProperties;
					string appearance = item.Appearance;
					bool flag = ((appearance == "default" || (appearance != null && appearance.Length == 0)) ? true : false);
					elementProperties2.Appearance = (flag ? "" : item.Appearance);
					properties2 = elementProperties;
				}
				if (Element(importedObject2, properties2))
				{
					entities++;
				}
				break;
			}
			case ImportedKind.Light:
				if (Element(importedObject, item.Properties ?? ElementProperties.Preset(ElementKind.Light)))
				{
					lights++;
				}
				break;
			case ImportedKind.Decal:
			{
				string text4 = Held(item.Resource);
				if (text4 == null)
				{
					Leave(item.Resource);
					break;
				}
				ElementProperties? obj = item.Properties ?? new ElementProperties(ElementKind.Decal);
				if (Element(importedObject, obj with
				{
					Resource = text4
				}))
				{
					decals++;
				}
				break;
			}
			case ImportedKind.Particle:
			case ImportedKind.Effect:
			{
				string text = Held(item.Resource);
				if (text == null)
				{
					Leave(item.Resource);
				}
				else if (Element(importedObject, new ElementProperties((item.Kind == ImportedKind.Particle) ? ElementKind.Particle : ElementKind.Effect)
				{
					Resource = text
				}))
				{
					effects++;
				}
				break;
			}
			case ImportedKind.Occluder:
			{
				string text2 = Held(item.Resource);
				if (text2 == null)
				{
					Leave(item.Resource);
				}
				else if (Element(importedObject, new ElementProperties(ElementKind.Occluder)
				{
					Resource = text2,
					OccluderType = (item.Occluder?.Type ?? "Default"),
					AutohideScale = (item.Occluder?.AutohideScale ?? 255)
				}))
				{
					occluders++;
				}
				break;
			}
			case ImportedKind.Collision:
			{
				ImmutableArray<CollisionShape> shapes = item.Shapes.Where((CollisionShape s) => !s.IsMesh || (s.MeshHash != 0L && item.CookedSector != 0)).Select((CollisionShape s) =>
				{
					switch (s.Kind)
					{
					case CollisionShapeKind.Box:
						return s with
						{
							Size = Vector3.Max(s.Size, new Vector3(0.005f))
						};
					case CollisionShapeKind.Sphere:
					case CollisionShapeKind.Capsule:
						return s with
						{
							Size = new Vector3(MathF.Max(s.Size.X, 0.005f), MathF.Max(s.Size.Y, 0f), 0f)
						};
					default:
						return s;
					}
				}).Take(64)
					.ToImmutableArray();
				if (shapes.Length < item.Shapes.Length)
				{
					skipped["collision shapes whose cooked mesh is not the game's"] = skipped.GetValueOrDefault("collision shapes whose cooked mesh is not the game's") + item.Shapes.Length - shapes.Length;
				}
				if (!shapes.IsEmpty)
				{
					AuthoredCollision authoredCollision = new AuthoredCollision(AuthoredCollision.NewId(), Unique(item.Name, used), transform, shapes)
					{
						CookedSector = item.CookedSector
					};
					try
					{
						authoredCollision = authoredCollision.Validated();
					}
					catch (InvalidDataException ex2)
					{
						string key = "collisions the editor refuses: " + ex2.Message;
						skipped[key] = skipped.GetValueOrDefault(key) + 1;
						break;
					}
					collisions.Add(authoredCollision);
					Place(authoredCollision.Id, importedObject);
				}
				break;
			}
			}
		}
		List<PlacementEdit> edits = new List<PlacementEdit>();
		int deleted = 0;
		int moved = 0;
		int left = 0;
		if (import.Edits.Count != 0)
		{
			Status = Loc.T("Finding the game nodes the file changes…");
			Dictionary<string, ulong> byPath = index.Sectors.GroupBy((ArchiveResource s) => s.Path, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, ArchiveResource> g) => g.Key, (IGrouping<string, ArchiveResource> g) => g.First().Hash, StringComparer.OrdinalIgnoreCase);
			SortedSet<string> refused = new SortedSet<string>(StringComparer.Ordinal);
			foreach (IGrouping<string, ImportedEdit> group in import.Edits.GroupBy((ImportedEdit e) => e.SectorPath.Replace('/', '\\'), StringComparer.OrdinalIgnoreCase))
			{
				if (!byPath.TryGetValue(group.Key, out var value))
				{
					left += group.Count();
					notes.Add(Loc.F("The game has no sector {0}: its {1} change(s) are left out.", Path.GetFileName(group.Key), group.Count()));
					continue;
				}
				SectorSnapshot sectorSnapshot = await index.LoadSectorAsync(value, default, 268435456L);
				foreach (ImportedEdit edit in group)
				{
					if (edit.ExpectedNodes >= 0 && edit.ExpectedNodes != sectorSnapshot.NodeCount)
					{
						left++;
						string item2 = Loc.F("{0} was changed for another version of the game (it expects {1} nodes, the game has {2}): its changes are left out.", Path.GetFileName(group.Key), edit.ExpectedNodes, sectorSnapshot.NodeCount);
						if (!notes.Contains(item2))
						{
							notes.Add(item2);
						}
						continue;
					}
					SourcePlacement[] array = sectorSnapshot.Placements.Where((SourcePlacement p) => p.Source.PlacementIndex == edit.Index).ToArray();
					CollisionActorRecord[] array2 = sectorSnapshot.CollisionActors.Where((CollisionActorRecord collisionActorRecord2) => collisionActorRecord2.PlacementIndex == edit.Index).ToArray();
					string text6 = array.FirstOrDefault()?.Source.NodeType ?? ((array2.Length != 0) ? "worldCollisionNode" : "");
					if (text6.Length == 0 || (edit.NodeType.Length != 0 && !edit.NodeType.Equals(text6, StringComparison.Ordinal)))
					{
						left++;
						continue;
					}
					int count = edits.Count;
					if (edit.WholeNode)
					{
						if (NodeFamilies.IsCollision(text6))
						{
							if (edit.Deleted)
							{
								CollisionActorRecord[] array3 = array2;
								foreach (CollisionActorRecord a in array3)
								{
									edits.Add(new PlacementEdit(sectorSnapshot.CollisionPlacement(a).Source, null, Deleted: true));
								}
							}
						}
						else if (array.All((SourcePlacement p) => p.CanEdit))
						{
							if (edit.Deleted)
							{
								SourcePlacement[] array4 = array;
								foreach (SourcePlacement sourcePlacement in array4)
								{
									edits.Add(new PlacementEdit(sourcePlacement.Source, null, Deleted: true));
								}
							}
							else if (array != null && array.Length == 1)
							{
								SourcePlacement sourcePlacement2 = array[0];
								if ((object)sourcePlacement2 != null)
								{
									SourceAnchor source = sourcePlacement2.Source;
									if ((object)source != null && source.InstanceIndex < 0)
									{
										edits.Add(new PlacementEdit(sourcePlacement2.Source, new PlacementTransform(edit.Position ?? sourcePlacement2.Transform.Position, edit.Rotation ?? sourcePlacement2.Transform.Rotation, edit.Scale ?? sourcePlacement2.Transform.Scale)));
									}
								}
							}
						}
						else
						{
							refused.Add(text6);
						}
					}
					else
					{
						foreach (ImportedPartEdit part in edit.Parts)
						{
							if (NodeFamilies.IsCollision(text6))
							{
								CollisionActorRecord collisionActorRecord = array2.FirstOrDefault((CollisionActorRecord collisionActorRecord2) => collisionActorRecord2.ActorIndex == part.Index);
								if ((object)collisionActorRecord != null && (edit.ExpectedParts < 0 || edit.ExpectedParts == collisionActorRecord.ActorCount))
								{
									SourceAnchor source2 = sectorSnapshot.CollisionPlacement(collisionActorRecord).Source;
									if (part.Deleted && part.Shape >= 0)
									{
										edits.Add(new PlacementEdit(source2)
										{
											DisabledShapes = ImmutableCollectionsMarshal.AsImmutableArray(new int[1] { part.Shape })
										});
									}
									else if (part.Deleted)
									{
										edits.Add(new PlacementEdit(source2, null, Deleted: true));
									}
									else
									{
										edits.Add(new PlacementEdit(source2, new PlacementTransform(part.Position ?? collisionActorRecord.Transform.Position, part.Rotation ?? collisionActorRecord.Transform.Rotation, collisionActorRecord.Transform.Scale)));
									}
								}
							}
							else
							{
								SourcePlacement sourcePlacement3 = array.FirstOrDefault((SourcePlacement p) => p.Source.InstanceIndex == part.Index);
								if ((object)sourcePlacement3 != null && sourcePlacement3.CanEdit && (edit.ExpectedParts < 0 || edit.ExpectedParts == sourcePlacement3.Source.ExpectedInstances))
								{
									edits.Add(part.Deleted ? new PlacementEdit(sourcePlacement3.Source, null, Deleted: true) : new PlacementEdit(sourcePlacement3.Source, new PlacementTransform(part.Position ?? sourcePlacement3.Transform.Position, part.Rotation ?? sourcePlacement3.Transform.Rotation, part.Scale ?? sourcePlacement3.Transform.Scale)));
								}
							}
						}
					}
					if (edits.Count == count)
					{
						left++;
					}
					else if (edits.Skip(count).Any((PlacementEdit e) => e.Deleted))
					{
						deleted++;
					}
					else
					{
						moved++;
					}
				}
			}
			if (refused.Count != 0)
			{
				notes.Add(Loc.F("Changes to nodes the editor does not edit are left out ({0}).", string.Join(", ", refused)));
			}
		}
		IReadOnlyList<string> created = Array.Empty<string>();
		string title = (string.IsNullOrWhiteSpace(import.Name) ? import.Format : import.Name);
		if (folders.Count != 0 && folders.Values.All((ImmutableArray<string> f) => !f.IsDefaultOrEmpty && string.Equals(f[0], title, StringComparison.OrdinalIgnoreCase)))
		{
			string[] array5 = folders.Keys.ToArray();
			foreach (string key2 in array5)
			{
				folders[key2] = folders[key2].RemoveAt(0);
			}
		}
		if (objects.Count + elements.Count + collisions.Count + edits.Count != 0 && !Apply(() =>
		{
			created = Document.Import(Loc.F("Import {0}", title), title, objects, elements, collisions, edits, folders, hidden);
		}))
		{
			return null;
		}
		Vector3? centre = null;
		Vector3[] array6 = objects.Select((AuthoredPlacement o) => o.Transform.Position).Concat(elements.Select((AuthoredElement e) => e.Transform.Position)).Concat(collisions.Select((AuthoredCollision c) => c.Transform.Position))
			.ToArray();
		if (created.Count != 0 && array6.Length != 0)
		{
			Vector3 middle = new Vector3(Middle(array6.Select((Vector3 p) => p.X)), Middle(array6.Select((Vector3 p) => p.Y)), Middle(array6.Select((Vector3 p) => p.Z)));
			float[] array7 = array6.Select((Vector3 p) => Vector3.Distance(p, middle)).Order().ToArray();
			float value2 = Math.Max(8f, array7[Math.Min(array7.Length - 1, array7.Length * 4 / 5)]);
			centre = middle;
			if (select)
			{
				if (created.Count <= 400)
				{
					SelectMany(created, recordHistory: false);
				}
				FrameFromAbove(new _003C_003Ez__ReadOnlyArray<Vector3>(new Vector3[2]
				{
					middle - new Vector3(value2),
					middle + new Vector3(value2)
				}), title, 15f);
			}
		}
		ImportReport importReport = (LastImport = new ImportReport(import.Format, title)
		{
			Meshes = meshes,
			Entities = entities,
			Lights = lights,
			Decals = decals,
			Effects = effects,
			Collisions = collisions.Count,
			Occluders = occluders,
			Deleted = deleted,
			Moved = moved,
			EditsLeftOut = left,
			MissingResources = missing.ToImmutableSortedDictionary(StringComparer.OrdinalIgnoreCase),
			Skipped = skipped.ToImmutableSortedDictionary(StringComparer.Ordinal),
			Notes = ImmutableCollectionsMarshal.AsImmutableArray(notes.ToArray()),
			Created = ImmutableCollectionsMarshal.AsImmutableArray(created.ToArray()),
			Centre = centre
		});
		Status = (importReport.Empty ? Loc.F("{0}: nothing to import.", title) : Loc.F("Imported {0}: {1} object(s) added, {2} game node(s) deleted, {3} moved, {4} left out.", title, importReport.Added, importReport.Deleted, importReport.Moved, importReport.LeftOut + importReport.EditsLeftOut + importReport.Skipped.Values.Sum()));
		return importReport;
		bool Element(ImportedObject from, ElementProperties properties3)
		{
			AuthoredElement authoredElement = new AuthoredElement(AuthoredElement.NewId(), Unique(from.Name, elementNames), properties3, from.Transform)
			{
				NodeReference = from.NodeReference
			};
			try
			{
				authoredElement = authoredElement.Validated();
			}
			catch (InvalidDataException ex3)
			{
				skipped["objects with values the editor refuses"] = skipped.GetValueOrDefault("objects with values the editor refuses") + 1;
				if (!notes.Contains(ex3.Message))
				{
					notes.Add(ex3.Message);
				}
				return false;
			}
			elements.Add(authoredElement);
			Place(authoredElement.Id, from);
			return true;
		}
		string? Held(string path)
		{
			object obj2;
			if (path.Length != 0)
			{
				obj2 = index.Find(CustomMeshInfo.Fnv1a64(path.Replace('/', '\\').ToLowerInvariant()))?.Path;
				if (obj2 == null)
				{
					return index.Find(CustomMeshInfo.Fnv1a64(path))?.Path;
				}
			}
			else
			{
				obj2 = null;
			}
			return (string?)obj2;
		}
		void Leave(string resource)
		{
			missing[(resource.Length == 0) ? "(no resource)" : resource] = missing.GetValueOrDefault((resource.Length == 0) ? "(no resource)" : resource) + 1;
		}
		static float Middle(IEnumerable<float> values)
		{
			float[] array8 = values.Order().ToArray();
			return array8[array8.Length / 2];
		}
		void Place(string id, ImportedObject from)
		{
			folders[id] = (from.Folder.IsDefault ? ImmutableArray<string>.Empty : from.Folder);
			if (from.Hidden)
			{
				hidden.Add(id);
			}
		}
		static string Unique(string name, HashSet<string> hashSet)
		{
			name = (string.IsNullOrWhiteSpace(name) ? "Object" : name.Trim());
			if (name.Length > 180)
			{
				name = name.Substring(0, 180);
			}
			string text7 = name;
			int num2 = 2;
			while (!hashSet.Add(text7))
			{
				text7 = $"{name} {num2}";
				num2++;
			}
			return text7;
		}
	}

	private static Matrix4x4 InteriorModel(PlacementTransform zone)
	{
		return Matrix4x4.CreateTranslation(0f, 0f, 0.5f) * zone.GameMatrix;
	}

	public string? AddInteriorZoneAt(Vector3 point, InteriorSettings? settings = null, Vector3? size = null)
	{
		AuthoredElement element = new AuthoredElement(AuthoredElement.NewId(), UniqueName(Loc.T("Interior zone")), new ElementProperties(ElementKind.Interior)
		{
			Interior = (settings ?? new InteriorSettings())
		}, PlacementTransform.Identity with
		{
			Position = point,
			Scale = (size ?? DefaultInteriorSize)
		});
		string id = null;
		if (Apply(() =>
		{
			id = Document.AddElement(element);
		}))
		{
			Select(id, recordHistory: false);
			ElementVersion++;
			Status = Loc.F("{0} added: size it to the room with the Scale tool (4), then choose how it sounds in the Inspector.", element.Name);
		}
		return id;
	}

	public string? AddInteriorZoneAroundSelection(InteriorSettings? settings = null)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		foreach (ScenePlacement item in SelectedObjects())
		{
			if (!item.Deleted && (object)item.Mesh != null && _assets.TryGetValue(MeshKeyFor(item.Id, item.Mesh), out MeshAsset value))
			{
				Matrix4x4 viewMatrix = item.Transform.ViewMatrix;
				for (int i = 0; i < 8; i++)
				{
					Vector3 value2 = Coordinates.ViewToGame(Vector3.Transform(new Vector3(((i & 1) == 0) ? value.Bounds.Min.X : value.Bounds.Max.X, ((i & 2) == 0) ? value.Bounds.Min.Y : value.Bounds.Max.Y, ((i & 4) == 0) ? value.Bounds.Min.Z : value.Bounds.Max.Z), viewMatrix));
					vector = Vector3.Min(vector, value2);
					vector2 = Vector3.Max(vector2, value2);
				}
			}
		}
		if (!(vector2.X > vector.X))
		{
			Status = Loc.T("Select the walls or the floor of the room first: the zone takes their box.");
			return null;
		}
		Vector3 value3 = Vector3.Max(vector2 - vector + new Vector3(0.6f, 0.6f, 0.3f), new Vector3(0.2f));
		return AddInteriorZoneAt(new Vector3((vector.X + vector2.X) / 2f, (vector.Y + vector2.Y) / 2f, vector.Z - 0.15f), settings, value3);
	}

	public static string DescribeInterior(InteriorSettings s, Vector3 size)
	{
		List<string> list = new List<string>();
		if (s.Sound)
		{
			string item = InteriorNodes.Heard(s).Reverb;
			list.Add(Loc.F("sound ({0}, city shut out at {1:0} %)", item.Replace("revb_", ""), s.Isolation * 100f));
		}
		if (s.Air)
		{
			list.Add(Loc.F("own air (fog {0:0.###})", s.FogDensity));
		}
		if (s.Interior)
		{
			list.Add(Loc.T("interior"));
		}
		return Loc.F("{0:0.#} × {1:0.#} × {2:0.#} m · {3}", MathF.Abs(size.X), MathF.Abs(size.Y), MathF.Abs(size.Z), string.Join(" · ", list));
	}

	private void BuildInteriorOverlay()
	{
		Vector3 vector = Coordinates.ViewToGame(Camera.Eye);
		float num = InteriorRange * InteriorRange;
		bool interiorsShown = InteriorsShown;
		bool flag = FadeUnselected && Layer == EditLayer.Interior && _selectionSet.Count > 0;
		foreach (AuthoredElement interiorZone in InteriorZones)
		{
			bool flag2 = _selectionSet.Contains(interiorZone.Id);
			if (!flag2 && (!interiorsShown || !IsShown(interiorZone.Id)))
			{
				continue;
			}
			PlacementTransform zone = ((flag2 && _previews != null && _previews.TryGetValue(interiorZone.Id, out var value)) ? value : interiorZone.Transform);
			if (flag2 || !(Vector3.DistanceSquared(zone.Position, vector) > num))
			{
				bool flag3 = Layer == EditLayer.Interior && _hoverShape == interiorZone.Id && !flag2;
				Vector4 lineColor;
				if (flag2)
				{
					lineColor = SelectedCollision;
				}
				else
				{
					lineColor = (flag3 ? HoverOutline : Dimmed(InteriorColor, flag ? 0.35f : 0.95f));
				}
				float alpha;
				if (flag2)
				{
					alpha = 0.228f;
				}
				else if (flag3)
				{
					alpha = 0.192f;
				}
				else
				{
					alpha = (flag ? 0.05f : 0.120000005f);
				}
				AddShape(_renderer.OverlayLines, _renderer.OverlayFills, InteriorBox, InteriorModel(zone), lineColor, flag2 ? SelectedCollision : InteriorColor, alpha, vector);
			}
		}
	}

	public string? PickInterior(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Vector3 vector = Coordinates.ViewToGame(ray.Origin + valueOrDefault.Origin);
			Vector3 normal = Vector3.Normalize(Coordinates.ViewToGame(ray.Direction));
			float num = InteriorRange * InteriorRange;
			string text = null;
			string text2 = null;
			float num2 = float.PositiveInfinity;
			float num3 = float.PositiveInfinity;
			foreach (AuthoredElement interiorZone in InteriorZones)
			{
				if (!IsShown(interiorZone.Id) || Vector3.DistanceSquared(interiorZone.Transform.Position, vector) > num || !Matrix4x4.Invert(InteriorModel(interiorZone.Transform), out var result))
				{
					continue;
				}
				Vector3 vector2 = Vector3.Transform(vector, result);
				Vector3 vector3 = Vector3.TransformNormal(normal, result);
				float num4 = float.NegativeInfinity;
				float num5 = float.PositiveInfinity;
				bool flag = false;
				for (int i = 0; i < 3; i++)
				{
					if (flag)
					{
						break;
					}
					float num6 = i switch
					{
						1 => vector2.Y, 
						0 => vector2.X, 
						_ => vector2.Z, 
					};
					float num7 = i switch
					{
						1 => vector3.Y, 
						0 => vector3.X, 
						_ => vector3.Z, 
					};
					if (MathF.Abs(num7) < 1E-09f)
					{
						flag = MathF.Abs(num6) > 0.5f;
						continue;
					}
					float x = (-0.5f - num6) / num7;
					float y = (0.5f - num6) / num7;
					num4 = MathF.Max(num4, MathF.Min(x, y));
					num5 = MathF.Min(num5, MathF.Max(x, y));
				}
				if (flag || num5 < MathF.Max(num4, 0f))
				{
					continue;
				}
				if (num4 > 0f)
				{
					if (num4 < num2)
					{
						num2 = num4;
						text = interiorZone.Id;
					}
					continue;
				}
				Vector3 vector4 = Vector3.Abs(interiorZone.Transform.Scale);
				float num8 = vector4.X * vector4.Y * vector4.Z;
				if (num8 < num3)
				{
					num3 = num8;
					text2 = interiorZone.Id;
				}
			}
			return text ?? text2;
		}
		return null;
	}

	private List<string> InteriorsInRectangle(Vector2 min, Vector2 max, CameraFrame frame, Vector2 viewport)
	{
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		float range2 = InteriorRange * InteriorRange;
		return (from z in InteriorZones.Where((AuthoredElement z) =>
			{
				if (IsShown(z.Id) && Vector3.DistanceSquared(z.Transform.Position, eye) <= range2)
				{
					Vector2? vector = ProjectView(Coordinates.GameToView(Vector3.Transform(new Vector3(0f, 0f, 0.5f), z.Transform.GameMatrix)), frame, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault = vector.GetValueOrDefault();
						if (valueOrDefault.X >= min.X && valueOrDefault.Y >= min.Y && valueOrDefault.X <= max.X)
						{
							return valueOrDefault.Y <= max.Y;
						}
					}
				}
				return false;
			})
			select z.Id).ToList();
	}

	public RoadProfile? RoadProfileOf(MeshReference template)
	{
		if (_roadProfiles.TryGetValue(template.Hash, out var value))
		{
			return value;
		}
		if (!_roadTemplates.TryGetValue(template.Hash, out MeshAsset value2))
		{
			return null;
		}
		RoadBending.Axis axis = RoadBending.AxisOf(value2.ResourcePath);
		RoadProfile roadProfile;
		try
		{
			roadProfile = NCWE.Core.RoadProfile.Of(value2, axis);
		}
		catch (Exception ex) when ((ex is ArgumentException || ex is InvalidDataException) ? true : false)
		{
			roadProfile = NCWE.Core.RoadProfile.Flat(MathF.Max(0.5f, RoadBending.HalfWidth(value2, axis)));
		}
		return _roadProfiles[template.Hash] = roadProfile;
	}

	private JunctionPlan PlanJunctions(IEnumerable<RoadDefinition> roads)
	{
		List<RoadDefinition> list = roads.Where((RoadDefinition r) => r.Joins).ToList();
		List<JunctionRoad> list2 = new List<JunctionRoad>();
		foreach (RoadDefinition item in list)
		{
			RoadProfile? roadProfile = RoadProfileOf(item.Template);
			if (roadProfile.HasValue)
			{
				RoadProfile valueOrDefault = roadProfile.GetValueOrDefault();
				list2.Add(new JunctionRoad(item.Id, item.Points, valueOrDefault)
				{
					Style = _roadStyles.GetValueOrDefault(item.Template.Hash)
				});
			}
		}
		if (list2.Count == 0)
		{
			return JunctionPlan.Empty;
		}
		HashSet<string> excluded = Roads.Values.SelectMany((RoadDefinition r) => r.Replaces).Concat(from e in Document.Project.Changes.Modified
			where e.Value.Deleted || e.Value.Transform.HasValue
			select e.Key).ToHashSet(StringComparer.Ordinal);
		list2.AddRange(GameRoadPieces.Near(GameRoadPlacements(), list, excluded, (MeshReference template) =>
		{
			RoadProfile? roadProfile2 = RoadProfileOf(template);
			if (roadProfile2.HasValue)
			{
				return roadProfile2.GetValueOrDefault();
			}
			LoadRoadTemplate(template);
			return (RoadProfile?)null;
		}));
		return RoadJunctions.Find(list2);
	}

	public IEnumerable<object> GameRoadsAround()
	{
		List<SourcePlacement> placements = GameRoadPlacements();
		List<RoadDefinition> list = new List<RoadDefinition>();
		list.AddRange(Roads.Values.Where((RoadDefinition r) => r.Joins));
		return GameRoadPieces.Near(placements, new _003C_003Ez__ReadOnlyList<RoadDefinition>(list), new HashSet<string>(StringComparer.Ordinal), (MeshReference t) => RoadProfileOf(t)).Select((JunctionRoad r) =>
		{
			string id = r.Id;
			int length = r.Points.Length;
			float length2 = MathF.Round(RoadSpline.Length(r.Points), 1);
			float outer = r.Profile.Outer;
			float carriage = r.Profile.Carriage;
			float[] start = new float[2]
			{
				r.Points[0].X,
				r.Points[0].Y
			};
			float[] array = new float[2];
			ImmutableArray<Vector3> points = r.Points;
			array[0] = points[points.Length - 1].X;
			ImmutableArray<Vector3> points2 = r.Points;
			array[1] = points2[points2.Length - 1].Y;
			return new
			{
				Id = id,
				points = length,
				length = length2,
				outer = outer,
				carriage = carriage,
				start = start,
				end = array
			};
		});
	}

	public IEnumerable<object> GamePiecesNear(Vector2 at, float radius)
	{
		return (from p in Document.ResidentSectors.Values.SelectMany((SectorSnapshot s) => s.Placements)
			where !p.Deformation.IsDefaultOrEmpty && (object)p.Mesh != null
			select (p: p, line: GameRoadPieces.Line(p)) into x
			where x.line.Any((Vector3 q) => Vector2.Distance(new Vector2(q.X, q.Y), at) < radius)
			select x).Select(((SourcePlacement p, ImmutableArray<Vector3> line) x) =>
		{
			string id = x.p.Id;
			string path = x.p.Mesh.Path;
			bool road = RoadBending.IsRoadPiece(x.p.Mesh.Path);
			float profile = RoadProfileOf(x.p.Mesh)?.Outer ?? (-1f);
			float[] start = new float[3]
			{
				x.line[0].X,
				x.line[0].Y,
				x.line[0].Z
			};
			float[] array = new float[3];
			ref ImmutableArray<Vector3> item = ref x.line;
			array[0] = item[item.Length - 1].X;
			ref ImmutableArray<Vector3> item2 = ref x.line;
			array[1] = item2[item2.Length - 1].Y;
			ref ImmutableArray<Vector3> item3 = ref x.line;
			array[2] = item3[item3.Length - 1].Z;
			return new
			{
				Id = id,
				mesh = path,
				road = road,
				profile = profile,
				start = start,
				end = array
			};
		});
	}

	private List<SourcePlacement> GameRoadPlacements()
	{
		(long, int) tuple = (Document.Revision, Document.ResidentSectors.Count);
		(long, int) tuple2 = tuple;
		(long, int) gameRoadPlacementsKey = _gameRoadPlacementsKey;
		if (tuple2.Item1 == gameRoadPlacementsKey.Item1 && tuple2.Item2 == gameRoadPlacementsKey.Item2)
		{
			return _gameRoadPlacements;
		}
		_gameRoadPlacementsKey = tuple;
		return _gameRoadPlacements = Document.ResidentSectors.Values.SelectMany((SectorSnapshot s) => s.Placements).Where((SourcePlacement p) =>
		{
			if (!p.Deformation.IsDefaultOrEmpty)
			{
				MeshReference mesh = p.Mesh;
				if ((object)mesh != null)
				{
					return RoadBending.IsRoadPiece(mesh.Path);
				}
			}
			return false;
		}).ToList();
	}

	private static ulong JunctionKey(string key)
	{
		ulong num = 14695981039346656037uL;
		string text = "junction:" + key;
		foreach (char c in text)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num | 0x4000000000000000L | 0x8000000000000000uL;
	}

	private bool UpdateJunctionMeshes(JunctionPlan plan, long generation)
	{
		bool result = false;
		foreach (var value in _junctionMeshes.Values)
		{
			ulong item = value.Key;
			_assets.Remove(item);
			result = true;
		}
		_junctionMeshes.Clear();
		foreach (JunctionStyle item2 in plan.Junctions.Select((Junction j) => j.Style).Distinct())
		{
			EnsureJunctionTextures(item2);
		}
		foreach (Junction junction in plan.Junctions)
		{
			try
			{
				MeshAsset meshAsset = JunctionAsset(junction, RoadJunctions.Mesh(junction), generation);
				ulong num = JunctionKey(junction.Key);
				_junctionMeshes[junction.Key] = (num, meshAsset, junction.Center);
				_assets[num] = meshAsset;
				result = true;
			}
			catch (Exception ex) when ((ex is ArgumentException || ex is InvalidDataException) ? true : false)
			{
				Error = Loc.F("Junction: {0}", ex.Message);
			}
		}
		return result;
	}

	private MeshAsset JunctionAsset(Junction junction, RoadJunctions.JunctionMesh mesh, long generation)
	{
		List<MeshPart> list = new List<MeshPart>();
		List<SurfaceTexture> list2 = new List<SurfaceTexture>();
		SurfaceTexture[] valueOrDefault = _junctionTextures.GetValueOrDefault(junction.Style);
		List<uint>[] array = new List<uint>[3] { mesh.Asphalt, mesh.Sidewalk, mesh.Curb };
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].Count == 0)
			{
				continue;
			}
			Dictionary<uint, uint> dictionary = new Dictionary<uint, uint>();
			List<MeshVertex> list3 = new List<MeshVertex>();
			List<Vector2> list4 = new List<Vector2>();
			uint[] array2 = new uint[array[i].Count];
			for (int j = 0; j < array2.Length; j++)
			{
				uint num = array[i][j];
				if (!dictionary.TryGetValue(num, out var value))
				{
					value = (dictionary[num] = (uint)list3.Count);
					list3.Add(new MeshVertex(Coordinates.GameToView(mesh.Positions[(int)num] - junction.Center), Coordinates.GameToView(mesh.Normals[(int)num])));
					list4.Add(mesh.Uv[(int)num]);
				}
				array2[j] = value;
			}
			for (int k = 0; k + 2 < array2.Length; k += 3)
			{
				ref uint reference = ref array2[k];
				ref uint reference2 = ref array2[k + 1];
				uint num2 = array2[k + 1];
				uint num3 = array2[k];
				reference = num2;
				reference2 = num3;
			}
			list.Add(new MeshPart(RoadJunctions.Materials[i].Name, 1u, list3.ToArray(), array2)
			{
				Uv = list4.ToArray()
			});
			list2.Add((valueOrDefault != null) ? valueOrDefault[i] : null);
		}
		Bounds3 bounds = Bounds3.From(from v in list.SelectMany((MeshPart p) => p.Vertices)
			select v.Position);
		return new MeshAsset($"Junction · {junction.Arms.Length} roads", $"junction-{generation}", list.ToArray(), bounds, "Generated in code", 0.0)
		{
			PartTextures = (list2.Any((SurfaceTexture t) => (object)t != null) ? list2 : null),
			AppearanceColors = new Dictionary<string, Vector4[]> { ["default"] = list.Select((MeshPart p) => (!(p.Name == "asphalt")) ? new Vector4(0.52f, 0.51f, 0.5f, 1f) : new Vector4(0.24f, 0.24f, 0.25f, 1f)).ToArray() }
		};
	}

	private async void EnsureJunctionTextures(JunctionStyle style)
	{
		if (_junctionTextures.ContainsKey(style))
		{
			return;
		}
		GameArchiveIndex index = Index;
		if (index == null)
		{
			return;
		}
		_junctionTextures[style] = null;
		try
		{
			SurfaceTexture[] value = await Task.Run(() => Enumerable.Range(0, RoadJunctions.Materials.Length).Select((int part) =>
			{
				StreetLayer streetLayer = style[part];
				try
				{
					return index.BakeMultilayer($"junction-{RoadJunctions.Materials[part].Name}-{Hash(streetLayer.Setup):x16}-{Hash(streetLayer.Mask):x16}", Hash(streetLayer.Setup), Hash(streetLayer.Mask), 1024, _shutdown.Token);
				}
				catch (Exception ex2) when ((ex2 is InvalidDataException || ex2 is IOException || ex2 is ArgumentException) ? true : false)
				{
					return (SurfaceTexture)null;
				}
			}).ToArray());
			_junctionTextures[style] = value;
			_roadsDirty = true;
		}
		catch (OperationCanceledException)
		{
		}
		static ulong Hash(string path)
		{
			return FNV1A64HashAlgorithm.HashString(path);
		}
	}

	private bool AddJunctionAssets()
	{
		bool result = false;
		foreach (var (key, value, _) in _junctionMeshes.Values)
		{
			if (!_assets.ContainsKey(key))
			{
				_assets[key] = value;
				result = true;
			}
		}
		return result;
	}

	private void AddJunctionInstances(List<RenderPlacement> instances)
	{
		foreach (KeyValuePair<string, (ulong, MeshAsset, Vector3)> junctionMesh in _junctionMeshes)
		{
			junctionMesh.Deconstruct(out var key, out var value);
			(ulong, MeshAsset, Vector3) tuple = value;
			string text = key;
			var (meshHash, _, p) = tuple;
			instances.Add(new RenderPlacement("junction:" + text, meshHash, Matrix4x4.CreateTranslation(Coordinates.GameToView(p)), Selected: false, Placeholder: false, 0f, null, 4299840106uL));
		}
	}

	public void FollowCamera()
	{
		if (Hold != LoadingHold.Follow)
		{
			Hold = LoadingHold.Follow;
			_held = ImmutableArray<StreamingDescriptor>.Empty;
			HoldLeftOut = 0;
			bool holdLoading = (HoldOutside = false);
			HoldLoading = holdLoading;
			_nextPlan = 0.0;
			_plannedAt = new Vector3(float.NaN);
			Status = Loc.T("Loading follows the camera again.");
		}
	}

	public bool KeepLoaded()
	{
		if (_streamer == null)
		{
			Status = Loc.T("The world is not loaded yet.");
			return false;
		}
		if (Hold == LoadingHold.Follow)
		{
			if (_lastDesired.IsDefaultOrEmpty)
			{
				Status = Loc.T("The world is not loaded yet.");
				return false;
			}
			_held = _lastDesired;
			HoldCentre = Coordinates.ViewToGame(Camera.Eye);
		}
		Hold = LoadingHold.Keep;
		HoldRadius = 0f;
		HoldLeftOut = 0;
		HoldLoading = false;
		_holdChanged = true;
		_nextHoldCheck = 0.0;
		Status = Loc.F("Loading frozen: the {0:N0} sectors loaded here stay and nothing else loads (World ▸ Loading to resume).", _held.Length);
		return true;
	}

	public bool HoldArea(float radius)
	{
		if (_streamer == null || Spatial == null)
		{
			Status = Loc.T("The world is not loaded yet.");
			return false;
		}
		radius = (float.IsFinite(radius) ? Math.Clamp(radius, 25f, 2000f) : 300f);
		Vector3 vector = Coordinates.ViewToGame(Camera.Eye);
		ImmutableArray<StreamingDescriptor> immutableArray = NeighborhoodPolicy.ChooseArea(Spatial, vector, radius, 100000);
		int maximumSectors = _streamer.Budgets.MaximumSectors;
		_held = ((immutableArray.Length > maximumSectors) ? immutableArray.Slice(0, maximumSectors) : immutableArray);
		HoldLeftOut = immutableArray.Length - _held.Length;
		Hold = LoadingHold.Area;
		HoldCentre = vector;
		HoldRadius = radius;
		HoldLoading = true;
		_holdChanged = true;
		_nextHoldCheck = 0.0;
		Settings.HoldRadius = radius;
		Settings.Save();
		Status = Loc.F("Loading everything within {0:0} m of the camera ({1:N0} sectors); nothing else will load after that…", radius, _held.Length);
		return true;
	}

	private void UpdateHold(double now)
	{
		if (Hold == LoadingHold.Follow || _streamer == null || now < _nextHoldCheck)
		{
			return;
		}
		_nextHoldCheck = now + 0.5;
		Vector3 point = Coordinates.ViewToGame(Camera.Eye);
		bool flag = _held.Length == 0;
		bool flag2 = false;
		foreach (StreamingDescriptor item in _held)
		{
			if (item.Level == 0)
			{
				flag2 = true;
				if (SectorSpatialIndex.DistanceSquared(point, item.GameBounds) <= 1600.0)
				{
					flag = true;
					break;
				}
			}
		}
		HoldOutside = flag2 && !flag;
		if (!HoldLoading || _holdChanged)
		{
			return;
		}
		StreamingMetrics metrics = _streamer.Metrics;
		if (metrics.PendingSectors <= 0 && metrics.PendingMeshes <= 0 && metrics.DeferredMeshes <= 0 && metrics.ActiveWorkers <= 0 && _renderer.PendingWorldUploads <= 0)
		{
			HoldLoading = false;
			int num = _streamer.Errors.Values.Count((string e) => e.Contains("budget", StringComparison.OrdinalIgnoreCase));
			Status = Loc.F("{0:0} m around this place are loaded ({1:N0} sectors): loading is frozen (World ▸ Loading to resume).", HoldRadius, metrics.ResidentSectors) + ((HoldLeftOut > 0 || num > 0) ? (" " + Loc.T("Not everything fits in memory at this distance: the furthest parts were left out.")) : "");
		}
	}

	private IMaterialSource DressedMaterials(IMaterialSource inner)
	{
		Index.MaterialStore = MaterialBank;
		_dressedAssets.Clear();
		_dressedKeys.Clear();
		_dressedAdded = null;
		return _projectMaterials = new ProjectMaterialSource(inner, Index, (ulong key) => _editedMaterials?.PartSlots(key, Index.PartSlots), CustomOwnSurface);
	}

	private MeshSurface? CustomOwnSurface(ulong hash)
	{
		return CustomMeshes.OwnSurface(hash, (CustomMeshInfo info, CustomMaterial material) => (material.Kind != CustomMaterialKind.Standard || !(material.EmissiveEV > 0f)) ? null : DefinitionSurface(material, CustomMeshes.TexturesFolder(info.Id)));
	}

	public SurfaceMaterial? DefinitionSurface(CustomMaterial material, string? textureFolder = null)
	{
		GameArchiveIndex index = Index;
		if (index != null)
		{
			ProjectMaterialSource source = _projectMaterials;
			if (source != null)
			{
				Dictionary<string, MaterialInstances.OwnTexture> own = (from t in MaterialInstances.OwnTextures(material)
					group t by t.Channel).ToDictionary((IGrouping<string, MaterialInstances.OwnTexture> g) => g.Key, (IGrouping<string, MaterialInstances.OwnTexture> g) => g.First());
				return index.MaterialSurface(material, "def:" + MaterialDefinitions.Fingerprint(material) + ((textureFolder == null) ? "" : (":" + textureFolder.GetHashCode().ToString("x8"))), (string channel, string file) =>
				{
					string file2 = ((textureFolder != null) ? Path.Combine(textureFolder, file) : (MaterialBank.TexturePath(file) ?? Path.Combine(MaterialBank.TexturesFolder, file)));
					MaterialInstances.OwnTexture valueOrDefault = own.GetValueOrDefault(channel);
					return source.Texture(file2, TextureCode(material, channel), valueOrDefault?.Prepare ?? ((Func<RgbaImage, RgbaImage>)((RgbaImage x) => x)), MaterialInstances.IsColorTexture(channel));
				});
			}
		}
		return null;
	}

	private static string TextureCode(CustomMaterial m, string channel)
	{
		return channel switch
		{
			"n" => "n" + (m.FlipNormalGreen ? 1 : 0), 
			"r" => $"r{m.RoughnessChannel}{(m.InvertRoughness ? 1 : 0)}", 
			"m" => $"m{m.MetalnessChannel}", 
			_ => channel, 
		};
	}

	public IReadOnlyList<MaterialAsset> BankMaterials()
	{
		return MaterialBank.List();
	}

	public MaterialAsset? SaveBankMaterial(MaterialAsset asset)
	{
		try
		{
			MaterialAsset result = MaterialBank.Save(asset);
			Error = "";
			return result;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			Error = ex.Message;
			return null;
		}
	}

	public void DeleteBankMaterial(string id)
	{
		try
		{
			MaterialBank.Delete(id);
			Error = "";
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			Error = ex.Message;
		}
	}

	public string? AddMaterialTexture(string file)
	{
		try
		{
			return MaterialBank.AddTexture(file);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			Error = ex.Message;
			return null;
		}
	}

	public MaterialAsset? ImportSlotToBank(ulong mesh, string slot, bool editable, string? name = null, string category = "")
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			Error = Loc.T("Open the game first.");
			return null;
		}
		try
		{
			GameArchiveIndex.ImportedMaterial importedMaterial = index.ImportSlotMaterial(mesh, slot, editable);
			MaterialAsset materialAsset = SaveBankMaterial(new MaterialAsset(MaterialAsset.NewId(name ?? importedMaterial.Material.Name), name ?? importedMaterial.Material.Name, importedMaterial.Material)
			{
				Source = importedMaterial.Source,
				Category = category
			});
			if ((object)materialAsset != null)
			{
				Status = ((importedMaterial.Skipped > 0) ? Loc.F("Material “{0}” imported into the bank ({1} value(s) of an unsupported type left to its base).", materialAsset.Name, importedMaterial.Skipped) : Loc.F("Material “{0}” imported into the bank.", materialAsset.Name));
			}
			return materialAsset;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is FileNotFoundException || ex is IOException || ex is NotSupportedException) ? true : false)
		{
			Error = ex.Message;
			return null;
		}
	}

	public MaterialAsset? ImportMaterialFileToBank(string path, bool editable, string category = "")
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			Error = Loc.T("Open the game first.");
			return null;
		}
		try
		{
			GameArchiveIndex.ImportedMaterial importedMaterial = index.ImportMaterialFile(path, editable);
			MaterialAsset materialAsset = SaveBankMaterial(new MaterialAsset(MaterialAsset.NewId(importedMaterial.Material.Name), importedMaterial.Material.Name, importedMaterial.Material)
			{
				Source = importedMaterial.Source,
				Category = category
			});
			if ((object)materialAsset != null)
			{
				Status = Loc.F("Material “{0}” imported into the bank.", materialAsset.Name);
			}
			return materialAsset;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is FileNotFoundException || ex is IOException || ex is NotSupportedException) ? true : false)
		{
			Error = ex.Message;
			return null;
		}
	}

	public MaterialAsset? SaveProjectMaterialToBank(string materialId, bool asNew = false)
	{
		if (!Document.Materials.TryGetValue(materialId, out ProjectMaterial material))
		{
			return null;
		}
		object obj;
		if (!asNew)
		{
			string bankId = material.BankId;
			if (bankId != null)
			{
				obj = MaterialBank.Get(bankId);
				goto IL_0049;
			}
		}
		obj = null;
		goto IL_0049;
		IL_0049:
		MaterialAsset materialAsset = (MaterialAsset)obj;
		MaterialAsset asset = SaveBankMaterial(((object)materialAsset != null) ? (materialAsset with
		{
			Name = material.Name,
			Material = material.Material
		}) : new MaterialAsset(MaterialAsset.NewId(material.Name), material.Name, material.Material)
		{
			Source = Loc.F("project “{0}”", Document.Project.Name)
		});
		if ((object)asset != null && material.BankId != asset.Id)
		{
			Apply(() =>
			{
				Document.UpdateMaterial(material with
				{
					BankId = asset.Id
				});
			});
		}
		if ((object)asset != null)
		{
			Status = Loc.F("Material “{0}” saved in the bank.", asset.Name);
		}
		return asset;
	}

	public IReadOnlyList<(GameArchiveIndex.SlotInfo Slot, ProjectMaterial? Worn)> SlotsOf(string id)
	{
		GameArchiveIndex index = Index;
		if (index != null)
		{
			ScenePlacement item = Document.TryGetObject(id);
			if ((object)item != null)
			{
				MeshReference mesh = item.Mesh;
				if ((object)mesh != null)
				{
					IReadOnlyList<GameArchiveIndex.SlotInfo> source;
					try
					{
						source = index.MeshSlots(mesh.Hash, mesh.Appearance);
					}
					catch (Exception ex) when ((ex is InvalidDataException || ex is FileNotFoundException || ex is IOException || ex is NotSupportedException) ? true : false)
					{
						return Array.Empty<(GameArchiveIndex.SlotInfo, ProjectMaterial)>();
					}
					ImmutableDictionary<string, ProjectMaterial> materials = Document.Materials;
					List<(GameArchiveIndex.SlotInfo, ProjectMaterial)> list = new List<(GameArchiveIndex.SlotInfo, ProjectMaterial)>();
					list.AddRange(source.Select((GameArchiveIndex.SlotInfo s) =>
					{
						GameArchiveIndex.SlotInfo item2 = s;
						SlotMaterial slotMaterial = item.Materials.FirstOrDefault((SlotMaterial m) => m.Slot == s.Name);
						return (s: item2, ((object)slotMaterial != null) ? CollectionExtensions.GetValueOrDefault(materials, slotMaterial.Material) : null);
					}));
					return new _003C_003Ez__ReadOnlyList<(GameArchiveIndex.SlotInfo, ProjectMaterial)>(list);
				}
			}
		}
		return Array.Empty<(GameArchiveIndex.SlotInfo, ProjectMaterial)>();
	}

	public bool CanWearMaterials(string id, out string reason)
	{
		return Document.CanWearMaterials(id, out reason);
	}

	public IReadOnlyList<string> ApplyBankMaterial(IEnumerable<string> ids, string? slot, string bankId)
	{
		MaterialAsset asset = MaterialBank.Get(bankId);
		if ((object)asset == null)
		{
			Error = Loc.T("This material is no longer in the bank.");
			return Array.Empty<string>();
		}
		ProjectMaterial projectMaterial = Document.Materials.Values.FirstOrDefault((ProjectMaterial m) => m.BankId == bankId && m.Material == asset.Material);
		ProjectMaterial projectMaterial2 = projectMaterial ?? new ProjectMaterial(ProjectMaterial.NewId(), asset.Name, asset.Material)
		{
			BankId = bankId
		};
		string id = projectMaterial2.Id;
		IReadOnlyList<ProjectMaterial> add;
		if ((object)projectMaterial != null)
		{
			IReadOnlyList<ProjectMaterial> readOnlyList = Array.Empty<ProjectMaterial>();
			add = readOnlyList;
		}
		else
		{
			IReadOnlyList<ProjectMaterial> readOnlyList = new _003C_003Ez__ReadOnlySingleElementList<ProjectMaterial>(projectMaterial2);
			add = readOnlyList;
		}
		return ApplyMaterial(ids, slot, id, add);
	}

	public IReadOnlyList<string> ApplyMaterial(IEnumerable<string> ids, string? slot, string? materialId, IReadOnlyList<ProjectMaterial>? add = null)
	{
		string[] array = ids.Distinct(StringComparer.Ordinal).ToArray();
		Dictionary<string, (List<string>, string[])> dictionary = new Dictionary<string, (List<string>, string[])>(StringComparer.Ordinal);
		int num = 0;
		string[] array2 = array;
		foreach (string text in array2)
		{
			if (!Document.CanWearMaterials(text, out string reason))
			{
				num++;
				if (array.Length == 1)
				{
					Error = reason;
				}
				continue;
			}
			string[] array3 = (from x in SlotsOf(text)
				select x.Slot.Name).ToArray();
			string[] array4;
			if (slot == null)
			{
				array4 = array3;
			}
			else
			{
				array4 = ((!array3.Contains(slot, StringComparer.Ordinal)) ? Array.Empty<string>() : new string[1] { slot });
			}
			if (array4.Length == 0)
			{
				num++;
				continue;
			}
			string key = string.Join("|", array4);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = (new List<string>(), array4));
			}
			value.Item1.Add(text);
		}
		List<string> result = new List<string>();
		bool first = true;
		foreach (var value2 in dictionary.Values)
		{
			List<string> members = value2.Item1;
			string[] slots = value2.Item2;
			IReadOnlyList<string> done = Array.Empty<string>();
			if (!Apply(() =>
			{
				done = Document.AssignMaterial(members, slots, materialId, first ? add : null);
			}))
			{
				break;
			}
			first = false;
			result.AddRange(done);
		}
		if (result.Count == 0)
		{
			if (Error.Length == 0)
			{
				Error = Loc.T("None of the selected objects has this slot.");
			}
			return Array.Empty<string>();
		}
		string[] second = array.Where((string id) => result.Contains(id)).ToArray();
		if (!result.SequenceEqual(second) || result.Count != array.Length)
		{
			SelectMany(result, recordHistory: false);
		}
		bool flag = result.Except(array).Any();
		string text2 = ((materialId == null) ? null : Document.Materials[materialId].Name);
		string text3;
		if (text2 == null)
		{
			text3 = ((slot != null) ? Loc.F("Slot {0} wears its mesh's material again.", slot) : Loc.T("Every slot wears its mesh's material again."));
		}
		else if (slot == null)
		{
			text3 = ((!flag) ? Loc.F("Material “{0}” on every slot of {1} object(s).", text2, result.Count) : Loc.F("Material “{0}” on every slot of {1} object(s) (game meshes are now project copies of their nodes; Ctrl+Z restores them).", text2, result.Count));
		}
		else
		{
			text3 = ((!flag) ? Loc.F("Material “{0}” on slot {1} of {2} object(s).", text2, slot, result.Count) : Loc.F("Material “{0}” on slot {1} of {2} object(s) (game meshes are now project copies of their nodes; Ctrl+Z restores them).", text2, slot, result.Count));
		}
		Status = text3 + ((num > 0) ? Loc.F(" {0} object(s) skipped (no such slot, or not a mesh that can be copied).", num) : "");
		MaterialVersion++;
		return result;
	}

	public ProjectMaterial? MakeSlotMaterial(string id, string slot)
	{
		GameArchiveIndex index = Index;
		if (index != null)
		{
			ScenePlacement scenePlacement = Document.TryGetObject(id);
			if ((object)scenePlacement != null)
			{
				MeshReference mesh = scenePlacement.Mesh;
				if ((object)mesh != null)
				{
					try
					{
						GameArchiveIndex.ImportedMaterial importedMaterial = index.ImportSlotMaterial(mesh.Hash, slot);
						ProjectMaterial projectMaterial = new ProjectMaterial(ProjectMaterial.NewId(), importedMaterial.Material.Name, importedMaterial.Material);
						return (ApplyMaterial(new _003C_003Ez__ReadOnlySingleElementList<string>(id), slot, projectMaterial.Id, new _003C_003Ez__ReadOnlySingleElementList<ProjectMaterial>(projectMaterial)).Count > 0) ? projectMaterial : null;
					}
					catch (Exception ex) when ((ex is InvalidDataException || ex is FileNotFoundException || ex is IOException || ex is NotSupportedException) ? true : false)
					{
						Error = ex.Message;
						return null;
					}
				}
			}
		}
		return null;
	}

	public void UpdateProjectMaterial(ProjectMaterial material)
	{
		if (Apply(() =>
		{
			Document.UpdateMaterial(material);
		}))
		{
			MaterialVersion++;
			Status = Loc.F("Material “{0}” updated on every mesh wearing it.", material.Name);
		}
	}

	public void AddProjectMaterial(ProjectMaterial material)
	{
		if (Apply(() =>
		{
			Document.SetMaterials(new _003C_003Ez__ReadOnlySingleElementList<ProjectMaterial>(material), "Add material");
		}))
		{
			MaterialVersion++;
		}
	}

	public void RemoveProjectMaterial(string id)
	{
		if (Apply(() =>
		{
			Document.RemoveMaterial(id);
		}))
		{
			MaterialVersion++;
			Status = Loc.T("Material deleted; the slots wearing it wear their mesh's material again.");
		}
	}

	public void TryMaterial(MaterialTrial? trial, object? owner = null)
	{
		_trialOwner = (((object)trial == null) ? null : owner);
		if (!SameTrial(trial, _trial))
		{
			_trial = trial;
			_sceneDirty = true;
		}
	}

	public void EndTrial(object owner)
	{
		if (owner == _trialOwner)
		{
			TryMaterial(null);
		}
	}

	public bool TrialIs(object owner)
	{
		if ((object)_trial != null)
		{
			return owner == _trialOwner;
		}
		return false;
	}

	private static bool SameTrial(MaterialTrial? a, MaterialTrial? b)
	{
		if ((object)a != b)
		{
			if ((object)a != null && (object)b != null && a.Signature == b.Signature && a.Ids.SequenceEqual(b.Ids, StringComparer.Ordinal))
			{
				if (a.Slots != null)
				{
					if (b.Slots != null)
					{
						return a.Slots.Order(StringComparer.Ordinal).SequenceEqual(b.Slots.Order(StringComparer.Ordinal), StringComparer.Ordinal);
					}
					return false;
				}
				return b.Slots == null;
			}
			return false;
		}
		return true;
	}

	public MaterialTrial? TrialOf(IReadOnlyList<string> ids, IReadOnlyCollection<string>? slots, CustomMaterial material)
	{
		SurfaceMaterial surfaceMaterial = DefinitionSurface(material);
		if ((object)surfaceMaterial == null)
		{
			return null;
		}
		return new MaterialTrial(ids, slots, surfaceMaterial, "def:" + MaterialDefinitions.Fingerprint(material));
	}

	public MaterialTrial? HighlightTrial(IReadOnlyList<string> ids, string slot)
	{
		return TrialOf(ids, new _003C_003Ez__ReadOnlySingleElementList<string>(slot), Highlight);
	}

	internal bool Untinted(string id)
	{
		return _trial?.Ids.Contains(id, StringComparer.Ordinal) ?? false;
	}

	public (string Id, string? Slot)? SlotAt(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			GameArchiveIndex index = Index;
			if (index != null)
			{
				Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
				IReadOnlySet<string> locked = LockedIds;
				(DrawnPlacement, float)? tuple = NearestDrawn(ray, valueOrDefault, (DrawnPlacement item) => locked.Count == 0 || !locked.Contains(item.Id));
				if (tuple.HasValue)
				{
					(DrawnPlacement, float) valueOrDefault2 = tuple.GetValueOrDefault();
					ScenePlacement scenePlacement = Document.TryGetObject(valueOrDefault2.Item1.Id);
					if ((object)scenePlacement != null)
					{
						MeshReference mesh = scenePlacement.Mesh;
						if ((object)mesh != null)
						{
							if (_assets.TryGetValue(valueOrDefault2.Item1.MeshHash, out MeshAsset value))
							{
								(float, int)? tuple2 = ScenePicking.IntersectPart(ray, value, valueOrDefault2.Item1.RelativeModel, valueOrDefault2.Item1.LodMask, PickFronts);
								if (tuple2.HasValue)
								{
									(float, int) valueOrDefault3 = tuple2.GetValueOrDefault();
									IReadOnlyDictionary<string, string[]> readOnlyDictionary = index.PartSlots(mesh.Hash);
									string[] array = ((readOnlyDictionary != null) ? readOnlyDictionary.GetValueOrDefault(mesh.Appearance) : null) ?? ((readOnlyDictionary != null) ? readOnlyDictionary.GetValueOrDefault("default") : null) ?? readOnlyDictionary?.Values.FirstOrDefault();
									return (valueOrDefault2.Item1.Id, (array != null && valueOrDefault3.Item2 >= 0 && valueOrDefault3.Item2 < array.Length) ? array[valueOrDefault3.Item2] : null);
								}
							}
							return (valueOrDefault2.Item1.Id, null);
						}
					}
					return null;
				}
				return null;
			}
		}
		return null;
	}

	public IReadOnlyList<string> ApplyGameMaterial(IEnumerable<string> ids, string? slot, string path)
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			Error = Loc.T("Open the game first.");
			return Array.Empty<string>();
		}
		GameArchiveIndex.ImportedMaterial imported;
		try
		{
			imported = index.ImportMaterialFile(path, editable: false);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is FileNotFoundException || ex is IOException || ex is NotSupportedException) ? true : false)
		{
			Error = ex.Message;
			return Array.Empty<string>();
		}
		ProjectMaterial projectMaterial = Document.Materials.Values.FirstOrDefault((ProjectMaterial m) => m.Material.Kind == CustomMaterialKind.Game && string.Equals(m.Material.GameMaterial, imported.Material.GameMaterial, StringComparison.OrdinalIgnoreCase));
		ProjectMaterial projectMaterial2 = projectMaterial ?? new ProjectMaterial(ProjectMaterial.NewId(), imported.Material.Name, imported.Material);
		string id = projectMaterial2.Id;
		IReadOnlyList<ProjectMaterial> add;
		if ((object)projectMaterial != null)
		{
			IReadOnlyList<ProjectMaterial> readOnlyList = Array.Empty<ProjectMaterial>();
			add = readOnlyList;
		}
		else
		{
			IReadOnlyList<ProjectMaterial> readOnlyList = new _003C_003Ez__ReadOnlySingleElementList<ProjectMaterial>(projectMaterial2);
			add = readOnlyList;
		}
		return ApplyMaterial(ids, slot, id, add);
	}

	public IReadOnlyList<string> ApplySlotMaterial(IEnumerable<string> ids, string? slot, ulong mesh, string sourceSlot)
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			Error = Loc.T("Open the game first.");
			return Array.Empty<string>();
		}
		GameArchiveIndex.ImportedMaterial imported;
		try
		{
			imported = index.ImportSlotMaterial(mesh, sourceSlot, editable: false);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is FileNotFoundException || ex is IOException || ex is NotSupportedException) ? true : false)
		{
			Error = ex.Message;
			return Array.Empty<string>();
		}
		ProjectMaterial projectMaterial = Document.Materials.Values.FirstOrDefault((ProjectMaterial m) => m.Material == imported.Material);
		ProjectMaterial projectMaterial2 = projectMaterial ?? new ProjectMaterial(ProjectMaterial.NewId(), imported.Material.Name, imported.Material);
		string id = projectMaterial2.Id;
		IReadOnlyList<ProjectMaterial> add;
		if ((object)projectMaterial != null)
		{
			IReadOnlyList<ProjectMaterial> readOnlyList = Array.Empty<ProjectMaterial>();
			add = readOnlyList;
		}
		else
		{
			IReadOnlyList<ProjectMaterial> readOnlyList = new _003C_003Ez__ReadOnlySingleElementList<ProjectMaterial>(projectMaterial2);
			add = readOnlyList;
		}
		return ApplyMaterial(ids, slot, id, add);
	}

	private void UpdateMaterialDressing()
	{
		ImmutableDictionary<string, AuthoredPlacement> added = Document.Project.Changes.Added;
		ImmutableDictionary<string, ProjectMaterial> materials = Document.Materials;
		MaterialTrial trial = _trial;
		if (added == _dressedAdded && materials == _dressedMaterials && trial == _dressedTrial && (!_dressPending || _dressedMeshRevision == _meshRevision))
		{
			return;
		}
		bool flag = trial != _dressedTrial;
		_dressedAdded = added;
		_dressedMaterials = materials;
		_dressedTrial = trial;
		_dressedMeshRevision = _meshRevision;
		_dressPending = false;
		Dictionary<string, (MeshReference, SortedDictionary<string, (string, Func<SurfaceMaterial>)>)> dictionary = new Dictionary<string, (MeshReference, SortedDictionary<string, (string, Func<SurfaceMaterial>)>)>(StringComparer.Ordinal);
		foreach (AuthoredPlacement value11 in added.Values)
		{
			if (value11.Materials.IsDefaultOrEmpty)
			{
				continue;
			}
			SortedDictionary<string, (string, Func<SurfaceMaterial>)> sortedDictionary = new SortedDictionary<string, (string, Func<SurfaceMaterial>)>(StringComparer.Ordinal);
			foreach (SlotMaterial material in value11.Materials)
			{
				if (materials.TryGetValue(material.Material, out var m))
				{
					sortedDictionary[material.Slot] = (MaterialDefinitions.Fingerprint(m.Material), () => DefinitionSurface(m.Material));
				}
			}
			if (sortedDictionary.Count > 0)
			{
				dictionary[value11.Id] = (value11.Mesh, sortedDictionary);
			}
		}
		string key;
		if ((object)trial != null)
		{
			SurfaceMaterial tried = trial.Surface;
			if ((object)tried != null)
			{
				foreach (string id in trial.Ids)
				{
					if (!Document.CanWearMaterials(id, out key))
					{
						continue;
					}
					ScenePlacement scenePlacement = Document.TryGetObject(id);
					if ((object)scenePlacement == null)
					{
						continue;
					}
					MeshReference mesh = scenePlacement.Mesh;
					if ((object)mesh == null)
					{
						continue;
					}
					(MeshReference, SortedDictionary<string, (string, Func<SurfaceMaterial>)>) value = (dictionary.TryGetValue(id, out var value2) ? value2 : (mesh, new SortedDictionary<string, (string, Func<SurfaceMaterial>)>(StringComparer.Ordinal)));
					object obj = trial.Slots;
					if (obj == null)
					{
						IReadOnlyCollection<string> readOnlyCollection = Index?.PartSlots(mesh.Hash)?.Values.SelectMany((string[] v) => v).Distinct(StringComparer.Ordinal).ToArray();
						obj = readOnlyCollection ?? Array.Empty<string>();
					}
					foreach (string item3 in (IEnumerable<string>)obj)
					{
						value.Item2[item3] = ("trial:" + trial.Signature, () => tried);
					}
					dictionary[id] = value;
				}
			}
		}
		Dictionary<string, ulong> dictionary2 = new Dictionary<string, ulong>(StringComparer.Ordinal);
		Dictionary<ulong, MeshAsset> assets = new Dictionary<ulong, MeshAsset>();
		bool flag2 = flag;
		foreach (KeyValuePair<string, (MeshReference, SortedDictionary<string, (string, Func<SurfaceMaterial>)>)> item4 in dictionary)
		{
			item4.Deconstruct(out key, out var value3);
			(MeshReference, SortedDictionary<string, (string, Func<SurfaceMaterial>)>) tuple = value3;
			string key2 = key;
			MeshReference item = tuple.Item1;
			SortedDictionary<string, (string, Func<SurfaceMaterial>)> item2 = tuple.Item2;
			ulong num = ((_editedKeys.TryGetValue(key2, out var value4) && _assets.ContainsKey(value4)) ? value4 : item.Hash);
			string text = $"{item.Hash:x16}|" + ((num != item.Hash) ? (_assets[num].SourceHash + "|") : "") + string.Join("|", item2.Select((KeyValuePair<string, (string Signature, Func<SurfaceMaterial> Surface)> s) => s.Key + "=" + s.Value.Signature));
			ulong num2 = DressedKey(text);
			if (!assets.ContainsKey(num2))
			{
				if (_dressedAssets.TryGetValue(num2, out MeshAsset value5))
				{
					assets[num2] = value5;
				}
				else
				{
					if (!_assets.TryGetValue(num, out MeshAsset value6))
					{
						_dressPending = true;
						continue;
					}
					Dictionary<string, SurfaceMaterial> slots = item2.ToDictionary((KeyValuePair<string, (string Signature, Func<SurfaceMaterial> Surface)> s) => s.Key, (KeyValuePair<string, (string Signature, Func<SurfaceMaterial> Surface)> s) => s.Value.Surface(), StringComparer.Ordinal);
					ProjectMaterialSource? projectMaterials = _projectMaterials;
					if (projectMaterials != null)
					{
						GameArchiveIndex? index = Index;
						projectMaterials.Dress(num2, new ProjectMaterialSource.Dressing(num, slots, (index != null && index.IsCustom(item.Hash)) ? value6 : null));
					}
					assets[num2] = value6 with
					{
						SourceHash = value6.SourceHash + "+dressed:" + text
					};
					flag2 = true;
				}
			}
			dictionary2[key2] = num2;
		}
		ulong[] array = _dressedAssets.Keys.Where((ulong k) => !assets.ContainsKey(k)).ToArray();
		foreach (ulong key3 in array)
		{
			_projectMaterials?.Undress(key3);
			_assets.Remove(key3);
			flag2 = true;
		}
		ulong value7;
		foreach (KeyValuePair<ulong, MeshAsset> item5 in assets)
		{
			item5.Deconstruct(out value7, out var value8);
			ulong key4 = value7;
			MeshAsset meshAsset = value8;
			if (!_assets.TryGetValue(key4, out MeshAsset value9) || (object)value9 != meshAsset)
			{
				_assets[key4] = meshAsset;
				flag2 = true;
			}
		}
		if (!dictionary2.OrderBy((KeyValuePair<string, ulong> k) => k.Key, StringComparer.Ordinal).SequenceEqual(_dressedKeys.OrderBy((KeyValuePair<string, ulong> k) => k.Key, StringComparer.Ordinal)))
		{
			flag2 = true;
		}
		_dressedAssets = assets;
		_dressedKeys.Clear();
		foreach (KeyValuePair<string, ulong> item6 in dictionary2)
		{
			item6.Deconstruct(out key, out value7);
			string key5 = key;
			ulong value10 = value7;
			_dressedKeys[key5] = value10;
		}
		if (flag2)
		{
			SetWorldAssets();
			_sceneDirty = true;
		}
	}

	private bool AddDressedAssets()
	{
		bool result = false;
		foreach (var (key, value) in _dressedAssets)
		{
			if (!_assets.ContainsKey(key))
			{
				_assets[key] = value;
				result = true;
			}
		}
		if (_dressPending)
		{
			_dressedAdded = null;
		}
		return result;
	}

	private static ulong DressedKey(string signature)
	{
		ulong num = 14695981039346656037uL;
		foreach (char c in signature)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num | 0x8000000000000000uL | 0x1000000000000000L;
	}

	private IMaterialSource EditedMaterials(IMaterialSource inner)
	{
		_edited.Clear();
		_editedKeys.Clear();
		_editSources.Clear();
		_customLooks.Clear();
		_editedAdded = null;
		return _editedMaterials = new EditedMaterialSource(inner);
	}

	internal static ulong EditedKey(string id)
	{
		ulong num = 14695981039346656037uL;
		string text = "mesh-edit:" + id;
		foreach (char c in text)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num | 0x8000000000000000uL | 0x800000000000000L;
	}

	private Task<EditableSource> EditSource(ulong hash)
	{
		if (!_editSources.TryGetValue(hash, out Task<EditableSource> value))
		{
			GameArchiveIndex index = Index;
			value = (_editSources[hash] = ((index == null) ? Task.FromException<EditableSource>(new InvalidOperationException("Open the game first.")) : Task.Run(async () =>
			{
				EditableSource source = index.ReadEditableMesh(hash);
				if (index.IsCustom(hash))
				{
					try
					{
						ConcurrentDictionary<ulong, MeshAsset> customLooks = _customLooks;
						ulong key = hash;
						customLooks[key] = await index.ReadSurfacedMeshAsync(hash, 1024, _shutdown.Token);
					}
					catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is NotSupportedException || ex is ArgumentException || ex is OperationCanceledException) ? true : false)
					{
					}
				}
				return source;
			})));
		}
		return value;
	}

	private void UpdateMeshEdits()
	{
		ImmutableDictionary<string, AuthoredPlacement> added = Document.Project.Changes.Added;
		if (added == _editedAdded && !_editsPending && !_editPreviewChanged)
		{
			return;
		}
		_editedAdded = added;
		_editsPending = false;
		_editPreviewChanged = false;
		bool flag = false;
		HashSet<string> live = new HashSet<string>(StringComparer.Ordinal);
		foreach (AuthoredPlacement value3 in added.Values)
		{
			MeshEditDefinition meshEdit = value3.MeshEdit;
			if ((object)meshEdit == null)
			{
				continue;
			}
			live.Add(value3.Id);
			if (!_edited.TryGetValue(value3.Id, out EditedState value))
			{
				Dictionary<string, EditedState> edited = _edited;
				string id = value3.Id;
				EditedState editedState = new EditedState
				{
					Key = EditedKey(value3.Id)
				};
				value = editedState;
				edited[id] = editedState;
			}
			ImmutableArray<MeshEditOp> immutableArray = (meshEdit.Ops.IsDefault ? ImmutableArray<MeshEditOp>.Empty : meshEdit.Ops);
			(string, MeshEditOp)? meshEditPreview = _meshEditPreview;
			object obj;
			if (meshEditPreview.HasValue)
			{
				(string, MeshEditOp) valueOrDefault = meshEditPreview.GetValueOrDefault();
				if (valueOrDefault.Item1 == value3.Id)
				{
					obj = valueOrDefault.Item2;
					goto IL_0136;
				}
			}
			obj = null;
			goto IL_0136;
			IL_0136:
			MeshEditOp meshEditOp = (MeshEditOp)obj;
			if ((object)value.Asset != null && value.SourceHash == value3.Mesh.Hash && value.Ops == immutableArray && (object)value.PreviewOp == meshEditOp)
			{
				continue;
			}
			Task<EditableSource> task = EditSource(value3.Mesh.Hash);
			if (!task.IsCompleted)
			{
				_editsPending = true;
				continue;
			}
			if (!task.IsCompletedSuccessfully)
			{
				value.Error = task.Exception?.GetBaseException().Message ?? "The mesh could not be read.";
				continue;
			}
			value.Source = task.Result;
			try
			{
				int num;
				if (value.Committed != null && value.SourceHash == value3.Mesh.Hash)
				{
					num = ((value.Ops == immutableArray) ? 1 : 0);
					if (num != 0)
					{
						goto IL_0484;
					}
				}
				else
				{
					num = 0;
				}
				int num2;
				int num3;
				if (value.Committed != null)
				{
					num2 = ((value.SourceHash == value3.Mesh.Hash) ? 1 : 0);
					if (num2 != 0 && immutableArray.Length > value.Ops.Length)
					{
						num3 = (immutableArray.Take(value.Ops.Length).Zip(value.Ops).All(((MeshEditOp First, MeshEditOp Second) x) => (object)x.First == x.Second) ? 1 : 0);
						goto IL_029f;
					}
				}
				else
				{
					num2 = 0;
				}
				num3 = 0;
				goto IL_029f;
				IL_029f:
				bool flag2 = (byte)num3 != 0;
				bool num4 = num2 != 0 && value.BeforeLast != null && immutableArray.Length == value.Ops.Length && immutableArray.Length > 0 && immutableArray.Take(immutableArray.Length - 1).Zip(value.Ops).All(((MeshEditOp First, MeshEditOp Second) x) => (object)x.First == x.Second);
				long timestamp = Stopwatch.GetTimestamp();
				if (num4)
				{
					value.Committed = MeshEditor.Apply(value.BeforeLast, new _003C_003Ez__ReadOnlySingleElementList<MeshEditOp>(immutableArray[immutableArray.Length - 1]));
				}
				else if (flag2)
				{
					MeshEditOp[] array = immutableArray.Skip(value.Ops.Length).ToArray();
					value.BeforeLast = ((array.Length == 1) ? value.Committed : MeshEditor.Apply(value.Committed, array[..^1]));
					value.Committed = MeshEditor.Apply(value.BeforeLast, new _003C_003Ez__ReadOnlySingleElementList<MeshEditOp>(array[^1]));
				}
				else
				{
					value.BeforeLast = ((immutableArray.Length == 0) ? null : MeshEditor.Apply(value.Source.Mesh, immutableArray.Take(immutableArray.Length - 1)));
					EditedState editedState2 = value;
					EditableMesh committed;
					if (value.BeforeLast != null)
					{
						committed = MeshEditor.Apply(value.BeforeLast, new _003C_003Ez__ReadOnlySingleElementList<MeshEditOp>(immutableArray[immutableArray.Length - 1]));
					}
					else
					{
						committed = MeshEditor.Apply(value.Source.Mesh, immutableArray);
					}
					editedState2.Committed = committed;
				}
				FrameProfile.Record("meshedit.apply", Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
				value.Ops = immutableArray;
				value.SourceHash = value3.Mesh.Hash;
				goto IL_0484;
				IL_0484:
				value.PreviewOp = meshEditOp;
				EditableMesh? result = (((object)meshEditOp == null) ? value.Committed : MeshEditor.Apply(value.Committed, new _003C_003Ez__ReadOnlySingleElementList<MeshEditOp>(meshEditOp)));
				EditableMesh editableMesh = (value.Result = result);
				long timestamp2 = Stopwatch.GetTimestamp();
				MeshAsset meshAsset = WithCustomLook(value3.Mesh.Hash, value.Source, editableMesh, editableMesh.ToAsset(value.Source.Path, $"mesh-edit:{value3.Id}:{++_editGeneration}"));
				FrameProfile.Record("meshedit.asset", Stopwatch.GetElapsedTime(timestamp2).TotalMilliseconds);
				value.Error = null;
				if (num != 0 && (object)value.Asset != null && _assets.TryGetValue(value.Key, out MeshAsset value2) && (object)value2 == value.Asset && _renderer.UpdateWorldMeshInPlace(value.Key, meshAsset))
				{
					value.Asset = meshAsset;
					_assets[value.Key] = meshAsset;
					continue;
				}
				value.Asset = meshAsset;
				_assets[value.Key] = meshAsset;
				flag = true;
				RegisterEditedSurface(value, editableMesh, meshAsset);
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is InvalidOperationException || ex is ArgumentException || ex is IndexOutOfRangeException) ? true : false)
			{
				value.Error = ex.Message;
			}
		}
		string[] array2 = _edited.Keys.Where((string k) => !live.Contains(k)).ToArray();
		foreach (string text in array2)
		{
			EditedState editedState3 = _edited[text];
			_assets.Remove(editedState3.Key);
			_editedMaterials?.Remove(editedState3.Key);
			_edited.Remove(text);
			flag = true;
			if (MeshEditId == text)
			{
				EndMeshEditing();
			}
		}
		_editedKeys.Clear();
		foreach (var (key, editedState5) in _edited)
		{
			if ((object)editedState5.Asset != null)
			{
				_editedKeys[key] = editedState5.Key;
			}
		}
		if (flag)
		{
			SetWorldAssets();
			_sceneDirty = true;
			_dressedAdded = null;
			MeshEditVersion++;
		}
	}

	private MeshAsset WithCustomLook(ulong hash, EditableSource source, EditableMesh result, MeshAsset asset)
	{
		if (!_customLooks.TryGetValue(hash, out MeshAsset value))
		{
			return asset;
		}
		int[] from = (from p in result.Parts
			where p.TriangleCount > 0
			select (p.Chunk < 0 || p.Chunk >= source.SurfaceParts.Length) ? (-1) : source.SurfaceParts[p.Chunk]).ToArray();
		if (from.Length != asset.Parts.Length)
		{
			return asset;
		}
		IReadOnlyList<SurfaceTexture?> baked = value.PartTextures;
		SurfaceTexture[] partTextures = ((baked != null) ? from.Select((int i) => (i < 0 || i >= baked.Count) ? null : baked[i]).ToArray() : null);
		IReadOnlyDictionary<string, Vector4[]>? appearanceColors = value.AppearanceColors;
		Dictionary<string, Vector4[]> dictionary = ((appearanceColors != null) ? appearanceColors.ToDictionary((KeyValuePair<string, Vector4[]> a) => a.Key, (KeyValuePair<string, Vector4[]> a) => from.Select((int i) => (i < 0 || i >= a.Value.Length) ? Vector4.Zero : a.Value[i]).ToArray(), StringComparer.Ordinal) : null);
		MeshAsset meshAsset = asset with
		{
			PartTextures = partTextures
		};
		IReadOnlyDictionary<string, Vector4[]> readOnlyDictionary = dictionary;
		meshAsset.AppearanceColors = readOnlyDictionary ?? asset.AppearanceColors;
		return meshAsset;
	}

	private void RegisterEditedSurface(EditedState state, EditableMesh result, MeshAsset asset)
	{
		if (_editedMaterials == null)
		{
			return;
		}
		EditableSource source = state.Source;
		if ((object)source != null)
		{
			EditablePart[] array = result.Parts.Where((EditablePart p) => p.TriangleCount > 0).ToArray();
			int[] surfaceParts = ((array.Length == asset.Parts.Length) ? array.Select((EditablePart p) => (p.Chunk < 0 || p.Chunk >= source.SurfaceParts.Length) ? (-1) : source.SurfaceParts[p.Chunk]).ToArray() : Enumerable.Repeat(-1, asset.Parts.Length).ToArray());
			_editedMaterials.Set(state.Key, new EditedMaterialSource.Entry(state.SourceHash, surfaceParts, asset.Parts.Select((MeshPart p) => p.Uv).ToArray(), asset.Parts.Select((MeshPart p) => p.Vertices.Length).ToArray()));
		}
	}

	private bool AddEditedAssets()
	{
		bool result = false;
		foreach (EditedState value in _edited.Values)
		{
			if ((object)value.Asset != null && !_assets.ContainsKey(value.Key))
			{
				_assets[value.Key] = value.Asset;
				result = true;
			}
		}
		return result;
	}

	public string? MeshEditError(string id)
	{
		if (!_edited.TryGetValue(id, out EditedState value))
		{
			return null;
		}
		return value.Error;
	}

	public bool MeshEditLoading(string id)
	{
		if (_edited.TryGetValue(id, out EditedState value))
		{
			return value.Result == null;
		}
		return true;
	}

	public EditableMesh? EditedMesh(string id)
	{
		if (!_edited.TryGetValue(id, out EditedState value))
		{
			return null;
		}
		return value.Result;
	}

	public EditableMesh? EditedCommitted(string id)
	{
		if (!_edited.TryGetValue(id, out EditedState value))
		{
			return null;
		}
		return value.Committed ?? value.Result;
	}

	public EditableSource? EditedSource(string id)
	{
		if (!_edited.TryGetValue(id, out EditedState value))
		{
			return null;
		}
		return value.Source;
	}

	public bool BeginMeshEditing(string? id = null)
	{
		if (id == null)
		{
			id = SelectedId;
		}
		if (id == null)
		{
			Error = Loc.T("Select a mesh to edit.");
			return false;
		}
		if ((object)Document.TryGetObject(id) == null)
		{
			Error = Loc.T("Unknown object.");
			return false;
		}
		string edited = null;
		if (!Apply(() =>
		{
			edited = Document.BeginMeshEdit(id);
		}) || edited == null)
		{
			return false;
		}
		if (edited != id)
		{
			Select(edited, recordHistory: false);
		}
		if (MeshEditId != edited)
		{
			_uvMaterial = null;
		}
		MeshEditId = edited;
		MeshSelected = ImmutableArray<PartIndices>.Empty;
		MeshHover = null;
		_meshCut = null;
		_meshEditPreview = null;
		_editedAdded = null;
		_sceneDirty = true;
		MeshEditVersion++;
		Status = Loc.T("Editing the mesh: click faces or vertices, drag the gizmo, draw openings.");
		return true;
	}

	public bool MeshCreateFace(int part = -1)
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult == null)
		{
			Error = Loc.T("Edit a mesh first.");
			return false;
		}
		try
		{
			return MeshEditDo(FaceBuilder.FromSelection(meshEditResult, MeshSelectedVertices, part), "Create face");
		}
		catch (InvalidOperationException ex)
		{
			Error = Loc.T(ex.Message);
			return false;
		}
	}

	public void EndMeshEditing()
	{
		if (MeshEditId != null)
		{
			MeshEditId = null;
			MeshSelected = ImmutableArray<PartIndices>.Empty;
			MeshHover = null;
			_meshCut = null;
			_sceneDirty = true;
			(string, MeshEditOp)? meshEditPreview = _meshEditPreview;
			if (meshEditPreview.HasValue)
			{
				_meshEditPreview = null;
				_editPreviewChanged = true;
			}
			MeshEditVersion++;
		}
	}

	private (Matrix4x4 Model, Matrix4x4 Inverse)? EditFrame()
	{
		string meshEditId = MeshEditId;
		if (meshEditId != null)
		{
			ScenePlacement scenePlacement = Document.TryGetObject(meshEditId);
			if ((object)scenePlacement != null)
			{
				Matrix4x4 viewMatrix = ((_previews != null && _previews.TryGetValue(meshEditId, out var value)) ? value : scenePlacement.Transform).ViewMatrix;
				if (!Matrix4x4.Invert(viewMatrix, out var result))
				{
					return null;
				}
				return (viewMatrix, result);
			}
		}
		return null;
	}

	public bool MeshEditDo(MeshEditOp op, string? name = null)
	{
		string id = MeshEditId;
		if (id == null)
		{
			Error = Loc.T("Edit a mesh first.");
			return false;
		}
		ImmutableArray<PartIndices> meshSelected = MeshSelected;
		if (!Apply(() =>
		{
			Document.EditMesh(id, new _003C_003Ez__ReadOnlySingleElementList<MeshEditOp>(op), name);
		}))
		{
			return false;
		}
		MeshEditOp meshEditOp = op;
		ImmutableArray<PartIndices> meshSelected2;
		if (meshEditOp is TransformVerticesOp || meshEditOp is UvProjectOp || meshEditOp is UvTransformOp || meshEditOp is UvMoveOp || meshEditOp is UvCornersOp || meshEditOp is UvSeamsOp || meshEditOp is UvPinsOp)
		{
			meshSelected2 = meshSelected;
		}
		else
		{
			meshSelected2 = (((!(meshEditOp is FlipFacesOp) && !(meshEditOp is NormalsOp) && !(meshEditOp is ExtrudeFacesOp)) || MeshSelectMode != MeshSelectMode.Face) ? ImmutableArray<PartIndices>.Empty : meshSelected);
		}
		MeshSelected = meshSelected2;
		MeshHover = null;
		MeshEditVersion++;
		return true;
	}

	public void MeshSelect(ImmutableArray<PartIndices> items, bool additive = false, bool subtract = false)
	{
		HashSet<(int, int)> hashSet = ((additive | subtract) ? MeshSelection.Flatten(MeshSelected).ToHashSet() : new HashSet<(int, int)>());
		foreach (var item in MeshSelection.Flatten(items))
		{
			if (subtract)
			{
				hashSet.Remove(item);
			}
			else
			{
				hashSet.Add(item);
			}
		}
		MeshSelected = MeshSelection.Group(hashSet);
		MeshEditVersion++;
	}

	public void MeshSelectAll()
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult == null)
		{
			return;
		}
		MeshSelected = ((MeshSelectMode == MeshSelectMode.Face) ? MeshSelection.Group(MeshSelection.AllFaces(meshEditResult)) : MeshSelection.Group(meshEditResult.Parts.SelectMany((EditablePart p, int i) => from v in MeshSelection.UsedVertices(p)
			select (i: i, v: v))));
		MeshEditVersion++;
	}

	public void MeshSelectNone()
	{
		MeshSelected = ImmutableArray<PartIndices>.Empty;
		MeshEditVersion++;
	}

	public void MeshSelectLinked(bool coplanar)
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult != null)
		{
			ImmutableArray<PartIndices> meshSelectedFaces = MeshSelectedFaces;
			if (!meshSelectedFaces.IsDefaultOrEmpty)
			{
				ImmutableArray<PartIndices> immutableArray = (coplanar ? MeshSelection.Coplanar(meshEditResult, meshSelectedFaces) : MeshSelection.Linked(meshEditResult, meshSelectedFaces));
				MeshSelected = ((MeshSelectMode == MeshSelectMode.Face) ? immutableArray : MeshSelection.VerticesOfFaces(meshEditResult, immutableArray));
				MeshEditVersion++;
			}
		}
	}

	private SelectionFacts? Facts()
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult == null)
		{
			return null;
		}
		SelectionFacts selectionFacts = _selectionFacts;
		if (selectionFacts != null && selectionFacts.Mesh == meshEditResult && selectionFacts.Selected == MeshSelected && selectionFacts.Mode == MeshSelectMode)
		{
			return selectionFacts;
		}
		return _selectionFacts = new SelectionFacts(meshEditResult, MeshSelected, MeshSelectMode);
	}

	private void ConvertMeshSelection(MeshSelectMode next)
	{
		SelectionFacts selectionFacts = Facts();
		if (selectionFacts != null && !MeshSelected.IsDefaultOrEmpty)
		{
			MeshSelected = ((next == MeshSelectMode.Vertex) ? selectionFacts.Vertices : selectionFacts.Faces);
		}
	}

	public (int Part, int Face, Vector3 Point, Vector3 Normal)? MeshPick(Vector2 pixel, Vector2 viewport)
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult != null)
		{
			(Matrix4x4, Matrix4x4)? tuple = EditFrame();
			if (tuple.HasValue)
			{
				(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
				CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
				if (renderedWorldCamera.HasValue)
				{
					CameraFrame valueOrDefault2 = renderedWorldCamera.GetValueOrDefault();
					Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault2.View, valueOrDefault2.Projection);
					Vector3 vector = Vector3.Transform(ray.Origin + valueOrDefault2.Origin, valueOrDefault.Item2);
					Vector3 vector2 = Vector3.TransformNormal(ray.Direction, valueOrDefault.Item2);
					(int, int, float)? tuple2 = MeshSelection.Raycast(meshEditResult, vector, vector2);
					if (tuple2.HasValue)
					{
						(int, int, float) valueOrDefault3 = tuple2.GetValueOrDefault();
						EditablePart editablePart = meshEditResult.Parts[valueOrDefault3.Item1];
						Vector3 item = EditablePart.Unit(editablePart.FaceCross(valueOrDefault3.Item2) * editablePart.WindingSign());
						return (valueOrDefault3.Item1, valueOrDefault3.Item2, vector + vector2 * valueOrDefault3.Item3, item);
					}
					return null;
				}
			}
		}
		return null;
	}

	private Vector2? ScreenOfLocal(Vector3 local, Matrix4x4 model, CameraFrame frame, Vector2 viewport)
	{
		return ProjectView(Vector3.Transform(local, model), frame, viewport);
	}

	private (int Part, int Vertex)? PickVertex(Vector2 pixel, Vector2 viewport)
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult != null)
		{
			(Matrix4x4, Matrix4x4)? tuple = EditFrame();
			if (tuple.HasValue)
			{
				(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
				CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
				if (renderedWorldCamera.HasValue)
				{
					CameraFrame valueOrDefault2 = renderedWorldCamera.GetValueOrDefault();
					(int, int)? result = null;
					float num = 14f;
					(int, int, Vector3, Vector3)? tuple2 = MeshPick(pixel, viewport);
					if (tuple2.HasValue)
					{
						(int, int, Vector3, Vector3) valueOrDefault3 = tuple2.GetValueOrDefault();
						(int A, int B, int C) tuple3 = meshEditResult.Parts[valueOrDefault3.Item1].Triangle(valueOrDefault3.Item2);
						int item = tuple3.A;
						int item2 = tuple3.B;
						int item3 = tuple3.C;
						int[] array = new int[3] { item, item2, item3 };
						foreach (int num2 in array)
						{
							Vector2? vector = ScreenOfLocal(meshEditResult.Parts[valueOrDefault3.Item1].Positions[num2], valueOrDefault.Item1, valueOrDefault2, viewport);
							if (!vector.HasValue)
							{
								continue;
							}
							Vector2 valueOrDefault4 = vector.GetValueOrDefault();
							if (Vector2.Distance(valueOrDefault4, pixel) < num + 16f)
							{
								float num3 = Vector2.Distance(valueOrDefault4, pixel);
								if (!result.HasValue || num3 < num + 16f)
								{
									result = (valueOrDefault3.Item1, num2);
									num = Math.Min(num, num3);
								}
							}
						}
						if (result.HasValue)
						{
							return result;
						}
					}
					for (int j = 0; j < meshEditResult.Parts.Count; j++)
					{
						foreach (int item4 in MeshSelection.UsedVertices(meshEditResult.Parts[j]))
						{
							Vector2? vector = ScreenOfLocal(meshEditResult.Parts[j].Positions[item4], valueOrDefault.Item1, valueOrDefault2, viewport);
							if (vector.HasValue)
							{
								Vector2 valueOrDefault5 = vector.GetValueOrDefault();
								if (Vector2.Distance(valueOrDefault5, pixel) < num)
								{
									num = Vector2.Distance(valueOrDefault5, pixel);
									result = (j, item4);
								}
							}
						}
					}
					return result;
				}
			}
		}
		return null;
	}

	public void UpdateMeshEditHover(Vector2? pixel, Vector2 viewport)
	{
		(int Part, int Index)? meshHover = MeshHover;
		(int, int)? meshHover2;
		if (pixel.HasValue)
		{
			Vector2 valueOrDefault = pixel.GetValueOrDefault();
			if (MeshSelectMode != MeshSelectMode.Face)
			{
				meshHover2 = PickVertex(valueOrDefault, viewport);
			}
			else
			{
				(int, int, Vector3, Vector3)? tuple = MeshPick(valueOrDefault, viewport);
				if (tuple.HasValue)
				{
					(int, int, Vector3, Vector3) valueOrDefault2 = tuple.GetValueOrDefault();
					meshHover2 = (valueOrDefault2.Item1, valueOrDefault2.Item2);
				}
				else
				{
					meshHover2 = null;
				}
			}
		}
		else
		{
			meshHover2 = null;
		}
		MeshHover = meshHover2;
		(int, int)? tuple2 = meshHover;
		(int, int)? meshHover3 = MeshHover;
		bool hasValue = tuple2.HasValue;
		if (hasValue == meshHover3.HasValue)
		{
			if (!hasValue)
			{
				return;
			}
			(int, int) valueOrDefault3 = tuple2.GetValueOrDefault();
			(int, int) valueOrDefault4 = meshHover3.GetValueOrDefault();
			if (valueOrDefault3.Item1 == valueOrDefault4.Item1 && valueOrDefault3.Item2 == valueOrDefault4.Item2)
			{
				return;
			}
		}
		MeshEditVersion++;
	}

	public void MeshEditClick(Vector2 pixel, Vector2 viewport, bool additive, bool subtract)
	{
		(int, int)? tuple;
		if (MeshSelectMode != MeshSelectMode.Face)
		{
			tuple = PickVertex(pixel, viewport);
		}
		else
		{
			(int, int, Vector3, Vector3)? tuple2 = MeshPick(pixel, viewport);
			if (tuple2.HasValue)
			{
				(int, int, Vector3, Vector3) valueOrDefault = tuple2.GetValueOrDefault();
				tuple = (valueOrDefault.Item1, valueOrDefault.Item2);
			}
			else
			{
				tuple = null;
			}
		}
		(int, int)? tuple3 = tuple;
		if (tuple3.HasValue)
		{
			(int, int) valueOrDefault2 = tuple3.GetValueOrDefault();
			MeshSelect(ImmutableCollectionsMarshal.AsImmutableArray(new PartIndices[1]
			{
				new PartIndices(valueOrDefault2.Item1, ImmutableCollectionsMarshal.AsImmutableArray(new int[1] { valueOrDefault2.Item2 }))
			}), additive, subtract);
		}
		else if (!additive && !subtract)
		{
			MeshSelectNone();
		}
	}

	public int MeshEditRectangle(Vector2 a, Vector2 b, Vector2 viewport, bool additive, bool subtract)
	{
		EditableMesh meshEditResult = MeshEditResult;
		(Matrix4x4 Model, Matrix4x4 Inverse) edit;
		CameraFrame frame;
		Vector2 min;
		Vector2 max;
		if (meshEditResult != null)
		{
			(Matrix4x4, Matrix4x4)? tuple = EditFrame();
			if (tuple.HasValue)
			{
				edit = tuple.GetValueOrDefault();
				CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
				if (renderedWorldCamera.HasValue)
				{
					frame = renderedWorldCamera.GetValueOrDefault();
					min = Vector2.Min(a, b);
					max = Vector2.Max(a, b);
					Matrix4x4.Invert(frame.View, out var result);
					Vector3 vector = Vector3.Transform(result.Translation + frame.Origin, edit.Inverse);
					List<(int, int)> list = new List<(int, int)>();
					for (int i = 0; i < meshEditResult.Parts.Count; i++)
					{
						EditablePart editablePart = meshEditResult.Parts[i];
						int num = editablePart.WindingSign();
						if (MeshSelectMode == MeshSelectMode.Face)
						{
							for (int j = 0; j < editablePart.TriangleCount; j++)
							{
								Vector3 vector2 = editablePart.FaceCenter(j);
								if (Vector3.Dot(editablePart.FaceCross(j) * num, vector - vector2) > 0f && Inside(vector2))
								{
									list.Add((i, j));
								}
							}
							continue;
						}
						foreach (int item in MeshSelection.UsedVertices(editablePart))
						{
							if (Vector3.Dot(editablePart.Normals[item], vector - editablePart.Positions[item]) > -0.0001f && Inside(editablePart.Positions[item]))
							{
								list.Add((i, item));
							}
						}
					}
					MeshSelect(MeshSelection.Group(list), additive, subtract);
					return list.Count;
				}
			}
		}
		return 0;
		bool Inside(Vector3 local)
		{
			Vector2? vector3 = ScreenOfLocal(local, edit.Model, frame, viewport);
			if (vector3.HasValue)
			{
				Vector2 valueOrDefault = vector3.GetValueOrDefault();
				if (valueOrDefault.X >= min.X && valueOrDefault.X <= max.X && valueOrDefault.Y >= min.Y)
				{
					return valueOrDefault.Y <= max.Y;
				}
			}
			return false;
		}
	}

	public void MeshEditPreviewTransform(Matrix4x4 viewDelta)
	{
		string meshEditId = MeshEditId;
		if (meshEditId == null)
		{
			return;
		}
		(Matrix4x4, Matrix4x4)? tuple = EditFrame();
		if (tuple.HasValue)
		{
			(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
			ImmutableArray<PartIndices> meshSelectedVertices = MeshSelectedVertices;
			if (!meshSelectedVertices.IsDefaultOrEmpty)
			{
				Matrix4x4 matrix = valueOrDefault.Item1 * viewDelta * valueOrDefault.Item2;
				_meshEditPreview = (meshEditId, new TransformVerticesOp(meshSelectedVertices, matrix));
				_editPreviewChanged = true;
			}
		}
	}

	public void MeshEditCommitTransform()
	{
		(string, MeshEditOp)? meshEditPreview = _meshEditPreview;
		if (meshEditPreview.HasValue)
		{
			(string, MeshEditOp) valueOrDefault = meshEditPreview.GetValueOrDefault();
			_meshEditPreview = null;
			_editPreviewChanged = true;
			if (valueOrDefault.Item2 is TransformVerticesOp transformVerticesOp && transformVerticesOp.Matrix != Matrix4x4.Identity)
			{
				MeshEditDo(transformVerticesOp);
			}
		}
	}

	public void MeshEditCancelPreview()
	{
		(string, MeshEditOp)? meshEditPreview = _meshEditPreview;
		if (meshEditPreview.HasValue)
		{
			_meshEditPreview = null;
			_editPreviewChanged = true;
		}
	}

	public bool MeshEditTransformView(Matrix4x4 viewDelta)
	{
		(Matrix4x4, Matrix4x4)? tuple = EditFrame();
		if (tuple.HasValue)
		{
			(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
			ImmutableArray<PartIndices> meshSelectedVertices = MeshSelectedVertices;
			if (meshSelectedVertices.IsDefaultOrEmpty)
			{
				Error = Loc.T("Select vertices or faces first.");
				return false;
			}
			return MeshEditDo(new TransformVerticesOp(meshSelectedVertices, valueOrDefault.Item1 * viewDelta * valueOrDefault.Item2));
		}
		Error = Loc.T("Edit a mesh first.");
		return false;
	}

	public bool BeginMeshCut(Vector2 pixel, Vector2 viewport)
	{
		(int, int, Vector3, Vector3)? tuple = MeshPick(pixel, viewport);
		if (tuple.HasValue)
		{
			(int, int, Vector3, Vector3) valueOrDefault = tuple.GetValueOrDefault();
			(Matrix4x4, Matrix4x4)? tuple2 = EditFrame();
			if (tuple2.HasValue)
			{
				(Matrix4x4, Matrix4x4) valueOrDefault2 = tuple2.GetValueOrDefault();
				CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
				if (renderedWorldCamera.HasValue)
				{
					CameraFrame valueOrDefault3 = renderedWorldCamera.GetValueOrDefault();
					Matrix4x4.Invert(valueOrDefault3.View, out var result);
					Vector3 vector = Vector3.Transform(result.Translation + valueOrDefault3.Origin, valueOrDefault2.Item2);
					Vector3 vector2 = ((Vector3.Dot(valueOrDefault.Item4, vector - valueOrDefault.Item3) < 0f) ? (-valueOrDefault.Item4) : valueOrDefault.Item4);
					Vector3 value = Vector3.Cross(EditablePart.Unit(Vector3.TransformNormal(Vector3.UnitY, valueOrDefault2.Item2)), vector2);
					value = ((value.LengthSquared() < 1E-06f) ? EditablePart.Unit(Vector3.Cross(Vector3.UnitX, vector2)) : Vector3.Normalize(value));
					Vector3 item = Vector3.Normalize(Vector3.Cross(vector2, value));
					_meshCut = (valueOrDefault.Item3, valueOrDefault.Item3, vector2, value, item);
					MeshEditVersion++;
					return true;
				}
			}
		}
		return false;
	}

	public void UpdateMeshCut(Vector2 pixel, Vector2 viewport)
	{
		(Vector3, Vector3, Vector3, Vector3, Vector3)? meshCut = _meshCut;
		if (!meshCut.HasValue)
		{
			return;
		}
		(Vector3, Vector3, Vector3, Vector3, Vector3) valueOrDefault = meshCut.GetValueOrDefault();
		(Matrix4x4, Matrix4x4)? tuple = EditFrame();
		if (!tuple.HasValue)
		{
			return;
		}
		(Matrix4x4, Matrix4x4) valueOrDefault2 = tuple.GetValueOrDefault();
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (!renderedWorldCamera.HasValue)
		{
			return;
		}
		CameraFrame valueOrDefault3 = renderedWorldCamera.GetValueOrDefault();
		Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault3.View, valueOrDefault3.Projection);
		Vector3 vector = Vector3.Transform(ray.Origin + valueOrDefault3.Origin, valueOrDefault2.Item2);
		Vector3 vector2 = Vector3.TransformNormal(ray.Direction, valueOrDefault2.Item2);
		float num = Vector3.Dot(vector2, valueOrDefault.Item3);
		if (!(MathF.Abs(num) < 1E-06f))
		{
			float num2 = Vector3.Dot(valueOrDefault.Item1 - vector, valueOrDefault.Item3) / num;
			if (!(num2 <= 0f))
			{
				Vector3 vector3 = vector + vector2 * num2 - valueOrDefault.Item1;
				(Vector3, Vector3, Vector3, Vector3, Vector3) value = valueOrDefault;
				value.Item2 = valueOrDefault.Item1 + valueOrDefault.Item4 * Snap(Vector3.Dot(vector3, valueOrDefault.Item4)) + valueOrDefault.Item5 * Snap(Vector3.Dot(vector3, valueOrDefault.Item5));
				_meshCut = value;
				MeshEditVersion++;
			}
		}
		float Snap(float v)
		{
			if (!(CutGrid > 0f))
			{
				return v;
			}
			return MathF.Round(v / CutGrid) * CutGrid;
		}
	}

	public bool EndMeshCut()
	{
		(Vector3, Vector3, Vector3, Vector3, Vector3)? meshCut = _meshCut;
		if (meshCut.HasValue)
		{
			(Vector3, Vector3, Vector3, Vector3, Vector3) valueOrDefault = meshCut.GetValueOrDefault();
			_meshCut = null;
			MeshEditVersion++;
			Vector3 vector = valueOrDefault.Item2 - valueOrDefault.Item1;
			float num = MathF.Abs(Vector3.Dot(vector, valueOrDefault.Item4));
			float num2 = MathF.Abs(Vector3.Dot(vector, valueOrDefault.Item5));
			if (num < 0.02f || num2 < 0.02f)
			{
				return false;
			}
			return MeshEditDo(CutOp((valueOrDefault.Item1 + valueOrDefault.Item2) / 2f, valueOrDefault.Item4, valueOrDefault.Item5, valueOrDefault.Item3, num, num2, CutDepth, CutJambs));
		}
		return false;
	}

	public bool MeshCutAround(ImmutableArray<PartIndices> faces)
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult != null)
		{
			(Matrix4x4, Matrix4x4)? tuple = EditFrame();
			if (tuple.HasValue)
			{
				(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
				if (!faces.IsDefaultOrEmpty)
				{
					Vector3 zero = Vector3.Zero;
					foreach (var (num, num2) in MeshSelection.Flatten(faces))
					{
						if (num < meshEditResult.Parts.Count && num2 < meshEditResult.Parts[num].TriangleCount)
						{
							zero += meshEditResult.Parts[num].FaceCross(num2) * meshEditResult.Parts[num].WindingSign();
						}
					}
					Vector3 vector = EditablePart.Unit(zero);
					Vector3 value = Vector3.Cross(EditablePart.Unit(Vector3.TransformNormal(Vector3.UnitY, valueOrDefault.Item2)), vector);
					value = ((value.LengthSquared() < 1E-06f) ? EditablePart.Unit(Vector3.Cross(Vector3.UnitX, vector)) : Vector3.Normalize(value));
					Vector3 vector2 = Vector3.Normalize(Vector3.Cross(vector, value));
					float num3 = float.MaxValue;
					float num4 = float.MinValue;
					float num5 = float.MaxValue;
					float num6 = float.MinValue;
					float num7 = 0f;
					int num8 = 0;
					foreach (var item3 in MeshSelection.Flatten(MeshSelection.VerticesOfFaces(meshEditResult, faces)))
					{
						int item = item3.Part;
						int item2 = item3.Index;
						Vector3 vector3 = meshEditResult.Parts[item].Positions[item2];
						num3 = Math.Min(num3, Vector3.Dot(vector3, value));
						num4 = Math.Max(num4, Vector3.Dot(vector3, value));
						num5 = Math.Min(num5, Vector3.Dot(vector3, vector2));
						num6 = Math.Max(num6, Vector3.Dot(vector3, vector2));
						num7 += Vector3.Dot(vector3, vector);
						num8++;
					}
					if (num8 == 0 || num4 - num3 < 0.02f || num6 - num5 < 0.02f)
					{
						Error = Loc.T("The selected faces are too small to open.");
						return false;
					}
					Vector3 center = value * ((num3 + num4) / 2f) + vector2 * ((num5 + num6) / 2f) + vector * (num7 / (float)num8);
					return MeshEditDo(CutOp(center, value, vector2, vector, num4 - num3, num6 - num5, CutDepth, CutJambs));
				}
			}
		}
		return false;
	}

	public Vector2 MeshUvCenter(ImmutableArray<PartIndices> faces)
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult == null)
		{
			return Vector2.Zero;
		}
		Vector2 vector = default;
		int num = 0;
		foreach (var (index, index2) in MeshSelection.Flatten(MeshSelection.VerticesOfFaces(meshEditResult, faces)))
		{
			vector += meshEditResult.Parts[index].Uv0[index2];
			num++;
		}
		if (num <= 0)
		{
			return Vector2.Zero;
		}
		return vector / num;
	}

	public bool MeshUvProject(ImmutableArray<PartIndices> faces, Vector3? axis = null, Vector2? scale = null, Vector2 offset = default(Vector2), float degrees = 0f, int channel = 0)
	{
		EditableMesh meshEditResult = MeshEditResult;
		if (meshEditResult != null)
		{
			(Matrix4x4, Matrix4x4)? tuple = EditFrame();
			if (tuple.HasValue)
			{
				(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
				if (!faces.IsDefaultOrEmpty)
				{
					Vector3 vector;
					if (axis.HasValue)
					{
						Vector3 valueOrDefault2 = axis.GetValueOrDefault();
						vector = EditablePart.Unit(valueOrDefault2);
					}
					else
					{
						Vector3 zero = Vector3.Zero;
						foreach (var (num, num2) in MeshSelection.Flatten(faces))
						{
							if (num < meshEditResult.Parts.Count && num2 < meshEditResult.Parts[num].TriangleCount)
							{
								zero += meshEditResult.Parts[num].FaceCross(num2) * meshEditResult.Parts[num].WindingSign();
							}
						}
						vector = EditablePart.Unit(zero);
					}
					Vector3 value = Vector3.Cross(EditablePart.Unit(Vector3.TransformNormal(Vector3.UnitY, valueOrDefault.Item2)), vector);
					value = ((value.LengthSquared() < 1E-06f) ? EditablePart.Unit(Vector3.Cross(Vector3.UnitZ, vector)) : Vector3.Normalize(value));
					Vector3 vector2 = -Vector3.Normalize(Vector3.Cross(vector, value));
					if (degrees != 0f)
					{
						Quaternion rotation = Quaternion.CreateFromAxisAngle(vector, degrees * (float)Math.PI / 180f);
						value = Vector3.Transform(value, rotation);
						vector2 = Vector3.Transform(vector2, rotation);
					}
					int num3 = (from x in MeshSelection.Flatten(faces)
						select x.Part).FirstOrDefault();
					float value2 = ((num3 < meshEditResult.Parts.Count) ? meshEditResult.Parts[num3].TexelDensity() : 1f);
					return MeshEditDo(new UvProjectOp(faces, Vector3.Zero, value, vector2, scale ?? new Vector2(value2), offset, channel));
				}
			}
		}
		return false;
	}

	public void CancelMeshCut()
	{
		(Vector3, Vector3, Vector3, Vector3, Vector3)? meshCut = _meshCut;
		if (meshCut.HasValue)
		{
			_meshCut = null;
			MeshEditVersion++;
		}
	}

	internal static CutBoxOp CutOp(Vector3 center, Vector3 x, Vector3 y, Vector3 normal, float width, float height, float depth, bool jambs)
	{
		Quaternion rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, normal.X, normal.Y, normal.Z, 0f, 0f, 0f, 0f, 1f)));
		return new CutBoxOp(center, rotation, new Vector3(width / 2f, height / 2f, Math.Max(0.01f, depth / 2f)), jambs);
	}

	private void BuildMeshEditOverlay()
	{
		StudioSession studioSession = this;
		EditableMesh mesh = MeshEditResult;
		Matrix4x4 model;
		(EditableMesh, Matrix4x4)? meshWireKey;
		if (mesh != null)
		{
			(Matrix4x4, Matrix4x4)? tuple = EditFrame();
			if (tuple.HasValue)
			{
				model = tuple.GetValueOrDefault().Item1;
				meshWireKey = _meshWireKey;
				if (meshWireKey.HasValue)
				{
					(EditableMesh, Matrix4x4) valueOrDefault = meshWireKey.GetValueOrDefault();
					if (valueOrDefault.Item1 == mesh && !(valueOrDefault.Item2 != model))
					{
						goto IL_0254;
					}
				}
				_meshWire.Clear();
				HashSet<long> hashSet = new HashSet<long>(MixedKeys.Instance);
				int num = 150000;
				for (int i = 0; i < mesh.Parts.Count; i++)
				{
					if (num <= 0)
					{
						break;
					}
					EditablePart editablePart = mesh.Parts[i];
					for (int j = 0; j < editablePart.TriangleCount; j++)
					{
						if (num <= 0)
						{
							break;
						}
						for (int k = 0; k < 3; k++)
						{
							int num2 = editablePart.Indices[j * 3 + k];
							int num3 = editablePart.Indices[j * 3 + (k + 1) % 3];
							long item = ((long)i << 52) | ((long)Math.Min(num2, num3) << 26) | (uint)Math.Max(num2, num3);
							if (hashSet.Add(item))
							{
								_meshWire.Add(new DebugLine(W(editablePart.Positions[num2]), W(editablePart.Positions[num3]), MeshWire));
								num--;
							}
						}
					}
				}
				_meshWireKey = (mesh, model);
				_renderer.SetStaticXray(4, _meshWire, ++_xrayVersion, dimmed: false);
				goto IL_0254;
			}
		}
		meshWireKey = _meshWireKey;
		if (meshWireKey.HasValue)
		{
			_meshWireKey = null;
			_renderer.SetStaticXray(4, null, 0L);
		}
		(EditableMesh, Matrix4x4, ImmutableArray<PartIndices>)? meshFillKey = _meshFillKey;
		if (meshFillKey.HasValue)
		{
			_meshFillKey = null;
			_renderer.SetStaticFill(4, null, 0L);
		}
		return;
		IL_0254:
		ImmutableArray<PartIndices> immutableArray = ((MeshSelectMode == MeshSelectMode.Face) ? MeshSelected : ImmutableArray<PartIndices>.Empty);
		meshFillKey = _meshFillKey;
		if (meshFillKey.HasValue)
		{
			(EditableMesh, Matrix4x4, ImmutableArray<PartIndices>) valueOrDefault2 = meshFillKey.GetValueOrDefault();
			if (valueOrDefault2.Item1 == mesh && !(valueOrDefault2.Item2 != model) && !(valueOrDefault2.Item3 != immutableArray))
			{
				goto IL_0452;
			}
		}
		_meshFills.Clear();
		foreach (var (num4, num5) in MeshSelection.Flatten(immutableArray).Take(200000))
		{
			if (num4 < mesh.Parts.Count && num5 < mesh.Parts[num4].TriangleCount)
			{
				var (index, index2, index3) = mesh.Parts[num4].Triangle(num5);
				_meshFills.Add(new DebugTriangle(W(mesh.Parts[num4].Positions[index]), W(mesh.Parts[num4].Positions[index2]), W(mesh.Parts[num4].Positions[index3]), MeshSelectedFill));
			}
		}
		_meshFillKey = (mesh, model, immutableArray);
		_renderer.SetStaticFill(4, (_meshFills.Count > 0) ? _meshFills : null, ++_fillVersion);
		goto IL_0452;
		IL_0452:
		if (MeshSelectMode == MeshSelectMode.Face)
		{
			(int, int)? meshHover = MeshHover;
			if (meshHover.HasValue)
			{
				(int, int) valueOrDefault3 = meshHover.GetValueOrDefault();
				Face(valueOrDefault3.Item1, valueOrDefault3.Item2, MeshHoverFill);
			}
		}
		else
		{
			foreach (var (num6, num7) in MeshSelection.Flatten(MeshSelected).Take(20000))
			{
				if (num6 < mesh.Parts.Count && num7 < mesh.Parts[num6].VertexCount)
				{
					Cross(mesh.Parts[num6].Positions[num7], MeshSelectedVertex);
				}
			}
			(int, int)? meshHover = MeshHover;
			if (meshHover.HasValue)
			{
				(int, int) valueOrDefault4 = meshHover.GetValueOrDefault();
				if (valueOrDefault4.Item1 < mesh.Parts.Count && valueOrDefault4.Item2 < mesh.Parts[valueOrDefault4.Item1].VertexCount)
				{
					Cross(mesh.Parts[valueOrDefault4.Item1].Positions[valueOrDefault4.Item2], MeshVertexColor);
				}
			}
		}
		(Vector3, Vector3, Vector3, Vector3, Vector3)? meshCut = _meshCut;
		if (!meshCut.HasValue)
		{
			return;
		}
		(Vector3 A, Vector3 B, Vector3 Normal, Vector3 X, Vector3 Y) cut = meshCut.GetValueOrDefault();
		float num8 = 0f;
		float num9 = Vector3.Dot(cut.B - cut.A, cut.X);
		float num10 = 0f;
		float num11 = Vector3.Dot(cut.B - cut.A, cut.Y);
		float num12 = CutDepth / 2f;
		float[] array = new float[3]
		{
			0f - num12,
			0f,
			num12
		};
		foreach (float num13 in array)
		{
			Vector4 vector;
			if (num13 != 0f)
			{
				Vector4 meshCutColor = MeshCutColor;
				meshCutColor.W = 0.45f;
				vector = meshCutColor;
			}
			else
			{
				vector = MeshCutColor;
			}
			Vector4 color = vector;
			_renderer.OverlayLines.Add(new DebugLine(P(num8, num10, num13), P(num9, num10, num13), color));
			_renderer.OverlayLines.Add(new DebugLine(P(num9, num10, num13), P(num9, num11, num13), color));
			_renderer.OverlayLines.Add(new DebugLine(P(num9, num11, num13), P(num8, num11, num13), color));
			_renderer.OverlayLines.Add(new DebugLine(P(num8, num11, num13), P(num8, num10, num13), color));
		}
		(float, float)[] array2 = new (float, float)[4]
		{
			(num8, num10),
			(num9, num10),
			(num9, num11),
			(num8, num11)
		};
		for (int l = 0; l < array2.Length; l++)
		{
			(float, float) tuple5 = array2[l];
			float item2 = tuple5.Item1;
			float item3 = tuple5.Item2;
			List<DebugLine> overlayLines = _renderer.OverlayLines;
			Vector3 a = P(item2, item3, 0f - num12);
			Vector3 b = P(item2, item3, num12);
			Vector4 meshCutColor = MeshCutColor;
			meshCutColor.W = 0.45f;
			overlayLines.Add(new DebugLine(a, b, meshCutColor));
		}
		void Cross(Vector3 local, Vector4 color2)
		{
			Vector3 vector2 = W(local);
			float num14 = Size(vector2);
			_renderer.OverlayLines.Add(new DebugLine(vector2 - Vector3.UnitX * num14, vector2 + Vector3.UnitX * num14, color2));
			_renderer.OverlayLines.Add(new DebugLine(vector2 - Vector3.UnitY * num14, vector2 + Vector3.UnitY * num14, color2));
			_renderer.OverlayLines.Add(new DebugLine(vector2 - Vector3.UnitZ * num14, vector2 + Vector3.UnitZ * num14, color2));
		}
		void Face(int p, int f, Vector4 color2)
		{
			if (p < mesh.Parts.Count && f < mesh.Parts[p].TriangleCount)
			{
				var (index4, index5, index6) = mesh.Parts[p].Triangle(f);
				_renderer.OverlayFills.Add(new DebugTriangle(W(mesh.Parts[p].Positions[index4]), W(mesh.Parts[p].Positions[index5]), W(mesh.Parts[p].Positions[index6]), color2));
			}
		}
		Vector3 P(float x, float y, float z)
		{
			return W(cut.A + cut.X * x + cut.Y * y + cut.Normal * z);
		}
		float Size(Vector3 view)
		{
			return Math.Max(0.01f, Vector3.Distance(view, Camera.Eye) * 0.006f);
		}
		Vector3 W(Vector3 local)
		{
			return Vector3.Transform(local, model);
		}
	}

	public bool SetSelectedNodeReference(string reference)
	{
		ScenePlacement selected = Selected;
		if ((object)selected == null)
		{
			return false;
		}
		bool flag = Apply(() =>
		{
			Document.SetNodeReference(selected.Id, reference);
		});
		if (flag)
		{
			ElementVersion++;
		}
		return flag;
	}

	public string? PlaceNifHelper(NifPlacementHelper helper, PlacementTransform transform)
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			Error = Loc.T("Choose a game installation first.");
			return null;
		}
		string id = null;
		if (!Apply(() =>
		{
			NifPlacementBundle bundle = helper.Place(Document.Project.Id, transform, Resolve);
			IReadOnlyList<string> source = Document.Import("Place NIF helper", helper.Name, bundle.Objects, bundle.Elements, bundle.Collisions, Array.Empty<PlacementEdit>(), new Dictionary<string, ImmutableArray<string>>(), new HashSet<string>());
			SelectMany(source.Where((string x) => x != bundle.InteractionId).Append(bundle.InteractionId), recordHistory: false);
			id = bundle.InteractionId;
		}))
		{
			return null;
		}
		ElementVersion++;
		Status = Loc.T("NIF helper placed. Move or rotate the selected group together to keep the props aligned.");
		return id;
		ulong Resolve(string path)
		{
			ulong num = CustomMeshInfo.Fnv1a64(path);
			if ((object)index.Find(num) == null)
			{
				throw new InvalidDataException("NIF helper resource is missing from the game: " + path);
			}
			return num;
		}
	}

	public IReadOnlyList<string> ImportNif(string json)
	{
		IReadOnlyList<string> created = Array.Empty<string>();
		if (Apply(() =>
		{
			AuthoredElement[] source = NifProjectFormat.Import(json);
			Dictionary<string, string> references = (from id in Document.Project.Changes.Added.Keys.Concat(Document.Project.Changes.Elements.Keys)
				select (id: id, reference: NodeReferences.Of(Document.Project, id)) into x
				where x.reference.Length > 0
				select x).ToDictionary(((string id, string reference) x) => x.reference, ((string id, string reference) x) => x.id);
			source = source.Select((AuthoredElement e) =>
			{
				NifInteraction interaction = e.Properties.Interaction;
				JsonObject jsonObject = interaction.Settings();
				ImmutableDictionary<string, string> immutableDictionary = interaction.ObjectLinks;
				foreach (NifField item in NifCatalog.Get(interaction.Type).Fields.Where((NifField f) => f.Kind == "reference"))
				{
					if (references.TryGetValue(jsonObject[item.Key]?.GetValue<string>() ?? "", out var value))
					{
						immutableDictionary = immutableDictionary.SetItem(item.Key, value);
					}
				}
				return e with
				{
					Properties = e.Properties with
					{
						Interaction = interaction with
						{
							ObjectLinks = immutableDictionary
						}
					}
				};
			}).ToArray();
			created = Document.Import("Import NIF interactions", "NIF interactions", Array.Empty<AuthoredPlacement>(), source, Array.Empty<AuthoredCollision>(), Array.Empty<PlacementEdit>(), new Dictionary<string, ImmutableArray<string>>(), new HashSet<string>());
			SelectMany(created, recordHistory: false);
		}))
		{
			ElementVersion++;
		}
		return created;
	}

	private NavBlock? NavBlockAt(NavAgent agent, int x, int y)
	{
		if (_navBlocks.TryGetValue((agent, x, y), out NavBlock value))
		{
			return value;
		}
		GameArchiveIndex index = Index;
		if (index == null || !_navPending.TryAdd((agent, x, y), 0))
		{
			return null;
		}
		Task.Run(() =>
		{
			NavBlock value2;
			try
			{
				value2 = GameNavigation.Read(index, agent, x, y);
			}
			catch (Exception ex) when (!(ex is OutOfMemoryException))
			{
				value2 = new NavBlock(agent, x, y, ImmutableArray<NavBlockPart>.Empty);
				NavigationErrors.Enqueue(GameNavigation.ResourcePath(agent, x, y) + ": " + ex.Message);
			}
			_navBlocks[(agent, x, y)] = value2;
			_navPending.TryRemove((agent, x, y), out var _);
			Interlocked.Increment(ref _navVersion);
		});
		return null;
	}

	private void ResetNavigation()
	{
		_navBlocks.Clear();
		_navigationKey = default;
		_navShown = Array.Empty<NavShown>();
		Interlocked.Increment(ref _navVersion);
		ResetNavigationProject();
	}

	private void ResetNavigationProject()
	{
		_navUnchanged.Clear();
		_navForced.Clear();
		SelectedNavZoneId = null;
		_navZonePreview = null;
		_hoverNavZone = null;
		_navChecked = (Revision: -1L, Loaded: -1, Forced: -1);
		NavigationError = null;
		NavZoneVersion++;
	}

	private static NavTile Decoded(NavTileData data)
	{
		return NavDecoded.GetValue(data, (NavTileData d) => d.Read());
	}

	public static Vector4 NavAreaColor(NavArea area)
	{
		return area switch
		{
			NavArea.Regular => new Vector4(0.3f, 0.58f, 1f, 1f), 
			NavArea.Road => new Vector4(0.66f, 0.68f, 0.74f, 1f), 
			NavArea.Pavement => new Vector4(1f, 0.78f, 0.3f, 1f), 
			NavArea.Terrain => new Vector4(0.45f, 0.8f, 0.38f, 1f), 
			NavArea.Stairs => new Vector4(0.95f, 0.45f, 0.9f, 1f), 
			NavArea.Crouchable => new Vector4(0.3f, 0.9f, 0.9f, 1f), 
			NavArea.Drones => new Vector4(0.95f, 0.95f, 1f, 1f), 
			NavArea.Door => new Vector4(1f, 0.55f, 0.2f, 1f), 
			NavArea.Ladder => new Vector4(0.7f, 0.5f, 1f, 1f), 
			NavArea.Jump => new Vector4(1f, 0.92f, 0.3f, 1f), 
			NavArea.Elevator => new Vector4(0.3f, 1f, 0.8f, 1f), 
			_ => new Vector4(1f, 0.35f, 0.35f, 1f), 
		};
	}

	public static string NavAreaName(NavArea area)
	{
		return area switch
		{
			NavArea.Regular => Loc.T("Regular ground"), 
			NavArea.Road => Loc.T("Road"), 
			NavArea.Pavement => Loc.T("Pavement"), 
			NavArea.Terrain => Loc.T("Terrain"), 
			NavArea.Stairs => Loc.T("Stairs"), 
			NavArea.Crouchable => Loc.T("Crouching only"), 
			NavArea.Drones => Loc.T("Drones"), 
			NavArea.Door => Loc.T("Door"), 
			NavArea.Ladder => Loc.T("Ladder"), 
			NavArea.Jump => Loc.T("Jump"), 
			NavArea.Elevator => Loc.T("Elevator"), 
			NavArea.Exploration => Loc.T("Exploration"), 
			_ => Loc.T("Not walkable"), 
		};
	}

	public static Vector4 NavZoneColor(NavZoneKind kind)
	{
		return kind switch
		{
			NavZoneKind.Rebuild => new Vector4(0.35f, 1f, 0.55f, 1f), 
			NavZoneKind.Block => new Vector4(1f, 0.35f, 0.3f, 1f), 
			NavZoneKind.Walkable => new Vector4(0.35f, 0.7f, 1f, 1f), 
			_ => new Vector4(1f, 0.85f, 0.3f, 1f), 
		};
	}

	private static NavTileShape Shape(NavTile tile)
	{
		return NavShapes.GetValue(tile, (NavTile t) =>
		{
			Vector3 vector = new Vector3(0f, 0f, 0.12f);
			Vector3[] array = new Vector3[t.Vertices.Length];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = Coordinates.GameToView(t.Vertices[i] + vector);
			}
			List<DebugTriangle> list = new List<DebugTriangle>(t.GroundCount);
			List<DebugLine> list2 = new List<DebugLine>();
			List<DebugLine> list3 = new List<DebugLine>();
			List<DebugLine> list4 = new List<DebugLine>();
			for (int j = 0; j < t.GroundCount; j++)
			{
				NavPoly navPoly = t.Polys[j];
				Vector4 vector2 = NavAreaColor(navPoly.Area);
				if (navPoly.Kind == NavPolyKind.Restricted)
				{
					vector2 = new Vector4(vector2.X * 0.72f, vector2.Y * 0.72f, vector2.Z * 0.72f, 1f);
				}
				list.Add(new DebugTriangle(array[navPoly.A], array[navPoly.B], array[navPoly.C], Shaded(vector2, t.Vertices[navPoly.A], t.Vertices[navPoly.B], t.Vertices[navPoly.C], 0.34f)));
				for (int k = 0; k < 3; k++)
				{
					int num = navPoly.Neighbour(k);
					Vector3 a = array[navPoly.Vertex(k)];
					Vector3 b = array[navPoly.Vertex((k + 1) % 3)];
					if (num == 0)
					{
						list2.Add(new DebugLine(a, b, new Vector4(1f, 1f, 1f, 0.95f)));
					}
					else if (num >= 32768 || num - 1 > j)
					{
						Vector4 color = vector2;
						color.W = ((num >= 32768) ? 0.5f : 0.3f);
						list3.Add(new DebugLine(a, b, color));
					}
				}
			}
			for (int l = 0; l < t.Links.Length; l++)
			{
				NavOffMeshLink navOffMeshLink = t.Links[l];
				Vector4 vector3 = NavAreaColor(t.Polys[t.FirstLinkPoly + l].Area);
				Vector3 vector4 = Coordinates.GameToView(navOffMeshLink.Start + vector);
				Vector3 vector5 = Coordinates.GameToView(navOffMeshLink.End + vector);
				Vector3 vector6 = new Vector3(0f, 0.35f, 0f);
				list4.Add(new DebugLine(vector4, vector5, vector3));
				list4.Add(new DebugLine(vector4, vector4 + vector6, vector3));
				list4.Add(new DebugLine(vector5, vector5 + vector6, vector3));
				Vector3 a2 = vector4 + vector6;
				Vector3 b2 = vector5 + vector6;
				Vector4 color = vector3;
				color.W = 0.5f;
				list4.Add(new DebugLine(a2, b2, color));
			}
			return new NavTileShape(list.ToArray(), list2.ToArray(), list3.ToArray(), list4.ToArray(), t.GroundCount);
		});
	}

	private List<NavShown> NavigationTilesAround(Vector3 eye, float range, NavAgent agent)
	{
		List<NavShown> list = new List<NavShown>();
		ImmutableDictionary<string, NavTileData> navTiles = Document.NavTiles;
		(int X, int Y) tuple = NavTile.At(eye.X - range, eye.Y - range);
		int item = tuple.X;
		int item2 = tuple.Y;
		(int X, int Y) tuple2 = NavTile.At(eye.X + range, eye.Y + range);
		int item3 = tuple2.X;
		int item4 = tuple2.Y;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		for (int i = NavTile.Block(item2); i <= NavTile.Block(item4); i++)
		{
			for (int j = NavTile.Block(item); j <= NavTile.Block(item3); j++)
			{
				NavBlock navBlock = NavBlockAt(agent, j, i);
				if ((object)navBlock == null)
				{
					continue;
				}
				foreach (NavBlockTile tile in navBlock.Tiles)
				{
					if (tile.Key.X >= item && tile.Key.X <= item3 && tile.Key.Y >= item2 && tile.Key.Y <= item4)
					{
						string text = tile.Key.ToString();
						hashSet.Add(text);
						if (navTiles.TryGetValue(text, out var value))
						{
							list.Add(new NavShown(tile.Key, Decoded(value), Changed: true));
						}
						else
						{
							list.Add(new NavShown(tile.Key, tile.Tile, Changed: false));
						}
					}
				}
			}
		}
		foreach (var (text3, data) in navTiles)
		{
			if (!hashSet.Contains(text3))
			{
				NavTileKey key = NavTileKey.Parse(text3);
				if (key.Agent == agent && key.X >= item && key.X <= item3 && key.Y >= item2 && key.Y <= item4)
				{
					list.Add(new NavShown(key, Decoded(data), Changed: true));
				}
			}
		}
		return list;
	}

	private void BuildNavigationOverlay()
	{
		bool flag = ShowNavigation || Layer == EditLayer.Navigation;
		(int, int, long, int, float, NavAgent, bool, long) navigationKey;
		if (!flag)
		{
			if (!_navigationDrawn)
			{
				navigationKey = _navigationKey;
				if (navigationKey.Item1 == 0 && navigationKey.Item2 == 0 && navigationKey.Item3 == 0L && navigationKey.Item4 == 0 && navigationKey.Item5 == 0f && navigationKey.Item6 == NavAgent.Human && !navigationKey.Item7 && navigationKey.Item8 == 0L)
				{
					return;
				}
			}
			_navigationDrawn = false;
			_navigationKey = default;
			_navShown = Array.Empty<NavShown>();
			_renderer.SetStaticXray(3, null, 0L);
			_renderer.SetStaticFill(3, null, 0L);
			NavigationStats = default;
			return;
		}
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		(int, int, long, int, float, NavAgent, bool, long) tuple = ((int)MathF.Floor(eye.X / 8f), (int)MathF.Floor(eye.Y / 8f), Document.Revision, Volatile.Read(in _navVersion), NavigationRange, NavigationAgent, flag, NavigationDisplayVersion);
		Task<(List<DebugLine>, List<DebugTriangle>)> navigationBuild = _navigationBuild;
		if (navigationBuild != null && navigationBuild.IsCompleted)
		{
			_navigationBuild = null;
			if (navigationBuild.IsCompletedSuccessfully)
			{
				(List<DebugLine>, List<DebugTriangle>) result = navigationBuild.Result;
				_navigationLines = result.Item1;
				_navigationFills = result.Item2;
				_navigationKey = _navigationBuildKey;
				_navShown = _navBuilding;
				_renderer.SetStaticXray(3, _navigationLines, ++_xrayVersion, NavigationXray);
				_renderer.SetStaticFill(3, _navigationFills, ++_fillVersion);
				_navigationDrawn = true;
				NavigationStats = (Tiles: _navShown.Length, Triangles: _navShown.Sum((NavShown s) => s.Tile.GroundCount), Changed: _navShown.Count((NavShown s) => s.Changed));
			}
		}
		(int, int, long, int, float, NavAgent, bool, long) tuple2 = tuple;
		navigationKey = _navigationKey;
		if ((tuple2.Item1 != navigationKey.Item1 || tuple2.Item2 != navigationKey.Item2 || tuple2.Item3 != navigationKey.Item3 || tuple2.Item4 != navigationKey.Item4 || tuple2.Item5 != navigationKey.Item5 || tuple2.Item6 != navigationKey.Item6 || tuple2.Item7 != navigationKey.Item7 || tuple2.Item8 != navigationKey.Item8) && _navigationBuild == null)
		{
			NavShown[] tiles = NavigationTilesAround(eye, NavigationRange, NavigationAgent).ToArray();
			bool triangles = ShowNavigationTriangles;
			float range = NavigationRange;
			_navigationBuildKey = tuple;
			_navBuilding = tiles;
			_navigationBuild = Task.Run(() => NavigationGeometry(tiles, eye, range, triangles));
		}
		DrawNavZones(eye);
	}

	private static (List<DebugLine> Lines, List<DebugTriangle> Fills) NavigationGeometry(NavShown[] tiles, Vector3 eye, float range, bool triangles)
	{
		List<DebugLine> list = new List<DebugLine>();
		List<DebugTriangle> list2 = new List<DebugTriangle>();
		foreach (NavShown item in tiles.OrderBy((NavShown t) => Vector2.DistanceSquared(new Vector2(eye.X, eye.Y), new Vector2(t.Tile.Minimum.X + 16.2f, t.Tile.Minimum.Y + 16.2f))))
		{
			NavTile tile = item.Tile;
			float num = MathF.Max(MathF.Max(tile.Minimum.X - eye.X, eye.X - tile.Maximum.X), 0f);
			float num2 = MathF.Max(MathF.Max(tile.Minimum.Y - eye.Y, eye.Y - tile.Maximum.Y), 0f);
			if (num * num + num2 * num2 > range * range)
			{
				continue;
			}
			NavTileShape navTileShape = Shape(tile);
			list2.AddRange(navTileShape.Fills);
			if (list.Count + navTileShape.Outline.Length < 400000)
			{
				list.AddRange(navTileShape.Outline);
			}
			list.AddRange(navTileShape.Links);
			if (triangles && list.Count + navTileShape.Inner.Length < 300000)
			{
				list.AddRange(navTileShape.Inner);
			}
			if (item.Changed)
			{
				float z = ((tile.Vertices.Length != 0) ? (tile.Vertices.Average((Vector3 v) => v.Z) + 0.12f) : eye.Z);
				Vector3[] array = new Vector3[4]
				{
					new Vector3(tile.Minimum.X, tile.Minimum.Y, z),
					new Vector3(tile.Maximum.X, tile.Minimum.Y, z),
					new Vector3(tile.Maximum.X, tile.Maximum.Y, z),
					new Vector3(tile.Minimum.X, tile.Maximum.Y, z)
				};
				for (int num3 = 0; num3 < 4; num3++)
				{
					list.Add(new DebugLine(Coordinates.GameToView(array[num3]), Coordinates.GameToView(array[(num3 + 1) % 4]), new Vector4(1f, 0.6f, 0.15f, 0.9f)));
				}
			}
		}
		return (Lines: list, Fills: list2);
	}

	public void SelectNavZone(string? id)
	{
		if (id != null && !Document.NavZones.ContainsKey(id))
		{
			id = null;
		}
		if (!(SelectedNavZoneId == id))
		{
			SelectedNavZoneId = id;
			_navZonePreview = null;
			NavZoneVersion++;
		}
	}

	private static Vector3[] ZoneCorners(NavZone zone)
	{
		Vector3[] array = new Vector3[8];
		for (int i = 0; i < 8; i++)
		{
			array[i] = zone.ToWorld(new Vector3(((i & 1) == 0) ? ((0f - zone.Size.X) / 2f) : (zone.Size.X / 2f), ((i & 2) == 0) ? ((0f - zone.Size.Y) / 2f) : (zone.Size.Y / 2f), ((i & 4) == 0) ? ((0f - zone.Size.Z) / 2f) : (zone.Size.Z / 2f)));
		}
		return array;
	}

	private void DrawNavZones(Vector3 eye)
	{
		string selectedNavZoneId = SelectedNavZoneId;
		if (selectedNavZoneId != null && !Document.NavZones.ContainsKey(selectedNavZoneId))
		{
			SelectNavZone(null);
		}
		float num = (NavigationRange + 200f) * (NavigationRange + 200f);
		foreach (NavZone value in Document.NavZones.Values)
		{
			NavZone navZonePreview = _navZonePreview;
			NavZone navZone = (((object)navZonePreview != null && navZonePreview.Id == value.Id) ? navZonePreview : value);
			if (Vector3.DistanceSquared(navZone.Position, eye) > num)
			{
				continue;
			}
			bool flag = navZone.Id == SelectedNavZoneId;
			bool flag2 = navZone.Id == _hoverNavZone;
			Vector4 vector = NavZoneColor(navZone.Kind);
			Vector3[] array = ZoneCorners(navZone);
			Vector3[] array2 = array.Select(Coordinates.GameToView).ToArray();
			Vector4 color;
			if (flag)
			{
				color = SelectedCollision;
			}
			else
			{
				color = (flag2 ? HoverOutline : vector);
			}
			List<DebugLine> list = ((flag | flag2) ? _renderer.OverlayLines : _renderer.XrayLines);
			for (int i = 0; i + 1 < BoxEdges.Length; i += 2)
			{
				list.Add(new DebugLine(array2[BoxEdges[i]], array2[BoxEdges[i + 1]], color));
			}
			if (!navZone.Contains(eye))
			{
				float alpha;
				if (flag)
				{
					alpha = 0.22f;
				}
				else
				{
					alpha = (flag2 ? 0.18f : 0.1f);
				}
				for (int j = 0; j + 2 < BoxFaces.Length; j += 3)
				{
					_renderer.OverlayFills.Add(new DebugTriangle(array2[BoxFaces[j]], array2[BoxFaces[j + 1]], array2[BoxFaces[j + 2]], Shaded(vector, array[BoxFaces[j]], array[BoxFaces[j + 1]], array[BoxFaces[j + 2]], alpha)));
				}
			}
		}
	}

	public string? PickNavZone(Vector2 pixel, Vector2 viewport)
	{
		(Vector3, Vector3)? tuple = GameRay(pixel, viewport);
		if (tuple.HasValue)
		{
			(Vector3, Vector3) valueOrDefault = tuple.GetValueOrDefault();
			Vector3 item = valueOrDefault.Item1;
			Vector3 item2 = valueOrDefault.Item2;
			string result = null;
			float num = float.PositiveInfinity;
			{
				foreach (NavZone value in Document.NavZones.Values)
				{
					Vector3 vector = value.ToLocal(item);
					Vector3 d = value.ToLocal(item + item2) - vector;
					float? num2 = RayBox(vector, d, value.Size / 2f);
					if (num2.HasValue)
					{
						float valueOrDefault2 = num2.GetValueOrDefault();
						if (valueOrDefault2 < num)
						{
							num = valueOrDefault2;
							result = value.Id;
						}
					}
				}
				return result;
			}
		}
		return null;
	}

	private void UpdateNavigationHover(Vector2? pixel, Vector2 viewport)
	{
		_hoverNavZone = null;
		HoverLabel = null;
		if (!pixel.HasValue)
		{
			return;
		}
		Vector2 valueOrDefault = pixel.GetValueOrDefault();
		(Vector3, Vector3)? tuple = GameRay(valueOrDefault, viewport);
		if (!tuple.HasValue)
		{
			return;
		}
		(Vector3, Vector3) valueOrDefault2 = tuple.GetValueOrDefault();
		Vector3 item = valueOrDefault2.Item1;
		Vector3 item2 = valueOrDefault2.Item2;
		string text = PickNavZone(valueOrDefault, viewport);
		if (text != null && Document.NavZones.TryGetValue(text, out NavZone value))
		{
			_hoverNavZone = text;
			HoverLabel = value.Name + " · " + NavZoneKindName(value.Kind);
			return;
		}
		(NavTileKey, NavArea, Vector3, bool)? tuple2 = NavigationHit(item, item2);
		if (tuple2.HasValue)
		{
			(NavTileKey, NavArea, Vector3, bool) valueOrDefault3 = tuple2.GetValueOrDefault();
			HoverLabel = Loc.F("{0} · {1} · tile {2}; {3}{4}", NavAreaName(valueOrDefault3.Item2), (NavigationAgent == NavAgent.Vehicle) ? Loc.T("vehicles") : Loc.T("people"), valueOrDefault3.Item1.X, valueOrDefault3.Item1.Y, valueOrDefault3.Item4 ? Loc.T(" · changed by the project") : "");
		}
	}

	public static string NavZoneKindName(NavZoneKind kind)
	{
		return kind switch
		{
			NavZoneKind.Rebuild => Loc.T("Rebuild from collision"), 
			NavZoneKind.Block => Loc.T("No navigation"), 
			NavZoneKind.Walkable => Loc.T("Walkable floor"), 
			_ => Loc.T("Kind of ground"), 
		};
	}

	public (NavTileKey Key, NavArea Area, Vector3 Point, bool Changed)? NavigationHit(Vector3 origin, Vector3 direction)
	{
		(NavTileKey, NavArea, Vector3, bool)? result = null;
		float num = float.PositiveInfinity;
		NavShown[] navShown = _navShown;
		foreach (NavShown navShown2 in navShown)
		{
			NavTile tile = navShown2.Tile;
			if (!RayBox(origin - (tile.Minimum + tile.Maximum) / 2f, direction, (tile.Maximum - tile.Minimum) / 2f + new Vector3(0.5f)).HasValue && !Inside(origin, tile))
			{
				continue;
			}
			for (int j = 0; j < tile.GroundCount; j++)
			{
				NavPoly navPoly = tile.Polys[j];
				Vector3 vector = tile.Vertices[navPoly.A];
				Vector3 vector2 = tile.Vertices[navPoly.B] - vector;
				Vector3 vector3 = tile.Vertices[navPoly.C] - vector;
				Vector3 vector4 = Vector3.Cross(direction, vector3);
				float num2 = Vector3.Dot(vector2, vector4);
				if (MathF.Abs(num2) < 1E-09f)
				{
					continue;
				}
				Vector3 vector5 = origin - vector;
				float num3 = Vector3.Dot(vector5, vector4) / num2;
				if (num3 < 0f || num3 > 1f)
				{
					continue;
				}
				Vector3 vector6 = Vector3.Cross(vector5, vector2);
				float num4 = Vector3.Dot(direction, vector6) / num2;
				if (!(num4 < 0f) && !(num3 + num4 > 1f))
				{
					float num5 = Vector3.Dot(vector3, vector6) / num2;
					if (num5 > 0f && num5 < num)
					{
						num = num5;
						result = (navShown2.Key, navPoly.Area, origin + direction * num5, navShown2.Changed);
					}
				}
			}
		}
		return result;
		static bool Inside(Vector3 p, NavTile navTile)
		{
			if (p.X >= navTile.Minimum.X && p.X <= navTile.Maximum.X && p.Y >= navTile.Minimum.Y)
			{
				return p.Y <= navTile.Maximum.Y;
			}
			return false;
		}
	}

	public string? AddNavZoneAt(NavZoneKind kind, Vector3 gamePosition)
	{
		NavZone zone = NewNavZoneAt(kind, gamePosition);
		string id = null;
		if (Apply(() =>
		{
			id = Document.AddNavZone(zone);
		}))
		{
			SelectNavZone(id);
			Status = Loc.F("{0} added: move, turn and resize the box with the gizmo (2 / 3 / 4); the navigation follows.", zone.Name);
		}
		return id;
	}

	public NavZone NewNavZoneAt(NavZoneKind kind, Vector3 gamePosition)
	{
		Vector3 size = kind switch
		{
			NavZoneKind.Rebuild => new Vector3(12f, 12f, 6f), 
			NavZoneKind.Block => new Vector3(4f, 4f, 3f), 
			NavZoneKind.Walkable => new Vector3(4f, 4f, 2.4f), 
			_ => new Vector3(6f, 6f, 3f), 
		};
		float num = ((kind == NavZoneKind.Walkable) ? 0f : 0.9f);
		string text = kind switch
		{
			NavZoneKind.Rebuild => Loc.T("Rebuilt navigation"), 
			NavZoneKind.Block => Loc.T("Blocked navigation"), 
			NavZoneKind.Walkable => Loc.T("Walkable floor"), 
			_ => Loc.T("Kind of ground"), 
		};
		HashSet<string> hashSet = Document.NavZones.Values.Select((NavZone z) => z.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		string text2 = text;
		int num2 = 2;
		while (hashSet.Contains(text2))
		{
			text2 = $"{text} {num2}";
			num2++;
		}
		return new NavZone(NavZone.NewId(), text2, kind, gamePosition + new Vector3(0f, 0f, size.Z / 2f - num), size, 0f)
		{
			Area = ((kind == NavZoneKind.Area) ? NavArea.Pavement : NavArea.Regular)
		};
	}

	public string? AddNavZone(NavZone zone)
	{
		string id = null;
		if (Apply(() =>
		{
			id = Document.AddNavZone(zone);
		}))
		{
			SelectNavZone(id);
		}
		return id;
	}

	public bool UpdateNavZone(NavZone zone, string? name = null)
	{
		if (name == null)
		{
			name = Loc.T("Edit navigation zone");
		}
		try
		{
			zone = zone.Validated();
		}
		catch (InvalidDataException ex)
		{
			Error = ex.Message;
			return false;
		}
		bool flag = Apply(() =>
		{
			Document.UpdateNavZone(zone, name);
		});
		if (flag)
		{
			NavZoneVersion++;
		}
		return flag;
	}

	public bool DeleteNavZones(IEnumerable<string> ids)
	{
		string[] list = ids.Where(Document.NavZones.ContainsKey).ToArray();
		if (list.Length == 0)
		{
			return false;
		}
		bool flag = Apply(() =>
		{
			Document.RemoveNavZones(list, (list.Length == 1) ? Loc.T("Delete navigation zone") : Loc.T("Delete navigation zones"));
		});
		if (flag)
		{
			string selectedNavZoneId = SelectedNavZoneId;
			if (selectedNavZoneId != null && list.Contains(selectedNavZoneId))
			{
				SelectNavZone(null);
			}
			NavZoneVersion++;
			Status = Loc.T("Navigation zone deleted: the game's navigation is back where nothing else changes it.");
		}
		return flag;
	}

	public void FrameNavZone(string id)
	{
		if (Document.NavZones.TryGetValue(id, out NavZone value))
		{
			Camera.Frame(Bounds3.From(ZoneCorners(value).Select(Coordinates.GameToView)));
			_nextPlan = 0.0;
		}
	}

	public int AddNavZonesForChanges()
	{
		ChangeSet changes = Document.Project.Changes;
		List<(Vector3 Low, Vector3 High)> boxes = new List<(Vector3, Vector3)>();
		foreach (AuthoredCollision value3 in changes.Collisions.Values)
		{
			Around(value3.Transform, value3.Shapes, value3.CookedSector);
		}
		foreach (var (id, placementEdit2) in changes.Modified)
		{
			if (!NodeFamilies.IsCollision(placementEdit2.Source.NodeType))
			{
				continue;
			}
			ScenePlacement scenePlacement = Document.TryGetObject(id);
			if ((object)scenePlacement == null)
			{
				continue;
			}
			SourcePlacement original = scenePlacement.Original;
			if ((object)original == null)
			{
				continue;
			}
			CollisionActorRecord collision = original.Collision;
			if ((object)collision == null)
			{
				continue;
			}
			Around(original.Transform, collision.Shapes, collision.CookedSector);
			if (!placementEdit2.Deleted)
			{
				PlacementTransform? transform = placementEdit2.Transform;
				if (transform.HasValue)
				{
					PlacementTransform valueOrDefault = transform.GetValueOrDefault();
					Around(valueOrDefault, collision.Shapes, collision.CookedSector);
				}
			}
		}
		foreach (RoadMeshes value4 in _roadMeshes.Values)
		{
			if (!value4.Road.IsCable)
			{
				(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>)[] segments = value4.Segments;
				for (int i = 0; i < segments.Length; i++)
				{
					(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>) tuple = segments[i];
					MeshAsset item = tuple.Item2;
					Vector3 item2 = tuple.Item3;
					ImmutableArray<Matrix4x4> item3 = tuple.Item4;
					Around(PlacementTransform.Identity with
					{
						Position = item2
					}, RoadShapes(item, item3), 0uL);
				}
			}
		}
		foreach (TerrainCellData value5 in changes.Terrain.Values)
		{
			TerrainCellEdit terrainCellEdit;
			try
			{
				terrainCellEdit = value5.Read();
			}
			catch (Exception ex) when ((ex is FormatException || ex is InvalidDataException || ex is EndOfStreamException) ? true : false)
			{
				continue;
			}
			Vector2 minimum = terrainCellEdit.Cell.Minimum;
			Vector3 low = new Vector3(float.MaxValue);
			Vector3 high = new Vector3(float.MinValue);
			float[] height = terrainCellEdit.Height;
			if (height != null)
			{
				for (int j = 0; j < 257; j++)
				{
					for (int k = 0; k < 257; k++)
					{
						if (MathF.Abs(height[TerrainBase.Index(k, j)]) > 0.05f)
						{
							Sample(minimum.X + (float)k * 0.5f, minimum.Y + (float)j * 0.5f);
						}
					}
				}
			}
			bool[] holes = terrainCellEdit.Holes;
			if (holes != null)
			{
				for (int l = 0; l < 128; l++)
				{
					for (int m = 0; m < 128; m++)
					{
						if (holes[l * 128 + m])
						{
							Sample(minimum.X + (float)m, minimum.Y + (float)l);
							Sample(minimum.X + (float)m + 1f, minimum.Y + (float)l + 1f);
						}
					}
				}
			}
			if (low.X <= high.X)
			{
				boxes.Add((low, high));
			}
			void Sample(float x, float y)
			{
				float z = Terrain?.HeightAt(new Vector2(x, y)) ?? Coordinates.ViewToGame(Camera.Eye).Z;
				low = Vector3.Min(low, new Vector3(x, y, z));
				high = Vector3.Max(high, new Vector3(x, y, z));
			}
		}
		for (int n = 0; n < boxes.Count; n++)
		{
			boxes[n] = (boxes[n].Low - new Vector3(2.5f, 2.5f, 1.2f), boxes[n].High + new Vector3(2.5f, 2.5f, 2.5f));
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			for (int num = 0; num < boxes.Count; num++)
			{
				if (flag)
				{
					break;
				}
				for (int num2 = num + 1; num2 < boxes.Count; num2++)
				{
					(Vector3 Low, Vector3 High) tuple2 = boxes[num];
					(Vector3, Vector3) tuple3 = boxes[num2];
					(Vector3, Vector3) tuple4 = tuple2;
					if (!(tuple4.Item1.X > tuple3.Item2.X) && !(tuple3.Item1.X > tuple4.Item2.X) && !(tuple4.Item1.Y > tuple3.Item2.Y) && !(tuple3.Item1.Y > tuple4.Item2.Y) && !(tuple4.Item1.Z > tuple3.Item2.Z) && !(tuple3.Item1.Z > tuple4.Item2.Z))
					{
						boxes[num] = (Vector3.Min(tuple4.Item1, tuple3.Item1), Vector3.Max(tuple4.Item2, tuple3.Item2));
						boxes.RemoveAt(num2);
						flag = true;
						break;
					}
				}
			}
		}
		NavZone[] rebuilt = Document.NavZones.Values.Where((NavZone z) => z.Kind == NavZoneKind.Rebuild && z.Agents == NavAgents.Both).ToArray();
		List<NavZone> zones = new List<NavZone>();
		int num3 = Document.NavZones.Count;
		foreach (var item6 in boxes.Where(((Vector3 Low, Vector3 High) b) => !Covered(b)).Take(128))
		{
			zones.Add(new NavZone(NavZone.NewId(), Loc.F("Rebuilt navigation {0}", ++num3), NavZoneKind.Rebuild, (item6.Low + item6.High) / 2f, item6.High - item6.Low, 0f));
		}
		if (zones.Count == 0)
		{
			Status = ((boxes.Count == 0) ? Loc.T("Nothing in this project changes what characters stand on or bump into: no zone is needed.") : Loc.T("Every changed place is already inside a rebuild zone."));
			return 0;
		}
		IReadOnlyList<string> ids = Array.Empty<string>();
		if (Apply(() =>
		{
			ids = Document.AddNavZones(zones, Loc.T("Add navigation zones"));
		}))
		{
			NavZoneVersion++;
			Status = Loc.F("{0} rebuild zone{1} added around what the project changed; their navigation is being worked out.", ids.Count, (ids.Count == 1) ? "" : "s");
		}
		return ids.Count;
		void Around(PlacementTransform actor, ImmutableArray<CollisionShape> shapes, ulong cookedSector)
		{
			Matrix4x4 gameMatrix = actor.GameMatrix;
			Vector3 vector = new Vector3(float.MaxValue);
			Vector3 vector2 = new Vector3(float.MinValue);
			foreach (CollisionShape item7 in shapes)
			{
				Matrix4x4 matrix = Matrix4x4.CreateFromQuaternion(item7.Rotation) * Matrix4x4.CreateTranslation(item7.Position) * gameMatrix;
				Vector3 vector3 = Vector3.Zero;
				Vector3 vector4 = item7.HalfExtents;
				if (item7.IsMesh)
				{
					CollisionMeshData collisionMeshData = Index?.CollisionMesh(cookedSector, item7.MeshHash);
					if ((object)collisionMeshData != null)
					{
						Vector3[] vertices = collisionMeshData.Vertices;
						if (vertices != null && vertices.Length > 0)
						{
							Vector3 vector5 = collisionMeshData.Vertices[0];
							Vector3 vector6 = collisionMeshData.Vertices[0];
							vertices = collisionMeshData.Vertices;
							foreach (Vector3 value in vertices)
							{
								vector5 = Vector3.Min(vector5, value);
								vector6 = Vector3.Max(vector6, value);
							}
							vector3 = (vector5 + vector6) / 2f;
							vector4 = (vector6 - vector5) / 2f;
							goto IL_0146;
						}
					}
					vector4 = new Vector3(2f);
				}
				goto IL_0146;
				IL_0146:
				for (int num5 = 0; num5 < 8; num5++)
				{
					Vector3 value2 = Vector3.Transform(vector3 + new Vector3(((num5 & 1) == 0) ? (0f - vector4.X) : vector4.X, ((num5 & 2) == 0) ? (0f - vector4.Y) : vector4.Y, ((num5 & 4) == 0) ? (0f - vector4.Z) : vector4.Z), matrix);
					vector = Vector3.Min(vector, value2);
					vector2 = Vector3.Max(vector2, value2);
				}
			}
			if (!(vector.X > vector2.X))
			{
				(float, float)[] array = new (float, float)[5]
				{
					(vector.X, vector.Y),
					(vector2.X, vector.Y),
					(vector.X, vector2.Y),
					(vector2.X, vector2.Y),
					((vector.X + vector2.X) / 2f, (vector.Y + vector2.Y) / 2f)
				};
				for (int num4 = 0; num4 < array.Length; num4++)
				{
					(float, float) tuple5 = array[num4];
					float item4 = tuple5.Item1;
					float item5 = tuple5.Item2;
					float? num6 = Terrain?.HeightAt(new Vector2(item4, item5));
					if (num6.HasValue)
					{
						float valueOrDefault2 = num6.GetValueOrDefault();
						if (valueOrDefault2 < vector.Z && vector.Z - valueOrDefault2 < 30f)
						{
							vector.Z = valueOrDefault2;
						}
					}
				}
				boxes.Add((vector, vector2));
			}
		}
		bool Covered((Vector3 Low, Vector3 High) box)
		{
			return rebuilt.Any((NavZone z) => Enumerable.Range(0, 8).All((int num4) => z.Contains(new Vector3(((num4 & 1) == 0) ? (box.Low.X + 2f) : (box.High.X - 2f), ((num4 & 2) == 0) ? (box.Low.Y + 2f) : (box.High.Y - 2f), ((num4 & 4) == 0) ? (box.Low.Z + 1f) : (box.High.Z - 2f)))));
		}
	}

	public Matrix4x4? NavZoneGizmo()
	{
		NavZone selectedNavZone = SelectedNavZone;
		if ((object)selectedNavZone == null)
		{
			return null;
		}
		return new PlacementTransform(selectedNavZone.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, selectedNavZone.Yaw * (float)Math.PI / 180f), selectedNavZone.Size).ViewMatrix;
	}

	public void PreviewNavZoneGizmo(Matrix4x4 view)
	{
		string selectedNavZoneId = SelectedNavZoneId;
		if (selectedNavZoneId == null || !Document.NavZones.TryGetValue(selectedNavZoneId, out NavZone value))
		{
			return;
		}
		PlacementTransform placementTransform;
		try
		{
			placementTransform = PlacementTransform.FromViewMatrix(view);
		}
		catch (InvalidDataException)
		{
			return;
		}
		Quaternion rotation = placementTransform.Rotation;
		float yaw = MathF.Atan2(2f * (rotation.W * rotation.Z + rotation.X * rotation.Y), 1f - 2f * (rotation.Y * rotation.Y + rotation.Z * rotation.Z)) * 180f / (float)Math.PI;
		try
		{
			_navZonePreview = (value with
			{
				Position = placementTransform.Position,
				Size = Vector3.Abs(placementTransform.Scale),
				Yaw = yaw
			}).Validated();
		}
		catch (InvalidDataException)
		{
		}
	}

	public void CommitNavZonePreview()
	{
		NavZone navZonePreview = _navZonePreview;
		if ((object)navZonePreview != null)
		{
			_navZonePreview = null;
			UpdateNavZone(navZonePreview, Loc.T("Move navigation zone"));
		}
	}

	public async Task<IReadOnlyList<(NavTileKey Key, NavTile Now, NavTile? Game, bool Changed)>> NavigationTilesAsync(NavAgent agent, int x, int y)
	{
		GameArchiveIndex index = Index ?? throw new InvalidOperationException("Open the game first.");
		int blockX = NavTile.Block(x);
		int blockY = NavTile.Block(y);
		if (!_navBlocks.TryGetValue((agent, blockX, blockY), out NavBlock value))
		{
			value = await Task.Run(() => GameNavigation.Read(index, agent, blockX, blockY));
			_navBlocks[(agent, blockX, blockY)] = value;
			Interlocked.Increment(ref _navVersion);
		}
		List<(NavTileKey, NavTile, NavTile, bool)> list = new List<(NavTileKey, NavTile, NavTile, bool)>();
		ImmutableDictionary<string, NavTileData> navTiles = Document.NavTiles;
		foreach (NavBlockTile tile in value.Tiles)
		{
			if (tile.Key.X == x && tile.Key.Y == y)
			{
				if (navTiles.TryGetValue(tile.Key.ToString(), out var value2))
				{
					list.Add((tile.Key, Decoded(value2), tile.Tile, true));
				}
				else
				{
					list.Add((tile.Key, tile.Tile, tile.Tile, false));
				}
			}
		}
		NavTileKey item = new NavTileKey(agent, x, y, 0);
		if (list.Count == 0 && navTiles.TryGetValue(item.ToString(), out var value3))
		{
			list.Add((item, Decoded(value3), null, true));
		}
		return list;
	}

	private List<(NavTileKey Key, NavBlockTile? Game, NavBlock Block)>? NavigationKeys(IEnumerable<NavZone> zones)
	{
		Dictionary<string, (NavTileKey, NavBlockTile, NavBlock)> dictionary = new Dictionary<string, (NavTileKey, NavBlockTile, NavBlock)>(StringComparer.Ordinal);
		bool flag = true;
		foreach (NavZone zone in zones)
		{
			NavAgent[] array = new NavAgent[2]
			{
				NavAgent.Human,
				NavAgent.Vehicle
			};
			foreach (NavAgent agent in array)
			{
				if (!zone.For(agent))
				{
					continue;
				}
				foreach (var item4 in zone.Tiles())
				{
					int item = item4.X;
					int item2 = item4.Y;
					NavBlock navBlock = NavBlockAt(agent, NavTile.Block(item), NavTile.Block(item2));
					if ((object)navBlock == null)
					{
						flag = false;
						continue;
					}
					bool flag2 = false;
					foreach (NavBlockTile tile in navBlock.Tiles)
					{
						if (tile.Key.X == item && tile.Key.Y == item2)
						{
							dictionary[tile.Key.ToString()] = (tile.Key, tile, navBlock);
							flag2 = true;
						}
					}
					if (!flag2)
					{
						NavTileKey item3 = new NavTileKey(agent, item, item2, 0);
						dictionary[item3.ToString()] = (item3, null, navBlock);
					}
				}
			}
		}
		if (!flag)
		{
			return null;
		}
		return dictionary.Values.ToList();
	}

	public int RebuildNavigation(string? zoneId = null)
	{
		NavZone[] zones;
		if (zoneId == null)
		{
			zones = Document.NavZones.Values.ToArray();
		}
		else
		{
			zones = ((!Document.NavZones.TryGetValue(zoneId, out NavZone value)) ? Array.Empty<NavZone>() : new NavZone[1] { value });
		}
		List<(NavTileKey, NavBlockTile, NavBlock)> list = NavigationKeys(zones);
		if (list == null)
		{
			Status = Loc.T("The game's navigation is still being read here: try again in a moment.");
			return 0;
		}
		foreach (var item2 in list)
		{
			NavTileKey item = item2.Item1;
			_navForced.Add(item.ToString());
			_navUnchanged.Remove(item.ToString());
		}
		_navForceVersion++;
		Status = ((list.Count == 0) ? Loc.T("No navigation zone to rebuild: add one first.") : Loc.F("Rebuilding the navigation of {0} tile{1}...", list.Count, (list.Count == 1) ? "" : "s"));
		return list.Count;
	}

	private void UpdateNavigation(double now)
	{
		Task<NavBakeResult> navBake = _navBake;
		if (navBake != null && navBake.IsCompleted)
		{
			_navBake = null;
			if (navBake.IsCompletedSuccessfully)
			{
				NavBakeResult result = navBake.Result;
				foreach (var (key, value) in result.Unchanged)
				{
					_navUnchanged[key] = value;
				}
				if (result.Tiles.Count > 0 && !Document.ReadOnly)
				{
					Apply(() =>
					{
						Document.SetNavTiles(result.Tiles);
					});
				}
				NavigationError = ((result.Errors.Count > 0) ? result.Errors[0] : null);
				foreach (string error in result.Errors)
				{
					NavigationErrors.Enqueue(error);
				}
				if (result.Errors.Count > 0)
				{
					Status = Loc.F("Navigation: {0}", result.Errors[0]);
				}
				else if (result.Rebuilt > 0)
				{
					Status = Loc.F("Navigation updated: {0} tile{1} in {2:0.0} s.", result.Rebuilt, (result.Rebuilt == 1) ? "" : "s", result.Seconds);
				}
				NavigationBakeVersion++;
			}
			else
			{
				NavigationError = navBake.Exception?.GetBaseException().Message;
				string navigationError = NavigationError;
				if (navigationError != null)
				{
					Status = Loc.F("Navigation: {0}", navigationError);
				}
			}
			_navChecked = (Revision: -1L, Loaded: -1, Forced: -1);
		}
		if (_navBake != null)
		{
			return;
		}
		GameArchiveIndex index = Index;
		if (index == null || Document.ReadOnly)
		{
			return;
		}
		(long, int, int) tuple = (Document.Revision, Volatile.Read(in _navVersion), _navForceVersion);
		(long, int, int) tuple2 = tuple;
		(long, int, int) navChecked = _navChecked;
		if (tuple2.Item1 == navChecked.Item1 && tuple2.Item2 == navChecked.Item2 && tuple2.Item3 == navChecked.Item3)
		{
			return;
		}
		NavZone[] array = Document.NavZones.Values.ToArray();
		ImmutableDictionary<string, NavTileData> navTiles = Document.NavTiles;
		if (array.Length == 0 && navTiles.Count == 0)
		{
			_navChecked = tuple;
			NavigationWaiting = 0;
			return;
		}
		List<(NavTileKey, NavBlockTile, NavBlock)> list = NavigationKeys(array);
		if (list == null)
		{
			return;
		}
		_navChecked = tuple;
		List<NavJob> jobs = new List<NavJob>();
		Dictionary<string, NavTileData?> restore = new Dictionary<string, NavTileData>(StringComparer.Ordinal);
		HashSet<string> wanted = new HashSet<string>(StringComparer.Ordinal);
		foreach (var item4 in list)
		{
			NavTileKey item = item4.Item1;
			NavBlockTile item2 = item4.Item2;
			NavBlock item3 = item4.Item3;
			string text3 = item.ToString();
			wanted.Add(text3);
			NavZone[] array2 = NavZones.For(array, item.Agent, item.X, item.Y);
			string text4 = NavZones.Signature(array2);
			if (_navForced.Contains(text3) || !(navTiles.TryGetValue(text3, out var value2) ? (value2.Source == text4) : (_navUnchanged.GetValueOrDefault(text3) == text4)))
			{
				float minimumUp = (item3.Parts.IsEmpty ? (MathF.Floor(array2.Min((NavZone z) => z.Bottom)) - 20f) : item3.Parts.Min((NavBlockPart p) => p.Centre.Z - p.HalfHeight));
				float maximumUp = (item3.Parts.IsEmpty ? (MathF.Ceiling(array2.Max((NavZone z) => z.Top)) + 20f) : item3.Parts.Max((NavBlockPart p) => p.Centre.Z + p.HalfHeight));
				jobs.Add(new NavJob(item, item2?.Tile, minimumUp, maximumUp, array2, text4));
			}
		}
		foreach (string key3 in navTiles.Keys)
		{
			if (!wanted.Contains(key3))
			{
				restore[key3] = null;
			}
		}
		string[] array3 = _navUnchanged.Keys.Where((string k) => !wanted.Contains(k)).ToArray();
		foreach (string key2 in array3)
		{
			_navUnchanged.Remove(key2);
		}
		_navForced.Clear();
		NavigationWaiting = jobs.Count;
		if (restore.Count > 0)
		{
			Apply(() =>
			{
				Document.SetNavTiles(restore);
			});
		}
		if (jobs.Count == 0)
		{
			return;
		}
		ChangeSet changes = Document.Project.Changes;
		(Vector3 Origin, ImmutableArray<CollisionShape> Shapes)[] roads = _roadMeshes.Where((KeyValuePair<string, RoadMeshes> r) => !r.Value.Road.IsCable).SelectMany((KeyValuePair<string, RoadMeshes> r) => r.Value.Segments.Select(((ulong Key, MeshAsset Mesh, Vector3 Origin, ImmutableArray<Matrix4x4> Frames) s) => (Origin: s.Origin, Shapes: RoadShapes(s.Mesh, s.Frames)))).ToArray();
		TerrainShape[] shapes = Terrain?.Shapes.ToArray() ?? Array.Empty<TerrainShape>();
		CachedStreamingSource source = _source;
		SectorSpatialIndex spatial = Spatial;
		CancellationToken cancellation = _shutdown.Token;
		_navBake = Task.Run(() => BakeNavigation(jobs, index, source, spatial, changes, roads, shapes, cancellation));
	}

	private static NavBakeResult BakeNavigation(List<NavJob> jobs, GameArchiveIndex index, CachedStreamingSource? source, SectorSpatialIndex? spatial, ChangeSet changes, (Vector3 Origin, ImmutableArray<CollisionShape> Shapes)[] roads, TerrainShape[] shapes, CancellationToken cancellation)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		NavBakeResult navBakeResult = new NavBakeResult(new Dictionary<string, NavTileData>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal), new List<string>(), 0, 0.0);
		RecastMesher mesher = new RecastMesher();
		Dictionary<ulong, SectorSnapshot?> sectors = new Dictionary<ulong, SectorSnapshot>();
		TerrainSculptor sculptor = null;
		int num = 0;
		foreach (NavJob job in jobs)
		{
			cancellation.ThrowIfCancellationRequested();
			string key = job.Key.ToString();
			try
			{
				NavAgentSettings agent = NavAgentSettings.Of(job.Key.Agent);
				NavTile navTile = NavPatcher.Patch(new NavPatchInput(job.Key.X, job.Key.Y, agent, job.Original, job.MinimumUp, job.MaximumUp, job.Zones), mesher, (Vector3 low, Vector3 high) =>
				{
					NavCollisionBuilder navCollisionBuilder = new NavCollisionBuilder(low, high, job.Key.Agent, index.CollisionMesh);
					GatherGameCollision(navCollisionBuilder, low, high, source, spatial, changes, sectors, cancellation);
					foreach (AuthoredCollision value in changes.Collisions.Values)
					{
						navCollisionBuilder.Add(value.Transform, value.Shapes, value.CookedSector, NavArea.Regular);
					}
					(Vector3, ImmutableArray<CollisionShape>)[] array = roads;
					for (int i = 0; i < array.Length; i++)
					{
						var (position, shapes2) = array[i];
						navCollisionBuilder.Add(PlacementTransform.Identity with
						{
							Position = position
						}, shapes2, 0uL, NavArea.Road);
					}
					if (sculptor == null)
					{
						sculptor = NavigationTerrain(index, changes, shapes);
					}
					sculptor.Load(TerrainCell.Covering(new Vector2((low.X + high.X) / 2f, (low.Y + high.Y) / 2f), new Vector2(high.X - low.X, high.Y - low.Y).Length() / 2f + 1f), cancellation);
					navCollisionBuilder.AddGround((Vector2 p) => (!sculptor.IsHole(p)) ? sculptor.HeightAt(p) : ((float?)null));
					return navCollisionBuilder.Build();
				});
				if (navTile == null)
				{
					navBakeResult.Unchanged[key] = job.Signature;
					continue;
				}
				navBakeResult.Tiles[key] = NavTileData.From(navTile, job.Signature);
				num++;
			}
			catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is OutOfMemoryException))
			{
				navBakeResult.Errors.Add(Loc.F("tile {0}; {1}: {2}", job.Key.X, job.Key.Y, ex.Message));
				navBakeResult.Unchanged[key] = job.Signature;
			}
		}
		return navBakeResult with
		{
			Rebuilt = num,
			Seconds = stopwatch.Elapsed.TotalSeconds
		};
	}

	private static TerrainSculptor NavigationTerrain(GameArchiveIndex index, ChangeSet changes, TerrainShape[] shapes)
	{
		TerrainSculptor terrainSculptor = new TerrainSculptor(new ArchiveTerrainSource(index));
		terrainSculptor.SetCommitted(changes.Terrain ?? ImmutableDictionary<string, TerrainCellData>.Empty);
		if (shapes.Length != 0)
		{
			terrainSculptor.SetShapes(shapes);
		}
		return terrainSculptor;
	}

	private static void GatherGameCollision(NavCollisionBuilder builder, Vector3 low, Vector3 high, CachedStreamingSource? source, SectorSpatialIndex? spatial, ChangeSet changes, Dictionary<ulong, SectorSnapshot?> sectors, CancellationToken cancellation)
	{
		if (source == null || spatial == null)
		{
			return;
		}
		Vector3 gamePosition = (low + high) / 2f;
		float radius = (high - low).Length() / 2f;
		foreach (StreamingDescriptor candidate in spatial.Query(gamePosition, radius, 4096, NeighborhoodPolicy.SupportsRuntime).Candidates)
		{
			Bounds3 gameBounds = candidate.GameBounds;
			if (gameBounds.Min.X > high.X || gameBounds.Max.X < low.X || gameBounds.Min.Y > high.Y || gameBounds.Max.Y < low.Y || gameBounds.Min.Z > high.Z || gameBounds.Max.Z < low.Z)
			{
				continue;
			}
			if (!sectors.TryGetValue(candidate.Sector.Hash, out SectorSnapshot value))
			{
				try
				{
					value = NeighborhoodPolicy.Variant(source.ReadSectorAsync(candidate.Sector.Hash, 268435456L, cancellation).GetAwaiter().GetResult(), candidate, VariantSelection.Default);
				}
				catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is OutOfMemoryException))
				{
					value = null;
				}
				sectors[candidate.Sector.Hash] = value;
			}
			if ((object)value == null || value.CollisionActors.IsDefaultOrEmpty)
			{
				continue;
			}
			foreach (CollisionActorRecord collisionActor in value.CollisionActors)
			{
				changes.Modified.TryGetValue(ActorId(value, collisionActor), out PlacementEdit value2);
				if ((object)value2 == null || !value2.Deleted)
				{
					PlacementTransform actor = value2?.Transform ?? collisionActor.Transform;
					Vector3 position = actor.Position;
					if (!(MathF.Max(MathF.Max(MathF.Max(low.X - position.X, position.X - high.X), MathF.Max(low.Y - position.Y, position.Y - high.Y)), MathF.Max(low.Z - position.Z, position.Z - high.Z)) > 400f))
					{
						builder.Add(actor, collisionActor.Shapes, collisionActor.CookedSector, NavArea.Regular, value2?.DisabledShapes ?? default(ImmutableArray<int>));
					}
				}
			}
		}
	}

	public void UpdateNoteHover(Vector2? pixel, Vector2 viewport)
	{
		Vector3? noteHover;
		if (pixel.HasValue)
		{
			Vector2 valueOrDefault = pixel.GetValueOrDefault();
			noteHover = PlacementPoint(valueOrDefault, viewport);
		}
		else
		{
			noteHover = null;
		}
		_noteHover = noteHover;
	}

	public void NoteClick(Vector2 pixel, Vector2 viewport, bool additive)
	{
		bool flag = IsNoteDoubleClick(pixel);
		switch (NoteKindChoice)
		{
		case NoteKind.Point:
			Complete(NoteKind.Point, new Vector3[1] { PlacementPoint(pixel, viewport) }, Array.Empty<string>());
			break;
		case NoteKind.Objects:
		{
			if (flag)
			{
				FinishNote();
				break;
			}
			string text = Pick(pixel, viewport, additive);
			if (text != null && !_noteObjects.Remove(text))
			{
				_noteObjects.Add(text);
			}
			break;
		}
		case NoteKind.Line:
			if (flag)
			{
				FinishNote();
			}
			else
			{
				_noteDraft.Add(PlacementPoint(pixel, viewport));
			}
			break;
		case NoteKind.Box:
			if (_noteDraft.Count == 0)
			{
				_noteDraft.Add(PlacementPoint(pixel, viewport));
				break;
			}
			Complete(NoteKind.Box, new Vector3[2]
			{
				_noteDraft[0],
				PlacementPoint(pixel, viewport)
			}, Array.Empty<string>());
			break;
		}
	}

	public void NoteDrag(Vector2 from, Vector2 to, Vector2 viewport)
	{
		if (NoteKindChoice == NoteKind.Box)
		{
			_noteDraft.Clear();
			Vector3 vector = PlacementPoint(from, viewport);
			Vector3 vector2 = PlacementPoint(to, viewport);
			if (!(Vector2.Distance(from, to) < 4f))
			{
				Complete(NoteKind.Box, new Vector3[2] { vector, vector2 }, Array.Empty<string>());
			}
		}
	}

	public bool FinishNote()
	{
		if (NoteKindChoice == NoteKind.Line && _noteDraft.Count >= 2)
		{
			Complete(NoteKind.Line, _noteDraft.ToArray(), Array.Empty<string>());
			return true;
		}
		if (NoteKindChoice == NoteKind.Objects && _noteObjects.Count > 0)
		{
			string[] array = _noteObjects.ToArray();
			Vector3[] points = array.Select((string id) => Document.TryGetObject(id)?.Transform.Position ?? Vector3.Zero).ToArray();
			Complete(NoteKind.Objects, points, array);
			return true;
		}
		return false;
	}

	public bool CancelNote()
	{
		if (_noteDraft.Count == 0 && _noteObjects.Count == 0)
		{
			return false;
		}
		_noteDraft.Clear();
		_noteObjects.Clear();
		return true;
	}

	public void NoteBackspace()
	{
		if (_noteDraft.Count > 0)
		{
			_noteDraft.RemoveAt(_noteDraft.Count - 1);
		}
		else if (_noteObjects.Count > 0)
		{
			_noteObjects.RemoveAt(_noteObjects.Count - 1);
		}
	}

	public void FrameNote(ProjectNote note)
	{
		FrameFromAbove(note.Points, $"Note {note.Number}", 15f);
	}

	public void SelectNote(string? id)
	{
		if (id != null && !Document.Notes.ContainsKey(id))
		{
			id = null;
		}
		SelectedNoteId = id;
		if (id != null)
		{
			Select(null);
		}
	}

	public bool DeleteSelectedNote()
	{
		string selectedNoteId = SelectedNoteId;
		if (selectedNoteId == null || _selection.Count > 0)
		{
			return false;
		}
		SelectedNoteId = null;
		Document.RemoveNote(selectedNoteId);
		return true;
	}

	public IReadOnlyList<NoteMark> NoteMarks()
	{
		List<NoteMark> list = new List<NoteMark>();
		foreach (ProjectNote value in Document.Notes.Values)
		{
			if (!value.Resolved)
			{
				list.Add(new NoteMark(value.Number, value.Kind, value.Points.ToArray(), value.Text, Draft: false, value.Id == SelectedNoteId));
			}
		}
		if (NoteDraftActive)
		{
			list.Add(DraftMark());
		}
		return list;
	}

	private NoteMark DraftMark()
	{
		Vector3? noteHover = _noteHover;
		switch (NoteKindChoice)
		{
		case NoteKind.Point:
		{
			object points2;
			if (noteHover.HasValue)
			{
				Vector3 valueOrDefault = noteHover.GetValueOrDefault();
				points2 = new Vector3[1] { valueOrDefault };
			}
			else
			{
				points2 = Array.Empty<Vector3>();
			}
			return new NoteMark(0, NoteKind.Point, (Vector3[])points2, "Click to place the note", Draft: true);
		}
		case NoteKind.Line:
		{
			List<Vector3> list = _noteDraft.ToList();
			if (noteHover.HasValue)
			{
				Vector3 valueOrDefault2 = noteHover.GetValueOrDefault();
				list.Add(valueOrDefault2);
			}
			return new NoteMark(0, NoteKind.Line, list.ToArray(), (_noteDraft.Count >= 2) ? "Double-click or Enter to finish the line" : "Click each point of the line", Draft: true);
		}
		case NoteKind.Box:
		{
			if (_noteDraft.Count == 0)
			{
				object points3;
				if (noteHover.HasValue)
				{
					Vector3 valueOrDefault3 = noteHover.GetValueOrDefault();
					points3 = new Vector3[1] { valueOrDefault3 };
				}
				else
				{
					points3 = Array.Empty<Vector3>();
				}
				return new NoteMark(0, NoteKind.Box, (Vector3[])points3, "Drag a box, or click two opposite corners", Draft: true);
			}
			Vector3 vector = _noteDraft[0];
			Vector3 vector2 = noteHover ?? vector;
			return new NoteMark(0, NoteKind.Box, new Vector3[2] { vector, vector2 }, "Click the opposite corner", Draft: true);
		}
		default:
		{
			Vector3[] points = _noteObjects.Select((string id) => Document.TryGetObject(id)?.Transform.Position ?? Vector3.Zero).ToArray();
			return new NoteMark(0, NoteKind.Objects, points, (_noteObjects.Count > 0) ? "Click more pieces, double-click or Enter to finish" : "Click the pieces the note is about", Draft: true);
		}
		}
	}

	private bool IsNoteDoubleClick(Vector2 pixel)
	{
		long timestamp = Stopwatch.GetTimestamp();
		bool flag = _noteLastClick != 0L && Stopwatch.GetElapsedTime(_noteLastClick, timestamp) < TimeSpan.FromMilliseconds(400L) && Vector2.Distance(pixel, _noteLastPixel) < 8f;
		_noteLastClick = (flag ? 0 : timestamp);
		_noteLastPixel = pixel;
		return flag;
	}

	private void Complete(NoteKind kind, Vector3[] points, string[] ids)
	{
		if (kind == NoteKind.Box && points.Length == 2)
		{
			float num = Math.Min(points[0].Z, points[1].Z);
			if (Math.Max(points[0].Z, points[1].Z) - num < 0.5f)
			{
				points[1] = new Vector3(points[1].X, points[1].Y, num + 3f);
			}
		}
		_noteDraft.Clear();
		_noteObjects.Clear();
		NoteReady?.Invoke(kind, points, ids);
	}

	public IReadOnlyList<OutlinerItem> OutlinerItems()
	{
		(long, bool, List<OutlinerItem>)? outlinerItems = _outlinerItems;
		if (outlinerItems.HasValue)
		{
			(long, bool, List<OutlinerItem>) valueOrDefault = outlinerItems.GetValueOrDefault();
			if (valueOrDefault.Item1 == Document.ContentRevision && valueOrDefault.Item2 == (Traffic != null))
			{
				return valueOrDefault.Item3;
			}
		}
		ChangeSet changes = Document.Project.Changes;
		ProjectOutliner outliner = Outliner;
		List<OutlinerItem> list = new List<OutlinerItem>(changes.Added.Count + changes.Elements.Count + changes.Collisions.Count + changes.Roads.Count + changes.Modified.Count);
		foreach (AuthoredPlacement value4 in changes.Added.Values)
		{
			list.Add(new OutlinerItem(value4.Id, value4.Name, OutlinerKind.Mesh, Path.GetFileNameWithoutExtension(value4.Mesh.Path), value4.Transform.Position));
		}
		foreach (AuthoredElement value5 in changes.Elements.Values)
		{
			list.Add(new OutlinerItem(value5.Id, value5.Name, KindOf(value5.Properties.Kind), ElementDetail(value5.Properties), value5.Transform.Position));
		}
		foreach (AuthoredCollision value6 in changes.Collisions.Values)
		{
			list.Add(new OutlinerItem(value6.Id, value6.Name, OutlinerKind.Collision, (value6.AttachedTo == null) ? Loc.F("{0} shape{1}", value6.Shapes.Length, (value6.Shapes.Length == 1) ? "" : "s") : Loc.T("follows its mesh"), value6.Transform.Position));
		}
		foreach (RoadDefinition value7 in changes.Roads.Values)
		{
			list.Add(new OutlinerItem(value7.Id, value7.Name, OutlinerKind.Road, Path.GetFileNameWithoutExtension(value7.Template.Path), value7.Points.IsDefaultOrEmpty ? ((Vector3?)null) : new Vector3?(value7.Points[value7.Points.Length / 2])));
		}
		foreach (ElevatorDefinition value8 in Document.Elevators.Values)
		{
			string id = value8.Id;
			string name = value8.Name;
			object[] array = new object[3]
			{
				value8.TypeInfo.Name,
				value8.Floors.Length,
				null
			};
			ImmutableArray<ElevatorFloor> floors = value8.Floors;
			array[2] = floors[floors.Length - 1].Height;
			list.Add(new OutlinerItem(id, name, OutlinerKind.Elevator, Loc.F("{0} · {1} floors · {2:0.#} m", array), value8.Position));
		}
		ImmutableDictionary<string, TrafficLaneEdit> trafficEdits = TrafficEdits;
		string key;
		foreach (KeyValuePair<string, TrafficLaneEdit> item in trafficEdits)
		{
			item.Deconstruct(out key, out var value);
			string text = key;
			TrafficLaneEdit trafficLaneEdit = value;
			TrafficLaneState state = trafficLaneEdit.State;
			Vector3? position = (state.Outline.IsDefaultOrEmpty ? ((Vector3?)null) : new Vector3?(state.Outline[state.Outline.Length / 2]));
			if (!trafficLaneEdit.IsCreated)
			{
				list.Add(new OutlinerItem(text, (trafficLaneEdit.Name.Length > 0) ? trafficLaneEdit.Name : Loc.F("{0} lane {1}", Loc.T(LaneKind(state.Flags)), TrafficKeys.GameIndex(text)), OutlinerKind.GameLane, GameLaneChange(text, trafficLaneEdit), position));
			}
			else if (!(LaneEntryId(text) != text))
			{
				string twin = trafficLaneEdit.Twin;
				TrafficLaneEdit trafficLaneEdit2 = ((twin != null) ? CollectionExtensions.GetValueOrDefault(trafficEdits, twin) : null);
				int num = state.Out.Length + state.In.Length + (((object)trafficLaneEdit2 != null) ? (trafficLaneEdit2.State.Out.Length + trafficLaneEdit2.State.In.Length) : 0);
				list.Add(new OutlinerItem(text, (trafficLaneEdit.Name.Length > 0) ? trafficLaneEdit.Name : Loc.F("{0} lane", Loc.T(LaneKind(state.Flags))), OutlinerKind.Lane, $"{state.Length:0.#} m · {(((object)trafficLaneEdit2 == null) ? Loc.T("one way") : Loc.T("both ways"))} · {((num == 0) ? Loc.T("not linked") : Loc.F("{0} link{1}", num, (num == 1) ? "" : "s"))}", position));
			}
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (AuthoredElement value9 in changes.Elements.Values)
		{
			if (!value9.Replaces.IsDefault)
			{
				hashSet.UnionWith(value9.Replaces);
			}
		}
		foreach (AuthoredCollision value10 in changes.Collisions.Values)
		{
			if (!value10.Replaces.IsDefault)
			{
				hashSet.UnionWith(value10.Replaces);
			}
		}
		foreach (RoadDefinition value11 in changes.Roads.Values)
		{
			if (!value11.Replaces.IsDefault)
			{
				hashSet.UnionWith(value11.Replaces);
			}
		}
		foreach (AuthoredPlacement value12 in changes.Added.Values)
		{
			if (!value12.Replaces.IsDefault)
			{
				hashSet.UnionWith(value12.Replaces);
			}
		}
		foreach (KeyValuePair<string, PlacementEdit> item2 in changes.Modified)
		{
			item2.Deconstruct(out key, out var value2);
			string text2 = key;
			PlacementEdit placementEdit = value2;
			if (!placementEdit.Deleted || !hashSet.Contains(text2))
			{
				ScenePlacement scenePlacement = Document.TryGetObject(text2);
				string name2 = scenePlacement?.Name ?? ($"{placementEdit.Source.NodeType} #{placementEdit.Source.PlacementIndex}" + ((placementEdit.Source.InstanceIndex >= 0) ? $" / {placementEdit.Source.InstanceIndex}" : ""));
				string text3;
				if (placementEdit.Deleted)
				{
					text3 = Loc.T("deleted · ");
				}
				else
				{
					text3 = (placementEdit.DisabledShapes.IsDefaultOrEmpty ? Loc.T("moved · ") : Loc.T("shapes off · "));
				}
				string detail = text3 + Path.GetFileNameWithoutExtension(placementEdit.Source.Sector.Path);
				int kind = (placementEdit.Deleted ? 13 : 12);
				PlacementTransform? transform = placementEdit.Transform;
				list.Add(new OutlinerItem(text2, name2, (OutlinerKind)kind, detail, transform.HasValue ? new Vector3?(transform.GetValueOrDefault().Position) : scenePlacement?.Original?.Transform.Position));
			}
		}
		foreach (KeyValuePair<string, OutlinerEntry> entry in outliner.Entries)
		{
			entry.Deconstruct(out key, out var value3);
			string text4 = key;
			OutlinerEntry outlinerEntry = value3;
			if ((outlinerEntry.Hidden || outlinerEntry.Locked) && !changes.Modified.ContainsKey(text4) && text4.StartsWith("s:", StringComparison.Ordinal))
			{
				ScenePlacement scenePlacement2 = Document.TryGetObject(text4);
				string text5;
				if (outlinerEntry.Hidden && outlinerEntry.Locked)
				{
					text5 = Loc.T("hidden, locked");
				}
				else
				{
					text5 = (outlinerEntry.Hidden ? Loc.T("hidden") : Loc.T("locked"));
				}
				string name3 = scenePlacement2?.Name ?? Loc.T("Game object");
				string text6 = text5;
				SourcePlacement sourcePlacement = scenePlacement2?.Original;
				list.Add(new OutlinerItem(text4, name3, OutlinerKind.Game, text6 + (((object)sourcePlacement != null) ? (" · " + Path.GetFileNameWithoutExtension(sourcePlacement.Source.Sector.Path)) : Loc.T(" · not loaded")), scenePlacement2?.Transform.Position));
			}
		}
		for (int i = 0; i < list.Count; i++)
		{
			string text7 = CollectionExtensions.GetValueOrDefault(outliner.Entries, list[i].Id)?.Label;
			if (text7 != null)
			{
				list[i] = list[i] with
				{
					Name = text7
				};
			}
		}
		_outlinerItems = (Document.ContentRevision, Traffic != null, list);
		return list;
	}

	private string GameLaneChange(string key, TrafficLaneEdit edit)
	{
		if (edit.Deleted)
		{
			return Loc.T("disabled · game lane");
		}
		int num = TrafficKeys.GameIndex(key);
		TrafficNetwork traffic = Traffic;
		if (traffic == null || num < 0 || num >= traffic.Count)
		{
			return Loc.T("edited · game lane");
		}
		TrafficLaneState trafficLaneState = traffic.Lanes[num];
		TrafficLaneState state = edit.State;
		string text;
		if (state.Outline.SequenceEqual(trafficLaneState.Outline))
		{
			text = ((state.Flags != trafficLaneState.Flags || state.Width != trafficLaneState.Width || state.MaxSpeed != trafficLaneState.MaxSpeed) ? Loc.T("edited") : Loc.T("links changed"));
		}
		else
		{
			text = "reshaped";
		}
		return Loc.F("{0} · game lane", text);
	}

	public static OutlinerKind KindOf(ElementKind kind)
	{
		switch (kind)
		{
		case ElementKind.NativeInteraction:
			return OutlinerKind.NativeInteraction;
		case ElementKind.NpcSpawner:
			return OutlinerKind.Npc;
		case ElementKind.Workspot:
			return OutlinerKind.Workspot;
		case ElementKind.Community:
			return OutlinerKind.Community;
		case ElementKind.CrowdExclusion:
			return OutlinerKind.CrowdExclusion;
		case ElementKind.Light:
			return OutlinerKind.Light;
		case ElementKind.Sound:
		case ElementKind.CustomSound:
			return OutlinerKind.Sound;
		case ElementKind.Interior:
			return OutlinerKind.Interior;
		case ElementKind.Zone:
			return OutlinerKind.Zone;
		case ElementKind.Decal:
			return OutlinerKind.Decal;
		case ElementKind.Door:
			return OutlinerKind.Door;
		case ElementKind.Entity:
			return OutlinerKind.Entity;
		case ElementKind.Occluder:
			return OutlinerKind.Occluder;
		default:
			return OutlinerKind.Effect;
		}
	}

	private static string ElementDetail(ElementProperties p)
	{
		switch (p.Kind)
		{
		case ElementKind.NpcSpawner:
			return p.Npc?.CharacterRecord ?? "";
		case ElementKind.Workspot:
			return p.Resource;
		case ElementKind.Community:
			return Loc.T("Community");
		case ElementKind.CrowdExclusion:
			return Loc.T("Crowd exclusion");
		case ElementKind.Light:
			return Loc.F("{0} · {1:0} lm", p.LightType, p.Intensity);
		case ElementKind.Sound:
			return Loc.F("sound · {0:0.#} m", p.Radius);
		case ElementKind.NativeInteraction:
		{
			NifInteraction interaction = p.Interaction;
			return ((object)interaction != null) ? ("NIF · " + Loc.T(NifCatalog.Get(interaction.Type).Name)) : "NIF";
		}
		case ElementKind.CustomSound:
		{
			object[] array = new object[2] { p.Radius, null };
			SoundSettings audio = p.Audio;
			array[1] = (((object)audio != null && audio.Synced) ? Loc.T(" · synced") : "");
			return Loc.F("custom sound · {0:0.#} m{1}", array);
		}
		case ElementKind.Door:
		case ElementKind.Entity:
			return Path.GetFileNameWithoutExtension(p.Resource);
		case ElementKind.Occluder:
			return Loc.F("occluder · {0}", p.OccluderType);
		case ElementKind.Interior:
			return Loc.T("interior zone");
		case ElementKind.Zone:
		{
			ZoneSettings zone = p.Zone;
			return ((object)zone == null) ? Loc.T("zone") : (zone.Kind switch
			{
				ZoneKind.Security => Loc.F("security area · {0}", Loc.T(SecurityName(zone.Security))), 
				ZoneKind.PoliceFree => Loc.T("police-free area"), 
				_ => Loc.T("zone"), 
			});
		}
		default:
			return Path.GetFileNameWithoutExtension(p.Resource);
		}
	}

	public string DisplayName(ScenePlacement o)
	{
		return CollectionExtensions.GetValueOrDefault(Outliner.Entries, o.Id)?.Label ?? o.Name;
	}

	public IReadOnlyList<string> ObjectsIn(string folder)
	{
		IReadOnlySet<string> tree = Outliner.Subtree(folder);
		ProjectOutliner outliner = Outliner;
		return (from i in OutlinerItems().Where((OutlinerItem i) =>
			{
				string text = outliner.FolderOf(i.Id);
				return text != null && tree.Contains(text);
			})
			select i.Id).ToArray();
	}

	public IReadOnlyList<OutlinerItem> MembersOf(string? folder)
	{
		ProjectOutliner outliner = Outliner;
		return (from i in OutlinerItems()
			where outliner.FolderOf(i.Id) == folder
			orderby outliner.EntryOf(i.Id).Order
			select i).ThenBy((OutlinerItem i) => i.Name, StringComparer.OrdinalIgnoreCase).ToArray();
	}

	private bool EditOutliner(Func<ProjectOutliner, ProjectOutliner> change, string name)
	{
		bool flag = Apply(() =>
		{
			Document.UpdateOutliner(change, name);
		});
		if (flag)
		{
			OutlinerVersion++;
		}
		return flag;
	}

	public string? NewFolder(string name, string? parent, IReadOnlyCollection<string>? objects = null, IReadOnlyCollection<string>? folders = null)
	{
		string id = ProjectOutliner.NewFolderId();
		if (parent != null && !Outliner.Folders.ContainsKey(parent))
		{
			parent = null;
		}
		if (!EditOutliner((ProjectOutliner o) =>
		{
			o = o.AddFolder(id, UniqueFolderName(o, name, parent), parent);
			if (objects != null && objects.Count > 0)
			{
				o = o.MoveObjects(objects, id);
			}
			if (folders != null && folders.Count > 0)
			{
				o = o.MoveFolders(folders, id);
			}
			return o;
		}, Loc.T("New folder")))
		{
			return null;
		}
		Status = Loc.T("Folder created: new objects go into the active folder (click a folder to make it active).");
		return id;
	}

	private static string UniqueFolderName(ProjectOutliner o, string name, string? parent)
	{
		name = ((name.Trim().Length == 0) ? Loc.T("Folder") : name.Trim());
		HashSet<string> hashSet = (from f in o.Folders.Values
			where f.Parent == parent
			select f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (!hashSet.Contains(name))
		{
			return name;
		}
		int num = 2;
		while (hashSet.Contains($"{name} {num}"))
		{
			num++;
		}
		return $"{name} {num}";
	}

	public bool RenameFolder(string id, string name)
	{
		if (name.Trim().Length > 0)
		{
			return EditOutliner((ProjectOutliner o) => o.RenameFolder(id, name), Loc.T("Rename folder"));
		}
		return false;
	}

	public bool SetColor(IReadOnlyCollection<string> objects, IReadOnlyCollection<string> folders, string? color)
	{
		return EditOutliner((ProjectOutliner o) =>
		{
			foreach (string folder in folders)
			{
				o = o.SetFolderColor(folder, color);
			}
			return (objects.Count != 0) ? o.Update(objects, (OutlinerEntry e) => e with
			{
				Color = color
			}) : o;
		}, (color == null) ? Loc.T("Clear colour") : Loc.T("Set colour"));
	}

	public bool Rename(string id, string name)
	{
		if (name.Trim().Length == 0)
		{
			return false;
		}
		if (Outliner.Folders.ContainsKey(id))
		{
			return RenameFolder(id, name);
		}
		bool flag = Apply(() =>
		{
			Document.RenameObject(id, name);
		});
		if (flag)
		{
			OutlinerVersion++;
			ElementVersion++;
			RoadVersion++;
			TrafficVersion++;
			ElevatorVersion++;
		}
		return flag;
	}

	public bool MoveInto(IReadOnlyCollection<string> objects, IReadOnlyCollection<string> folders, string? target, string? before = null)
	{
		if (target != null && !Outliner.Folders.ContainsKey(target))
		{
			return false;
		}
		List<string> members = (from i in MembersOf(target)
			select i.Id into id
			where !objects.Contains(id)
			select id).ToList();
		int num = ((before == null) ? members.Count : members.IndexOf(before));
		if (num < 0)
		{
			num = members.Count;
		}
		HashSet<string> hashSet = (from i in OutlinerItems()
			select i.Id).ToHashSet(StringComparer.Ordinal);
		members.InsertRange(num, objects.Where(hashSet.Contains));
		List<string> siblings = (from f in Outliner.ChildFolders(target)
			select f.Id into id
			where !folders.Contains(id)
			select id).ToList();
		siblings.AddRange(folders);
		string name;
		if (folders.Count > 0 && objects.Count == 0)
		{
			name = Loc.T("Move folder");
		}
		else
		{
			name = ((objects.Count + folders.Count == 1) ? Loc.T("Move to folder") : Loc.F("Move {0} items", objects.Count + folders.Count));
		}
		return EditOutliner((ProjectOutliner o) => o.MoveFolders(folders, target).MoveObjects(objects, target).Reorder(siblings, members), name);
	}

	public bool DeleteFolder(string id, bool withContents)
	{
		if (!Outliner.Folders.ContainsKey(id))
		{
			return false;
		}
		if (withContents)
		{
			string[] source = ObjectsIn(id).Where((string o) =>
			{
				ScenePlacement scenePlacement = Document.TryGetObject(o);
				return ((object)scenePlacement != null && scenePlacement.CanEdit && !scenePlacement.Deleted) || Document.Project.Changes.Roads.ContainsKey(o) || TrafficEdits.ContainsKey(o) || Elevators.ContainsKey(o);
			}).ToArray();
			HashSet<string> lanes = source.Where(TrafficEdits.ContainsKey).ToHashSet(StringComparer.Ordinal);
			if (lanes.Count > 0 && TrafficReady())
			{
				foreach (string item in lanes)
				{
					if ((object)Lane(item) != null && !IsLaneDeleted(item))
					{
						DeleteLane(item, TrafficKeys.IsCreated(item));
					}
				}
			}
			foreach (string road in source.Where(Document.Project.Changes.Roads.ContainsKey))
			{
				Apply(() =>
				{
					Document.DeleteRoad(road);
				});
			}
			string[] array = source.Where(Elevators.ContainsKey).ToArray();
			foreach (string lift in array)
			{
				Apply(() =>
				{
					Document.DeleteElevator(lift);
				});
			}
			string[] rest = source.Where((string o) => !Document.Project.Changes.Roads.ContainsKey(o) && !lanes.Contains(o) && !Document.Elevators.ContainsKey(o)).ToArray();
			if (rest.Length != 0 && !Apply(() =>
			{
				Document.DeleteMany(rest);
			}))
			{
				return false;
			}
			Select(null, recordHistory: false);
			RoadVersion++;
			return EditOutliner((ProjectOutliner o) => o.DeleteSubtree(id), Loc.T("Delete folder"));
		}
		if (ActiveFolder == id)
		{
			ActiveFolder = Outliner.Folders[id].Parent;
		}
		return EditOutliner((ProjectOutliner o) => o.DeleteFolder(id), Loc.T("Delete folder"));
	}

	public int SelectFolder(string folder)
	{
		string[] array = ObjectsIn(folder).Where((string id) =>
		{
			ScenePlacement scenePlacement = Document.TryGetObject(id);
			return (object)scenePlacement != null && !scenePlacement.Deleted;
		}).ToArray();
		SelectMany(array);
		return array.Length;
	}

	public void FocusObject(string id)
	{
		if (Document.Project.Changes.Roads.TryGetValue(id, out RoadDefinition value))
		{
			SelectRoad(value.Id, 0);
			FrameRoad(value);
			return;
		}
		if (TrafficEdits.ContainsKey(id))
		{
			SelectLane(id);
			FrameLane(id);
			return;
		}
		if (Elevators.TryGetValue(id, out ElevatorDefinition value2))
		{
			SelectElevator(id);
			FrameElevator(value2);
			return;
		}
		if ((object)Document.TryGetObject(id) != null)
		{
			Select(id);
			FrameSelection();
			return;
		}
		Vector3? vector = OutlinerItems().FirstOrDefault((OutlinerItem i) => i.Id == id)?.Position;
		if (vector.HasValue)
		{
			Vector3 valueOrDefault = vector.GetValueOrDefault();
			CameraBookmark cameraBookmark = CurrentView("Outliner");
			GoTo(cameraBookmark with
			{
				X = valueOrDefault.X - 12f * MathF.Sin(cameraBookmark.Yaw),
				Y = valueOrDefault.Y + 12f * MathF.Cos(cameraBookmark.Yaw),
				Z = valueOrDefault.Z + 8f,
				Pitch = 0.45f
			});
			Select(id);
		}
	}

	private IReadOnlyList<ScenePlacement> CachedSelection()
	{
		(long, long) tuple = (SelectionVersion, Document.Revision);
		(long, long) tuple2 = tuple;
		(long, long) selectionCacheKey = _selectionCacheKey;
		if (tuple2.Item1 != selectionCacheKey.Item1 || tuple2.Item2 != selectionCacheKey.Item2)
		{
			_selectionCache = SelectedObjects();
			_selectionCacheKey = tuple;
		}
		return _selectionCache;
	}

	public void UpdateHover(Vector2? pixel, Vector2 viewport)
	{
		HoverId = null;
		_hover = null;
		object hoverLabel;
		if (Layer == EditLayer.Scene)
		{
			_hoverShape = null;
			HoverLabel = null;
		}
		else
		{
			if (Layer == EditLayer.Navigation)
			{
				_hoverShape = null;
				UpdateNavigationHover(pixel, viewport);
				return;
			}
			if (Layer == EditLayer.Interior)
			{
				object hoverShape;
				if (pixel.HasValue)
				{
					Vector2 valueOrDefault = pixel.GetValueOrDefault();
					hoverShape = PickInterior(valueOrDefault, viewport);
				}
				else
				{
					hoverShape = null;
				}
				_hoverShape = (string?)hoverShape;
				string hoverShape2 = _hoverShape;
				if (hoverShape2 != null && Elements.TryGetValue(hoverShape2, out AuthoredElement value))
				{
					InteriorSettings interior = value.Properties.Interior;
					if ((object)interior != null)
					{
						hoverLabel = value.Name + "\n" + DescribeInterior(interior, value.Transform.Scale);
						goto IL_00d4;
					}
				}
				hoverLabel = null;
				goto IL_00d4;
			}
			if (Layer == EditLayer.Zone)
			{
				object hoverShape3;
				if (pixel.HasValue)
				{
					Vector2 valueOrDefault2 = pixel.GetValueOrDefault();
					hoverShape3 = PickZone(valueOrDefault2, viewport);
				}
				else
				{
					hoverShape3 = null;
				}
				_hoverShape = (string?)hoverShape3;
				string hoverShape4 = _hoverShape;
				HoverLabel = ((hoverShape4 != null) ? ZoneLabel(hoverShape4) : null);
				return;
			}
			UpdateLayerHover(pixel, viewport);
		}
		object hoverLabel2;
		if (PopulationMode && Layer == EditLayer.Scene)
		{
			object hoverId;
			if (pixel.HasValue)
			{
				Vector2 valueOrDefault3 = pixel.GetValueOrDefault();
				hoverId = IconAt(valueOrDefault3)?.Id;
			}
			else
			{
				hoverId = null;
			}
			HoverId = (string?)hoverId;
			string hoverId2 = HoverId;
			if (hoverId2 != null)
			{
				ScenePlacement scenePlacement = Document.TryGetObject(hoverId2);
				if ((object)scenePlacement != null)
				{
					hoverLabel2 = scenePlacement.Name;
					goto IL_01ac;
				}
			}
			hoverLabel2 = null;
			goto IL_01ac;
		}
		if (Layer == EditLayer.Collision || _hoverShape != null || !pixel.HasValue)
		{
			return;
		}
		Vector2 valueOrDefault4 = pixel.GetValueOrDefault();
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault5 = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(valueOrDefault4, viewport, valueOrDefault5.View, valueOrDefault5.Projection);
			(DrawnPlacement, float)? tuple = NearestDrawn(ray, valueOrDefault5);
			if (tuple.HasValue)
			{
				(DrawnPlacement, float) valueOrDefault6 = tuple.GetValueOrDefault();
				HoverId = valueOrDefault6.Item1.Id;
				_hover = (valueOrDefault6.Item1.MeshHash, valueOrDefault5.Absolute(valueOrDefault6.Item1.RelativeModel));
			}
		}
		return;
		IL_01ac:
		HoverLabel = (string?)hoverLabel2;
		return;
		IL_00d4:
		HoverLabel = (string?)hoverLabel;
	}

	private static void AddRadius(List<DebugLine> lines, Vector3 p, DebugMarker marker)
	{
		float radius = marker.Radius;
		if (!(radius > 0.2f) || !(radius < 80f))
		{
			return;
		}
		Vector4 color = marker.Color;
		color.W = 0.7f;
		Vector4 vector = color;
		for (int i = 0; i < 48; i++)
		{
			float t = (float)i * ((float)Math.PI * 2f) / 48f;
			float t2 = (float)(i + 1) * ((float)Math.PI * 2f) / 48f;
			for (int j = 0; j < 3; j++)
			{
				Vector3 a = p + Ring(t, j);
				Vector3 b = p + Ring(t2, j);
				Vector4 color2;
				if (j != 0)
				{
					color = vector;
					color.W = 0.35f;
					color2 = color;
				}
				else
				{
					color2 = vector;
				}
				lines.Add(new DebugLine(a, b, color2));
			}
		}
		Vector3 Ring(float x, int plane)
		{
			return plane switch
			{
				0 => new Vector3(MathF.Cos(x), 0f, MathF.Sin(x)), 
				1 => new Vector3(MathF.Cos(x), MathF.Sin(x), 0f), 
				_ => new Vector3(0f, MathF.Cos(x), MathF.Sin(x)), 
			} * marker.Radius;
		}
	}

	private void BuildOverlays()
	{
		_renderer.SceneLines.Clear();
		_renderer.OverlayLines.Clear();
		_renderer.XrayLines.Clear();
		_renderer.OverlayFills.Clear();
		if (ShowSelectionBounds)
		{
			foreach (ScenePlacement item2 in CachedSelection().Take(512))
			{
				if (!item2.Deleted)
				{
					Bounds3? bounds = EntityBounds(item2, (_previews != null && _previews.TryGetValue(item2.Id, out var value)) ? value : item2.Transform);
					if (bounds.HasValue)
					{
						Bounds3 valueOrDefault = bounds.GetValueOrDefault();
						D3DRenderer.AddBox(_renderer.OverlayLines, valueOrDefault, Matrix4x4.Identity, (item2.Id == SelectedId) ? PrimaryLine : SelectionLine);
						continue;
					}
				}
				if (!item2.Deleted && (object)item2.Mesh != null && _assets.TryGetValue(MeshKeyFor(item2.Id, item2.Mesh), out MeshAsset value2))
				{
					PlacementTransform placementTransform = ((_previews != null && _previews.TryGetValue(item2.Id, out var value3)) ? value3 : item2.Transform);
					D3DRenderer.AddBox(_renderer.OverlayLines, value2.Bounds, placementTransform.ViewMatrix, (item2.Id == SelectedId) ? PrimaryLine : SelectionLine);
				}
			}
			(ulong, Matrix4x4)? hover = _hover;
			if (hover.HasValue)
			{
				(ulong, Matrix4x4) valueOrDefault2 = hover.GetValueOrDefault();
				if (HoverId != null && !IsSelected(HoverId) && _assets.TryGetValue(valueOrDefault2.Item1, out MeshAsset value4))
				{
					D3DRenderer.AddBox(_renderer.OverlayLines, value4.Bounds, valueOrDefault2.Item2, HoverLine);
				}
			}
		}
		BuildCollisionOverlay();
		BuildOccluderOverlay();
		BuildNavigationOverlay();
		BuildInteriorOverlay();
		BuildZoneOverlay();
		int count = _selection.Count;
		if (count > 0 && count <= 64)
		{
			foreach (SectorRender value9 in _sectorRender.Values)
			{
				MarkerEntry[] markers = value9.Markers;
				for (count = 0; count < markers.Length; count++)
				{
					MarkerEntry markerEntry = markers[count];
					bool flag = _selectionSet.Contains(markerEntry.Id);
					if (flag)
					{
						string kind = markerEntry.Marker.Kind;
						bool flag2 = ((kind == "Light" || kind == "Sound") ? true : false);
						flag = flag2;
					}
					if (flag)
					{
						AddRadius(_renderer.OverlayLines, (_previews != null && _previews.TryGetValue(markerEntry.Id, out var value5)) ? Coordinates.GameToView(value5.Position) : markerEntry.Position, markerEntry.Marker);
					}
				}
			}
		}
		BuildRoadOverlay();
		BuildTrafficOverlay();
		BuildElementOverlay();
		BuildPuppetOverlay();
		BuildDoorOverlay();
		BuildElevatorOverlay();
		long timestamp = Stopwatch.GetTimestamp();
		BuildMeshEditOverlay();
		if (MeshEditing)
		{
			FrameProfile.Record("meshedit.overlay", Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
		}
		if (!ShowSectorBounds || (object)Catalog == null)
		{
			return;
		}
		if (_sectorBounds == null)
		{
			_sectorBounds = (from d in Catalog.Descriptors
				where d.HasValidBounds
				group d by d.Sector.Hash).ToDictionary((IGrouping<ulong, StreamingDescriptor> g) => g.Key, (IGrouping<ulong, StreamingDescriptor> g) => (GameBounds: g.First().GameBounds, Level: g.First().Level));
		}
		foreach (ulong key in Document.ResidentSectors.Keys)
		{
			if (_sectorBounds.TryGetValue(key, out (Bounds3, byte) value6))
			{
				Bounds3 item = value6.Item1;
				Vector3 value7 = Coordinates.GameToView(item.Min);
				Vector3 value8 = Coordinates.GameToView(item.Max);
				D3DRenderer.AddBox(_renderer.SceneLines, new Bounds3(Vector3.Min(value7, value8), Vector3.Max(value7, value8)), Matrix4x4.Identity, LevelLines[Math.Min(value6.Item2, LevelLines.Length - 1)]);
			}
		}
	}

	public (PlacementTransform Transform, string With)? LinedUp(ulong meshHash, PlacementTransform transform, string? self = null)
	{
		if (_assets.TryGetValue(meshHash, out MeshAsset value))
		{
			CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
			if (renderedWorldCamera.HasValue)
			{
				CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
				Matrix4x4 model = valueOrDefault.Relative(transform.ViewMatrix);
				InstanceBounds instanceBounds = InstanceBounds.From(value.Bounds, model);
				float num = instanceBounds.Extents.Length() + 3.5f;
				List<EdgeAlignment.Neighbour> list = new List<EdgeAlignment.Neighbour>();
				List<string> list2 = new List<string>();
				int visibleCount = _renderer.VisibleCount;
				for (int i = 0; i < visibleCount; i++)
				{
					if (list.Count >= 400)
					{
						break;
					}
					InstanceBounds instanceBounds2 = _renderer.VisibleBounds(i);
					Vector3 extents = instanceBounds2.Extents;
					if (extents == Vector3.Zero || MathF.Max(extents.X, MathF.Max(extents.Y, extents.Z)) > 40f || Vector3.Distance(instanceBounds2.Center - valueOrDefault.Origin, instanceBounds.Center) > num + extents.Length())
					{
						continue;
					}
					DrawnPlacement? drawnPlacement = _renderer.VisibleAt(i);
					if (!drawnPlacement.HasValue)
					{
						continue;
					}
					DrawnPlacement valueOrDefault2 = drawnPlacement.GetValueOrDefault();
					if (!(valueOrDefault2.Id == self) && !LightGradient.IsMesh(valueOrDefault2.MeshHash) && _assets.TryGetValue(valueOrDefault2.MeshHash, out MeshAsset value2))
					{
						ScenePlacement scenePlacement = Document.TryGetObject(valueOrDefault2.Id);
						if ((object)scenePlacement != null && !scenePlacement.Deleted && !(scenePlacement.Original?.Source.NodeType == "worldFoliageNode"))
						{
							list.Add(new EdgeAlignment.Neighbour(value2.Bounds, valueOrDefault2.RelativeModel, (valueOrDefault2.MeshHash != meshHash) ? (((object)scenePlacement.Added != null) ? 1 : 2) : 0));
							list2.Add(valueOrDefault2.Id);
						}
					}
				}
				EdgeAlignment.Result? result = EdgeAlignment.Align(value.Bounds, model, list);
				if (result.HasValue)
				{
					EdgeAlignment.Result valueOrDefault3 = result.GetValueOrDefault();
					PlacementTransform item = EdgeAlignment.Apply(transform, valueOrDefault3);
					ScenePlacement scenePlacement2 = Document.TryGetObject(list2[valueOrDefault3.Neighbour]);
					return (item, ((object)scenePlacement2 != null) ? DisplayName(scenePlacement2) : "");
				}
				return null;
			}
		}
		return null;
	}

	private void LineUpPending()
	{
		(string, ulong, double)? lineUpPending = _lineUpPending;
		if (!lineUpPending.HasValue)
		{
			return;
		}
		(string, ulong, double) valueOrDefault = lineUpPending.GetValueOrDefault();
		if (!(_now > valueOrDefault.Item3))
		{
			ScenePlacement scenePlacement = Document.TryGetObject(valueOrDefault.Item1);
			if ((object)scenePlacement != null && (object)scenePlacement.Added != null)
			{
				if (!_assets.ContainsKey(valueOrDefault.Item2))
				{
					return;
				}
				_lineUpPending = null;
				(PlacementTransform, string)? tuple = LinedUp(valueOrDefault.Item2, scenePlacement.Transform, valueOrDefault.Item1);
				if (tuple.HasValue)
				{
					(PlacementTransform, string) valueOrDefault2 = tuple.GetValueOrDefault();
					if (Document.AmendAdded(valueOrDefault.Item1, valueOrDefault2.Item1))
					{
						_sceneDirty = true;
						Status = Loc.F("Added {0}, lined up with {1} (hold Alt to place freely).", scenePlacement.Name, valueOrDefault2.Item2);
					}
				}
				return;
			}
		}
		_lineUpPending = null;
	}

	public void SetPopulationLibrary(PopulationCatalog? catalog)
	{
		PopulationLibrary = catalog;
		_populationCharacters = catalog?.Characters.ToDictionary((PopulationCharacter c) => c.Record, StringComparer.Ordinal) ?? new Dictionary<string, PopulationCharacter>(StringComparer.Ordinal);
		if ((object)catalog != null)
		{
			foreach (PopulationCharacter character in catalog.Characters)
			{
				_populationCharacters.TryAdd($"TweakDBID.x{PopulationNodes.Record(character.Record):X}", character);
			}
		}
		_sceneDirty = true;
		ElementVersion++;
	}

	public PopulationCharacter? PopulationCharacter(string record)
	{
		return _populationCharacters.GetValueOrDefault(record);
	}

	public Task LoadPopulationDataAsync()
	{
		GameArchiveIndex index = Index;
		if (index == null)
		{
			return Task.CompletedTask;
		}
		if (_populationLibraryIndex == index && _populationLibraryTask != null)
		{
			return _populationLibraryTask;
		}
		_populationLibraryIndex = index;
		SetPopulationLibrary(null);
		NativeCrowdProfiles = ImmutableArray<NativeCrowdProfile>.Empty;
		PopulationLibraryError = "";
		return _populationLibraryTask = Load();
		async Task Load()
		{
			_ = 1;
			try
			{
				PopulationCatalog populationLibrary = await Task.Run(() => PopulationCatalog.Load(index, _shutdown.Token));
				if (Index == index)
				{
					SetPopulationLibrary(populationLibrary);
					ImmutableArray<NativeCrowdProfile> nativeCrowdProfiles = await Task.Run(() => CrowdProfiles.Load(index), _shutdown.Token);
					if (Index == index)
					{
						NativeCrowdProfiles = nativeCrowdProfiles;
					}
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				if (Index == index)
				{
					PopulationLibraryError = ex2.Message;
				}
			}
		}
	}

	private void EnsurePopulationVisuals()
	{
		if (Index != null && (PopulationMode || Elements.Values.Any((AuthoredElement e) => (object)e.Properties.Npc != null)))
		{
			LoadPopulationDataAsync();
		}
	}

	public bool MatchesPopulationFilter(ElementKind kind)
	{
		if (PopulationRules.IsPopulation(kind))
		{
			if ((object)PopulationLinking == null)
			{
				if (PopulationFilter.HasValue)
				{
					return kind == PopulationFilter;
				}
				return true;
			}
			return kind == ElementKind.Workspot;
		}
		return false;
	}

	private static Vector4 PopulationColor(ElementKind kind)
	{
		return kind switch
		{
			ElementKind.Workspot => new Vector4(0.25f, 0.9f, 0.75f, 1f), 
			ElementKind.Community => new Vector4(0.85f, 0.65f, 1f, 1f), 
			ElementKind.CrowdExclusion => new Vector4(1f, 0.45f, 0.35f, 1f), 
			_ => new Vector4(0.4f, 0.75f, 1f, 1f), 
		};
	}

	public void PreviewPopulationActivity(string id, int entry, int phase, int period, string? spot = null)
	{
		CommunitySettings communitySettings = Document.TryGetObject(id)?.ElementProperties?.Community ?? throw new InvalidOperationException("Select a community.");
		if (entry < 0 || entry >= communitySettings.Entries.Length || phase < 0 || phase >= communitySettings.Entries[entry].Phases.Length || period < 0 || period >= communitySettings.Entries[entry].Phases[phase].Periods.Length)
		{
			throw new InvalidOperationException("The selected resident schedule no longer exists.");
		}
		if (spot != null && !PopulationActivitySpots(communitySettings.Entries[entry].Phases[phase].Periods[period]).Contains(spot))
		{
			throw new InvalidOperationException("The preview workspot is not assigned to this schedule.");
		}
		_populationPreviewSelection = (Id: id, Entry: entry, Phase: phase, Period: period, Spot: spot);
	}

	public ScenePlacement[] PopulationSceneObjects()
	{
		if (_populationObjectsRevision != Document.Revision || _populationObjectsDocument != Document)
		{
			_populationObjectsDocument = Document;
			_populationObjectsRevision = Document.Revision;
			_populationActivityCache.Clear();
			_populationObjects = Elements.Keys.Concat(from p in Document.ResidentSectors.Values.SelectMany((SectorSnapshot s) => s.Placements).Where((SourcePlacement p) =>
				{
					ElementProperties element = p.Element;
					return (object)element != null && PopulationRules.IsPopulation(element.Kind);
				})
				select p.Id).Distinct().Select(Document.TryGetObject)
				.OfType<ScenePlacement>()
				.Where((ScenePlacement p) =>
				{
					if (!p.Deleted)
					{
						ElementProperties elementProperties = p.ElementProperties;
						if ((object)elementProperties != null)
						{
							return PopulationRules.IsPopulation(elementProperties.Kind);
						}
					}
					return false;
				})
				.ToArray();
		}
		return _populationObjects;
	}

	private string PopulationReference(ScenePlacement p)
	{
		if ((object)p.Element == null)
		{
			return $"NodeRef.x{p.Original.PopulationId:X}";
		}
		return NodeReferences.Of(Document.Project, p.Id);
	}

	public string[] PopulationActivitySpots(CommunityPeriod period)
	{
		ScenePlacement[] source = PopulationSceneObjects();
		if (_populationActivityCache.TryGetValue(period, out string[] value))
		{
			return value;
		}
		HashSet<ulong> external = period.ExternalSpotRefs.Select((Func<string, ulong>)((string r) => PopulationNodes.Ref(r))).ToHashSet();
		return _populationActivityCache[period] = (from p in source.Where((ScenePlacement p) =>
			{
				WorkspotSettings workspotSettings = p.ElementProperties?.Workspot;
				return (object)workspotSettings != null && (period.SpotIds.Contains(p.Id) || workspotSettings.Markings.Any(period.Markings.Contains) || external.Contains(PopulationNodes.Ref(PopulationReference(p))));
			})
			select p.Id).ToArray();
	}

	private (CommunityEntry Entry, CommunityPhase Phase, CommunityPeriod Period, string? Spot)? SelectedPopulationSchedule()
	{
		ScenePlacement selected = Selected;
		if ((object)selected != null)
		{
			ElementProperties elementProperties = selected.ElementProperties;
			if ((object)elementProperties != null)
			{
				CommunitySettings community = elementProperties.Community;
				if ((object)community != null)
				{
					(string, int, int, int, string) tuple = ((_populationPreviewSelection.Id == selected.Id) ? _populationPreviewSelection : (selected.Id, 0, 0, 0, null));
					if (tuple.Item2 < 0 || tuple.Item2 >= community.Entries.Length)
					{
						return null;
					}
					CommunityEntry communityEntry = community.Entries[tuple.Item2];
					if (tuple.Item3 < 0 || tuple.Item3 >= communityEntry.Phases.Length)
					{
						return null;
					}
					CommunityPhase communityPhase = communityEntry.Phases[tuple.Item3];
					if (tuple.Item4 < 0 || tuple.Item4 >= communityPhase.Periods.Length || communityPhase.Periods[tuple.Item4].Quantity == 0)
					{
						return null;
					}
					return (communityEntry, communityPhase, communityPhase.Periods[tuple.Item4], tuple.Item5);
				}
			}
		}
		return null;
	}

	private PopulationActivityTarget? SelectedPopulationActivity()
	{
		(CommunityEntry, CommunityPhase, CommunityPeriod, string)? tuple = SelectedPopulationSchedule();
		if (tuple.HasValue)
		{
			(CommunityEntry, CommunityPhase, CommunityPeriod, string) valueOrDefault = tuple.GetValueOrDefault();
			string[] array = PopulationActivitySpots(valueOrDefault.Item3);
			string item = valueOrDefault.Item4;
			string text = ((item != null && array.Contains(item)) ? item : array.FirstOrDefault());
			if (text != null)
			{
				ScenePlacement scenePlacement = Document.TryGetObject(text);
				if ((object)scenePlacement != null)
				{
					return new PopulationActivityTarget(scenePlacement, valueOrDefault.Item1.CharacterRecord, valueOrDefault.Item2.Appearances.FirstOrDefault() ?? "default");
				}
			}
			return null;
		}
		return null;
	}

	public void BeginPopulationLink(string id, int entry = 0, int phase = 0, int period = 0)
	{
		ElementKind? elementKind = Document.TryGetObject(id)?.ElementProperties?.Kind;
		bool flag;
		if (elementKind.HasValue)
		{
			ElementKind valueOrDefault = elementKind.GetValueOrDefault();
			if ((uint)(valueOrDefault - 13) <= 1u)
			{
				flag = true;
				goto IL_0058;
			}
		}
		flag = false;
		goto IL_0058;
		IL_0058:
		if (flag)
		{
			ArmElement(null);
			PopulationLinking = new PopulationLink(id, entry, phase, period);
			Status = Loc.T("Click a workspot in the scene to assign it. Esc to cancel.");
		}
	}

	public void CancelPopulationLink()
	{
		PopulationLinking = null;
		Status = "";
	}

	private bool TryPopulationLink(string? id)
	{
		PopulationLink link = PopulationLinking;
		if ((object)link == null)
		{
			return false;
		}
		if (id == null)
		{
			CancelPopulationLink();
			return false;
		}
		ScenePlacement scenePlacement = Document.TryGetObject(id);
		if ((object)scenePlacement != null)
		{
			ElementProperties elementProperties = scenePlacement.ElementProperties;
			if ((object)elementProperties != null && elementProperties.Kind == ElementKind.Workspot)
			{
				string linked = null;
				if (Apply(() =>
				{
					linked = Document.AssignPopulationWorkspot(link.SourceId, id, link.Entry, link.Phase, link.Period);
				}))
				{
					PopulationLinking = null;
					Select(linked);
					ElementVersion++;
					Status = Loc.F("Activity assigned: {0}", scenePlacement.Name);
				}
				return true;
			}
		}
		return false;
	}

	private void BuildPopulationOverlay()
	{
		if (!PopulationMode && !CachedSelection().Any((ScenePlacement p) =>
		{
			ElementProperties elementProperties2 = p.ElementProperties;
			return (object)elementProperties2 != null && PopulationRules.IsPopulation(elementProperties2.Kind);
		}))
		{
			return;
		}
		Vector3 value = Coordinates.ViewToGame(Camera.Eye);
		IEnumerable<ScenePlacement> enumerable = CachedSelection().AsEnumerable();
		if (PopulationMode)
		{
			string hoverId = HoverId;
			if (hoverId != null && !IsSelected(hoverId))
			{
				ScenePlacement scenePlacement = Document.TryGetObject(hoverId);
				if ((object)scenePlacement != null)
				{
					enumerable = enumerable.Append(scenePlacement);
				}
			}
		}
		foreach (ScenePlacement item2 in enumerable)
		{
			if (item2.Deleted)
			{
				continue;
			}
			ElementProperties elementProperties = item2.ElementProperties;
			if ((object)elementProperties == null || !PopulationRules.IsPopulation(elementProperties.Kind) || !IsShown(item2.Id))
			{
				continue;
			}
			PlacementTransform t = At(item2);
			bool flag = IsSelected(item2.Id);
			Vector4 vector = PopulationColor(elementProperties.Kind);
			vector.W = (flag ? 1f : 0.65f);
			Vector4 color = vector;
			CrowdExclusionSettings crowdExclusion = elementProperties.CrowdExclusion;
			if ((object)crowdExclusion != null)
			{
				for (int num = 0; num < crowdExclusion.Outline.Length; num++)
				{
					Vector3 vector2 = crowdExclusion.Outline[num];
					Vector3 vector3 = crowdExclusion.Outline[(num + 1) % crowdExclusion.Outline.Length];
					Vector3 vector4 = Vector3.UnitZ * crowdExclusion.Height;
					Line(Point(vector2), Point(vector3), color);
					Line(Point(vector2 + vector4), Point(vector3 + vector4), color);
					Line(Point(vector2), Point(vector2 + vector4), color);
				}
			}
			else
			{
				ElementKind kind = elementProperties.Kind;
				if ((uint)(kind - 12) <= 1u)
				{
					Line(Point(new Vector3(-0.3f, -0.3f, 0.02f)), Point(new Vector3(0.3f, -0.3f, 0.02f)), color);
					Line(Point(new Vector3(0.3f, -0.3f, 0.02f)), Point(new Vector3(0.3f, 0.3f, 0.02f)), color);
					Line(Point(new Vector3(0.3f, 0.3f, 0.02f)), Point(new Vector3(-0.3f, 0.3f, 0.02f)), color);
					Line(Point(new Vector3(-0.3f, 0.3f, 0.02f)), Point(new Vector3(-0.3f, -0.3f, 0.02f)), color);
					Line(Point(new Vector3(0f, 0f, 0.02f)), Point(new Vector3(0f, 0.9f, 0.02f)), color);
					Line(Point(new Vector3(0f, 0.9f, 0.02f)), Point(new Vector3(-0.15f, 0.65f, 0.02f)), color);
					Line(Point(new Vector3(0f, 0.9f, 0.02f)), Point(new Vector3(0.15f, 0.65f, 0.02f)), color);
					if (elementProperties.Kind == ElementKind.NpcSpawner)
					{
						Line(t.Position, Point(new Vector3(0f, 0f, 1.7f)), color);
					}
				}
			}
			if (!ShowPopulationLinks || !(item2.Id == SelectedId))
			{
				continue;
			}
			(CommunityEntry, CommunityPhase, CommunityPeriod, string)? tuple = SelectedPopulationSchedule();
			if (!tuple.HasValue)
			{
				continue;
			}
			(CommunityEntry, CommunityPhase, CommunityPeriod, string) valueOrDefault = tuple.GetValueOrDefault();
			Vector3 vector5 = t.Position + Vector3.UnitZ;
			CommunityPeriod item = valueOrDefault.Item3;
			string[] array = PopulationActivitySpots(item);
			foreach (string id in array)
			{
				ScenePlacement scenePlacement2 = Document.TryGetObject(id);
				if ((object)scenePlacement2 != null)
				{
					Vector3 vector6 = At(scenePlacement2).Position + Vector3.UnitZ * 0.12f;
					float num3 = Math.Clamp(PopulationMarkerRange, 10f, 150f);
					if (IsShown(id) && Vector3.DistanceSquared(vector6, value) <= num3 * num3 && Vector3.DistanceSquared(vector5, value) <= num3 * num3)
					{
						Line(vector5, vector6, color);
					}
					if (item.Sequence)
					{
						vector5 = vector6;
					}
				}
			}
			Vector3 Point(Vector3 local)
			{
				return Vector3.Transform(local, t.GameMatrix);
			}
		}
		PlacementTransform At(ScenePlacement e)
		{
			return _previews?.GetValueOrDefault(e.Id) ?? e.Transform;
		}
		void Line(Vector3 a, Vector3 b, Vector4 color2)
		{
			_renderer.OverlayLines.Add(new DebugLine(Coordinates.GameToView(a), Coordinates.GameToView(b), color2));
		}
	}

	public object PuppetState()
	{
		bool puppetEnabled = PuppetEnabled;
		string? item = _puppetKey.Id;
		string body = PuppetBody.ToString();
		bool puppetReady = PuppetReady;
		bool puppetLoading = PuppetLoading;
		string puppetStatus = PuppetStatus;
		string[] puppetDiagnostics = PuppetDiagnostics;
		double time = PuppetPlayback.Time;
		double puppetDuration = PuppetDuration;
		bool playing = PuppetPlayback.Playing;
		bool loop = PuppetPlayback.Loop;
		double speed = PuppetPlayback.Speed;
		float puppetOpacity = PuppetOpacity;
		bool puppetSkeletonVisible = PuppetSkeletonVisible;
		bool puppetXray = PuppetXray;
		string animation = PuppetOption?.Id;
		string source = _puppetClip?.Resource;
		string rig = _puppetClip?.Rig;
		string model = _puppetModel?.Name;
		string modelRig = _puppetModel?.Rig;
		string character = SelectedPopulationActivity()?.Record;
		var options = PuppetOptions.Select((NifAnimationOption o) => new
		{
			id = o.Id,
			name = o.Animation,
			phase = o.Phase,
			bank = o.Bank,
			workspot = o.Workspot
		});
		long puppetGpuBytes = _renderer.PuppetGpuBytes;
		int triangles = _puppetModel?.TriangleCount ?? 0;
		PuppetPose pose = _puppetPose;
		return new
		{
			enabled = puppetEnabled,
			target = item,
			body = body,
			ready = puppetReady,
			loading = puppetLoading,
			status = puppetStatus,
			diagnostics = puppetDiagnostics,
			time = time,
			duration = puppetDuration,
			playing = playing,
			loop = loop,
			speed = speed,
			opacity = puppetOpacity,
			skeleton = puppetSkeletonVisible,
			xray = puppetXray,
			animation = animation,
			source = source,
			rig = rig,
			model = model,
			modelRig = modelRig,
			character = character,
			options = options,
			gpuBytes = puppetGpuBytes,
			triangles = triangles,
			bones = ((pose == null) ? new Dictionary<string, float[]>() : pose.Skeleton.ByName.Where((KeyValuePair<string, int> b) =>
			{
				string key = b.Key;
				if (key != null)
				{
					int length = key.Length;
					if (length != 4)
					{
						if (length != 8)
						{
							if (length == 9)
							{
								char c = key[5];
								if (c != 'F')
								{
									if (c == 'H' && key == "RightHand")
									{
										goto IL_00d2;
									}
								}
								else if (key == "RightFoot")
								{
									goto IL_00d2;
								}
							}
						}
						else
						{
							char c = key[4];
							if (c != 'F')
							{
								if (c == 'H' && key == "LeftHand")
								{
									goto IL_00d2;
								}
							}
							else if (key == "LeftFoot")
							{
								goto IL_00d2;
							}
						}
					}
					else
					{
						char c = key[1];
						if (c != 'e')
						{
							if (c != 'i')
							{
								if (c == 'o' && key == "Root")
								{
									goto IL_00d2;
								}
							}
							else if (key == "Hips")
							{
								goto IL_00d2;
							}
						}
						else if (key == "Head")
						{
							goto IL_00d2;
						}
					}
				}
				return false;
				IL_00d2:
				return true;
			}).ToDictionary((KeyValuePair<string, int> b) => b.Key, (KeyValuePair<string, int> b) =>
			{
				Vector3 vector = Coordinates.ViewToGame(Vector3.Transform(pose.World[b.Value].Translation, _puppetTransform));
				return new float[3] { vector.X, vector.Y, vector.Z };
			}))
		};
	}

	public void ChoosePuppetAnimation(string id)
	{
		if (!PuppetOptions.Any((NifAnimationOption o) => o.Id == id))
		{
			throw new ArgumentException("Unknown NIF preview animation.");
		}
		_puppetChoice = id;
	}

	public void SeekPuppet(double time)
	{
		PuppetPlayback.Playing = false;
		PuppetPlayback.Seek(time, PuppetDuration);
		SamplePuppetPose();
	}

	public void RefreshPuppet()
	{
		UpdatePuppet(double.IsFinite(_puppetTime) ? _puppetTime : 0.0);
	}

	public void FramePuppet()
	{
		PuppetPose puppetPose = _puppetPose;
		if (puppetPose != null)
		{
			PuppetModel puppetModel = _puppetModel;
			if ((object)puppetModel != null)
			{
				Camera.Fit(PuppetDeformation.Bounds(puppetModel, puppetPose, _puppetTransform), (float)_renderer.SceneWidth / (float)Math.Max(1, _renderer.SceneHeight), anyYaw: false, 1.2f);
			}
		}
	}

	private void UpdatePuppet(double now)
	{
		ScenePlacement selected = Selected;
		PopulationActivityTarget actor = (PuppetEnabled ? SelectedPopulationActivity() : null);
		PopulationCharacter character = (((object)actor == null) ? null : PopulationCharacter(actor.Record));
		NifInteraction nif = ((!PuppetEnabled) ? null : selected?.ElementProperties?.Interaction);
		string workspot = actor?.Spot.ElementProperties?.Resource ?? ((PuppetEnabled && (object)selected != null && selected.ElementProperties?.Kind == ElementKind.Workspot) ? selected.ElementProperties.Resource : null);
		bool flag = (object)nif != null || workspot != null;
		(GameArchiveIndex, string, string, PuppetBody, string) tuple = (Index, flag ? selected.Id : null, ((object)actor != null) ? (workspot + "|" + actor.Spot.Id + "|" + actor.Record + "|" + actor.Appearance + "|" + character?.Template) : (workspot ?? (((object)nif == null) ? null : (nif.Type + "|" + nif.SettingsJson))), PuppetBody, _puppetChoice);
		if (_puppetKey.Id != tuple.Item2)
		{
			_puppetChoice = null;
			tuple.Item5 = null;
		}
		var (gameArchiveIndex, text, text2, puppetBody, text3) = tuple;
		var (gameArchiveIndex2, text4, text5, puppetBody2, text6) = _puppetKey;
		if (gameArchiveIndex != gameArchiveIndex2 || text != text4 || text2 != text5 || puppetBody != puppetBody2 || text3 != text6)
		{
			_puppetKey = tuple;
			_puppetCancellation?.Cancel();
			_puppetCancellation?.Dispose();
			_puppetCancellation = null;
			_puppetTask = null;
			_puppetPose = null;
			_puppetClip = null;
			_puppetModel = null;
			PuppetOption = null;
			PuppetOptions = Array.Empty<NifAnimationOption>();
			PuppetDuration = 0.0;
			PuppetPlayback.Seek(0.0, 0.0);
			PuppetDiagnostics = Array.Empty<string>();
			PuppetVersion++;
			if (!flag)
			{
				PuppetStatus = "";
			}
			else if ((object)nif != null && !NifCatalog.Get(nif.Type).Workspot)
			{
				PuppetStatus = Loc.T("This interaction has no character animation.");
			}
			else
			{
				GameArchiveIndex index = Index;
				if (index == null)
				{
					PuppetStatus = Loc.T("Choose a game installation to preview animations.");
				}
				else
				{
					PuppetStatus = Loc.T("Loading character and animation…");
					_puppetCancellation = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
					CancellationToken cancellation = _puppetCancellation.Token;
					PuppetBody body = PuppetBody;
					string choice = _puppetChoice;
					_puppetTask = Task.Run(async () =>
					{
						await _puppetWorker.WaitAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false);
						try
						{
							if (_puppetCacheIndex != index)
							{
								_puppetCacheIndex = index;
								_puppetModels.Clear();
								_puppetClips.Clear();
								_puppetResolver = new NifAnimationResolver(index);
							}
							PuppetModelSource puppetModelSource = (((object)character == null) ? null : index.CharacterPuppet(character.Template, actor.Appearance));
							if ((object)puppetModelSource != null && puppetModelSource.Rigs.Any((string r) => r.Contains("\\woman_base\\", StringComparison.Ordinal)))
							{
								body = PuppetBody.Female;
							}
							NifAnimationOptions nifAnimationOptions = ((workspot != null) ? _puppetResolver.ResolveWorkspot(workspot, body, cancellation) : _puppetResolver.Resolve(nif, body, null, cancellation));
							if ((object)actor != null && (object)puppetModelSource == null)
							{
								NifAnimationOptions nifAnimationOptions2 = nifAnimationOptions with { };
								string[] diagnostics = nifAnimationOptions.Diagnostics;
								int num3 = 0;
								string[] array2 = new string[1 + diagnostics.Length];
								ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(diagnostics);
								readOnlySpan.CopyTo(new Span<string>(array2).Slice(num3, readOnlySpan.Length));
								num3 += readOnlySpan.Length;
								array2[num3] = "The selected character has no available skin model; showing the standard preview body.";
								nifAnimationOptions2.Diagnostics = array2;
								nifAnimationOptions = nifAnimationOptions2;
							}
							NifAnimationOption nifAnimationOption = nifAnimationOptions.Options.FirstOrDefault((NifAnimationOption o) => o.Id == choice) ?? nifAnimationOptions.Options.FirstOrDefault();
							if ((object)nifAnimationOption == null)
							{
								return new PuppetLoad(null, null, null, nifAnimationOptions);
							}
							PuppetReader puppetReader = new PuppetReader(index);
							string key2 = (((object)puppetModelSource == null) ? body.ToString() : (character.Template + "|" + actor.Appearance));
							if (!_puppetModels.TryGetValue(key2, out PuppetModel value2))
							{
								value2 = puppetReader.ReadModel(puppetModelSource ?? PuppetProfiles.Cyberpunk(body), cancellation);
								if (_puppetModels.Count >= 8)
								{
									_puppetModels.Remove(_puppetModels.Keys.First());
								}
								_puppetModels[key2] = value2;
							}
							string key3 = nifAnimationOption.Bank + "|" + nifAnimationOption.Animation;
							if (!_puppetClips.TryGetValue(key3, out PuppetClip value3))
							{
								value3 = puppetReader.ReadClip(nifAnimationOption.Bank, nifAnimationOption.Animation, rootMotion: true, cancellation);
								if (_puppetClips.Count >= 8)
								{
									_puppetClips.Remove(_puppetClips.Keys.First());
								}
								_puppetClips[key3] = value3;
							}
							cancellation.ThrowIfCancellationRequested();
							return new PuppetLoad(value2, value3, nifAnimationOption, nifAnimationOptions);
						}
						finally
						{
							_puppetWorker.Release();
						}
					}, cancellation);
					_puppetTasks.Add(_puppetTask);
				}
			}
		}
		Task<PuppetLoad> puppetTask = _puppetTask;
		if (puppetTask != null && puppetTask.IsCompleted)
		{
			_puppetTask = null;
			try
			{
				PuppetLoad result = puppetTask.GetAwaiter().GetResult();
				_puppetModel = result.Model;
				_puppetClip = result.Clip;
				PuppetOption = result.Option;
				PuppetOptions = result.Options.Options;
				PuppetDiagnostics = result.Options.Diagnostics.Concat(result.Clip?.Diagnostics ?? Array.Empty<string>()).ToArray();
				PuppetModel model = result.Model;
				_puppetPose = (((object)model != null) ? new PuppetPose(model.Skeleton) : null);
				PuppetClip clip = result.Clip;
				if ((object)clip == null)
				{
					goto IL_05ae;
				}
				NifAnimationOption option = result.Option;
				if ((object)option == null)
				{
					goto IL_05ae;
				}
				double num = Math.Max(0f, clip.Duration - option.ClipFront - option.ClipEnd) * Math.Max(0.001f, option.Stretch);
				PuppetDuration = ((option.Duration > 0f) ? Math.Min(option.Duration, num) : num);
				PuppetStatus = Loc.F("{0} · {1:0.00} s", Loc.T(option.Phase), PuppetDuration);
				goto end_IL_0457;
				IL_05ae:
				PuppetStatus = Loc.T("No playable animation was found for this interaction.");
				end_IL_0457:;
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				PuppetStatus = ex2.Message;
				_puppetPose = null;
			}
			PuppetVersion++;
		}
		Task<PuppetLoad>[] array = _puppetTasks.Where((Task<PuppetLoad> t) => t.IsCompleted && t != _puppetTask).ToArray();
		foreach (Task<PuppetLoad> task in array)
		{
			_ = task.Exception;
			_puppetTasks.Remove(task);
		}
		double elapsed = (double.IsFinite(_puppetTime) ? Math.Clamp(now - _puppetTime, 0.0, 0.1) : 0.0);
		_puppetTime = now;
		if (flag)
		{
			PuppetPose puppetPose = _puppetPose;
			if (puppetPose != null && (object)_puppetClip != null)
			{
				PuppetModel puppetModel = _puppetModel;
				if ((object)puppetModel != null)
				{
					NifAnimationOption puppetOption = PuppetOption;
					if ((object)puppetOption != null)
					{
						PuppetPlayback.Advance(elapsed, PuppetDuration);
						SamplePuppetPose();
						string key = actor?.Spot.Id ?? selected.Id;
						PlacementTransform placementTransform = ((_previews != null && _previews.TryGetValue(key, out var value)) ? value : (actor?.Spot.Transform ?? selected.Transform));
						EulerAngles eulerAngles = EulerAngles.FromQuaternion(placementTransform.Rotation);
						EulerAngles eulerAngles2 = EulerAngles.FromQuaternion(puppetOption.Offset.Rotation);
						PlacementTransform placementTransform2 = new PlacementTransform(placementTransform.Position + Vector3.Transform(puppetOption.Offset.Position, placementTransform.Rotation), new EulerAngles(eulerAngles.Yaw + eulerAngles2.Yaw, eulerAngles.Pitch + eulerAngles2.Pitch, eulerAngles.Roll + eulerAngles2.Roll).ToQuaternion(), Vector3.One);
						_puppetTransform = placementTransform2.ViewMatrix;
						_renderer.Puppets = new _003C_003Ez__ReadOnlySingleElementList<PuppetRenderInstance>(new PuppetRenderInstance(puppetModel, puppetPose, _puppetTransform)
						{
							Opacity = PuppetOpacity,
							Xray = PuppetXray
						});
						return;
					}
				}
			}
		}
		_renderer.Puppets = Array.Empty<PuppetRenderInstance>();
	}

	private void SamplePuppetPose()
	{
		PuppetPose puppetPose = _puppetPose;
		if (puppetPose == null)
		{
			return;
		}
		PuppetClip puppetClip = _puppetClip;
		if ((object)puppetClip != null)
		{
			NifAnimationOption puppetOption = PuppetOption;
			if ((object)puppetOption != null)
			{
				puppetPose.Sample(puppetClip, puppetOption.ClipFront + (float)PuppetPlayback.Time / Math.Max(0.001f, puppetOption.Stretch), puppetOption.RootMotion);
			}
		}
	}

	private void BuildPuppetOverlay()
	{
		if (!PuppetSkeletonVisible)
		{
			return;
		}
		PuppetPose puppetPose = _puppetPose;
		if (puppetPose == null || _renderer.Puppets.Count == 0)
		{
			return;
		}
		for (int i = 0; i < puppetPose.World.Length; i++)
		{
			PuppetBone puppetBone = puppetPose.Skeleton.Bones[i];
			if (puppetBone.Parent >= 0 && !puppetBone.Name.Contains('_') && !puppetBone.Name.StartsWith("Face", StringComparison.Ordinal))
			{
				_renderer.OverlayLines.Add(new DebugLine(Vector3.Transform(puppetPose.World[puppetBone.Parent].Translation, _puppetTransform), Vector3.Transform(puppetPose.World[i].Translation, _puppetTransform), new Vector4(1f, 0.8f, 0.25f, 0.8f)));
			}
		}
	}

	private void StopPuppets()
	{
		_puppetCancellation?.Cancel();
		try
		{
			Task[] array = _puppetTasks.ToArray();
			Task.WaitAll((ReadOnlySpan<Task>)array);
		}
		catch (AggregateException)
		{
		}
		_puppetCancellation?.Dispose();
		_puppetCancellation = null;
		_puppetTasks.Clear();
		_puppetTask = null;
		_puppetKey = default;
		_puppetPose = null;
		_puppetModel = null;
		_puppetClip = null;
		_renderer.Puppets = Array.Empty<PuppetRenderInstance>();
		_puppetModels.Clear();
		_puppetClips.Clear();
		_puppetCacheIndex = null;
		_puppetResolver = null;
	}

	public void RestoreOriginal(IEnumerable<string>? ids = null)
	{
		string[] targets = (ids ?? SelectedIds).Distinct().ToArray();
		if (targets.Any(IsLocked))
		{
			Status = LockedMessage(targets.First(IsLocked));
			return;
		}
		IReadOnlyList<string> restored = Array.Empty<string>();
		if (Apply(() =>
		{
			restored = Document.RestoreOriginal(targets);
		}) && restored.Count != 0)
		{
			EndMeshEditing();
			SelectMany(restored, recordHistory: false);
			RoadVersion++;
			ElementVersion++;
			OutlinerVersion++;
			Status = Loc.T("Original game objects restored. Undo brings back your edits.");
		}
	}

	private List<RoadSnapTarget> SnapTargets()
	{
		(long, int, object, double) roadSnapTargetsKey = (Document.Revision, Document.ResidentSectors.Count, Roads, 0.0);
		if (_roadSnapTargets != null && _roadSnapTargetsKey.Revision == roadSnapTargetsKey.Item1 && _roadSnapTargetsKey.Sectors == roadSnapTargetsKey.Item2 && _roadSnapTargetsKey.Roads == roadSnapTargetsKey.Item3)
		{
			return _roadSnapTargets;
		}
		List<RoadSnapTarget> list = new List<RoadSnapTarget>();
		foreach (RoadDefinition value3 in Roads.Values)
		{
			if (value3.Points.Length >= 2)
			{
				list.Add(new RoadSnapTarget(value3.Points[0], -RoadSpline.StartDirection(value3.Points), value3.Name, value3.Id, Start: true));
				ImmutableArray<Vector3> points = value3.Points;
				list.Add(new RoadSnapTarget(points[points.Length - 1], RoadSpline.EndDirection(value3.Points), value3.Name, value3.Id, Start: false));
			}
		}
		HashSet<string> hashSet = Roads.Values.SelectMany((RoadDefinition r) => r.Replaces).ToHashSet(StringComparer.Ordinal);
		ImmutableDictionary<string, PlacementEdit> modified = Document.Project.Changes.Modified;
		foreach (SectorSnapshot value4 in Document.ResidentSectors.Values)
		{
			foreach (SourcePlacement placement in value4.Placements)
			{
				Matrix4x4 m;
				Matrix4x4 rotation;
				if (!placement.Deformation.IsDefaultOrEmpty && placement.Deformation.Length >= 2 && (object)placement.Mesh != null && RoadBending.IsRoadPiece(placement.Mesh.Path) && !hashSet.Contains(placement.Id) && (!modified.TryGetValue(placement.Id, out var value) || (!value.Deleted && !value.Transform.HasValue)))
				{
					m = placement.Transform.GameMatrix;
					rotation = m;
					rotation.Translation = Vector3.Zero;
					list.Add(new RoadSnapTarget(At(placement.Deformation[0]), -Along(placement.Deformation[0]), placement.Name, null, Start: true));
					ImmutableArray<Matrix4x4> deformation = placement.Deformation;
					Vector3 point = At(deformation[deformation.Length - 1]);
					ImmutableArray<Matrix4x4> deformation2 = placement.Deformation;
					list.Add(new RoadSnapTarget(point, Along(deformation2[deformation2.Length - 1]), placement.Name, null, Start: false));
				}
				Vector3 Along(Matrix4x4 f)
				{
					Vector3 value2 = Vector3.TransformNormal(new Vector3(f.M21, f.M22, f.M23), rotation);
					if (!(value2.LengthSquared() < 1E-08f))
					{
						return Vector3.Normalize(value2);
					}
					return Vector3.UnitY;
				}
				Vector3 At(Matrix4x4 f)
				{
					return Vector3.Transform(f.Translation, m);
				}
			}
		}
		_roadSnapTargetsKey = roadSnapTargetsKey;
		return _roadSnapTargets = list;
	}

	public IEnumerable<RoadSnapTarget> SnapTargetsNear(Vector3 game, float radius)
	{
		return from t in SnapTargets()
			where Vector2.DistanceSquared(new Vector2(t.Point.X, t.Point.Y), new Vector2(game.X, game.Y)) < radius * radius
			select t;
	}

	private (Vector3 Point, Vector3? Direction, int At, bool Prepend, bool Append)? DrawAnchor()
	{
		if (!RoadDrawing)
		{
			return null;
		}
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			int length = selectedRoad.Points.Length;
			if (SelectedRoadPoint == 0 && length > 1)
			{
				return (selectedRoad.Points[0], -RoadSpline.StartDirection(selectedRoad.Points), 0, true, false);
			}
			if (SelectedRoadPoint >= 0 && SelectedRoadPoint < length - 1)
			{
				int selectedRoadPoint = SelectedRoadPoint;
				Vector3 value = selectedRoad.Points[selectedRoadPoint + 1] - selectedRoad.Points[Math.Max(0, selectedRoadPoint - 1)];
				return (selectedRoad.Points[selectedRoadPoint], (value.LengthSquared() > 1E-08f) ? new Vector3?(Vector3.Normalize(value)) : ((Vector3?)null), selectedRoadPoint + 1, false, false);
			}
			ImmutableArray<Vector3> points = selectedRoad.Points;
			return (points[points.Length - 1], RoadSpline.EndDirection(selectedRoad.Points), length, false, true);
		}
		Vector3? roadFirstPoint = _roadFirstPoint;
		if (roadFirstPoint.HasValue)
		{
			Vector3 valueOrDefault = roadFirstPoint.GetValueOrDefault();
			return (valueOrDefault, _roadFirstOutward, 1, false, true);
		}
		return null;
	}

	private Vector3? RoadGroundHit(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Ray3 ray2 = new Ray3(ray.Origin + valueOrDefault.Origin, ray.Direction);
			float? num = Grid.Raycast(ray2, 2500f, null, "road:");
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				return Coordinates.ViewToGame(ray2.Origin + ray2.Direction * valueOrDefault2);
			}
			return Terrain?.Raycast(Coordinates.ViewToGame(ray2.Origin), Coordinates.ViewToGame(ray2.Direction), 2500f);
		}
		return null;
	}

	private float? GroundHeightAt(Vector3 game)
	{
		PlacementGrid grid = Grid;
		Vector3 point = Coordinates.GameToView(game);
		point.Y = game.Z + 60f;
		return grid.Ground(point, 0f, 800f, "road:") ?? Terrain?.HeightAt(new Vector2(game.X, game.Y));
	}

	public RoadCursor? RoadCursorAt(Vector2 pixel, Vector2 viewport, bool shift, bool control, string? excluded = null)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		(Vector3 Point, Vector3? Direction, int At, bool Prepend, bool Append)? anchor;
		string extending;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Vector3? vector = RoadGroundHit(pixel, viewport);
			if (vector.HasValue)
			{
				Vector3 valueOrDefault2 = vector.GetValueOrDefault();
				anchor = DrawAnchor();
				extending = (RoadDrawing ? SelectedRoadId : null);
				RoadSnapTarget roadSnapTarget = null;
				float num = 16f;
				foreach (RoadSnapTarget item4 in SnapTargets())
				{
					if (Skip(item4))
					{
						continue;
					}
					Vector2? vector2 = Project(item4.Point, valueOrDefault, viewport);
					if (vector2.HasValue)
					{
						Vector2 valueOrDefault3 = vector2.GetValueOrDefault();
						if (Vector2.Distance(valueOrDefault3, pixel) < num)
						{
							num = Vector2.Distance(valueOrDefault3, pixel);
							roadSnapTarget = item4;
						}
					}
				}
				if ((object)roadSnapTarget == null)
				{
					float num2 = 2.5f;
					foreach (RoadSnapTarget item5 in SnapTargets())
					{
						if (!Skip(item5))
						{
							float num3 = Vector3.Distance(item5.Point, valueOrDefault2);
							if (num3 < num2)
							{
								num2 = num3;
								roadSnapTarget = item5;
							}
						}
					}
				}
				Vector3 vector3 = valueOrDefault2;
				bool angled = false;
				bool level = false;
				if ((object)roadSnapTarget != null)
				{
					vector3 = roadSnapTarget.Point;
				}
				else
				{
					if (shift && anchor.HasValue)
					{
						(Vector3, Vector3?, int, bool, bool) valueOrDefault4 = anchor.GetValueOrDefault();
						if (Vector2.Distance(new Vector2(valueOrDefault4.Item1.X, valueOrDefault4.Item1.Y), new Vector2(valueOrDefault2.X, valueOrDefault2.Y)) > 0.5f)
						{
							vector3 = RoadGeometry.SnapAngle(valueOrDefault4.Item1, valueOrDefault4.Item2, valueOrDefault2);
							Vector3 vector4 = vector3;
							vector4.Z = GroundHeightAt(vector3) ?? valueOrDefault2.Z;
							vector3 = vector4;
							angled = true;
						}
					}
					if (control)
					{
						ref(Vector3 Point, Vector3? Direction, int At, bool Prepend, bool Append)? reference = ref anchor;
						vector = (reference.HasValue ? new Vector3?(reference.GetValueOrDefault().Point) : _roadDrag?.Start);
						if (vector.HasValue)
						{
							Vector3 valueOrDefault5 = vector.GetValueOrDefault();
							Vector3 vector4 = vector3;
							vector4.Z = valueOrDefault5.Z;
							vector3 = vector4;
							level = true;
						}
					}
				}
				MeshReference meshReference = SelectedRoad?.Template ?? RoadTemplate;
				float halfWidth = (((object)meshReference != null) ? RoadTemplateHalfWidth(meshReference).GetValueOrDefault() : 0f);
				float length = ((!anchor.HasValue) ? 0f : Vector3.Distance(anchor.GetValueOrDefault().Point, vector3));
				float? num4 = ((!anchor.HasValue) ? ((float?)null) : new float?(RoadGeometry.Grade(anchor.GetValueOrDefault().Point, vector3)));
				RoadCursor roadCursor = new RoadCursor(vector3, roadSnapTarget, angled, level, length, num4, null, halfWidth);
				if (anchor.HasValue)
				{
					(ImmutableArray<Vector3>, int, int, int)? tuple = Extended(roadCursor);
					if (tuple.HasValue)
					{
						(ImmutableArray<Vector3>, int, int, int) valueOrDefault6 = tuple.GetValueOrDefault();
						ref ImmutableArray<Vector3> item = ref valueOrDefault6.Item1;
						int item2 = valueOrDefault6.Item3;
						Vector3[] array = RoadSpline.Sample(item.Slice(item2, valueOrDefault6.Item4 + 1 - item2), 0.5f);
						float num5 = 0f;
						for (int i = 1; i < array.Length; i++)
						{
							num5 += new Vector2(array[i].X - array[i - 1].X, array[i].Y - array[i - 1].Y).Length();
						}
						ref ImmutableArray<Vector3> item3 = ref valueOrDefault6.Item1;
						item2 = Math.Max(0, valueOrDefault6.Item3 - 1);
						float num6 = RoadSpline.TightestRadius(item3.Slice(item2, Math.Min(valueOrDefault6.Item1.Length, valueOrDefault6.Item4 + 2) - item2));
						roadCursor = roadCursor with
						{
							Length = RoadSpline.Length(array),
							Grade = ((num5 > 0.5f) ? new float?((array[^1].Z - array[0].Z) / num5) : num4),
							Radius = (float.IsFinite(num6) ? new float?(num6) : ((float?)null))
						};
					}
				}
				return roadCursor;
			}
		}
		return null;
		bool Skip(RoadSnapTarget t)
		{
			string roadId = t.RoadId;
			if (roadId == null)
			{
				return false;
			}
			if (roadId == excluded)
			{
				(int, bool, Vector3)? roadDrag = _roadDrag;
				if (roadDrag.HasValue)
				{
					(int, bool, Vector3) valueOrDefault7 = roadDrag.GetValueOrDefault();
					if (!valueOrDefault7.Item2 && Roads.TryGetValue(roadId, out RoadDefinition value) && value.Points.Length > 2 && !IsLoop(value))
					{
						return !((valueOrDefault7.Item1 == value.Points.Length - 1) ? t.Start : (valueOrDefault7.Item1 == 0 && !t.Start));
					}
				}
				return true;
			}
			if (!(roadId == extending))
			{
				return false;
			}
			if (anchor.HasValue)
			{
				(Vector3, Vector3?, int, bool, bool) valueOrDefault8 = anchor.GetValueOrDefault();
				bool num7;
				if (!valueOrDefault8.Item5)
				{
					if (!valueOrDefault8.Item4)
					{
						goto IL_010c;
					}
					num7 = !t.Start;
				}
				else
				{
					num7 = t.Start;
				}
				if (num7)
				{
					return !(Vector3.Distance(t.Point, valueOrDefault8.Item1) > 1f);
				}
			}
			goto IL_010c;
			IL_010c:
			return true;
		}
	}

	private bool ClosesLoop(RoadSnapTarget? snap)
	{
		string text = snap?.RoadId;
		if (text != null && RoadDrawing)
		{
			return text == SelectedRoadId;
		}
		return false;
	}

	private (ImmutableArray<Vector3> Points, int Index, int From, int To)? Extended(RoadCursor cursor)
	{
		(Vector3, Vector3?, int, bool, bool)? tuple = DrawAnchor();
		(Vector3 Point, Vector3? Direction, int At, bool Prepend, bool Append) anchor;
		Vector3 p;
		float radius;
		Vector3? arrive;
		if (tuple.HasValue)
		{
			anchor = tuple.GetValueOrDefault();
			p = cursor.Snap?.Point ?? cursor.Point;
			if (Vector2.Distance(new Vector2(anchor.Point.X, anchor.Point.Y), new Vector2(p.X, p.Y)) < 0.5f)
			{
				return null;
			}
			radius = RoadGeometry.TurnRadius(cursor.HalfWidth);
			RoadSnapTarget snap = cursor.Snap;
			arrive = (((object)snap != null) ? new Vector3?(-snap.Outward) : ((Vector3?)null));
			RoadDefinition selectedRoad = SelectedRoad;
			if ((object)selectedRoad != null)
			{
				if (anchor.Prepend)
				{
					Vector3[] array = Stretch((!arrive.HasValue) ? ((Vector3?)null) : anchor.Direction, (selectedRoad.Points.Length > 1) ? new Vector3?(selectedRoad.Points[1]) : ((Vector3?)null)).Reverse().ToArray();
					return (selectedRoad.Points.InsertRange(0, array), 0, 0, array.Length);
				}
				if (anchor.Append)
				{
					Vector3? leave = ((!arrive.HasValue) ? ((Vector3?)null) : anchor.Direction);
					Vector3? behind;
					if (selectedRoad.Points.Length <= 1)
					{
						behind = null;
					}
					else
					{
						ImmutableArray<Vector3> points = selectedRoad.Points;
						behind = points[points.Length - 2];
					}
					Vector3[] items = Stretch(leave, behind);
					ImmutableArray<Vector3> item = selectedRoad.Points.AddRange(items);
					return (item, item.Length - 1, selectedRoad.Points.Length - 1, item.Length - 1);
				}
				return (selectedRoad.Points.Insert(anchor.At, p), anchor.At, anchor.At - 1, Math.Min(anchor.At + 1, selectedRoad.Points.Length));
			}
			Vector3? roadFirstPoint = _roadFirstPoint;
			if (roadFirstPoint.HasValue)
			{
				Vector3 valueOrDefault = roadFirstPoint.GetValueOrDefault();
				Vector3 vector = valueOrDefault;
				Vector3[] array2 = Stretch(_roadFirstOutward);
				int num = 0;
				Vector3[] array3 = new Vector3[1 + array2.Length];
				array3[num] = vector;
				num++;
				ReadOnlySpan<Vector3> readOnlySpan = new ReadOnlySpan<Vector3>(array2);
				readOnlySpan.CopyTo(new Span<Vector3>(array3).Slice(num, readOnlySpan.Length));
				num += readOnlySpan.Length;
				Vector3[] array4 = array3;
				return (ImmutableCollectionsMarshal.AsImmutableArray(array4.ToArray()), array4.Length - 1, 0, array4.Length - 1);
			}
			return null;
		}
		return null;
		Vector3[] Stretch(Vector3? leave2, Vector3? behind2 = null)
		{
			Vector3[] array5 = RoadGeometry.Connect(anchor.Point, leave2, p, arrive, radius, behind2);
			int num2 = 0;
			Vector3[] array6 = new Vector3[1 + array5.Length];
			ReadOnlySpan<Vector3> readOnlySpan2 = new ReadOnlySpan<Vector3>(array5);
			readOnlySpan2.CopyTo(new Span<Vector3>(array6).Slice(num2, readOnlySpan2.Length));
			num2 += readOnlySpan2.Length;
			array6[num2] = p;
			return array6;
		}
	}

	public void UpdateRoadHover(Vector2? pixel, Vector2 viewport, bool shift, bool control)
	{
		RoadHoverHandle = -1;
		RoadInsertHover = null;
		if (RoadDrawing)
		{
			object roadHover;
			if (pixel.HasValue)
			{
				Vector2 valueOrDefault = pixel.GetValueOrDefault();
				roadHover = RoadCursorAt(valueOrDefault, viewport, shift, control);
			}
			else
			{
				roadHover = null;
			}
			RoadHover = (RoadCursor?)roadHover;
			RoadCursor roadHover2 = RoadHover;
			(ImmutableArray<Vector3>, int, int, int)? tuple = (((object)roadHover2 != null) ? Extended(roadHover2) : (((ImmutableArray<Vector3>, int, int, int)?)null));
			if (tuple.HasValue)
			{
				(ImmutableArray<Vector3>, int, int, int) valueOrDefault2 = tuple.GetValueOrDefault();
				MeshReference meshReference = SelectedRoad?.Template ?? RoadTemplate;
				if ((object)meshReference != null)
				{
					_ghostStretch = (From: valueOrDefault2.Item3, To: valueOrDefault2.Item4);
					RoadDefinition selectedRoad = SelectedRoad;
					RoadDefinition roadDefinition;
					if ((object)selectedRoad == null)
					{
						roadDefinition = new RoadDefinition("r:~ghost", Loc.T("New road"), meshReference, valueOrDefault2.Item1)
						{
							Ground = NewRoadGround
						};
					}
					else
					{
						roadDefinition = selectedRoad with { };
						(roadDefinition.Points, _, _, _) = valueOrDefault2;
					}
					_roadGhost = roadDefinition;
					return;
				}
			}
			_roadGhost = null;
			return;
		}
		RoadHover = null;
		_roadGhost = null;
		if (!pixel.HasValue)
		{
			return;
		}
		Vector2 valueOrDefault3 = pixel.GetValueOrDefault();
		(int, bool, Vector3)? roadDrag = _roadDrag;
		if (!roadDrag.HasValue && (object)SelectedRoad != null)
		{
			RoadHoverHandle = RoadPointAt(valueOrDefault3, viewport);
			if (RoadHoverHandle < 0)
			{
				RoadInsertHover = RoadCurveAt(valueOrDefault3, viewport);
			}
		}
	}

	public void UpdateRoadPickHover(Vector2? pixel, Vector2 viewport)
	{
		UpdateHover(pixel, viewport);
		string hoverId = HoverId;
		if (hoverId == null || RoadIdOf(hoverId) != null)
		{
			return;
		}
		SourcePlacement sourcePlacement = Document.PlacementOf(hoverId);
		if ((object)sourcePlacement != null && !sourcePlacement.Deformation.IsDefaultOrEmpty)
		{
			MeshReference mesh = sourcePlacement.Mesh;
			if ((object)mesh != null && RoadBending.IsRoadPiece(mesh.Path))
			{
				return;
			}
		}
		HoverId = null;
		_hover = null;
	}

	public void RoadClick(Vector2 pixel, Vector2 viewport, bool shift = false, bool control = false)
	{
		if (!RoadDrawing)
		{
			int num = RoadPointAt(pixel, viewport);
			if (num >= 0)
			{
				SelectRoadPoint(num);
				return;
			}
			RoadDefinition selectedRoad = SelectedRoad;
			if ((object)selectedRoad != null)
			{
				(int, Vector3)? tuple = RoadCurveAt(pixel, viewport);
				if (tuple.HasValue)
				{
					(int, Vector3) valueOrDefault = tuple.GetValueOrDefault();
					CommitRoad(selectedRoad with
					{
						Points = selectedRoad.Points.Insert(valueOrDefault.Item1, valueOrDefault.Item2)
					}, Loc.T("Insert road point"));
					(SelectedRoadPoint, _) = valueOrDefault;
					return;
				}
			}
			string text = HitTest(pixel, viewport);
			string text2 = RoadIdOf(text);
			if (text2 != null && text2 != "r:~ghost")
			{
				SelectRoad(text2);
				return;
			}
			SelectRoad(null);
			Select(text);
			return;
		}
		double num2 = (double)Environment.TickCount64 / 1000.0;
		bool flag = num2 - _lastDrawClick.Time < 0.45 && Vector2.Distance(pixel, _lastDrawClick.Pixel) < 8f;
		_lastDrawClick = (flag ? (Time: double.NegativeInfinity, Pixel: default) : (Time: num2, Pixel: pixel));
		if (flag)
		{
			FinishRoadDrawing();
			return;
		}
		RoadCursor roadCursor = RoadCursorAt(pixel, viewport, shift, control);
		if ((object)roadCursor == null)
		{
			Status = Loc.T("Point at the ground to place the road.");
			return;
		}
		RoadDefinition selectedRoad2 = SelectedRoad;
		if ((object)selectedRoad2 != null)
		{
			(ImmutableArray<Vector3>, int, int, int)? tuple3 = Extended(roadCursor);
			if (tuple3.HasValue)
			{
				(ImmutableArray<Vector3>, int, int, int) valueOrDefault2 = tuple3.GetValueOrDefault();
				bool flag2 = ClosesLoop(roadCursor.Snap);
				RoadDefinition roadDefinition = selectedRoad2 with { };
				(roadDefinition.Points, _, _, _) = valueOrDefault2;
				CommitRoad(roadDefinition, flag2 ? Loc.T("Close the road's loop") : Loc.T("Add road point"));
				SelectedRoadPoint = valueOrDefault2.Item2;
				_roadGhost = null;
				RoadSnapTarget snap = roadCursor.Snap;
				if ((object)snap != null)
				{
					StopRoadDrawing();
					Status = (flag2 ? Loc.F("Loop closed: {0} ends where it starts.", selectedRoad2.Name) : Loc.F("Connected to {0}.", snap.Label));
				}
			}
			return;
		}
		Vector3? roadFirstPoint = _roadFirstPoint;
		if (roadFirstPoint.HasValue)
		{
			(ImmutableArray<Vector3>, int, int, int)? tuple3 = Extended(roadCursor);
			if (!tuple3.HasValue)
			{
				return;
			}
			(ImmutableArray<Vector3>, int, int, int) valueOrDefault3 = tuple3.GetValueOrDefault();
			MeshReference roadTemplate = RoadTemplate;
			if ((object)roadTemplate == null)
			{
				return;
			}
			RoadDefinition created = new RoadDefinition(EditorDocument.NewRoadId(), Loc.F("Road {0}", Roads.Count + 1), roadTemplate, valueOrDefault3.Item1)
			{
				Ground = NewRoadGround
			};
			if (Apply(() =>
			{
				Document.AddRoad(created);
			}))
			{
				if (SelectedId != null)
				{
					Select(null);
				}
				SelectedRoadId = created.Id;
				SelectedRoadPoint = valueOrDefault3.Item1.Length - 1;
				_roadFirstPoint = null;
				_roadFirstOutward = null;
				_roadGhost = null;
				_roadCreatedNow = created.Id;
				_roadsDirty = true;
				_sceneDirty = true;
				RoadVersion++;
				RoadSnapTarget snap2 = roadCursor.Snap;
				if ((object)snap2 != null)
				{
					StopRoadDrawing();
					Status = Loc.F("Connected to {0}.", snap2.Label);
				}
				else
				{
					Status = Loc.T("Road started: keep clicking to extend it. Double-click or Enter finishes.");
				}
			}
			return;
		}
		RoadSnapTarget snap3 = roadCursor.Snap;
		if ((object)snap3 != null)
		{
			string roadId = snap3.RoadId;
			if (roadId != null && Roads.TryGetValue(roadId, out RoadDefinition value))
			{
				if (SelectedId != null)
				{
					Select(null);
				}
				SelectedRoadId = roadId;
				SelectedRoadPoint = ((!snap3.Start) ? (value.Points.Length - 1) : 0);
				_roadPreview = null;
				_sceneDirty = true;
				RoadVersion++;
				Status = Loc.F("Continuing {0}: click to add points.", value.Name);
				return;
			}
		}
		_roadFirstPoint = roadCursor.Point;
		_roadFirstOutward = roadCursor.Snap?.Outward;
		RoadVersion++;
		RoadSnapTarget snap4 = roadCursor.Snap;
		Status = (((object)snap4 != null) ? Loc.F("Starting from {0}: click the next point.", snap4.Label) : Loc.T("Click the next point: the stretch follows the cursor."));
	}

	public void FinishRoadDrawing()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		StopRoadDrawing();
		if ((object)selectedRoad != null)
		{
			Status = Loc.F("{0}: {1:F0} m, {2} points.", selectedRoad.Name, RoadSpline.Length(RoadSpline.Sample(selectedRoad.Points)), selectedRoad.Points.Length);
		}
	}

	public void RoadBackspace()
	{
		if (!RoadDrawing)
		{
			return;
		}
		RoadDefinition road = SelectedRoad;
		if ((object)road != null)
		{
			int num = ((SelectedRoadPoint < 0) ? (road.Points.Length - 1) : SelectedRoadPoint);
			if (road.Points.Length > 2)
			{
				CommitRoad(road with
				{
					Points = road.Points.RemoveAt(num)
				}, Loc.T("Remove road point"));
				SelectedRoadPoint = ((num != 0) ? (num - 1) : 0);
			}
			else if (_roadCreatedNow == road.Id)
			{
				Vector3 value = ((num == 0) ? road.Points[1] : road.Points[0]);
				if (Apply(() =>
				{
					Document.DeleteRoad(road.Id);
				}))
				{
					SelectedRoadId = null;
					SelectedRoadPoint = -1;
					_roadFirstPoint = value;
					_roadFirstOutward = null;
					RoadVersion++;
				}
			}
			else
			{
				Status = Loc.T("A road keeps two points: delete the road instead.");
			}
			_roadGhost = null;
		}
		else
		{
			Vector3? roadFirstPoint = _roadFirstPoint;
			if (roadFirstPoint.HasValue)
			{
				_roadFirstPoint = null;
				_roadFirstOutward = null;
				_roadGhost = null;
				RoadVersion++;
			}
		}
	}

	public (int Index, Vector3 Point)? RoadCurveAt(Vector2 pixel, Vector2 viewport)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
			if (renderedWorldCamera.HasValue)
			{
				CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
				if (_curveSamples?.Road != selectedRoad)
				{
					_curveSamples = (selectedRoad, RoadSpline.SampleSegments(selectedRoad.Points, 1f));
				}
				foreach (Vector3 point in selectedRoad.Points)
				{
					Vector2? vector = Project(point, valueOrDefault, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault2 = vector.GetValueOrDefault();
						if (Vector2.Distance(valueOrDefault2, pixel) < 16f)
						{
							return null;
						}
					}
				}
				(int, Vector3)? result = null;
				float num = 10f;
				{
					foreach (var item3 in _curveSamples.Value.Samples)
					{
						int item = item3.Segment;
						Vector3 item2 = item3.Point;
						Vector2? vector = Project(item2, valueOrDefault, viewport);
						if (vector.HasValue)
						{
							Vector2 valueOrDefault3 = vector.GetValueOrDefault();
							if (Vector2.Distance(valueOrDefault3, pixel) < num)
							{
								num = Vector2.Distance(valueOrDefault3, pixel);
								result = (item + 1, item2);
							}
						}
					}
					return result;
				}
			}
		}
		return null;
	}

	public bool BeginRoadDrag(Vector2 pixel, Vector2 viewport)
	{
		if (!RoadDrawing)
		{
			RoadDefinition selectedRoad = SelectedRoad;
			if ((object)selectedRoad != null)
			{
				int num = RoadPointAt(pixel, viewport);
				if (num >= 0)
				{
					SelectRoadPoint(num);
					_roadDrag = (num, false, selectedRoad.Points[num]);
					return true;
				}
				(int, Vector3)? tuple = RoadCurveAt(pixel, viewport);
				if (tuple.HasValue)
				{
					(int, Vector3) valueOrDefault = tuple.GetValueOrDefault();
					_roadPreview = selectedRoad with
					{
						Points = selectedRoad.Points.Insert(valueOrDefault.Item1, valueOrDefault.Item2)
					};
					SelectedRoadPoint = valueOrDefault.Item1;
					_roadDrag = (valueOrDefault.Item1, true, valueOrDefault.Item2);
					_sceneDirty = true;
					RoadVersion++;
					return true;
				}
				return false;
			}
		}
		return false;
	}

	public void UpdateRoadDrag(Vector2 pixel, Vector2 viewport, bool control)
	{
		(int, bool, Vector3)? roadDrag = _roadDrag;
		if (!roadDrag.HasValue)
		{
			return;
		}
		(int, bool, Vector3) valueOrDefault = roadDrag.GetValueOrDefault();
		string selectedRoadId = SelectedRoadId;
		if (selectedRoadId == null || !Roads.TryGetValue(selectedRoadId, out RoadDefinition value))
		{
			return;
		}
		RoadCursor roadCursor = RoadCursorAt(pixel, viewport, shift: false, control: false, selectedRoadId);
		if ((object)roadCursor == null)
		{
			return;
		}
		Vector3 vector = roadCursor.Snap?.Point ?? roadCursor.Point;
		if (control && (object)roadCursor.Snap == null)
		{
			Vector3 vector2 = vector;
			vector2.Z = valueOrDefault.Item3.Z;
			vector = vector2;
		}
		ImmutableArray<Vector3> immutableArray = value.Points;
		int length = immutableArray.Length;
		bool flag = !valueOrDefault.Item2 && length >= 2 && (valueOrDefault.Item1 == 0 || valueOrDefault.Item1 == length - 1);
		if (valueOrDefault.Item2)
		{
			PreviewRoadPoint(vector);
		}
		else if (flag && IsLoop(value))
		{
			RoadDefinition roadDefinition = value with { };
			immutableArray = value.Points;
			immutableArray = immutableArray.SetItem(0, vector);
			roadDefinition.Points = immutableArray.SetItem(length - 1, vector);
			_roadPreview = roadDefinition;
		}
		else
		{
			if (flag)
			{
				RoadSnapTarget snap = roadCursor.Snap;
				if ((object)snap != null)
				{
					float radius = RoadGeometry.TurnRadius(roadCursor.HalfWidth);
					if (valueOrDefault.Item1 == length - 1)
					{
						immutableArray = value.Points;
						ref ImmutableArray<Vector3> reference = ref immutableArray;
						ImmutableArray<Vector3> immutableArray2 = reference.Slice(0, reference.Length - 1);
						Vector3? leave = ((immutableArray2.Length >= 2) ? new Vector3?(RoadSpline.EndDirection(immutableArray2)) : ((Vector3?)null));
						RoadDefinition roadDefinition2 = value with { };
						immutableArray = immutableArray2;
						Vector3 vector3 = immutableArray2[immutableArray2.Length - 1];
						Vector3 point = snap.Point;
						Vector3? arrive = -snap.Outward;
						Vector3? behind;
						if (immutableArray2.Length < 2)
						{
							behind = null;
						}
						else
						{
							behind = immutableArray2[immutableArray2.Length - 2];
						}
						Vector3[] array = RoadGeometry.Connect(vector3, leave, point, arrive, radius, behind);
						int num = 0;
						Vector3[] array2 = new Vector3[1 + (immutableArray.Length + array.Length)];
						ReadOnlySpan<Vector3> readOnlySpan = immutableArray.AsSpan();
						readOnlySpan.CopyTo(new Span<Vector3>(array2).Slice(num, readOnlySpan.Length));
						num += readOnlySpan.Length;
						ReadOnlySpan<Vector3> readOnlySpan2 = new ReadOnlySpan<Vector3>(array);
						readOnlySpan2.CopyTo(new Span<Vector3>(array2).Slice(num, readOnlySpan2.Length));
						num += readOnlySpan2.Length;
						array2[num] = snap.Point;
						roadDefinition2.Points = ImmutableCollectionsMarshal.AsImmutableArray(array2);
						_roadPreview = roadDefinition2;
						immutableArray = _roadPreview.Points;
						SelectedRoadPoint = immutableArray.Length - 1;
					}
					else
					{
						immutableArray = value.Points;
						ref ImmutableArray<Vector3> reference = ref immutableArray;
						ImmutableArray<Vector3> points = reference.Slice(1, reference.Length - 1);
						Vector3? leave2 = ((points.Length >= 2) ? new Vector3?(-RoadSpline.StartDirection(points)) : ((Vector3?)null));
						RoadDefinition roadDefinition3 = value with { };
						RoadDefinition roadDefinition4 = roadDefinition3;
						List<Vector3> list = new List<Vector3>();
						list.Add(snap.Point);
						list.AddRange(RoadGeometry.Connect(points[0], leave2, snap.Point, -snap.Outward, radius, (points.Length >= 2) ? new Vector3?(points[1]) : ((Vector3?)null)).Reverse());
						foreach (Vector3 item in points)
						{
							list.Add(item);
						}
						roadDefinition4.Points = ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray());
						_roadPreview = roadDefinition3;
						SelectedRoadPoint = 0;
					}
					goto IL_03f6;
				}
			}
			RoadDefinition roadDefinition5 = value with { };
			immutableArray = value.Points;
			roadDefinition5.Points = immutableArray.SetItem(valueOrDefault.Item1, vector);
			_roadPreview = roadDefinition5;
			(SelectedRoadPoint, _, _) = valueOrDefault;
		}
		goto IL_03f6;
		IL_03f6:
		_sceneDirty = true;
		RoadHover = roadCursor with
		{
			Point = vector
		};
	}

	private static bool IsLoop(RoadDefinition road)
	{
		if (road.Points.Length > 2)
		{
			Vector3 value = road.Points[0];
			ImmutableArray<Vector3> points = road.Points;
			return Vector3.Distance(value, points[points.Length - 1]) < 0.05f;
		}
		return false;
	}

	public void EndRoadDrag(bool moved)
	{
		(int, bool, Vector3)? roadDrag = _roadDrag;
		if (roadDrag.HasValue)
		{
			(int, bool, Vector3) valueOrDefault = roadDrag.GetValueOrDefault();
			_roadDrag = null;
			RoadHover = null;
			if (moved || valueOrDefault.Item2)
			{
				CommitRoad(_roadPreview ?? SelectedRoad, valueOrDefault.Item2 ? Loc.T("Insert road point") : Loc.T("Move road point"));
			}
			else
			{
				CancelRoadPreview();
			}
		}
	}

	public void CancelRoadDrag()
	{
		(int, bool, Vector3)? roadDrag = _roadDrag;
		if (roadDrag.HasValue)
		{
			_roadDrag = null;
			RoadHover = null;
			CancelRoadPreview();
		}
	}

	public IEnumerable<(Vector2 Screen, int Index, bool Selected, bool Hovered, bool End)> RoadHandles(Vector2 viewport)
	{
		RoadDefinition road = SelectedRoad;
		if ((object)road == null)
		{
			yield break;
		}
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (!renderedWorldCamera.HasValue)
		{
			yield break;
		}
		CameraFrame frame = renderedWorldCamera.GetValueOrDefault();
		for (int i = 0; i < road.Points.Length; i++)
		{
			Vector2? vector = Project(road.Points[i], frame, viewport);
			if (vector.HasValue)
			{
				Vector2 valueOrDefault = vector.GetValueOrDefault();
				yield return (Screen: valueOrDefault, Index: i, Selected: i == SelectedRoadPoint, Hovered: i == RoadHoverHandle, End: i == 0 || i == road.Points.Length - 1);
			}
		}
	}

	public Vector2? RoadScreen(Vector3 game, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			return Project(game, valueOrDefault, viewport);
		}
		return null;
	}

	public (float Distance, float Road, float? Ground)[] RoadProfile(RoadDefinition road, int samples = 120)
	{
		Vector3[] array = RoadSpline.Sample(road.Points, 0.5f);
		if (array.Length < 2)
		{
			return Array.Empty<(float, float, float?)>();
		}
		float[] array2 = new float[array.Length];
		for (int i = 1; i < array.Length; i++)
		{
			array2[i] = array2[i - 1] + Vector3.Distance(array[i - 1], array[i]);
		}
		(float, float, float?)[] array3 = new (float, float, float?)[samples];
		int j = 0;
		for (int k = 0; k < samples; k++)
		{
			float num;
			for (num = array2[^1] * (float)k / (float)(samples - 1); j + 1 < array2.Length - 1 && array2[j + 1] < num; j++)
			{
			}
			float num2 = array2[j + 1] - array2[j];
			Vector3 p = ((num2 < 1E-05f) ? array[j] : Vector3.Lerp(array[j], array[j + 1], Math.Clamp((num - array2[j]) / num2, 0f, 1f)));
			float? num3 = Terrain?.EditedGroundAt(new Vector2(p.X, p.Y));
			float? num4 = num3;
			if (!num4.HasValue)
			{
				PlacementGrid grid = Grid;
				Vector3 point = Coordinates.GameToView(p);
				point.Y = p.Z + 60f;
				num3 = grid.Ground(point, 0f, 800f, "road:");
			}
			array3[k] = (num, p.Z, num3);
		}
		return array3;
	}

	private void UpdateRoadShapes(TerrainSculptor sculptor, double now)
	{
		if (((object)_roadGhost != null || (object)_roadPreview != null) && now < _nextRoadShapes)
		{
			return;
		}
		_nextRoadShapes = now + 0.25;
		bool flag = _roadShapesBases != _terrainBasesArrived;
		_roadShapesBases = _terrainBasesArrived;
		List<TerrainShape> list = new List<TerrainShape>();
		HashSet<string> live = new HashSet<string>(StringComparer.Ordinal);
		bool flag2 = false;
		Dictionary<string, RoadDefinition> dictionary = new Dictionary<string, RoadDefinition>(StringComparer.Ordinal);
		foreach (RoadDefinition item in DrawnRoads(_roadGhost))
		{
			dictionary[item.Id] = item;
			if ((object)item.Ground == null)
			{
				continue;
			}
			float? num = RoadTemplateHalfWidth(item.Template);
			if (!num.HasValue)
			{
				continue;
			}
			float valueOrDefault = num.GetValueOrDefault();
			live.Add(item.Id);
			if (_roadShapes.TryGetValue(item.Id, out (RoadDefinition, float, bool, TerrainShape) value) && (object)value.Item1 == item && value.Item2 == valueOrDefault && (value.Item3 || !flag))
			{
				list.Add(value.Item4);
				continue;
			}
			TerrainShape terrainShape = RoadGround.Of(item, valueOrDefault);
			if (terrainShape != null)
			{
				_roadShapes[item.Id] = (item, valueOrDefault, Ensure(terrainShape.Line), terrainShape);
				list.Add(terrainShape);
				flag2 = true;
			}
		}
		string[] array = _roadShapes.Keys.Where((string k) => !live.Contains(k)).ToArray();
		foreach (string key in array)
		{
			_roadShapes.Remove(key);
			flag2 = true;
		}
		HashSet<string> junctions = new HashSet<string>(StringComparer.Ordinal);
		foreach (Junction junction in Junctions.Junctions)
		{
			RoadGround roadGround = RoadJunctions.GroundOf(junction, dictionary);
			if ((object)roadGround == null)
			{
				continue;
			}
			junctions.Add(junction.Key);
			if (_junctionShapes.TryGetValue(junction.Key, out (Junction, RoadGround, bool, TerrainShape[]) value2) && (object)value2.Item1 == junction && value2.Item2 == roadGround && (value2.Item3 || !flag))
			{
				list.AddRange(value2.Item4);
				continue;
			}
			TerrainShape[] array2 = RoadJunctions.Ground(junction, roadGround).ToArray();
			_junctionShapes[junction.Key] = (junction, roadGround, Ensure(array2.SelectMany((TerrainShape s) => s.Line)), array2);
			list.AddRange(array2);
			flag2 = true;
		}
		array = _junctionShapes.Keys.Where((string k) => !junctions.Contains(k)).ToArray();
		foreach (string key2 in array)
		{
			_junctionShapes.Remove(key2);
			flag2 = true;
		}
		if (flag2)
		{
			sculptor.SetShapes(list);
		}
		bool Ensure(IEnumerable<Vector3> line)
		{
			TerrainCell[] source = line.Select((Vector3 p) => TerrainCell.At(p.X, p.Y)).Distinct().ToArray();
			sculptor.Ensure(source.SelectMany((TerrainCell c) => Enumerable.Range(-1, 3).SelectMany((int dy) => from dx in Enumerable.Range(-1, 3)
				select new TerrainCell(c.X + dx, c.Y + dy))).Distinct());
			return source.All(sculptor.IsKnown);
		}
	}

	public static Vector4 GradeColor(float grade)
	{
		if (!(MathF.Abs(grade) < 0.06f))
		{
			if (!(MathF.Abs(grade) < 0.12f))
			{
				return RoadTooSteep;
			}
			return RoadSteep;
		}
		return RoadGentle;
	}

	private void BuildRoadOverlay()
	{
		List<DebugLine> overlayLines = _renderer.OverlayLines;
		float num;
		Vector3[] line;
		Vector4? color;
		if (RoadDrawing)
		{
			RoadDefinition roadGhost = _roadGhost;
			if ((object)roadGhost != null)
			{
				RoadCursor roadHover = RoadHover;
				if ((object)roadHover != null)
				{
					num = RoadTemplateHalfWidth(roadGhost.Template) ?? 3f;
					(int, int) ghostStretch = _ghostStretch;
					int from = ghostStretch.Item1;
					int to = ghostStretch.Item2;
					int lo = Math.Max(0, from - 1);
					int num2 = Math.Min(roadGhost.Points.Length, to + 2);
					ImmutableArray<Vector3> points = roadGhost.Points;
					int num3 = lo;
					line = (from s in RoadSpline.SampleSegments(points.Slice(num3, num2 - num3), 0.5f)
						where s.Segment + lo >= @from && s.Segment + lo < Math.Max(to, @from + 1)
						select s.Point).ToArray();
					float? radius = roadHover.Radius;
					if (radius.HasValue)
					{
						float valueOrDefault = radius.GetValueOrDefault();
						if (valueOrDefault < num)
						{
							color = RoadTooSteep;
							goto IL_014e;
						}
					}
					color = null;
					goto IL_014e;
				}
			}
		}
		goto IL_0153;
		IL_014e:
		AddRibbon(line, num, color);
		goto IL_0153;
		IL_0185:
		RoadDefinition? roadDefinition2;
		RoadDefinition roadDefinition = (RoadDefinition)roadDefinition2;
		if ((object)roadDefinition == null)
		{
			return;
		}
		float num4 = RoadTemplateHalfWidth(roadDefinition.Template) ?? 3f;
		if (_overlayLine?.Road != roadDefinition)
		{
			_overlayLine = (roadDefinition, RoadSpline.Sample(roadDefinition.Points, 1f));
		}
		Vector3[] item = _overlayLine.Value.Line;
		for (int num5 = 1; num5 < item.Length; num5++)
		{
			Vector3 vector = item[num5 - 1];
			Vector3 vector2 = item[num5];
			Vector4 color2 = GradeColor(RoadGeometry.Grade(vector, vector2));
			overlayLines.Add(new DebugLine(Coordinates.GameToView(vector) + Vector3.UnitY * 0.3f, Coordinates.GameToView(vector2) + Vector3.UnitY * 0.3f, color2));
			Vector3 vector3 = Right(vector2 - vector) * num4;
			overlayLines.Add(new DebugLine(Coordinates.GameToView(vector + vector3) + Vector3.UnitY * 0.15f, Coordinates.GameToView(vector2 + vector3) + Vector3.UnitY * 0.15f, RoadEdge));
			overlayLines.Add(new DebugLine(Coordinates.GameToView(vector - vector3) + Vector3.UnitY * 0.15f, Coordinates.GameToView(vector2 - vector3) + Vector3.UnitY * 0.15f, RoadEdge));
		}
		if (!_roadMeshes.TryGetValue(roadDefinition.Id, out RoadMeshes value))
		{
			return;
		}
		(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>)[] segments = value.Segments;
		for (int num3 = 0; num3 < segments.Length; num3++)
		{
			(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>) tuple = segments[num3];
			Vector3 item2 = tuple.Item3;
			ImmutableArray<Matrix4x4> item3 = tuple.Item4;
			if (!item3.IsDefaultOrEmpty)
			{
				Matrix4x4 matrix4x = item3[0];
				Vector3 vector4 = new Vector3(matrix4x.M11, matrix4x.M12, matrix4x.M13) * num4;
				Vector3 vector5 = item2 + matrix4x.Translation;
				overlayLines.Add(new DebugLine(Coordinates.GameToView(vector5 - vector4) + Vector3.UnitY * 0.3f, Coordinates.GameToView(vector5 + vector4) + Vector3.UnitY * 0.3f, RoadJoint));
			}
		}
		return;
		IL_0153:
		if (RoadDrawing)
		{
			RoadDefinition roadGhost2 = _roadGhost;
			if ((object)roadGhost2 != null && roadGhost2.Id == SelectedRoadId)
			{
				roadDefinition2 = roadGhost2;
				goto IL_0185;
			}
		}
		roadDefinition2 = SelectedRoad;
		goto IL_0185;
	}

	private static Vector3 Right(Vector3 along)
	{
		Vector3 value = new Vector3(along.X, along.Y, 0f);
		if (value.LengthSquared() < 1E-08f)
		{
			return Vector3.UnitX;
		}
		value = Vector3.Normalize(value);
		return new Vector3(value.Y, 0f - value.X, 0f);
	}

	private void AddRibbon(Vector3[] line, float half, Vector4? color)
	{
		List<DebugTriangle> overlayFills = _renderer.OverlayFills;
		List<DebugLine> overlayLines = _renderer.OverlayLines;
		Vector3 vector = Vector3.UnitY * 0.12f;
		for (int i = 1; i < line.Length; i++)
		{
			Vector3 vector2 = line[i - 1];
			Vector3 vector3 = line[i];
			Vector4 vector4 = color ?? GradeColor(RoadGeometry.Grade(vector2, vector3));
			Vector3 vector5 = Right(vector3 - vector2) * half;
			Vector3 a = Coordinates.GameToView(vector2 - vector5) + vector;
			Vector3 vector6 = Coordinates.GameToView(vector2 + vector5) + vector;
			Vector3 vector7 = Coordinates.GameToView(vector3 - vector5) + vector;
			Vector3 vector8 = Coordinates.GameToView(vector3 + vector5) + vector;
			Vector4 color2 = vector4;
			color2.W = 0.26f;
			overlayFills.Add(new DebugTriangle(a, vector6, vector8, color2));
			color2 = vector4;
			color2.W = 0.26f;
			overlayFills.Add(new DebugTriangle(a, vector8, vector7, color2));
			overlayLines.Add(new DebugLine(a, vector7, vector4));
			overlayLines.Add(new DebugLine(vector6, vector8, vector4));
			Vector3 a2 = Coordinates.GameToView(vector2) + vector * 2f;
			Vector3 b = Coordinates.GameToView(vector3) + vector * 2f;
			color2 = vector4;
			color2.W = 0.9f;
			overlayLines.Add(new DebugLine(a2, b, color2));
		}
	}

	private RoadDefinition? RoadById(string id)
	{
		if (!(_roadPreview?.Id == id))
		{
			if (!Roads.TryGetValue(id, out RoadDefinition value))
			{
				return null;
			}
			return value;
		}
		return _roadPreview;
	}

	public static string? RoadIdOf(string? placementId)
	{
		if (placementId == null || !placementId.StartsWith("road:", StringComparison.Ordinal))
		{
			return null;
		}
		int num = placementId.LastIndexOf(':');
		if (num <= "road:".Length)
		{
			return null;
		}
		int length = "road:".Length;
		return placementId.Substring(length, num - length);
	}

	public float? RoadTemplateLength(MeshReference template)
	{
		if (_roadTemplates.TryGetValue(template.Hash, out MeshAsset value))
		{
			return RoadBending.Length(value, RoadBending.AxisOf(value.ResourcePath));
		}
		LoadRoadTemplate(template);
		return null;
	}

	public string? RoadTemplateError(MeshReference template)
	{
		return _roadTemplateErrors.GetValueOrDefault(template.Hash);
	}

	public float? RoadTemplateHalfWidth(MeshReference template)
	{
		if (!_roadTemplates.TryGetValue(template.Hash, out MeshAsset value))
		{
			return null;
		}
		return RoadBending.HalfWidth(value, RoadBending.AxisOf(value.ResourcePath));
	}

	public bool? RoadExportable(MeshReference template)
	{
		if (!_roadTemplates.ContainsKey(template.Hash))
		{
			return null;
		}
		return (object)_roadRigs.GetValueOrDefault(template.Hash) != null;
	}

	private async void LoadRoadTemplate(MeshReference template)
	{
		if (_roadTemplates.ContainsKey(template.Hash) || _roadTemplateErrors.ContainsKey(template.Hash) || Index == null || !_roadTemplateLoading.Add(template.Hash))
		{
			return;
		}
		try
		{
			MeshAsset meshAsset;
			if (RoadBending.AxisOf(template.Path) == RoadBending.Axis.Y)
			{
				meshAsset = await Index.ReadSurfacedMeshAsync(template.Hash, 1024, _shutdown.Token);
			}
			else
			{
				CachedStreamingSource source = _source;
				MeshAsset meshAsset2 = ((source == null) ? (await Index.ReadMeshConcurrentAsync(template.Hash, _shutdown.Token, 100663296L, 100663296L)) : (await source.ReadMeshAsync(template.Hash, 100663296L, 100663296L, _shutdown.Token)));
				meshAsset = meshAsset2;
			}
			MeshAsset mesh = meshAsset;
			GameArchiveIndex index = Index;
			bool cable = CableBending.IsCable(mesh.ResourcePath);
			Dictionary<ulong, RoadRig?> roadRigs = _roadRigs;
			ulong hash = template.Hash;
			RoadRig value = ((!cable && RoadBending.AxisOf(mesh.ResourcePath) != RoadBending.Axis.Y) ? null : (await Task.Run(() => index.ReadRoadRig(template.Hash))));
			roadRigs[hash] = value;
			if (!cable)
			{
				Dictionary<ulong, JunctionStyle?> roadStyles = _roadStyles;
				hash = template.Hash;
				roadStyles[hash] = await Task.Run(() => JunctionStyle.Of(index.StreetLayers(template.Hash)));
			}
			_roadTemplates[template.Hash] = mesh;
			_roadsDirty = true;
			RoadVersion++;
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			_roadTemplateErrors[template.Hash] = ex2.Message;
			RoadVersion++;
		}
		finally
		{
			_roadTemplateLoading.Remove(template.Hash);
		}
	}

	private static ulong RoadKey(string id, int segment)
	{
		ulong num = 14695981039346656037uL;
		string text = "road:" + id + ":" + segment;
		foreach (char c in text)
		{
			num ^= c;
			num *= 1099511628211L;
		}
		return num | 0x4000000000000000L | 0x8000000000000000uL;
	}

	private IEnumerable<RoadDefinition> DrawnRoads(RoadDefinition? ghost)
	{
		foreach (RoadDefinition value in Roads.Values)
		{
			yield return (ghost?.Id == value.Id) ? ghost : ((_roadPreview?.Id == value.Id) ? _roadPreview : value);
		}
		if ((object)ghost != null && ghost.Id == "r:~ghost")
		{
			yield return ghost;
		}
	}

	private void UpdateRoadAssets(double now)
	{
		if ((object)_roadGhost != _roadGhostShown && now >= _roadGhostShownAt)
		{
			_roadGhostShown = _roadGhost;
			RoadDefinition roadGhost = _roadGhost;
			_roadGhostShownAt = now + (((object)roadGhost != null && RoadSegmentCount(roadGhost.Id) > 20) ? 0.35 : 0.12);
		}
		IReadOnlyDictionary<string, RoadDefinition> roads = Roads;
		if (!_roadsDirty && roads == _roadsBuiltFrom && _roadPreview == _roadsPreviewBuilt && _roadGhostShown == _roadsGhostBuilt)
		{
			return;
		}
		_roadsDirty = false;
		_roadsBuiltFrom = roads;
		_roadsPreviewBuilt = _roadPreview;
		_roadsGhostBuilt = _roadGhostShown;
		bool flag = false;
		HashSet<string> live = new HashSet<string>(StringComparer.Ordinal);
		List<RoadDefinition> list = DrawnRoads(_roadGhostShown).ToList();
		JunctionPlan junctionPlan = (Junctions = PlanJunctions(list));
		JunctionPlan junctionPlan3 = junctionPlan;
		foreach (RoadDefinition road in list)
		{
			live.Add(road.Id);
			ImmutableArray<(float, float)> immutableArray = junctionPlan3.GapsOf(road.Id);
			if (_roadMeshes.TryGetValue(road.Id, out RoadMeshes value) && value.Road == road && value.Gaps.SequenceEqual(immutableArray))
			{
				continue;
			}
			if (!_roadTemplates.TryGetValue(road.Template.Hash, out MeshAsset template))
			{
				LoadRoadTemplate(road.Template);
				continue;
			}
			flag |= RemoveRoadMeshes(road.Id);
			try
			{
				RoadBending.Axis axis = RoadBending.AxisOf(template.ResourcePath);
				RoadRig rig = _roadRigs.GetValueOrDefault(road.Template.Hash);
				ImmutableArray<RoadSegment> immutableArray2 = (((object)rig != null) ? RoadBuilder.Build(road, rig.Length, rig.Bones, immutableArray) : RoadBuilder.Build(road, RoadBending.Length(template, axis), 0, immutableArray));
				long generation = ++_roadGeneration;
				bool cable = road.IsCable;
				(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>)[] array = immutableArray2.Select((RoadSegment s) =>
				{
					ulong item = RoadKey(road.Id, s.Index);
					MeshAsset meshAsset = (cable ? CableBending.Deform(template, CableBending.Frames(s.Frames), $"{road.Name} · {s.Index + 1}", rig?.Thickness ?? 1f) : RoadBending.Deform(template, s.Frames, $"{road.Name} · {s.Index + 1}", axis));
					return (item, meshAsset with
					{
						SourceHash = $"{template.SourceHash}+road{generation}"
					}, Origin: s.Origin, Frames: s.Frames);
				}).ToArray();
				_roadMeshes[road.Id] = new RoadMeshes(road, immutableArray, array);
				(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>)[] array2 = array;
				for (int num = 0; num < array2.Length; num++)
				{
					var (key, value2, _, _) = array2[num];
					_assets[key] = value2;
				}
				flag = true;
			}
			catch (Exception ex) when ((ex is ArgumentException || ex is InvalidDataException) ? true : false)
			{
				Error = Loc.F("Road: {0}", ex.Message);
			}
		}
		string[] array3 = _roadMeshes.Keys.Where((string k) => !live.Contains(k)).ToArray();
		foreach (string id in array3)
		{
			flag |= RemoveRoadMeshes(id);
		}
		if (flag | UpdateJunctionMeshes(junctionPlan3, ++_roadGeneration))
		{
			SetWorldAssets();
			_sceneDirty = true;
			RoadVersion++;
		}
	}

	private bool RemoveRoadMeshes(string id)
	{
		if (!_roadMeshes.Remove(id, out RoadMeshes value))
		{
			return false;
		}
		(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>)[] segments = value.Segments;
		for (int i = 0; i < segments.Length; i++)
		{
			ulong item = segments[i].Item1;
			_assets.Remove(item);
		}
		return true;
	}

	private bool AddRoadAssets()
	{
		bool result = AddJunctionAssets();
		foreach (RoadMeshes value2 in _roadMeshes.Values)
		{
			(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>)[] segments = value2.Segments;
			for (int i = 0; i < segments.Length; i++)
			{
				var (key, value, _, _) = segments[i];
				if (!_assets.ContainsKey(key))
				{
					_assets[key] = value;
					result = true;
				}
			}
		}
		return result;
	}

	private void AddRoadInstances(List<RenderPlacement> instances)
	{
		AddJunctionInstances(instances);
		foreach (var (text2, roadMeshes2) in _roadMeshes)
		{
			if (IsShown(text2))
			{
				(ulong, MeshAsset, Vector3, ImmutableArray<Matrix4x4>)[] segments = roadMeshes2.Segments;
				for (int i = 0; i < segments.Length; i++)
				{
					var (meshHash, _, p, _) = segments[i];
					instances.Add(new RenderPlacement("road:" + text2 + ":" + meshHash, meshHash, Matrix4x4.CreateTranslation(Coordinates.GameToView(p)), Selected: false, Placeholder: false, 0f, null, 4299840106uL));
				}
			}
		}
	}

	public void SelectRoad(string? id, int point = -1)
	{
		if (id != null && !Roads.ContainsKey(id))
		{
			id = null;
		}
		if (id != SelectedRoadId)
		{
			RoadDrawing = false;
			_roadFirstPoint = null;
			_roadFirstOutward = null;
			_roadGhost = null;
		}
		SelectedRoadId = id;
		SelectedRoadPoint = ((id == null) ? (-1) : point);
		_roadPreview = null;
		if (id != null && SelectedId != null)
		{
			Select(null);
		}
		if (id != null && SelectedElevatorId != null)
		{
			SelectElevator(null);
		}
		_sceneDirty = true;
		RoadVersion++;
	}

	public void SelectRoadPoint(int index)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			SelectedRoadPoint = ((index >= 0 && index < selectedRoad.Points.Length) ? index : (-1));
			RoadVersion++;
		}
	}

	public int RoadPointAt(Vector2 pixel, Vector2 viewport)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
			if (renderedWorldCamera.HasValue)
			{
				CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
				int result = -1;
				float num = 14f;
				for (int i = 0; i < selectedRoad.Points.Length; i++)
				{
					Vector2? vector = Project(selectedRoad.Points[i], valueOrDefault, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault2 = vector.GetValueOrDefault();
						if (Vector2.Distance(valueOrDefault2, pixel) < num)
						{
							result = i;
							num = Vector2.Distance(valueOrDefault2, pixel);
						}
					}
				}
				return result;
			}
		}
		return -1;
	}

	private static Vector2? Project(Vector3 game, CameraFrame frame, Vector2 viewport)
	{
		Vector4 vector = Vector4.Transform(new Vector4(Coordinates.GameToView(game) - frame.Origin, 1f), frame.ViewProjection);
		if (vector.W <= 0.0001f)
		{
			return null;
		}
		return new Vector2((vector.X / vector.W * 0.5f + 0.5f) * viewport.X, (0.5f - vector.Y / vector.W * 0.5f) * viewport.Y);
	}

	public Vector3 RoadGroundPoint(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Ray3 ray2 = new Ray3(ray.Origin + valueOrDefault.Origin, ray.Direction);
			float? num = Grid.Raycast(ray2, 1500f, null, "road:");
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				return Coordinates.ViewToGame(ray2.Origin + ray2.Direction * valueOrDefault2);
			}
		}
		return Coordinates.ViewToGame(Camera.Eye + Camera.Forward * 20f);
	}

	public void StartRoadDrawing()
	{
		if ((object)RoadTemplate == null)
		{
			Status = Loc.T("Choose a road type in the Roads panel first.");
			return;
		}
		SelectRoad(null);
		RoadDrawing = true;
		_roadFirstPoint = null;
		_roadFirstOutward = null;
		_roadGhost = null;
		RoadVersion++;
		Status = Loc.T("Click on the ground to place the road's points: the next stretch follows the cursor. Double-click or Enter finishes.");
	}

	public void StopRoadDrawing()
	{
		RoadDrawing = false;
		_roadFirstPoint = null;
		_roadFirstOutward = null;
		_roadGhost = null;
		RoadHover = null;
		RoadVersion++;
	}

	public string? CreateRoad(IReadOnlyList<Vector3> points, string? name = null, RoadGround? ground = null, bool defaultGround = true)
	{
		MeshReference roadTemplate = RoadTemplate;
		if ((object)roadTemplate == null)
		{
			Error = Loc.T("Choose a road type first.");
			return null;
		}
		RoadDefinition road = new RoadDefinition(EditorDocument.NewRoadId(), name ?? Loc.F("Road {0}", Roads.Count + 1), roadTemplate, ImmutableCollectionsMarshal.AsImmutableArray(points.ToArray()))
		{
			Ground = (ground ?? (defaultGround ? NewRoadGround : null))
		};
		if (!Apply(() =>
		{
			Document.AddRoad(road);
		}))
		{
			return null;
		}
		SelectRoad(road.Id, points.Count - 1);
		return road.Id;
	}

	public int RoadSegmentCount(string id)
	{
		if (!_roadMeshes.TryGetValue(id, out RoadMeshes value))
		{
			return 0;
		}
		return value.Segments.Length;
	}

	public void ContinueRoadDrawing()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			if (SelectedRoadPoint < 0)
			{
				SelectedRoadPoint = selectedRoad.Points.Length - 1;
			}
			RoadDrawing = true;
			_roadFirstPoint = null;
			_roadFirstOutward = null;
			_roadGhost = null;
			RoadVersion++;
			Status = Loc.T("Click on the ground to add points: the next stretch follows the cursor. Double-click or Enter finishes.");
		}
	}

	public void FrameRoad(RoadDefinition road)
	{
		FrameFromAbove(road.Points, road.Name, 15f);
	}

	private void FrameFromAbove(IEnumerable<Vector3> points, string name, float minimum)
	{
		Bounds3 bounds = Bounds3.From(points.Select(Coordinates.GameToView));
		float num = Math.Max(minimum, bounds.Size.Length() * 0.6f);
		Vector3 vector = Coordinates.ViewToGame(bounds.Center);
		Vector3 vector2 = Coordinates.ViewToGame(Camera.Forward);
		vector2.Z = 0f;
		Vector3 value = vector2;
		value = ((value.LengthSquared() < 1E-06f) ? Vector3.UnitY : Vector3.Normalize(value));
		Vector3 vector3 = vector - value * num * 0.6f + Vector3.UnitZ * num * 0.8f;
		GoTo(CurrentView(name) with
		{
			X = vector3.X,
			Y = vector3.Y,
			Z = vector3.Z,
			Pitch = 0.9f
		});
	}

	private void CommitRoad(RoadDefinition road, string name)
	{
		_roadPreview = null;
		Apply(() =>
		{
			Document.UpdateRoad(road, name);
		});
		_roadsDirty = true;
		_sceneDirty = true;
		RoadVersion++;
	}

	public void PreviewRoadPoint(Vector3 game)
	{
		string selectedRoadId = SelectedRoadId;
		if (selectedRoadId != null && Roads.TryGetValue(selectedRoadId, out RoadDefinition value) && SelectedRoadPoint >= 0 && SelectedRoadPoint < value.Points.Length)
		{
			ImmutableArray<Vector3> points = ((_roadPreview?.Id == selectedRoadId) ? _roadPreview : value).Points.SetItem(SelectedRoadPoint, game);
			_roadPreview = value with
			{
				Points = points
			};
			_sceneDirty = true;
		}
	}

	public void CommitRoadPreview()
	{
		RoadDefinition roadPreview = _roadPreview;
		if ((object)roadPreview != null)
		{
			CommitRoad(roadPreview, Loc.T("Move road point"));
		}
	}

	public void CancelRoadPreview()
	{
		_roadPreview = null;
		_roadsDirty = true;
		_sceneDirty = true;
	}

	public void SetRoadPoint(int index, Vector3 game)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null && index >= 0 && index < selectedRoad.Points.Length)
		{
			CommitRoad(selectedRoad with
			{
				Points = selectedRoad.Points.SetItem(index, game)
			}, Loc.T("Move road point"));
		}
	}

	public void InsertRoadPoint()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			int num = Math.Clamp(SelectedRoadPoint, 0, selectedRoad.Points.Length - 2);
			Vector3[] source = RoadSpline.Sample(ImmutableCollectionsMarshal.AsImmutableArray(selectedRoad.Points.Skip(Math.Max(0, num - 1)).Take((num == 0) ? 3 : 4).ToArray()));
			Vector3 middle = (selectedRoad.Points[num] + selectedRoad.Points[num + 1]) * 0.5f;
			Vector3 item = source.OrderBy((Vector3 p) => Vector3.DistanceSquared(p, middle)).First();
			CommitRoad(selectedRoad with
			{
				Points = selectedRoad.Points.Insert(num + 1, item)
			}, Loc.T("Insert road point"));
			SelectedRoadPoint = num + 1;
		}
	}

	public void DeleteRoadPoint()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null && SelectedRoadPoint >= 0)
		{
			if (selectedRoad.Points.Length <= 2)
			{
				Status = Loc.T("A road needs two points: delete the road instead.");
				return;
			}
			int selectedRoadPoint = SelectedRoadPoint;
			CommitRoad(selectedRoad with
			{
				Points = selectedRoad.Points.RemoveAt(selectedRoadPoint)
			}, Loc.T("Delete road point"));
			SelectedRoadPoint = Math.Min(selectedRoadPoint, selectedRoad.Points.Length - 2);
		}
	}

	public void ReverseRoad()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			CommitRoad(selectedRoad with
			{
				Points = ImmutableCollectionsMarshal.AsImmutableArray(selectedRoad.Points.Reverse().ToArray())
			}, Loc.T("Reverse road"));
		}
	}

	public void SetRoadBanking(float degrees)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null && selectedRoad.Banking != degrees)
		{
			CommitRoad(selectedRoad with
			{
				Banking = Math.Clamp(degrees, -45f, 45f)
			}, Loc.T("Bank road"));
		}
	}

	public void RenameRoad(string name)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null && name.Trim().Length > 0 && selectedRoad.Name != name.Trim())
		{
			CommitRoad(selectedRoad with
			{
				Name = name.Trim()
			}, Loc.T("Rename road"));
		}
	}

	public void SetRoadTemplate(MeshReference template)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null && selectedRoad.Template != template)
		{
			CommitRoad(selectedRoad with
			{
				Template = template
			}, Loc.T("Change road type"));
		}
	}

	public void SnapRoadToGround()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad == null)
		{
			return;
		}
		ImmutableArray<Vector3> points = selectedRoad.Points.Select((Vector3 p) =>
		{
			Vector3 point = Coordinates.GameToView(p);
			float? num = Grid.Ground(point, 30f, 600f, "road:");
			if (!num.HasValue)
			{
				return p;
			}
			float valueOrDefault = num.GetValueOrDefault();
			Vector3 result = p;
			result.Z = valueOrDefault;
			return result;
		}).ToImmutableArray();
		CommitRoad(selectedRoad with
		{
			Points = points
		}, Loc.T("Snap road to ground"));
	}

	public void DeleteSelectedRoad()
	{
		string id = SelectedRoadId;
		if (id != null && Apply(() =>
		{
			Document.DeleteRoad(id);
		}))
		{
			SelectRoad(null);
		}
	}

	public void RebuildSelectedAsRoad()
	{
		if (CanRebuildSelectedAsRoad)
		{
			SourcePlacement sourcePlacement = Selected?.Original;
			if ((object)sourcePlacement != null)
			{
				RebuildGameRoad(sourcePlacement);
			}
		}
	}

	public string? RebuildGameRoad(SourcePlacement piece, MeshReference? type = null)
	{
		if ((object)piece.Mesh == null || piece.Deformation.IsDefaultOrEmpty)
		{
			return null;
		}
		Dictionary<string, SourcePlacement> dictionary = Document.Objects().Where((ScenePlacement o) =>
		{
			SourcePlacement original = o.Original;
			return (object)original != null && !original.Deformation.IsDefaultOrEmpty && original.Mesh?.Hash == piece.Mesh.Hash && !o.Deleted && !Roads.Values.Any((RoadDefinition r) => r.Replaces.Contains(o.Id));
		}).ToDictionary((ScenePlacement o) => o.Id, (ScenePlacement o) => o.Original);
		LinkedList<(SourcePlacement Piece, bool Reversed)> chain = new LinkedList<(SourcePlacement, bool)>();
		chain.AddFirst((piece, false));
		HashSet<string> used = new HashSet<string> { piece.Id };
		for (int num = 0; num < 64; num++)
		{
			Vector3 tail = Tail();
			SourcePlacement sourcePlacement = dictionary.Values.FirstOrDefault((SourcePlacement c) => !used.Contains(c.Id) && (Vector3.Distance(Start(c), tail) < 0.3f || Vector3.Distance(End(c), tail) < 0.3f));
			if ((object)sourcePlacement == null)
			{
				break;
			}
			chain.AddLast((sourcePlacement, Vector3.Distance(Start(sourcePlacement), tail) >= 0.3f));
			used.Add(sourcePlacement.Id);
		}
		for (int num2 = 0; num2 < 64; num2++)
		{
			Vector3 head = Head();
			SourcePlacement sourcePlacement2 = dictionary.Values.FirstOrDefault((SourcePlacement c) => !used.Contains(c.Id) && (Vector3.Distance(End(c), head) < 0.3f || Vector3.Distance(Start(c), head) < 0.3f));
			if ((object)sourcePlacement2 == null)
			{
				break;
			}
			chain.AddFirst((sourcePlacement2, Vector3.Distance(End(sourcePlacement2), head) >= 0.3f));
			used.Add(sourcePlacement2.Id);
		}
		List<Vector3> list = new List<Vector3>();
		foreach (var item3 in chain)
		{
			SourcePlacement item = item3.Piece;
			bool item2 = item3.Reversed;
			ImmutableArray<Vector3> immutableArray = RoadBuilder.ControlPoints(item.Transform, item.Deformation);
			IEnumerable<Vector3> enumerable2;
			if (!item2)
			{
				IEnumerable<Vector3> enumerable = immutableArray;
				enumerable2 = enumerable;
			}
			else
			{
				enumerable2 = immutableArray.Reverse();
			}
			IEnumerable<Vector3> enumerable3 = enumerable2;
			list.AddRange((list.Count == 0) ? enumerable3 : enumerable3.Skip(1));
		}
		bool flag = (object)type == null && CableBending.IsCable(piece.Mesh.Path);
		float x = (flag ? 0f : chain.Average(((SourcePlacement Piece, bool Reversed) c) => RoadBuilder.Banking(c.Piece.Transform, c.Piece.Deformation) * (float)((!c.Reversed) ? 1 : (-1))));
		RoadDefinition road = new RoadDefinition(EditorDocument.NewRoadId(), piece.Name, type ?? (piece.Mesh with
		{
			Appearance = "default"
		}), ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray()))
		{
			Banking = MathF.Round(x, 1)
		};
		string id = null;
		if (!Apply(() =>
		{
			id = Document.ReplaceWithRoad(chain.Select(((SourcePlacement Piece, bool Reversed) c) => c.Piece.Id).ToArray(), road);
		}))
		{
			return null;
		}
		SelectRoad(id);
		string status;
		if (flag)
		{
			status = ((chain.Count == 1) ? Loc.T("Cable ready to edit.") : Loc.F("{0} connected cables rebuilt as one editable cable.", chain.Count));
		}
		else
		{
			status = ((chain.Count == 1) ? Loc.T("Road piece ready to edit.") : Loc.F("{0} connected road pieces rebuilt as one editable road.", chain.Count));
		}
		Status = status;
		return id;
		static Vector3 End(SourcePlacement p)
		{
			ImmutableArray<Matrix4x4> deformation = p.Deformation;
			return Vector3.Transform(deformation[deformation.Length - 1].Translation, p.Transform.GameMatrix);
		}
		Vector3 Head()
		{
			if (!chain.First.Value.Reversed)
			{
				return Start(chain.First.Value.Piece);
			}
			return End(chain.First.Value.Piece);
		}
		static Vector3 Start(SourcePlacement p)
		{
			return Vector3.Transform(p.Deformation[0].Translation, p.Transform.GameMatrix);
		}
		Vector3 Tail()
		{
			if (!chain.Last.Value.Reversed)
			{
				return End(chain.Last.Value.Piece);
			}
			return Start(chain.Last.Value.Piece);
		}
	}

	public IReadOnlyList<SourcePlacement> GameRoadsMetBy(string roadId)
	{
		List<SourcePlacement> list = new List<SourcePlacement>();
		foreach (Junction item in Junctions.Junctions.Where((Junction j) => j.Arms.Any((JunctionArm a) => a.RoadId == roadId)))
		{
			foreach (JunctionArm item2 in item.Arms.Where((JunctionArm a) => !a.Trimmed && a.RoadId.StartsWith("game:", StringComparison.Ordinal)))
			{
				SourcePlacement piece = Document.TryGetObject(item2.RoadId.Substring("game:".Length))?.Original;
				if ((object)piece != null && !list.Any((SourcePlacement f) => f.Id == piece.Id))
				{
					list.Add(piece);
				}
			}
		}
		return list;
	}

	public void SmoothRoadProfile()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			CommitRoad(selectedRoad with
			{
				Points = RoadGeometry.SmoothProfile(selectedRoad.Points)
			}, Loc.T("Smooth road profile"));
		}
	}

	public void EvenRoadGrade()
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null)
		{
			CommitRoad(selectedRoad with
			{
				Points = RoadGeometry.EvenGrade(selectedRoad.Points)
			}, Loc.T("Even road grade"));
		}
	}

	public void SetRoadOverpass(bool overpass)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null && selectedRoad.Overpass != overpass)
		{
			CommitRoad(selectedRoad with
			{
				Overpass = overpass
			}, overpass ? Loc.T("Make the road an overpass") : Loc.T("Let the road meet others at junctions"));
		}
	}

	public void SetRoadGround(RoadGround? ground)
	{
		RoadDefinition selectedRoad = SelectedRoad;
		if ((object)selectedRoad != null && !(selectedRoad.Ground == ground))
		{
			RoadDefinition road = selectedRoad with
			{
				Ground = ground?.Validated()
			};
			string name;
			if ((object)ground == null)
			{
				name = Loc.T("Leave the terrain under the road");
			}
			else
			{
				name = (((object)selectedRoad.Ground == null) ? Loc.T("Shape the terrain under the road") : Loc.T("Change the road's earthworks"));
			}
			CommitRoad(road, name);
		}
	}

	public Task<GameSounds?> GameSoundsAsync()
	{
		if (_gameSounds != null)
		{
			return _gameSounds;
		}
		string game = Index?.GameDirectory;
		return _gameSounds = Task.Run(() =>
		{
			if (game == null)
			{
				GameSoundsError = Loc.T("Open a game installation first.");
				return (GameSounds)null;
			}
			if (!GameSounds.Installed(game))
			{
				GameSoundsError = Loc.T("The game's audio archives (audio_1_general, audio_2_soundbanks) are not installed.");
				return (GameSounds)null;
			}
			try
			{
				return GameSounds.Open(game);
			}
			catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is DllNotFoundException) ? true : false)
			{
				GameSoundsError = Loc.F("The game's sounds could not be read: {0}", ex.Message);
				return (GameSounds)null;
			}
		});
	}

	public IEnumerable<(string Id, string Event, Vector3 Position, float Radius)> SoundEmitters(Vector3 around, float range)
	{
		float limit = range * range;
		ImmutableDictionary<string, PlacementEdit> modified = Document.Project.Changes.Modified;
		foreach (SectorSnapshot value2 in Document.ResidentSectors.Values)
		{
			foreach (SourcePlacement placement in value2.Placements)
			{
				ElementProperties element = placement.Element;
				if ((object)element != null && element.Kind == ElementKind.Sound)
				{
					string soundEvent = element.SoundEvent;
					if (soundEvent != null && soundEvent.Length > 0 && Vector3.DistanceSquared(placement.Transform.Position, around) <= limit && (!modified.TryGetValue(placement.Source.ObjectId, out PlacementEdit value) || !value.Deleted))
					{
						yield return (Id: placement.Source.ObjectId, Event: element.SoundEvent, Position: placement.Transform.Position, Radius: element.Radius);
					}
				}
			}
		}
		foreach (AuthoredElement value3 in Elements.Values)
		{
			ElementProperties properties = value3.Properties;
			if ((object)properties != null && properties.Kind == ElementKind.Sound)
			{
				string soundEvent = properties.SoundEvent;
				if (soundEvent != null && soundEvent.Length > 0 && Vector3.DistanceSquared(value3.Transform.Position, around) <= limit)
				{
					yield return (Id: value3.Id, Event: properties.SoundEvent, Position: value3.Transform.Position, Radius: properties.Radius);
				}
			}
		}
	}

	public static ElementStamp SoundStamp(CustomSoundInfo info)
	{
		return new ElementStamp(info.Name, new ElementProperties(ElementKind.CustomSound)
		{
			Radius = 15f,
			Audio = new SoundSettings
			{
				Sound = info.Id,
				MinDistance = 2f
			}
		});
	}

	public int CustomSoundUses(string id)
	{
		return Elements.Values.Count((AuthoredElement e) => e.Properties.Audio?.Sound == id);
	}

	public Open77SoundSet SoundsForOpen77()
	{
		return Open77Sounds.Collect(Document.Project, CustomSounds);
	}

	public bool IsMissingSound(ElementProperties p)
	{
		if (p.Kind == ElementKind.CustomSound)
		{
			if ((object)p.Audio != null)
			{
				return (object)CustomSounds.Get(p.Audio.Sound) == null;
			}
			return true;
		}
		return false;
	}

	public static ulong TerrainMeshHash(TerrainCell cell)
	{
		return FNV1A64HashAlgorithm.HashString(cell.MeshPath);
	}

	private static ulong TerrainMaskHash(TerrainCell cell)
	{
		return FNV1A64HashAlgorithm.HashString("ncwe-terrain-mask:" + cell);
	}

	private IMaterialSource TerrainMaterials(IMaterialSource inner)
	{
		GameArchiveIndex index = Index;
		return _terrainMaterials = new TerrainMaterialSource(inner, this, (ulong mesh) => (!TerrainCell.TryParseMeshPath(index.Find(mesh)?.Path, out var cell)) ? ((TerrainCell?)null) : new TerrainCell?(cell), (TerrainCell cell) =>
		{
			try
			{
				return index.ReadTerrainCellTextures(cell);
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is NotSupportedException) ? true : false)
			{
				return ((MaskData? Mask, TextureData? Normal, TextureData? Tint))(Mask: null, Normal: null, Tint: null);
			}
		});
	}

	private void ResetTerrain()
	{
		TerrainCell[] array = _terrainPreviews.Keys.ToArray();
		foreach (TerrainCell cell in array)
		{
			RemoveTerrainPreview(cell);
		}
		_terrainPreviews.Clear();
		TerrainSurfaces.Clear();
		TerrainMasks.Clear();
		_terrainStroke = false;
		TerrainCursor = null;
		_terrainCommitted = null;
		if (Index == null)
		{
			Terrain = null;
			_terrainSource = null;
			return;
		}
		_terrainSource = new ArchiveTerrainSource(Index);
		Terrain = new TerrainSculptor(_terrainSource);
		Terrain.BaseLoaded += (TerrainCell _) =>
		{
			Interlocked.Increment(ref _terrainBasesArrived);
		};
	}

	private void UpdateTerrain(double now)
	{
		if (Index != null && Terrain == null)
		{
			ResetTerrain();
		}
		_renderer.PumpReloadedTextures();
		TerrainSculptor terrain = Terrain;
		if (terrain == null)
		{
			return;
		}
		UpdateRoadShapes(terrain, now);
		ImmutableDictionary<string, TerrainCellData> immutableDictionary = Document.Project.Changes.Terrain ?? ImmutableDictionary<string, TerrainCellData>.Empty;
		if (immutableDictionary != _terrainCommitted && !_terrainStroke)
		{
			terrain.SetCommitted(immutableDictionary);
			_terrainCommitted = immutableDictionary;
		}
		if (now >= _nextTerrainPrefetch)
		{
			_nextTerrainPrefetch = now + 0.5;
			terrain.Ensure(terrain.EditedCells);
			terrain.Ensure(terrain.ShapedCells);
			if (TerrainMode)
			{
				Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
				terrain.Ensure(from c in TerrainCell.Covering(new Vector2(eye.X, eye.Y), 320f)
					orderby Vector2.DistanceSquared(c.Centre, new Vector2(eye.X, eye.Y))
					select c);
			}
		}
		Vector3? terrainCursor = TerrainCursor;
		if (terrainCursor.HasValue)
		{
			Vector3 valueOrDefault = terrainCursor.GetValueOrDefault();
			terrain.Ensure(TerrainCell.Covering(new Vector2(valueOrDefault.X, valueOrDefault.Y), TerrainBrush.Radius + 8f));
		}
		UpdateTerrainPreviews(now);
		if (_terrainFollowCells.Count == 0 || !(now >= _nextTerrainFollow))
		{
			return;
		}
		foreach (var (item, sectorRender2) in _sectorRender)
		{
			HashSet<TerrainCell> foliageCells = sectorRender2.FoliageCells;
			if (foliageCells != null && foliageCells.Overlaps(_terrainFollowCells))
			{
				_terrainDirtySectors.Add(item);
			}
		}
		_terrainFollowCells.Clear();
		_nextTerrainFollow = now + (_terrainStroke ? 0.4 : 0.0);
		if (_terrainDirtySectors.Count != 0)
		{
			_sceneDirty = true;
		}
	}

	private void UpdateTerrainPreviews(double now)
	{
		TerrainSculptor sculptor = Terrain;
		bool flag = false;
		TerrainCell[] array = sculptor.EditedCells.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			TerrainCell terrainCell = array[i];
			TerrainBase terrainBase = sculptor.Base(terrainCell);
			if (terrainBase == null)
			{
				continue;
			}
			if (!_terrainPreviews.TryGetValue(terrainCell, out TerrainPreview value))
			{
				value = (_terrainPreviews[terrainCell] = new TerrainPreview());
			}
			int num = sculptor.Generation(terrainCell);
			if (value.Generation == num || (_terrainStroke && now - value.BuiltAt < 0.08))
			{
				continue;
			}
			TerrainCellEdit edit = sculptor.Effective(terrainCell);
			ulong num2 = TerrainMeshHash(terrainCell);
			MeshAsset meshAsset = TerrainMesher.Preview(terrainBase, edit, terrainCell.MeshPath + "#ncwe", num, keepVertices: true);
			if ((object)value.Asset == null)
			{
				value.Bounds = new Bounds3(meshAsset.Bounds.Min - new Vector3(0f, 300f, 0f), meshAsset.Bounds.Max + new Vector3(0f, 600f, 0f));
				TerrainSurfaces[num2] = new TerrainSurfaceState(terrainCell, TerrainMaskHash(terrainCell), meshAsset.Parts.Select((MeshPart p) => p.Vertices.Length).ToArray(), meshAsset.Parts.Select((MeshPart p) => p.Vertices.Select((MeshVertex v) =>
				{
					Vector3 vector = Coordinates.ViewToGame(v.Position);
					return new Vector2(vector.X, vector.Y);
				}).ToArray()).ToArray());
			}
			meshAsset = meshAsset with
			{
				Bounds = value.Bounds
			};
			_terrainFollowCells.Add(terrainCell);
			bool num3 = (object)value.Asset != null && _assets.TryGetValue(num2, out MeshAsset value2) && (object)value2 == value.Asset && _renderer.UpdateWorldMeshInPlace(num2, meshAsset);
			value.Asset = meshAsset;
			value.Generation = num;
			value.BuiltAt = now;
			_assets[num2] = meshAsset;
			if (!num3)
			{
				flag = true;
			}
			_gridDirty = true;
		}
		array = _terrainPreviews.Keys.Where((TerrainCell c) => sculptor.Effective(c) == null).ToArray();
		foreach (TerrainCell cell in array)
		{
			RemoveTerrainPreview(cell);
			flag = true;
		}
		if (flag)
		{
			SetWorldAssets();
			_sceneDirty = true;
		}
		foreach (var (cell2, terrainPreview3) in _terrainPreviews)
		{
			if (terrainPreview3.TexturesGeneration != terrainPreview3.Generation && (!_terrainStroke || !(now - terrainPreview3.TexturesAt < 0.25)))
			{
				TerrainBase terrainBase2 = sculptor.Base(cell2);
				if (terrainBase2 != null)
				{
					UpdateTerrainTextures(cell2, terrainBase2, sculptor.Effective(cell2));
					terrainPreview3.TexturesGeneration = terrainPreview3.Generation;
					terrainPreview3.TexturesAt = now;
				}
			}
		}
	}

	private void RemoveTerrainPreview(TerrainCell cell)
	{
		_terrainPreviews.Remove(cell);
		_terrainFollowCells.Add(cell);
		ulong hash = TerrainMeshHash(cell);
		TerrainSurfaces.TryRemove(hash, out TerrainSurfaceState _);
		TerrainMasks.TryRemove(TerrainMaskHash(cell), out MaskData _);
		NeighborhoodStreamer? streamer = _streamer;
		MeshAsset meshAsset = ((streamer != null) ? streamer.DrawableMeshes.FirstOrDefault((KeyValuePair<ulong, MeshAsset> m) => m.Key == hash).Value : null);
		if ((object)meshAsset != null)
		{
			_assets[hash] = meshAsset;
		}
		else
		{
			_assets.Remove(hash);
		}
		_gridDirty = true;
	}

	private bool AddTerrainAssets()
	{
		bool result = false;
		foreach (var (cell, terrainPreview2) in _terrainPreviews)
		{
			if ((object)terrainPreview2.Asset != null)
			{
				ulong key = TerrainMeshHash(cell);
				if (!_assets.TryGetValue(key, out MeshAsset value) || (object)value != terrainPreview2.Asset)
				{
					_assets[key] = terrainPreview2.Asset;
					result = true;
				}
			}
		}
		return result;
	}

	private void UpdateTerrainTextures(TerrainCell cell, TerrainBase b, TerrainCellEdit? edit)
	{
		ulong num = TerrainMaskHash(cell);
		TerrainMasks[num] = TerrainTextures.Mask(edit?.Paint?.Resolve(b) ?? b.Paint);
		_renderer.ReloadTexture(num, mask: true);
	}

	public void UpdateTerrainHover(Vector2? pixel, Vector2 viewport)
	{
		TerrainSculptor terrain = Terrain;
		if (terrain != null && pixel.HasValue)
		{
			Vector2 valueOrDefault = pixel.GetValueOrDefault();
			(Vector3, Vector3)? tuple = GameRay(valueOrDefault, viewport);
			if (tuple.HasValue)
			{
				(Vector3, Vector3) valueOrDefault2 = tuple.GetValueOrDefault();
				Vector3 item = valueOrDefault2.Item1;
				Vector3 item2 = valueOrDefault2.Item2;
				Vector3? vector = terrain.Raycast(item, item2, 3000f);
				if (!vector.HasValue && !_terrainStroke)
				{
					Ray3 ray = new Ray3(Coordinates.GameToView(item), Coordinates.GameToView(item2));
					float? num = Grid.Raycast(ray, 3000f);
					if (num.HasValue)
					{
						float valueOrDefault3 = num.GetValueOrDefault();
						Vector3 vector2 = item + item2 * valueOrDefault3;
						terrain.Ensure(TerrainCell.Covering(new Vector2(vector2.X, vector2.Y), 64f));
					}
				}
				TerrainCursor = vector ?? (_terrainStroke ? TerrainCursor : ((Vector3?)null));
				return;
			}
		}
		if (!_terrainStroke)
		{
			TerrainCursor = null;
		}
	}

	public bool BeginTerrainStroke(bool alternate)
	{
		TerrainSculptor terrain = Terrain;
		if (terrain != null)
		{
			Vector3? terrainCursor = TerrainCursor;
			if (terrainCursor.HasValue)
			{
				Vector3 valueOrDefault = terrainCursor.GetValueOrDefault();
				if (Document.ReadOnly)
				{
					Error = Loc.T("This project is read-only.");
					return false;
				}
				TerrainBrush terrainBrush = TerrainBrush with
				{
					Erase = (alternate != TerrainBrush.Erase)
				};
				terrain.BeginStroke(terrainBrush, new Vector2(valueOrDefault.X, valueOrDefault.Y));
				_terrainStroke = true;
				_terrainLast = new Vector2(valueOrDefault.X, valueOrDefault.Y);
				App.Breadcrumb("terrain stroke " + terrainBrush.Kind);
				TerrainStrokeTick(1f / 60f, first: true);
				return true;
			}
		}
		return false;
	}

	public void TerrainStrokeTick(float dt, bool first = false)
	{
		if (!_terrainStroke)
		{
			return;
		}
		TerrainSculptor terrain = Terrain;
		if (terrain == null)
		{
			return;
		}
		TerrainBrush brush = terrain.Brush;
		if ((object)brush == null)
		{
			return;
		}
		Vector3? terrainCursor = TerrainCursor;
		if (!terrainCursor.HasValue)
		{
			return;
		}
		Vector3 valueOrDefault = terrainCursor.GetValueOrDefault();
		Vector2 vector = new Vector2(valueOrDefault.X, valueOrDefault.Y);
		if (brush.Kind == TerrainBrushKind.Ramp)
		{
			terrain.Stamp(vector);
			_terrainLast = vector;
			return;
		}
		int num;
		switch (brush.Kind)
		{
		case TerrainBrushKind.Raise:
		case TerrainBrushKind.Lower:
		case TerrainBrushKind.Mountain:
		case TerrainBrushKind.Roughen:
			num = 1;
			break;
		case TerrainBrushKind.Hole:
		case TerrainBrushKind.ClearPlants:
			num = 1;
			break;
		default:
			num = 6;
			break;
		}
		float num2 = num;
		TerrainBrushKind kind = brush.Kind;
		bool flag = ((kind == TerrainBrushKind.Hole || kind == TerrainBrushKind.ClearPlants) ? true : false);
		float num3 = (flag ? 1f : (Math.Clamp(dt, 0f, 0.1f) * num2));
		float num4 = Math.Max(0.25f, brush.Radius * 0.25f);
		float num5 = Vector2.Distance(_terrainLast, vector);
		int num6 = (first ? 1 : Math.Clamp((int)MathF.Ceiling(num5 / num4), 1, 64));
		for (int i = 1; i <= num6; i++)
		{
			Vector2 vector2 = (first ? vector : Vector2.Lerp(_terrainLast, vector, (float)i / (float)num6));
			TerrainSculptor terrainSculptor = terrain;
			Vector2 centre = vector2;
			kind = brush.Kind;
			flag = ((kind == TerrainBrushKind.Hole || kind == TerrainBrushKind.ClearPlants) ? true : false);
			terrainSculptor.Stamp(centre, flag ? 1f : (num3 / (float)num6));
		}
		_terrainLast = vector;
	}

	public void EndTerrainStroke()
	{
		if (!_terrainStroke)
		{
			return;
		}
		TerrainSculptor terrain = Terrain;
		if (terrain == null)
		{
			return;
		}
		TerrainBrushKind? terrainBrushKind = terrain.Brush?.Kind;
		bool flag = terrain.Brush?.Erase ?? false;
		_terrainStroke = false;
		Dictionary<string, PlacementTransform> moved = TerrainFollowers(terrain);
		IReadOnlyDictionary<string, TerrainCellData?> changes = terrain.EndStroke();
		if (changes.Count == 0)
		{
			return;
		}
		string name = terrainBrushKind switch
		{
			TerrainBrushKind.Raise => flag ? Loc.T("Lower terrain") : Loc.T("Raise terrain"), 
			TerrainBrushKind.Lower => flag ? Loc.T("Raise terrain") : Loc.T("Lower terrain"), 
			TerrainBrushKind.Smooth => Loc.T("Smooth terrain"), 
			TerrainBrushKind.Flatten => Loc.T("Flatten terrain"), 
			TerrainBrushKind.Mountain => Loc.T("Raise mountains"), 
			TerrainBrushKind.Roughen => Loc.T("Roughen terrain"), 
			TerrainBrushKind.Hole => flag ? Loc.T("Fill terrain holes") : Loc.T("Cut terrain"), 
			TerrainBrushKind.Paint => flag ? Loc.T("Remove terrain paint") : Loc.T("Paint terrain"), 
			TerrainBrushKind.Terrace => Loc.T("Terrace terrain"), 
			TerrainBrushKind.Erode => Loc.T("Erode terrain"), 
			TerrainBrushKind.Ramp => Loc.T("Build a ramp"), 
			TerrainBrushKind.ClearPlants => flag ? Loc.T("Bring plants back") : Loc.T("Remove plants"), 
			_ => Loc.T("Restore terrain"), 
		};
		if (Apply(() =>
		{
			Document.UpdateTerrain(changes, name, moved);
		}))
		{
			_terrainCommitted = Document.Project.Changes.Terrain;
			Status = ((changes.Count == 1) ? Loc.F("{0}: 1 cell of 128 m changed.", name) : Loc.F("{0}: {1} cells of 128 m changed.", name, changes.Count));
			if (moved.Count > 0)
			{
				Status = Status + " " + ((moved.Count == 1) ? Loc.T("1 object on that ground moved with it.") : Loc.F("{0} objects on that ground moved with it.", moved.Count));
			}
			LastTerrainFollowers = moved.Count;
		}
		else
		{
			terrain.SetCommitted(Document.Project.Changes.Terrain ?? ImmutableDictionary<string, TerrainCellData>.Empty);
		}
	}

	private Dictionary<string, PlacementTransform> TerrainFollowers(TerrainSculptor sculptor)
	{
		Dictionary<string, PlacementTransform> moved = new Dictionary<string, PlacementTransform>(StringComparer.Ordinal);
		if (!TerrainObjectsFollow)
		{
			return moved;
		}
		HashSet<TerrainCell> cells = sculptor.StrokeCells.ToHashSet();
		if (cells.Count == 0)
		{
			return moved;
		}
		ImmutableDictionary<string, PlacementEdit> modified = Document.Project.Changes.Modified;
		foreach (SectorSnapshot value2 in Document.ResidentSectors.Values)
		{
			foreach (SourcePlacement placement in value2.Placements)
			{
				if (!placement.CanEdit)
				{
					continue;
				}
				Vector3? vector;
				if (modified.TryGetValue(placement.Id, out var value))
				{
					vector = (value.Deleted ? ((Vector3?)null) : new Vector3?((value.Transform ?? placement.Transform).Position));
				}
				else
				{
					vector = placement.Transform.Position;
				}
				if (!vector.HasValue)
				{
					continue;
				}
				Vector3 valueOrDefault = vector.GetValueOrDefault();
				if (Inside(valueOrDefault))
				{
					ScenePlacement scenePlacement = Document.TryGetObject(placement.Id);
					if ((object)scenePlacement != null)
					{
						Consider(scenePlacement);
					}
				}
			}
		}
		foreach (AuthoredPlacement value3 in Document.Project.Changes.Added.Values)
		{
			if (Inside(value3.Transform.Position))
			{
				ScenePlacement scenePlacement2 = Document.TryGetObject(value3.Id);
				if ((object)scenePlacement2 != null)
				{
					Consider(scenePlacement2);
				}
			}
		}
		foreach (AuthoredElement value4 in Document.Project.Changes.Elements.Values)
		{
			if (Inside(value4.Transform.Position))
			{
				ScenePlacement scenePlacement3 = Document.TryGetObject(value4.Id);
				if ((object)scenePlacement3 != null)
				{
					Consider(scenePlacement3);
				}
			}
		}
		return moved;
		void Consider(ScenePlacement item)
		{
			if (item.CanEdit && !item.Deleted && !item.IsCollision)
			{
				SourcePlacement? original = item.Original;
				if ((object)original == null || !original.OccluderNode)
				{
					bool flag;
					switch (item.Original?.Source.NodeType)
					{
					case "worldFoliageNode":
					case "worldTerrainMeshNode":
					case "worldTerrainCollisionNode":
					case "worldRoadProxyMeshNode":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (!flag)
					{
						PlacementTransform transform = item.Transform;
						Vector3 position = transform.Position;
						Bounds3? bounds = GameBounds(item);
						if (bounds.HasValue)
						{
							Bounds3 valueOrDefault2 = bounds.GetValueOrDefault();
							if (MathF.Max(valueOrDefault2.Max.X - valueOrDefault2.Min.X, valueOrDefault2.Max.Y - valueOrDefault2.Min.Y) > 40f)
							{
								return;
							}
							position = new Vector3((valueOrDefault2.Min.X + valueOrDefault2.Max.X) / 2f, (valueOrDefault2.Min.Y + valueOrDefault2.Max.Y) / 2f, valueOrDefault2.Min.Z);
						}
						float? num = TerrainFollow.GroundMoved(sculptor, sculptor.CommittedDeltaAt, position, 1.5f, 0.75f);
						if (num.HasValue)
						{
							float valueOrDefault3 = num.GetValueOrDefault();
							moved[item.Id] = transform with
							{
								Position = transform.Position + new Vector3(0f, 0f, valueOrDefault3)
							};
						}
					}
				}
			}
		}
		bool Inside(Vector3 p)
		{
			return cells.Contains(TerrainCell.At(new Vector2(p.X, p.Y)));
		}
	}

	public void CancelTerrainStroke()
	{
		if (_terrainStroke)
		{
			_terrainStroke = false;
			Terrain?.CancelStroke();
		}
	}

	public void ResizeTerrainBrush(float factor)
	{
		TerrainBrush = (TerrainBrush with
		{
			Radius = TerrainBrush.Radius * factor
		}).Validated();
	}

	public void ScaleTerrainStrength(float factor)
	{
		TerrainBrush terrainBrush = TerrainBrush;
		TerrainBrushKind kind = terrainBrush.Kind;
		bool flag = (((uint)kind <= 1u || (uint)(kind - 4) <= 1u) ? true : false);
		float max = ((!flag) ? 1 : 50);
		TerrainBrush = terrainBrush with
		{
			Strength = Math.Clamp(terrainBrush.Strength * factor, 0.01f, max)
		};
	}

	public IReadOnlyList<Vector2[]> TerrainBrushOutline(Vector2 viewport)
	{
		TerrainSculptor terrain = Terrain;
		if (terrain != null)
		{
			Vector3? terrainCursor = TerrainCursor;
			if (terrainCursor.HasValue)
			{
				Vector3 valueOrDefault = terrainCursor.GetValueOrDefault();
				List<Vector2[]> list = new List<Vector2[]>();
				float[] array = new float[2]
				{
					TerrainBrush.Radius,
					TerrainBrush.Radius * Math.Clamp(TerrainBrush.Hardness, 0f, 0.99f)
				};
				Vector2? vector;
				foreach (float num in array)
				{
					if (num < 0.3f)
					{
						continue;
					}
					List<Vector2> list2 = new List<Vector2>(65);
					for (int j = 0; j <= 64; j++)
					{
						float x = (float)j * ((float)Math.PI * 2f) / 64f;
						Vector2 position = new Vector2(valueOrDefault.X + MathF.Cos(x) * num, valueOrDefault.Y + MathF.Sin(x) * num);
						float z = (terrain.HeightAt(position) ?? valueOrDefault.Z) + 0.15f;
						vector = ScreenOf(Coordinates.GameToView(new Vector3(position.X, position.Y, z)), viewport);
						if (vector.HasValue)
						{
							Vector2 valueOrDefault2 = vector.GetValueOrDefault();
							list2.Add(valueOrDefault2);
						}
						else if (list2.Count > 1)
						{
							list.Add(list2.ToArray());
							list2.Clear();
						}
					}
					if (list2.Count > 1)
					{
						list.Add(list2.ToArray());
					}
				}
				vector = terrain.RampStart;
				if (vector.HasValue)
				{
					Vector2 valueOrDefault3 = vector.GetValueOrDefault();
					Vector2 value = new Vector2(valueOrDefault.X, valueOrDefault.Y);
					int num2 = Math.Clamp((int)(Vector2.Distance(valueOrDefault3, value) / 2f), 1, 128);
					List<Vector2> list3 = new List<Vector2>(num2 + 1);
					for (int k = 0; k <= num2; k++)
					{
						Vector2 position2 = Vector2.Lerp(valueOrDefault3, value, (float)k / (float)num2);
						vector = ScreenOf(Coordinates.GameToView(new Vector3(position2.X, position2.Y, (terrain.HeightAt(position2) ?? valueOrDefault.Z) + 0.3f)), viewport);
						if (vector.HasValue)
						{
							Vector2 valueOrDefault4 = vector.GetValueOrDefault();
							list3.Add(valueOrDefault4);
						}
					}
					if (list3.Count > 1)
					{
						list.Add(list3.ToArray());
					}
				}
				return list;
			}
		}
		return Array.Empty<Vector2[]>();
	}

	public int TerrainStroke(TerrainBrush brush, IReadOnlyList<Vector2> points, float amount = 1f)
	{
		TerrainSculptor sculptor = Terrain;
		if (sculptor == null)
		{
			throw new InvalidOperationException(Loc.T("Open the game first."));
		}
		if (Document.ReadOnly)
		{
			throw new InvalidOperationException(Loc.T("This project is read-only."));
		}
		if (points.Count == 0)
		{
			return 0;
		}
		TerrainCell[] array = points.SelectMany((Vector2 p) => TerrainCell.Covering(p, brush.Radius + 8f)).Distinct().ToArray();
		sculptor.Load(array);
		if (array.All((TerrainCell c) => sculptor.Base(c) == null))
		{
			throw new InvalidOperationException(Loc.T("There is no game terrain there."));
		}
		CancelTerrainStroke();
		sculptor.BeginStroke(brush, points[0]);
		foreach (Vector2 point in points)
		{
			sculptor.Stamp(point, amount);
		}
		_terrainStroke = true;
		TerrainBrush terrainBrush = TerrainBrush;
		try
		{
			EndTerrainStroke();
		}
		finally
		{
			TerrainBrush = terrainBrush;
		}
		return Document.Project.Changes.Terrain?.Count ?? 0;
	}

	public void ClearTerrain()
	{
		ImmutableDictionary<string, TerrainCellData> terrain = Document.Project.Changes.Terrain;
		if (terrain != null && terrain.Count > 0)
		{
			Dictionary<string, TerrainCellData> changes = terrain.Keys.ToDictionary((string k) => k, (string k) => (TerrainCellData)null);
			if (Apply(() =>
			{
				Document.UpdateTerrain(changes, Loc.T("Clear terrain edits"));
			}))
			{
				Status = Loc.F("Terrain edits cleared ({0} cells).", changes.Count);
			}
		}
	}

	public (int Cells, int Sculpted, int Painted, int Cut) TerrainSummary()
	{
		TerrainSculptor terrain = Terrain;
		if (terrain == null)
		{
			return default;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		foreach (TerrainCell editedCell in terrain.EditedCells)
		{
			TerrainCellEdit terrainCellEdit = terrain.Edit(editedCell);
			if (terrainCellEdit != null)
			{
				num++;
				if (terrainCellEdit.Height != null)
				{
					num2++;
				}
				if (terrainCellEdit.Paint != null)
				{
					num3++;
				}
				if (terrainCellEdit.Holes != null)
				{
					num4++;
				}
			}
		}
		return (Cells: num, Sculpted: num2, Painted: num3, Cut: num4);
	}

	public async Task<IReadOnlyList<string>?> CreateTextAsync(LetterTextOptions options, PlacementTransform origin)
	{
		try
		{
			GameArchiveIndex index = Index;
			if (index == null)
			{
				throw new InvalidOperationException("Load the game archives first.");
			}
			options = options.Validated();
			EditorDocument document = Document;
			Dictionary<char, LetterGlyph> glyphs = new Dictionary<char, LetterGlyph>();
			foreach (char c in (from c2 in options.Text.Append('A')
				where !char.IsWhiteSpace(c2)
				select c2).Distinct())
			{
				string path = LetterTextOptions.AssetPath(c);
				ArchiveResource resource = index.Find(FNV1A64HashAlgorithm.HashString(path)) ?? throw new InvalidDataException("Missing game letter: " + c);
				MeshAsset meshAsset = await index.ReadMeshConcurrentAsync(resource.Hash, default, long.MaxValue, 268435456L);
				glyphs.Add(c, new LetterGlyph(new MeshReference(resource.Hash, path), meshAsset.Bounds));
			}
			if (Document != document || Index != index)
			{
				throw new InvalidOperationException("The project changed while preparing the text.");
			}
			ImmutableArray<AuthoredPlacement> placements = LetterText.Layout(options, glyphs, origin);
			IReadOnlyList<string> ids = null;
			string name = options.Text.Replace('\n', ' ').Trim();
			if (name.Length > 80)
			{
				name = name.Substring(0, 80);
			}
			if (!Apply(() =>
			{
				ids = Document.AddBatch(placements, Array.Empty<AuthoredElement>(), Array.Empty<AuthoredCollision>(), Loc.T("Create 3D text"), name);
			}))
			{
				return null;
			}
			SelectMany(ids, recordHistory: false);
			OutlinerVersion++;
			Status = Loc.F("Created {0} letters in one group.", placements.Length);
			return ids;
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is IOException || ex is ArgumentException) ? true : false)
		{
			Error = ex.Message;
			return null;
		}
	}

	public void EnsureTraffic()
	{
		if (_trafficLoad != null)
		{
			return;
		}
		GameArchiveIndex index = Index;
		if (index != null)
		{
			Status = Loc.T("Reading the game's traffic lanes (about 32,000)…");
			_trafficLoad = Task.Run(() => TrafficNetwork.Load(index));
		}
	}

	public TrafficLaneState? Lane(string key)
	{
		if (TrafficEdits.TryGetValue(key, out TrafficLaneEdit value))
		{
			return value.State;
		}
		int num = TrafficKeys.GameIndex(key);
		TrafficNetwork traffic = Traffic;
		if (traffic == null || num < 0 || num >= traffic.Count)
		{
			return null;
		}
		return traffic.Lanes[num];
	}

	public bool IsLaneDeleted(string key)
	{
		if (TrafficEdits.TryGetValue(key, out TrafficLaneEdit value))
		{
			return value.Deleted;
		}
		return false;
	}

	public TrafficLaneEdit? LaneEdit(string key)
	{
		return TrafficEdits.GetValueOrDefault(key);
	}

	public string? TwinOf(string key)
	{
		if (TrafficKeys.IsCreated(key))
		{
			return TrafficEdits.GetValueOrDefault(key)?.Twin;
		}
		int num = Traffic?.TwinOf(TrafficKeys.GameIndex(key)) ?? (-1);
		if (num < 0)
		{
			return null;
		}
		return TrafficKeys.Game(num);
	}

	public string LaneEntryId(string key)
	{
		if (TrafficKeys.IsCreated(key))
		{
			string text = TrafficEdits.GetValueOrDefault(key)?.Twin;
			if (text != null && TrafficEdits.ContainsKey(text))
			{
				if (string.CompareOrdinal(key, text) <= 0)
				{
					return key;
				}
				return text;
			}
		}
		return key;
	}

	public void FrameLane(string key)
	{
		TrafficLaneState trafficLaneState = Lane(key);
		if ((object)trafficLaneState != null)
		{
			object points = trafficLaneState.Outline;
			string text = LaneEdit(key)?.Name;
			FrameFromAbove((IEnumerable<Vector3>)points, (text != null && text.Length > 0) ? text : Loc.F("{0} lane", Loc.T(LaneKind(trafficLaneState.Flags))), 12f);
		}
	}

	public bool LaneNearCamera(string key)
	{
		TrafficLaneState trafficLaneState = Lane(key);
		if ((object)trafficLaneState == null)
		{
			return false;
		}
		Vector3 vector = Coordinates.ViewToGame(Camera.Eye);
		return TrafficNetwork.Distance(TrafficNetwork.Flat(trafficLaneState.Outline, trafficLaneState.Width), new Vector2(vector.X, vector.Y)) <= Math.Min(TrafficRange, 400f) * 0.8f;
	}

	public bool TrafficReady()
	{
		EnsureTraffic();
		if (Traffic != null)
		{
			return true;
		}
		Status = Loc.T("The game's traffic lanes are still loading: try again in a moment.");
		return false;
	}

	public static string LaneKind(TrafficLaneFlags flags)
	{
		if ((flags & TrafficLaneFlags.Highway) == 0)
		{
			if ((flags & TrafficLaneFlags.Intersection) == 0 || (flags & TrafficLaneFlags.Road) == 0)
			{
				if ((flags & TrafficLaneFlags.CrossWalk) == 0)
				{
					if ((flags & TrafficLaneFlags.Road) == 0)
					{
						if ((flags & TrafficLaneFlags.Pavement) == 0)
						{
							if ((flags & TrafficLaneFlags.PatrolRoute) == 0)
							{
								return "Path";
							}
							return "Patrol route";
						}
						if ((flags & TrafficLaneFlags.Intersection) == 0)
						{
							return "Pavement";
						}
						return "Pavement crossing";
					}
					return "Road";
				}
				return "Crosswalk";
			}
			return "Road intersection";
		}
		return "Highway";
	}

	public List<string> LanesNear(Vector3 center, float radius)
	{
		List<string> list = new List<string>();
		TrafficNetwork traffic = Traffic;
		if (traffic != null)
		{
			foreach (int item2 in traffic.Near(center, radius))
			{
				list.Add(TrafficKeys.Game(item2));
			}
		}
		Vector2 point = new Vector2(center.X, center.Y);
		foreach (var (item, trafficLaneEdit2) in TrafficEdits)
		{
			if (trafficLaneEdit2.IsCreated && TrafficNetwork.Distance(TrafficNetwork.Flat(trafficLaneEdit2.State.Outline, trafficLaneEdit2.State.Width), point) <= radius)
			{
				list.Add(item);
			}
		}
		return list;
	}

	public void SelectLane(string? key, int point = -1)
	{
		if (key != null && (object)Lane(key) == null)
		{
			key = null;
		}
		SelectedLane = key;
		SelectedLanePoint = ((key == null) ? (-1) : point);
		_lanePreview = null;
		if (key != null && SelectedId != null)
		{
			Select(null);
		}
		TrafficVersion++;
	}

	public void SelectLanePoint(int index)
	{
		TrafficLaneState selectedLaneState = SelectedLaneState;
		if ((object)selectedLaneState != null)
		{
			SelectedLanePoint = ((index >= 0 && index < selectedLaneState.Outline.Length) ? index : (-1));
			TrafficVersion++;
		}
	}

	private static bool SameLane(TrafficLaneState a, TrafficLaneState b)
	{
		if (a.Width == b.Width && a.MaxSpeed == b.MaxSpeed && a.Flags == b.Flags && a.Outline.SequenceEqual(b.Outline) && a.Out.SequenceEqual(b.Out) && a.In.SequenceEqual(b.In))
		{
			return a.Crowd == b.Crowd;
		}
		return false;
	}

	public bool SetCrowdSlots(int period, float count)
	{
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			TrafficLaneState trafficLaneState = Lane(selectedLane);
			if ((object)trafficLaneState != null)
			{
				CrowdLaneSettings crowd = trafficLaneState.Crowd;
				if ((object)crowd != null)
				{
					return CommitTraffic(new Dictionary<string, TrafficLaneState> { [selectedLane] = trafficLaneState with
					{
						Crowd = crowd.WithSlots(period, count)
					} }, "Edit pedestrian population");
				}
			}
		}
		return false;
	}

	public bool ClearSelectedCrowd()
	{
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			TrafficLaneState trafficLaneState = Lane(selectedLane);
			if ((object)trafficLaneState != null)
			{
				CrowdLaneSettings crowdLaneSettings = trafficLaneState.Crowd;
				if ((object)crowdLaneSettings != null)
				{
					for (int i = 0; i < 4; i++)
					{
						crowdLaneSettings = crowdLaneSettings.WithSlots(i, 0f);
					}
					return CommitTraffic(new Dictionary<string, TrafficLaneState> { [selectedLane] = trafficLaneState with
					{
						Crowd = crowdLaneSettings
					} }, "Clear pedestrian population");
				}
			}
		}
		return false;
	}

	public bool AssignCrowdProfile(uint nativeIndex, string? profileId = null, int fragmentIndex = -1)
	{
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			TrafficLaneState lane = Lane(selectedLane);
			if ((object)lane != null && lane.IsPavement)
			{
				if (profileId != null && !Document.Project.Changes.CrowdProfiles.ContainsKey(profileId))
				{
					throw new InvalidDataException("Unknown project crowd profile.");
				}
				CrowdLaneSettings crowd = lane.Crowd;
				crowd = (((object)crowd != null && crowd.Fragments.Length > 0) ? (crowd with
				{
					Fragments = ImmutableCollectionsMarshal.AsImmutableArray(crowd.Fragments.Select((CrowdLaneFragment f, int i) => (fragmentIndex >= 0 && fragmentIndex != i) ? f : (f with
					{
						Profile = nativeIndex,
						ProfileId = profileId
					})).ToArray())
				}) : new CrowdLaneSettings(ImmutableCollectionsMarshal.AsImmutableArray(new CrowdLaneFragment[1]
				{
					new CrowdLaneFragment(0f, 1f, nativeIndex, ImmutableCollectionsMarshal.AsImmutableArray((from _ in Enumerable.Range(0, 4)
						select new CrowdLanePeriod(Math.Max(1f, lane.Length / 5f), 1f, 1f)).ToArray()))
					{
						ProfileId = profileId
					}
				})));
				return CommitTraffic(new Dictionary<string, TrafficLaneState> { [selectedLane] = lane with
				{
					Crowd = crowd
				} }, "Assign crowd profile");
			}
		}
		return false;
	}

	private bool CommitTraffic(IReadOnlyDictionary<string, TrafficLaneState> lanes, string name, IEnumerable<string>? delete = null, IEnumerable<string>? remove = null, IReadOnlyDictionary<string, string?>? twins = null, IReadOnlyDictionary<string, string>? names = null)
	{
		TrafficNetwork traffic = Traffic;
		if (traffic == null)
		{
			return false;
		}
		HashSet<string> hashSet = (delete ?? Array.Empty<string>()).ToHashSet(StringComparer.Ordinal);
		List<string> removed = (remove ?? Array.Empty<string>()).ToList();
		List<TrafficLaneEdit> edits = new List<TrafficLaneEdit>();
		foreach (var (text2, trafficLaneState2) in lanes)
		{
			int num = TrafficKeys.GameIndex(text2);
			TrafficLaneEdit valueOrDefault = TrafficEdits.GetValueOrDefault(text2);
			bool flag = hashSet.Contains(text2) || ((object)valueOrDefault != null && valueOrDefault.Deleted && !hashSet.Contains(text2) && delete == null);
			if (num >= 0 && !flag && SameLane(trafficLaneState2, traffic.Lanes[num]))
			{
				removed.Add(text2);
				continue;
			}
			edits.Add(new TrafficLaneEdit(text2, trafficLaneState2)
			{
				Game = ((num >= 0) ? new TrafficLaneId?(traffic.Ids[num]) : ((TrafficLaneId?)null)),
				Deleted = flag,
				Name = ((names != null && names.TryGetValue(text2, out string value)) ? value : (valueOrDefault?.Name ?? "")),
				Twin = ((twins != null && twins.TryGetValue(text2, out string value2)) ? value2 : valueOrDefault?.Twin)
			});
		}
		bool result = Apply(() =>
		{
			Document.UpdateTraffic(edits, removed, name);
		});
		_lanePreview = null;
		TrafficVersion++;
		return result;
	}

	private void WithTwin(Dictionary<string, TrafficLaneState> changes, string key, TrafficLaneState state, bool geometryOnly = true)
	{
		changes[key] = state;
		string text = TwinOf(key);
		if (text != null)
		{
			TrafficLaneState trafficLaneState = Lane(text);
			if ((object)trafficLaneState != null && !IsLaneDeleted(text))
			{
				changes[text] = (geometryOnly ? (trafficLaneState with
				{
					Outline = ImmutableCollectionsMarshal.AsImmutableArray(state.Outline.Reverse().ToArray()),
					Width = state.Width
				}) : (trafficLaneState with
				{
					Outline = ImmutableCollectionsMarshal.AsImmutableArray(state.Outline.Reverse().ToArray()),
					Width = state.Width,
					MaxSpeed = state.MaxSpeed,
					Flags = state.Flags
				}));
			}
		}
	}

	public void PreviewLanePoint(Vector3 game)
	{
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			TrafficLaneState trafficLaneState = Lane(selectedLane);
			if ((object)trafficLaneState != null && SelectedLanePoint >= 0 && SelectedLanePoint < trafficLaneState.Outline.Length)
			{
				TrafficLaneState? obj = _lanePreview ?? trafficLaneState;
				_lanePreview = obj with
				{
					Outline = (_lanePreview ?? trafficLaneState).Outline.SetItem(SelectedLanePoint, game)
				};
			}
		}
	}

	public void CommitLanePreview()
	{
		string selectedLane = SelectedLane;
		if (selectedLane == null)
		{
			return;
		}
		TrafficLaneState lanePreview = _lanePreview;
		if ((object)lanePreview == null)
		{
			return;
		}
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
		WithTwin(dictionary, selectedLane, Relink(selectedLane, lanePreview));
		foreach (var (text2, state) in dictionary.ToList())
		{
			if (text2 != selectedLane)
			{
				dictionary[text2] = Relink(text2, state);
			}
		}
		CommitTraffic(dictionary, Loc.T("Move lane point"));
	}

	public void CancelLanePreview()
	{
		_lanePreview = null;
		TrafficVersion++;
	}

	private TrafficLaneState Relink(string key, TrafficLaneState state)
	{
		float oldLength = Lane(key)?.Length ?? state.Length;
		float length = state.Length;
		return state with
		{
			Out = ImmutableCollectionsMarshal.AsImmutableArray(state.Out.Select((TrafficLink l) => l with
			{
				ExitPosition = ((Math.Abs(l.ExitPosition - oldLength) < 0.05f) ? length : Math.Min(l.ExitPosition, length))
			}).ToArray())
		};
	}

	public void SetLanePoint(int index, Vector3 game)
	{
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			TrafficLaneState trafficLaneState = Lane(selectedLane);
			if ((object)trafficLaneState != null && index >= 0 && index < trafficLaneState.Outline.Length)
			{
				Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
				WithTwin(dictionary, selectedLane, Relink(selectedLane, trafficLaneState with
				{
					Outline = trafficLaneState.Outline.SetItem(index, game)
				}));
				CommitTraffic(dictionary, Loc.T("Move lane point"));
			}
		}
	}

	public void InsertLanePoint(Vector3? at = null)
	{
		string selectedLane = SelectedLane;
		if (selectedLane == null)
		{
			return;
		}
		TrafficLaneState trafficLaneState = Lane(selectedLane);
		if ((object)trafficLaneState != null)
		{
			int num;
			Vector3 item;
			if (at.HasValue)
			{
				Vector3 valueOrDefault = at.GetValueOrDefault();
				num = NearestSegment(trafficLaneState.Outline, valueOrDefault);
				Vector3 vector = trafficLaneState.Outline[num];
				Vector3 vector2 = trafficLaneState.Outline[num + 1] - vector;
				float num2 = ((vector2.LengthSquared() < 1E-08f) ? 0.5f : Math.Clamp(Vector3.Dot(valueOrDefault - vector, vector2) / vector2.LengthSquared(), 0.05f, 0.95f));
				item = vector + vector2 * num2;
			}
			else
			{
				num = Math.Clamp(SelectedLanePoint, 0, trafficLaneState.Outline.Length - 2);
				item = (trafficLaneState.Outline[num] + trafficLaneState.Outline[num + 1]) * 0.5f;
			}
			Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
			WithTwin(dictionary, selectedLane, trafficLaneState with
			{
				Outline = trafficLaneState.Outline.Insert(num + 1, item)
			});
			if (CommitTraffic(dictionary, Loc.T("Insert lane point")))
			{
				SelectedLanePoint = num + 1;
				TrafficVersion++;
			}
		}
	}

	private static int NearestSegment(ImmutableArray<Vector3> outline, Vector3 p)
	{
		int result = 0;
		float num = float.MaxValue;
		for (int i = 0; i + 1 < outline.Length; i++)
		{
			Vector3 vector = outline[i];
			Vector3 vector2 = outline[i + 1] - vector;
			float num2 = ((vector2.LengthSquared() < 1E-08f) ? 0f : Math.Clamp(Vector3.Dot(p - vector, vector2) / vector2.LengthSquared(), 0f, 1f));
			float num3 = Vector3.DistanceSquared(vector + vector2 * num2, p);
			if (num3 < num)
			{
				num = num3;
				result = i;
			}
		}
		return result;
	}

	public void DeleteLanePoint()
	{
		string selectedLane = SelectedLane;
		if (selectedLane == null)
		{
			return;
		}
		TrafficLaneState trafficLaneState = Lane(selectedLane);
		if ((object)trafficLaneState == null || SelectedLanePoint < 0)
		{
			return;
		}
		if (trafficLaneState.Outline.Length <= 2)
		{
			Status = Loc.T("A lane keeps two points at least: delete the lane instead.");
			return;
		}
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
		WithTwin(dictionary, selectedLane, Relink(selectedLane, trafficLaneState with
		{
			Outline = trafficLaneState.Outline.RemoveAt(SelectedLanePoint)
		}));
		if (CommitTraffic(dictionary, Loc.T("Delete lane point")))
		{
			SelectedLanePoint = Math.Min(SelectedLanePoint, trafficLaneState.Outline.Length - 2);
			TrafficVersion++;
		}
	}

	public void SetLaneProperties(TrafficLaneFlags flags, float width, byte speed, bool bothWays = true)
	{
		string selectedLane = SelectedLane;
		if (selectedLane == null)
		{
			return;
		}
		TrafficLaneState trafficLaneState = Lane(selectedLane);
		if ((object)trafficLaneState == null)
		{
			return;
		}
		TrafficLaneState trafficLaneState2 = trafficLaneState with
		{
			Flags = flags,
			Width = Math.Clamp(width, 0.2f, 40f),
			MaxSpeed = Math.Max((byte)1, speed)
		};
		if (!SameLane(trafficLaneState2, trafficLaneState))
		{
			Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
			if (bothWays)
			{
				WithTwin(dictionary, selectedLane, trafficLaneState2, geometryOnly: false);
			}
			else
			{
				dictionary[selectedLane] = trafficLaneState2;
			}
			CommitTraffic(dictionary, Loc.T("Edit lane"));
		}
	}

	public bool EditLane(string key, ImmutableArray<Vector3>? outline, float? width, byte? speed, TrafficLaneFlags? flags, bool bothWays)
	{
		TrafficLaneState trafficLaneState = Lane(key);
		if ((object)trafficLaneState == null)
		{
			return false;
		}
		TrafficLaneState trafficLaneState2 = trafficLaneState with
		{
			Outline = (outline ?? trafficLaneState.Outline)
		};
		float width2;
		if (width.HasValue)
		{
			float valueOrDefault = width.GetValueOrDefault();
			width2 = Math.Clamp(valueOrDefault, 0.2f, 40f);
		}
		else
		{
			width2 = trafficLaneState.Width;
		}
		trafficLaneState2.Width = width2;
		byte maxSpeed;
		if (speed.HasValue)
		{
			byte valueOrDefault2 = speed.GetValueOrDefault();
			maxSpeed = Math.Max((byte)1, valueOrDefault2);
		}
		else
		{
			maxSpeed = trafficLaneState.MaxSpeed;
		}
		trafficLaneState2.MaxSpeed = maxSpeed;
		trafficLaneState2.Flags = flags ?? trafficLaneState.Flags;
		TrafficLaneState state = trafficLaneState2;
		state = Relink(key, state);
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
		if (bothWays)
		{
			WithTwin(dictionary, key, state, outline.HasValue && !width.HasValue && !speed.HasValue && !flags.HasValue);
		}
		else
		{
			dictionary[key] = state;
		}
		return CommitTraffic(dictionary, Loc.T("Edit lane"));
	}

	private TrafficLink LinkTo(string toKey, TrafficLaneState source, TrafficLaneState to, float? exit = null, float? entry = null)
	{
		ImmutableArray<Vector3> outline = source.Outline;
		Vector3 vector = outline[outline.Length - 1];
		Vector2 value = TrafficGeometry.EndDirection(source.Outline);
		float num = entry ?? TrafficGeometry.Station(to.Outline, vector);
		int num2 = Math.Clamp(NearestSegment(to.Outline, vector), 0, to.Outline.Length - 2);
		Vector3 vector2 = to.Outline[num2 + 1] - to.Outline[num2];
		Vector2 value2 = Vector2.Normalize(new Vector2(vector2.X, vector2.Y) + new Vector2(1E-06f, 0f));
		bool sharp = Vector2.Dot(value, value2) < 0.5f;
		return new TrafficLink(toKey)
		{
			ExitPosition = (exit ?? source.Length),
			EntryPosition = ((num < 0.5f) ? 0f : num),
			Sharp = sharp
		};
	}

	public bool LinkLanes(string fromKey, string toKey, Dictionary<string, TrafficLaneState>? into = null, float? exit = null, float? entry = null)
	{
		if (fromKey == toKey)
		{
			Status = Loc.T("A lane cannot lead into itself.");
			return false;
		}
		Dictionary<string, TrafficLaneState> dictionary = into ?? new Dictionary<string, TrafficLaneState>();
		TrafficLaneState trafficLaneState = dictionary.GetValueOrDefault(fromKey) ?? Lane(fromKey);
		if ((object)trafficLaneState != null)
		{
			TrafficLaneState trafficLaneState2 = dictionary.GetValueOrDefault(toKey) ?? Lane(toKey);
			if ((object)trafficLaneState2 != null)
			{
				if (trafficLaneState.Out.Any((TrafficLink l) => l.Lane == toKey))
				{
					Status = Loc.T("These lanes are already linked.");
					return false;
				}
				dictionary[fromKey] = trafficLaneState with
				{
					Out = trafficLaneState.Out.Add(LinkTo(toKey, trafficLaneState, trafficLaneState2, exit, entry))
				};
				dictionary[toKey] = trafficLaneState2 with
				{
					In = (trafficLaneState2.In.Contains(fromKey) ? trafficLaneState2.In : trafficLaneState2.In.Add(fromKey))
				};
				if (into == null)
				{
					return CommitTraffic(dictionary, Loc.T("Link lanes"));
				}
				return true;
			}
		}
		return false;
	}

	public bool UnlinkLanes(string fromKey, string toKey)
	{
		TrafficLaneState trafficLaneState = Lane(fromKey);
		if ((object)trafficLaneState != null)
		{
			TrafficLaneState trafficLaneState2 = Lane(toKey);
			if ((object)trafficLaneState2 != null)
			{
				Dictionary<string, TrafficLaneState> lanes = new Dictionary<string, TrafficLaneState>
				{
					[fromKey] = trafficLaneState with
					{
						Out = trafficLaneState.Out.RemoveAll((TrafficLink l) => l.Lane == toKey)
					},
					[toKey] = trafficLaneState2 with
					{
						In = trafficLaneState2.In.Remove(fromKey)
					}
				};
				return CommitTraffic(lanes, Loc.T("Unlink lanes"));
			}
		}
		return false;
	}

	public void StartLinking(bool incoming)
	{
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			TrafficLinking = (selectedLane, incoming);
			TrafficDrawing = false;
			TrafficVersion++;
			Status = (incoming ? Loc.T("Click the lane that should lead into the selected one. Esc cancels.") : Loc.T("Click the lane the selected one should lead into (where it joins it). Esc cancels."));
		}
	}

	public void CancelLinking()
	{
		if (TrafficLinking.HasValue)
		{
			TrafficLinking = null;
			TrafficVersion++;
			Status = "";
		}
	}

	public void DeleteLane(string key, bool bothWays)
	{
		List<string> list = new List<string> { key };
		if (bothWays)
		{
			string text = TwinOf(key);
			if (text != null)
			{
				list.Add(text);
			}
		}
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		foreach (string k in list)
		{
			TrafficLaneState trafficLaneState = Lane(k);
			if ((object)trafficLaneState == null)
			{
				continue;
			}
			foreach (TrafficLink item in trafficLaneState.Out)
			{
				TrafficLaneState trafficLaneState2 = dictionary.GetValueOrDefault(item.Lane) ?? Lane(item.Lane);
				if ((object)trafficLaneState2 != null)
				{
					dictionary[item.Lane] = trafficLaneState2 with
					{
						In = trafficLaneState2.In.Remove(k)
					};
				}
			}
			foreach (string item2 in trafficLaneState.In)
			{
				TrafficLaneState trafficLaneState3 = dictionary.GetValueOrDefault(item2) ?? Lane(item2);
				if ((object)trafficLaneState3 != null)
				{
					dictionary[item2] = trafficLaneState3 with
					{
						Out = trafficLaneState3.Out.RemoveAll((TrafficLink l) => l.Lane == k)
					};
				}
			}
			if (TrafficKeys.IsCreated(k))
			{
				list2.Add(k);
				continue;
			}
			dictionary[k] = trafficLaneState with
			{
				Out = ImmutableArray<TrafficLink>.Empty,
				In = ImmutableArray<string>.Empty
			};
			list3.Add(k);
		}
		foreach (string item3 in list2)
		{
			dictionary.Remove(item3);
		}
		foreach (string item4 in dictionary.Keys.ToList())
		{
			if (list.Contains(item4) && list2.Contains(item4))
			{
				dictionary.Remove(item4);
			}
		}
		if (CommitTraffic(dictionary, (list.Count > 1) ? Loc.T("Delete lanes") : Loc.T("Delete lane"), list3, list2))
		{
			string selectedLane = SelectedLane;
			if (selectedLane != null && list.Contains(selectedLane))
			{
				SelectLane(null);
			}
			Status = ((list3.Count > 0) ? Loc.T("Game lane disabled: no vehicle or pedestrian uses it any more (Ctrl+Z restores it).") : Loc.T("Lane deleted."));
		}
	}

	public void RevertLane(string key)
	{
		int num = TrafficKeys.GameIndex(key);
		TrafficNetwork traffic = Traffic;
		if (traffic == null || num < 0 || !TrafficEdits.ContainsKey(key))
		{
			return;
		}
		TrafficLaneState trafficLaneState = traffic.Lanes[num];
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
		foreach (TrafficLink item in trafficLaneState.Out)
		{
			if (TrafficEdits.ContainsKey(item.Lane) && !IsLaneDeleted(item.Lane))
			{
				TrafficLaneState trafficLaneState2 = Lane(item.Lane);
				if ((object)trafficLaneState2 != null && !trafficLaneState2.In.Contains(key))
				{
					dictionary[item.Lane] = trafficLaneState2 with
					{
						In = trafficLaneState2.In.Add(key)
					};
				}
			}
		}
		foreach (string item2 in trafficLaneState.In)
		{
			if (!TrafficEdits.ContainsKey(item2) || IsLaneDeleted(item2))
			{
				continue;
			}
			TrafficLaneState trafficLaneState3 = Lane(item2);
			if ((object)trafficLaneState3 != null && trafficLaneState3.Out.All((TrafficLink l) => l.Lane != key))
			{
				dictionary[item2] = trafficLaneState3 with
				{
					Out = trafficLaneState3.Out.Add(traffic.Lanes[TrafficKeys.GameIndex(item2)].Out.First((TrafficLink l) => l.Lane == key))
				};
			}
		}
		TrafficLaneState value = trafficLaneState with
		{
			Out = ImmutableCollectionsMarshal.AsImmutableArray(trafficLaneState.Out.Where((TrafficLink l) => !IsLaneDeleted(l.Lane)).ToArray()),
			In = ImmutableCollectionsMarshal.AsImmutableArray(trafficLaneState.In.Where((string k) => !IsLaneDeleted(k)).ToArray())
		};
		dictionary[key] = value;
		CommitTraffic(dictionary, Loc.T("Revert lane"), Array.Empty<string>());
	}

	public void StartTrafficDrawing()
	{
		SelectLane(null);
		TrafficLinking = null;
		TrafficDrawing = true;
		_drawPoints.Clear();
		TrafficVersion++;
		Status = Loc.T("Click on the ground to place the lane's points in its direction of travel. Enter finishes, Esc cancels.");
	}

	public void CancelTrafficDrawing()
	{
		TrafficDrawing = false;
		_drawPoints.Clear();
		TrafficVersion++;
	}

	public string? FinishTrafficDrawing()
	{
		List<Vector3> list = _drawPoints.ToList();
		TrafficDrawing = false;
		_drawPoints.Clear();
		TrafficVersion++;
		if (list.Count < 2)
		{
			Status = Loc.T("A lane needs two points at least.");
			return null;
		}
		return CreateLane(list, TrafficDraw);
	}

	public string? CreateLane(IReadOnlyList<Vector3> points, TrafficDrawSettings settings, string? name = null)
	{
		if (Traffic == null)
		{
			Error = Loc.T("The traffic lanes are still loading.");
			return null;
		}
		TrafficLaneFlags flags = (TrafficLaneFlags)((uint)settings.Kind | (uint)(settings.BothWays ? 2 : 0));
		string text = TrafficKeys.NewLane();
		TrafficLaneState trafficLaneState = new TrafficLaneState(ImmutableCollectionsMarshal.AsImmutableArray(points.ToArray()), Math.Clamp(settings.Width, 0.2f, 40f), Math.Max((byte)1, settings.Speed), flags);
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState> { [text] = trafficLaneState };
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>();
		string text2 = null;
		if (settings.BothWays)
		{
			text2 = TrafficKeys.NewLane();
			dictionary[text2] = trafficLaneState with
			{
				Outline = ImmutableCollectionsMarshal.AsImmutableArray(points.Reverse().ToArray())
			};
			dictionary2[text] = text2;
			dictionary2[text2] = text;
		}
		int num = 0;
		if (settings.AutoConnect)
		{
			string[] array = ((text2 != null) ? new string[2] { text, text2 } : new string[1] { text });
			foreach (string key2 in array)
			{
				num += AutoConnect(key2, dictionary);
			}
		}
		Dictionary<string, string> dictionary3 = ((name == null) ? null : new Dictionary<string, string> { [text] = name });
		if (text2 != null && name != null)
		{
			dictionary3[text2] = Loc.F("{0} (reverse)", name);
		}
		if (!CommitTraffic(dictionary, settings.BothWays ? Loc.T("Draw lanes") : Loc.T("Draw lane"), null, null, dictionary2, dictionary3))
		{
			return null;
		}
		SelectLane(text, points.Count - 1);
		Status = Loc.F("{0} lane drawn ({1:0.#} m{2}, {3} link{4}).", Loc.T(LaneKind(flags)), trafficLaneState.Length, settings.BothWays ? Loc.T(", both ways") : "", num, (num == 1) ? "" : "s");
		return text;
	}

	public int CreateLanesAlongRoad(string roadId, int forward, int backward, float laneWidth, byte speed)
	{
		if (Traffic == null)
		{
			EnsureTraffic();
			Error = Loc.T("The traffic lanes are still loading: try again in a moment.");
			return 0;
		}
		if (!Roads.TryGetValue(roadId, out RoadDefinition value))
		{
			return 0;
		}
		forward = Math.Clamp(forward, 0, 6);
		backward = Math.Clamp(backward, 0, 6);
		if (forward + backward == 0)
		{
			return 0;
		}
		laneWidth = Math.Clamp(laneWidth, 1.5f, 8f);
		Vector3[] points = (from p in TrafficGeometry.Resample(RoadSpline.Sample(value.Points), 4f)
			select p + new Vector3(0f, 0f, 0.05f)).ToArray();
		if (TrafficGeometry.Length(points) < 1f)
		{
			return 0;
		}
		TrafficLaneFlags flags = TrafficLaneFlags.FromRoadSpline | TrafficLaneFlags.Road;
		Dictionary<string, TrafficLaneState> changes = new Dictionary<string, TrafficLaneState>();
		Dictionary<string, string> names = new Dictionary<string, string>();
		List<string> keys = new List<string>();
		for (int num = 0; num < forward; num++)
		{
			Add(TrafficGeometry.Offset(points, (0f - ((float)num + 0.5f)) * laneWidth), Loc.F("{0} lane {1}", value.Name, num + 1));
		}
		for (int num2 = 0; num2 < backward; num2++)
		{
			Add(TrafficGeometry.Offset(points, ((float)num2 + 0.5f) * laneWidth).Reverse().ToArray(), Loc.F("{0} lane {1} (back)", value.Name, forward + num2 + 1));
		}
		int num3 = keys.Sum((string key) => AutoConnect(key, changes));
		if (!CommitTraffic(changes, Loc.T("Traffic lanes along road"), null, null, null, names))
		{
			return 0;
		}
		Status = Loc.F("{0} traffic lane{1} along {2} ({3} link{4} to the lanes their ends meet). The Traffic tool shows and edits them.", keys.Count, (keys.Count == 1) ? "" : "s", value.Name, num3, (num3 == 1) ? "" : "s");
		return keys.Count;
		void Add(Vector3[] source, string name)
		{
			string text = TrafficKeys.NewLane();
			changes[text] = new TrafficLaneState(ImmutableCollectionsMarshal.AsImmutableArray(source.ToArray()), laneWidth, Math.Max((byte)1, speed), flags);
			names[text] = name;
			keys.Add(text);
		}
	}

	private int AutoConnect(string key, Dictionary<string, TrafficLaneState> changes)
	{
		TrafficLaneState trafficLaneState = changes[key];
		TrafficLaneFlags trafficLaneFlags = trafficLaneState.Flags & (TrafficLaneFlags.Pavement | TrafficLaneFlags.Road);
		Vector3 vector = trafficLaneState.Outline[0];
		ImmutableArray<Vector3> outline = trafficLaneState.Outline;
		Vector3 vector2 = outline[outline.Length - 1];
		int num = 0;
		foreach (string item in from k in LanesNear(vector, 5f).Concat(LanesNear(vector2, 5f)).Distinct()
			where !changes.ContainsKey(k) || k != key
			select k)
		{
			if (item == key || IsLaneDeleted(item))
			{
				continue;
			}
			TrafficLaneState trafficLaneState2 = changes.GetValueOrDefault(item) ?? Lane(item);
			if ((object)trafficLaneState2 == null || (trafficLaneFlags != TrafficLaneFlags.None && (trafficLaneState2.Flags & trafficLaneFlags) == 0))
			{
				continue;
			}
			outline = trafficLaneState2.Outline;
			if (Vector3.Distance(outline[outline.Length - 1], vector) <= 3f)
			{
				if (LinkLanes(item, key, changes))
				{
					num++;
				}
			}
			else if (DistanceToLine(trafficLaneState2.Outline, vector) <= 1.5f && Vector3.Distance(trafficLaneState2.Outline[0], vector) > 3f && LinkLanes(item, key, changes, TrafficGeometry.Station(trafficLaneState2.Outline, vector), 0f))
			{
				num++;
			}
			if (Vector3.Distance(trafficLaneState2.Outline[0], vector2) <= 3f)
			{
				string fromKey = key;
				Dictionary<string, TrafficLaneState> dictionary = changes;
				float? entry = 0f;
				if (LinkLanes(fromKey, item, dictionary, null, entry))
				{
					num++;
				}
			}
			else if (DistanceToLine(trafficLaneState2.Outline, vector2) <= 1.5f)
			{
				outline = trafficLaneState2.Outline;
				if (Vector3.Distance(outline[outline.Length - 1], vector2) > 3f && LinkLanes(key, item, changes))
				{
					num++;
				}
			}
		}
		return num;
	}

	private static float DistanceToLine(ImmutableArray<Vector3> outline, Vector3 p)
	{
		int num = NearestSegment(outline, p);
		Vector3 vector = outline[num];
		Vector3 vector2 = outline[num + 1] - vector;
		float num2 = ((vector2.LengthSquared() < 1E-08f) ? 0f : Math.Clamp(Vector3.Dot(p - vector, vector2) / vector2.LengthSquared(), 0f, 1f));
		return Vector3.Distance(vector + vector2 * num2, p);
	}

	public void TrafficClick(Vector2 pixel, Vector2 viewport, bool control, bool alt = false)
	{
		if (Traffic == null)
		{
			EnsureTraffic();
			return;
		}
		if (TrafficDrawing)
		{
			Vector3 vector = RoadGroundPoint(pixel, viewport);
			foreach (string item2 in LanesNear(vector, 3f))
			{
				TrafficLaneState trafficLaneState = Lane(item2);
				if ((object)trafficLaneState == null || IsLaneDeleted(item2))
				{
					continue;
				}
				Vector3[] array = new Vector3[2]
				{
					trafficLaneState.Outline[0],
					default
				};
				ImmutableArray<Vector3> outline = trafficLaneState.Outline;
				array[1] = outline[outline.Length - 1];
				Vector3[] array2 = array;
				foreach (Vector3 vector2 in array2)
				{
					if (Vector3.Distance(vector2, vector) < 1.2f)
					{
						vector = vector2;
					}
				}
			}
			_drawPoints.Add(vector);
			TrafficVersion++;
			Status = Loc.F("{0} point{1} · Enter finishes the lane, Backspace removes the last point, Esc cancels.", _drawPoints.Count, (_drawPoints.Count == 1) ? "" : "s");
			return;
		}
		(string, bool)? trafficLinking = TrafficLinking;
		if (trafficLinking.HasValue)
		{
			(string, bool) valueOrDefault = trafficLinking.GetValueOrDefault();
			string text = TrafficLaneAt(pixel, viewport);
			if (text == null)
			{
				Status = Loc.T("Click a lane (Esc cancels).");
				return;
			}
			TrafficLinking = null;
			if (valueOrDefault.Item2)
			{
				LinkLanes(text, valueOrDefault.Item1);
			}
			else if ((object)Lane(valueOrDefault.Item1) != null)
			{
				TrafficLaneState trafficLaneState2 = Lane(text);
				if ((object)trafficLaneState2 != null)
				{
					Vector3 target = RoadGroundPoint(pixel, viewport);
					float num = TrafficGeometry.Station(trafficLaneState2.Outline, target);
					string item = valueOrDefault.Item1;
					float? entry = ((num < 2f) ? 0f : num);
					LinkLanes(item, text, null, null, entry);
				}
			}
			SelectLane(valueOrDefault.Item1);
		}
		else
		{
			if (alt && TrafficAltClick(pixel, viewport))
			{
				return;
			}
			int num2 = TrafficPointAt(pixel, viewport);
			if (num2 >= 0)
			{
				SelectLanePoint(num2);
				return;
			}
			string text2 = TrafficLaneAt(pixel, viewport);
			if (control && text2 != null && text2 == SelectedLane)
			{
				InsertLanePoint(RoadGroundPoint(pixel, viewport));
			}
			else
			{
				if (TrafficDoubleClick(text2, pixel, viewport))
				{
					return;
				}
				if (text2 != SelectedLane)
				{
					SelectLane(text2);
				}
				else if (SelectedLanePoint >= 0)
				{
					SelectLanePoint(-1);
				}
				if (text2 != null)
				{
					TrafficLaneState trafficLaneState3 = Lane(text2);
					if ((object)trafficLaneState3 != null)
					{
						Status = Loc.F("{0} lane · {1:0.#} m · drag its cyan end onto a lane to link it (or onto the ground to extend it), drag points to reshape, double-click adds a point, Alt+click deletes a point or a link.", Loc.T(LaneKind(trafficLaneState3.Flags)), trafficLaneState3.Length);
					}
				}
			}
		}
	}

	public void TrafficBackspace()
	{
		if (TrafficDrawing && _drawPoints.Count > 0)
		{
			_drawPoints.RemoveAt(_drawPoints.Count - 1);
			TrafficVersion++;
		}
	}

	public int TrafficPointAt(Vector2 pixel, Vector2 viewport)
	{
		TrafficLaneState selectedLaneState = SelectedLaneState;
		if ((object)selectedLaneState != null)
		{
			CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
			if (renderedWorldCamera.HasValue)
			{
				CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
				int result = -1;
				float num = 12f;
				for (int i = 0; i < selectedLaneState.Outline.Length; i++)
				{
					Vector2? vector = Project(selectedLaneState.Outline[i], valueOrDefault, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault2 = vector.GetValueOrDefault();
						if (Vector2.Distance(valueOrDefault2, pixel) < num)
						{
							result = i;
							num = Vector2.Distance(valueOrDefault2, pixel);
						}
					}
				}
				return result;
			}
		}
		return -1;
	}

	public string? TrafficLaneAt(Vector2 pixel, Vector2 viewport, string? exclude = null)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			string result = null;
			float num = float.MaxValue;
			Vector3 value = Coordinates.ViewToGame(Camera.Eye);
			IReadOnlySet<string> lockedIds = LockedIds;
			TrafficLaneView[] trafficVisible = _trafficVisible;
			foreach (TrafficLaneView trafficLaneView in trafficVisible)
			{
				if (trafficLaneView.Key == exclude || (lockedIds.Count > 0 && lockedIds.Contains(LaneEntryId(trafficLaneView.Key))))
				{
					continue;
				}
				for (int j = 0; j + 1 < trafficLaneView.Outline.Length; j++)
				{
					Vector2? vector = Project(trafficLaneView.Outline[j], valueOrDefault, viewport);
					if (!vector.HasValue)
					{
						continue;
					}
					Vector2 valueOrDefault2 = vector.GetValueOrDefault();
					vector = Project(trafficLaneView.Outline[j + 1], valueOrDefault, viewport);
					if (!vector.HasValue)
					{
						continue;
					}
					Vector2 valueOrDefault3 = vector.GetValueOrDefault();
					Vector2 vector2 = valueOrDefault3 - valueOrDefault2;
					float num2 = ((vector2.LengthSquared() < 1E-06f) ? 0f : Math.Clamp(Vector2.Dot(pixel - valueOrDefault2, vector2) / vector2.LengthSquared(), 0f, 1f));
					float num3 = Vector2.Distance(valueOrDefault2 + vector2 * num2, pixel);
					Vector3 vector3 = Vector3.Lerp(trafficLaneView.Outline[j], trafficLaneView.Outline[j + 1], num2);
					float num4 = 8f;
					vector = Project(vector3 + new Vector3(0f, 0f, 0f) + Perpendicular(trafficLaneView.Outline[j], trafficLaneView.Outline[j + 1]) * trafficLaneView.Width * 0.5f, valueOrDefault, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault4 = vector.GetValueOrDefault();
						num4 = Math.Clamp(Vector2.Distance(valueOrDefault4, valueOrDefault2 + vector2 * num2), 8f, 40f);
					}
					if (!(num3 > num4))
					{
						float num5 = num3 / num4 + Vector3.Distance(vector3, value) * 0.001f;
						if (num5 < num)
						{
							num = num5;
							result = trafficLaneView.Key;
						}
					}
				}
			}
			return result;
		}
		return null;
	}

	private static Vector3 Perpendicular(Vector3 a, Vector3 b)
	{
		Vector2 value = new Vector2(b.X - a.X, b.Y - a.Y);
		if (value.LengthSquared() < 1E-08f)
		{
			return Vector3.UnitX;
		}
		value = Vector2.Normalize(value);
		return new Vector3(0f - value.Y, value.X, 0f);
	}

	private void BuildTrafficOverlay()
	{
		(int, int, int, float, object, string, int, long, bool, bool, bool, bool, bool, bool) trafficKey;
		if (!TrafficMode && !ShowTrafficOverlay)
		{
			trafficKey = _trafficKey;
			if (trafficKey.Item1 != 0 || trafficKey.Item2 != 0 || trafficKey.Item3 != 0 || trafficKey.Item4 != 0f || trafficKey.Item5 != null || trafficKey.Item6 != null || trafficKey.Item7 != 0 || trafficKey.Item8 != 0L || trafficKey.Item9 || trafficKey.Item10 || trafficKey.Item11 || trafficKey.Item12 || trafficKey.Item13 || trafficKey.Item14)
			{
				_renderer.SetStaticXray(2, null, 0L);
				_renderer.SetStaticFill(null, 0L);
				_trafficKey = default;
				_trafficVisible = Array.Empty<TrafficLaneView>();
				TrafficShown = 0;
			}
			return;
		}
		EnsureTraffic();
		TrafficNetwork traffic = Traffic;
		if (traffic != null && !_trafficAnnounced)
		{
			_trafficAnnounced = true;
			Status = Loc.F("{0:N0} traffic lanes loaded: the ones within {1:0} m of the camera are shown (Traffic tool panel: range and filters).", traffic.Count, TrafficRange);
		}
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		int num = Math.Max(4, (int)(TrafficRange / 25f));
		IReadOnlySet<string> hidden = HiddenIds;
		(int, int, int, float, object, string, int, long, bool, bool, bool, bool, bool, bool) tuple = ((int)MathF.Floor(eye.X / (float)num), (int)MathF.Floor(eye.Y / (float)num), (int)MathF.Floor(eye.Z / (float)num), TrafficRange, (Document.Project.Changes.Traffic, hidden), SelectedLane, SelectedLanePoint, (_drag == null) ? TrafficVersion : _trafficKey.Version, TrafficRoads, TrafficPavements, TrafficShowDisabled, traffic != null, TrafficShowLinks, TrafficShowDeadEnds);
		Task<(List<DebugLine>, List<DebugTriangle>, TrafficLaneView[])> trafficBuild = _trafficBuild;
		if (trafficBuild != null && trafficBuild.IsCompleted)
		{
			_trafficBuild = null;
			if (trafficBuild.IsCompletedSuccessfully)
			{
				(List<DebugLine>, List<DebugTriangle>, TrafficLaneView[]) result = trafficBuild.Result;
				_trafficLines = result.Item1;
				_trafficFills = result.Item2;
				_trafficVisible = result.Item3;
				_trafficKey = _trafficBuildKey;
				TrafficShown = _trafficVisible.Length;
				_renderer.SetStaticXray(2, _trafficLines, ++_xrayVersion, dimmed: false);
				_renderer.SetStaticFill(_trafficFills, ++_trafficUpload);
			}
		}
		(int, int, int, float, object, string, int, long, bool, bool, bool, bool, bool, bool) tuple2 = tuple;
		trafficKey = _trafficKey;
		if ((tuple2.Item1 != trafficKey.Item1 || tuple2.Item2 != trafficKey.Item2 || tuple2.Item3 != trafficKey.Item3 || tuple2.Item4 != trafficKey.Item4 || tuple2.Item5 != trafficKey.Item5 || tuple2.Item6 != trafficKey.Item6 || tuple2.Item7 != trafficKey.Item7 || tuple2.Item8 != trafficKey.Item8 || tuple2.Item9 != trafficKey.Item9 || tuple2.Item10 != trafficKey.Item10 || tuple2.Item11 != trafficKey.Item11 || tuple2.Item12 != trafficKey.Item12 || tuple2.Item13 != trafficKey.Item13 || tuple2.Item14 != trafficKey.Item14) && _trafficBuild == null && traffic != null)
		{
			_trafficBuildKey = tuple;
			ImmutableDictionary<string, TrafficLaneEdit> edits = TrafficEdits;
			List<string> source = LanesNear(eye, TrafficRange);
			List<(string Key, TrafficLaneState State, TrafficLaneEdit Edit, int Pair)> lanes = (from k in source
				select (Key: k, State: Lane(k), Edit: edits.GetValueOrDefault(k), Pair: PairOf(k)) into x
				where (object)x.State != null && (hidden.Count == 0 || !hidden.Contains(LaneEntryId(x.Key)))
				select x).ToList();
			string selected = SelectedLane;
			int point = SelectedLanePoint;
			TrafficLaneState selectedState = ((selected != null) ? Lane(selected) : null);
			List<(string Key, bool Out, TrafficLaneState State)> linked = new List<(string, bool, TrafficLaneState)>();
			if ((object)selectedState != null)
			{
				foreach (TrafficLink item in selectedState.Out)
				{
					TrafficLaneState trafficLaneState = Lane(item.Lane);
					if ((object)trafficLaneState != null)
					{
						linked.Add((item.Lane, true, trafficLaneState));
					}
				}
				foreach (string item2 in selectedState.In)
				{
					TrafficLaneState trafficLaneState2 = Lane(item2);
					if ((object)trafficLaneState2 != null)
					{
						linked.Add((item2, false, trafficLaneState2));
					}
				}
			}
			bool roads = TrafficRoads;
			bool pavements = TrafficPavements;
			bool disabled = TrafficShowDisabled;
			bool showLinks = TrafficShowLinks;
			bool deadEnds = TrafficShowDeadEnds;
			Dictionary<string, TrafficLaneState> states = new Dictionary<string, TrafficLaneState>(StringComparer.Ordinal);
			foreach (var item3 in lanes)
			{
				states[item3.Key] = item3.State;
			}
			if (showLinks)
			{
				foreach (var item4 in lanes)
				{
					foreach (TrafficLink item5 in item4.State.Out)
					{
						if (!states.ContainsKey(item5.Lane))
						{
							TrafficLaneState trafficLaneState3 = Lane(item5.Lane);
							if ((object)trafficLaneState3 != null)
							{
								states[item5.Lane] = trafficLaneState3;
							}
						}
					}
				}
			}
			_trafficBuild = Task.Run(() => TrafficGeometryBuild(lanes, eye, selected, point, selectedState, linked, roads, pavements, disabled, states, showLinks, deadEnds));
		}
		if (TrafficDrawing && _drawPoints.Count > 0)
		{
			Vector4 color = new Vector4(1f, 0.85f, 0.2f, 1f);
			for (int num2 = 0; num2 < _drawPoints.Count; num2++)
			{
				Vector3 vector = Coordinates.GameToView(_drawPoints[num2] + new Vector3(0f, 0f, 0.2f));
				D3DRenderer.AddBox(_renderer.OverlayLines, new Bounds3(vector - new Vector3(0.25f), vector + new Vector3(0.25f)), Matrix4x4.Identity, color);
				if (num2 > 0)
				{
					_renderer.OverlayLines.Add(new DebugLine(Coordinates.GameToView(_drawPoints[num2 - 1] + new Vector3(0f, 0f, 0.2f)), vector, color));
				}
			}
		}
		DrawTrafficFeedback();
		if ((object)_lanePreview == null)
		{
			TrafficLaneState selectedLaneState = SelectedLaneState;
			if ((object)selectedLaneState != null)
			{
				Vector4 color2 = new Vector4(1f, 0.6f, 0.15f, 1f);
				for (int num3 = 0; num3 < selectedLaneState.Outline.Length; num3++)
				{
					Vector3 vector2 = Coordinates.GameToView(selectedLaneState.Outline[num3] + new Vector3(0f, 0f, 0.15f));
					float value = ((num3 == SelectedLanePoint) ? 0.35f : 0.2f);
					D3DRenderer.AddBox(_renderer.OverlayLines, new Bounds3(vector2 - new Vector3(value), vector2 + new Vector3(value)), Matrix4x4.Identity, (num3 == SelectedLanePoint) ? new Vector4(1f, 0.9f, 0.2f, 1f) : new Vector4(1f, 1f, 1f, 1f));
					if (num3 > 0)
					{
						_renderer.OverlayLines.Add(new DebugLine(Coordinates.GameToView(selectedLaneState.Outline[num3 - 1] + new Vector3(0f, 0f, 0.15f)), vector2, color2));
					}
				}
			}
		}
		TrafficLaneState lanePreview = _lanePreview;
		if ((object)lanePreview != null)
		{
			for (int num4 = 1; num4 < lanePreview.Outline.Length; num4++)
			{
				_renderer.OverlayLines.Add(new DebugLine(Coordinates.GameToView(lanePreview.Outline[num4 - 1] + new Vector3(0f, 0f, 0.2f)), Coordinates.GameToView(lanePreview.Outline[num4] + new Vector3(0f, 0f, 0.2f)), new Vector4(1f, 0.6f, 0.15f, 1f)));
			}
		}
	}

	private int PairOf(string key)
	{
		string text = TwinOf(key);
		if (text == null || IsLaneDeleted(text) || IsLaneDeleted(key))
		{
			return 0;
		}
		int num = TrafficKeys.GameIndex(key);
		if (!((num >= 0) ? Traffic.Ids[num].Reversed : (string.CompareOrdinal(key, text) > 0)))
		{
			return 1;
		}
		return -1;
	}

	public static Vector4 LaneColor(TrafficLaneFlags flags, bool deleted)
	{
		if (deleted || (flags & TrafficLaneFlags.TrafficDisabled) != 0)
		{
			return new Vector4(0.95f, 0.22f, 0.2f, 1f);
		}
		if ((flags & TrafficLaneFlags.CrossWalk) != 0)
		{
			return new Vector4(0.92f, 0.92f, 0.96f, 1f);
		}
		if ((flags & TrafficLaneFlags.Highway) != 0)
		{
			return new Vector4(0.15f, 0.85f, 0.78f, 1f);
		}
		if ((flags & TrafficLaneFlags.Road) != 0)
		{
			if ((flags & TrafficLaneFlags.Intersection) == 0)
			{
				return new Vector4(0.25f, 0.88f, 0.3f, 1f);
			}
			return new Vector4(0.97f, 0.82f, 0.15f, 1f);
		}
		if ((flags & TrafficLaneFlags.Pavement) != 0)
		{
			if ((flags & TrafficLaneFlags.Intersection) == 0)
			{
				return new Vector4(0.28f, 0.58f, 1f, 1f);
			}
			return new Vector4(0.55f, 0.45f, 1f, 1f);
		}
		if ((flags & TrafficLaneFlags.PatrolRoute) != 0)
		{
			return new Vector4(0.8f, 0.35f, 0.95f, 1f);
		}
		return new Vector4(0.6f, 0.62f, 0.68f, 1f);
	}

	private static (List<DebugLine>, List<DebugTriangle>, TrafficLaneView[]) TrafficGeometryBuild(List<(string Key, TrafficLaneState State, TrafficLaneEdit? Edit, int Pair)> lanes, Vector3 eye, string? selected, int point, TrafficLaneState? selectedState, List<(string Key, bool Out, TrafficLaneState State)> linked, bool roads, bool pavements, bool disabled, Dictionary<string, TrafficLaneState> states, bool showLinks, bool deadEnds)
	{
		List<DebugLine> list = new List<DebugLine>(lanes.Count * 24);
		List<DebugTriangle> list2 = new List<DebugTriangle>(lanes.Count * 24);
		List<TrafficLaneView> list3 = new List<TrafficLaneView>(lanes.Count);
		Vector3 lift = new Vector3(0f, 0f, 0.08f);
		foreach (var item7 in lanes.OrderBy(((string Key, TrafficLaneState State, TrafficLaneEdit Edit, int Pair) l) => TrafficNetwork.Distance(TrafficNetwork.Flat(l.State.Outline, l.State.Width), new Vector2(eye.X, eye.Y))).Take(9000))
		{
			string item = item7.Key;
			TrafficLaneState item2 = item7.State;
			TrafficLaneEdit item3 = item7.Edit;
			int item4 = item7.Pair;
			bool flag = item3?.Deleted ?? false;
			bool flag2 = (item2.Flags & TrafficLaneFlags.Road) != 0;
			bool flag3 = !flag2 && (item2.Flags & TrafficLaneFlags.Pavement) != 0;
			if ((flag2 && !roads) || (flag3 && !pavements) || (!disabled && (flag || (item2.Flags & TrafficLaneFlags.TrafficDisabled) != 0)))
			{
				continue;
			}
			Vector3[] outline = item2.Outline.ToArray();
			list3.Add(new TrafficLaneView(item, outline, item2.Width, item2.Flags, flag, (object)item3 != null));
			bool flag4 = item == selected;
			bool flag5 = flag || (item2.Flags & TrafficLaneFlags.TrafficDisabled) != 0;
			if (showLinks && !flag5 && !flag4)
			{
				foreach (TrafficLink item8 in item2.Out)
				{
					if (states.TryGetValue(item8.Lane, out TrafficLaneState value))
					{
						Vector3[] array = LinkCurve(item2, value, item8, 0.35f);
						Vector4 color = new Vector4(1f, 0.82f, 0.3f, 0.6f);
						for (int num = 1; num < array.Length; num++)
						{
							list.Add(new DebugLine(Coordinates.GameToView(array[num - 1]), Coordinates.GameToView(array[num]), color));
						}
						Vector3 vector = array[^1];
						Vector3 vector2 = vector - array[^2];
						Vector2 value2 = new Vector2(vector2.X, vector2.Y);
						if (value2.LengthSquared() > 1E-08f)
						{
							value2 = Vector2.Normalize(value2) * 0.45f;
							Vector3 vector3 = new Vector3(0f - value2.Y, value2.X, 0f) * 0.7f;
							list.Add(new DebugLine(Coordinates.GameToView(vector), Coordinates.GameToView(vector - new Vector3(value2, 0f) + vector3), color));
							list.Add(new DebugLine(Coordinates.GameToView(vector), Coordinates.GameToView(vector - new Vector3(value2, 0f) - vector3), color));
						}
					}
				}
			}
			if (!flag5 && item2.Out.Length == 0 && (item2.Flags & TrafficLaneFlags.NeverDeadEnd) == 0 && (deadEnds || (object)item3 != null) && outline.Length > 1)
			{
				Vector3 vector4 = outline[^1];
				Vector2 vector5 = TrafficGeometry.EndDirection(outline);
				Vector3 vector6 = new Vector3(0f - vector5.Y, vector5.X, 0f) * Math.Max(item2.Width * 0.55f, 0.8f);
				Vector4 color2 = new Vector4(1f, 0.3f, 0.25f, 1f);
				list.Add(new DebugLine(V(vector4 + vector6 + new Vector3(0f, 0f, 0.25f)), V(vector4 - vector6 + new Vector3(0f, 0f, 0.25f)), color2));
				list.Add(new DebugLine(V(vector4 + vector6 + new Vector3(vector5 * 0.3f, 0.25f)), V(vector4 - vector6 + new Vector3(vector5 * 0.3f, 0.25f)), color2));
			}
			if (item4 < 0 && !flag4)
			{
				continue;
			}
			Vector4 vector7 = LaneColor(item2.Flags, flag);
			Vector2[] polygon = TrafficGeometry.Polygon(outline, item2.Width);
			int n = outline.Length;
			float w;
			if (flag4)
			{
				w = 0.45f;
			}
			else
			{
				w = (flag ? 0.14f : 0.24f);
			}
			Vector4 vector8 = vector7;
			vector8.W = w;
			Vector4 color3 = vector8;
			for (int num2 = 0; num2 + 1 < n; num2++)
			{
				list2.Add(new DebugTriangle(L(num2), R(num2), L(num2 + 1), color3));
				list2.Add(new DebugTriangle(L(num2 + 1), R(num2), R(num2 + 1), color3));
			}
			Vector4 vector9;
			if (!flag4)
			{
				if ((object)item3 == null)
				{
					vector8 = vector7;
					vector8.W = 0.85f;
					vector9 = vector8;
				}
				else
				{
					vector9 = new Vector4(1f, 0.55f, 0.2f, 0.95f);
				}
			}
			else
			{
				vector9 = new Vector4(1f, 0.6f, 0.15f, 1f);
			}
			Vector4 color4 = vector9;
			for (int num3 = 1; num3 < n; num3++)
			{
				list.Add(new DebugLine(V(outline[num3 - 1]), V(outline[num3]), color4));
			}
			float num4 = TrafficGeometry.Length(outline);
			float num5 = Math.Max(12f, num4 / 3f);
			float num6 = Math.Clamp(item2.Width * 0.2f, 0.3f, 0.8f);
			float num7 = Math.Min(num5 * 0.5f, num4 * 0.5f);
			while (num4 > 2f && num7 < num4)
			{
				(Vector3 Point, Vector2 Direction) tuple = Along(outline, num7);
				Vector3 item5 = tuple.Point;
				Vector2 item6 = tuple.Direction;
				Vector3 vector10 = new Vector3(0f - item6.Y, item6.X, 0f) * num6;
				Vector3 vector11 = new Vector3(item6.X, item6.Y, 0f) * num6;
				Vector4 color5 = new Vector4(1f, 1f, 1f, flag ? 0.35f : 0.9f);
				list.Add(new DebugLine(V(item5 - vector11 + vector10), V(item5), color5));
				list.Add(new DebugLine(V(item5 - vector11 - vector10), V(item5), color5));
				if (item4 > 0)
				{
					list.Add(new DebugLine(V(item5 - vector11 * 2.2f + vector10), V(item5 - vector11 * 3.2f), color5));
					list.Add(new DebugLine(V(item5 - vector11 * 2.2f - vector10), V(item5 - vector11 * 3.2f), color5));
				}
				num7 += num5;
			}
			if (flag4)
			{
				for (int num8 = 0; num8 < n; num8++)
				{
					float num9 = ((num8 == point) ? 0.45f : 0.3f);
					Vector4 color6 = ((num8 == point) ? new Vector4(1f, 0.9f, 0.2f, 1f) : new Vector4(1f, 1f, 1f, 1f));
					Vector3 vector12 = outline[num8] + new Vector3(0f, 0f, 0.12f);
					Vector3 a = V(vector12 + new Vector3(0f - num9, 0f - num9, 0f));
					Vector3 b = V(vector12 + new Vector3(num9, 0f - num9, 0f));
					Vector3 vector13 = V(vector12 + new Vector3(num9, num9, 0f));
					Vector3 c = V(vector12 + new Vector3(0f - num9, num9, 0f));
					list2.Add(new DebugTriangle(a, b, vector13, color6));
					list2.Add(new DebugTriangle(a, vector13, c, color6));
				}
			}
			Vector3 L(int k)
			{
				return V(new Vector3(polygon[k].X, polygon[k].Y, outline[k].Z));
			}
			Vector3 R(int k)
			{
				return V(new Vector3(polygon[2 * n - 1 - k].X, polygon[2 * n - 1 - k].Y, outline[k].Z));
			}
		}
		return (list, list2, list3.ToArray());
		Vector3 V(Vector3 game)
		{
			return Coordinates.GameToView(game + lift);
		}
	}

	private static (Vector3 Point, Vector2 Direction) Along(Vector3[] outline, float distance)
	{
		float num = 0f;
		for (int i = 1; i < outline.Length; i++)
		{
			Vector3 vector = outline[i] - outline[i - 1];
			float num2 = vector.Length();
			if (num + num2 >= distance || i == outline.Length - 1)
			{
				float num3 = ((num2 < 1E-06f) ? 0f : Math.Clamp((distance - num) / num2, 0f, 1f));
				Vector2 value = new Vector2(vector.X, vector.Y);
				return (Point: outline[i - 1] + vector * num3, Direction: (value.LengthSquared() > 1E-08f) ? Vector2.Normalize(value) : Vector2.UnitX);
			}
			num += num2;
		}
		return (Point: outline[0], Direction: Vector2.UnitX);
	}

	private TrafficHover HitTraffic(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			TrafficLaneState selectedLaneState = SelectedLaneState;
			if ((object)selectedLaneState != null)
			{
				string selectedLane = SelectedLane;
				if (selectedLane != null)
				{
					int num = TrafficPointAt(pixel, viewport);
					if (num > 0 && num < selectedLaneState.Outline.Length - 1)
					{
						return new TrafficHover(TrafficHandle.Point, selectedLane, num);
					}
					TrafficHandle? trafficHandle = KnobAt(selectedLaneState, pixel, viewport, valueOrDefault);
					if (trafficHandle.HasValue)
					{
						TrafficHandle valueOrDefault2 = trafficHandle.GetValueOrDefault();
						return new TrafficHover(valueOrDefault2, selectedLane, (valueOrDefault2 == TrafficHandle.End) ? (selectedLaneState.Outline.Length - 1) : 0);
					}
					if (num >= 0)
					{
						return new TrafficHover(TrafficHandle.Point, selectedLane, num);
					}
					TrafficHover? trafficHover = LinkAt(selectedLane, selectedLaneState, pixel, viewport, valueOrDefault);
					if (trafficHover.HasValue)
					{
						return trafficHover.GetValueOrDefault();
					}
				}
			}
			string text = TrafficLaneAt(pixel, viewport);
			if (text != null)
			{
				TrafficLaneState trafficLaneState = Lane(text);
				if ((object)trafficLaneState != null)
				{
					ImmutableArray<Vector3> outline = trafficLaneState.Outline;
					Vector2? vector = Project(outline[outline.Length - 1], valueOrDefault, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault3 = vector.GetValueOrDefault();
						if (Vector2.Distance(valueOrDefault3, pixel) < 16f)
						{
							return new TrafficHover(TrafficHandle.End, text, trafficLaneState.Outline.Length - 1);
						}
					}
					return new TrafficHover(TrafficHandle.Lane, text);
				}
			}
			return default;
		}
		return default;
	}

	private TrafficHandle? KnobAt(TrafficLaneState lane, Vector2 pixel, Vector2 viewport, CameraFrame frame)
	{
		ImmutableArray<Vector3> outline = lane.Outline;
		Vector2? vector = Project(outline[outline.Length - 1], frame, viewport);
		float num;
		if (vector.HasValue)
		{
			Vector2 valueOrDefault = vector.GetValueOrDefault();
			num = Vector2.Distance(valueOrDefault, pixel);
		}
		else
		{
			num = float.MaxValue;
		}
		float num2 = num;
		vector = Project(lane.Outline[0], frame, viewport);
		float num3;
		if (vector.HasValue)
		{
			Vector2 valueOrDefault2 = vector.GetValueOrDefault();
			num3 = Vector2.Distance(valueOrDefault2, pixel);
		}
		else
		{
			num3 = float.MaxValue;
		}
		float num4 = num3;
		if (Math.Min(num2, num4) > KnobPixels)
		{
			return null;
		}
		return (num2 <= num4) ? TrafficHandle.End : TrafficHandle.Start;
	}

	private TrafficHover? LinkAt(string key, TrafficLaneState lane, Vector2 pixel, Vector2 viewport, CameraFrame frame)
	{
		TrafficHover? best = null;
		float bestDistance = 9f;
		foreach (TrafficLink item in lane.Out)
		{
			TrafficLaneState trafficLaneState = Lane(item.Lane);
			if ((object)trafficLaneState != null)
			{
				Test(key, item.Lane, LinkCurve(lane, trafficLaneState, item, 0.45f));
			}
		}
		foreach (string item2 in lane.In)
		{
			TrafficLaneState trafficLaneState2 = Lane(item2);
			if ((object)trafficLaneState2 != null)
			{
				TrafficLink trafficLink = trafficLaneState2.Out.FirstOrDefault((TrafficLink l) => l.Lane == key);
				if ((object)trafficLink != null)
				{
					Test(item2, key, LinkCurve(trafficLaneState2, lane, trafficLink, 0.45f));
				}
			}
		}
		return best;
		void Test(string from, string to, Vector3[] curve)
		{
			for (int i = 1; i < curve.Length; i++)
			{
				Vector2? vector = Project(curve[i - 1], frame, viewport);
				if (vector.HasValue)
				{
					Vector2 valueOrDefault = vector.GetValueOrDefault();
					vector = Project(curve[i], frame, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault2 = vector.GetValueOrDefault();
						Vector2 vector2 = valueOrDefault2 - valueOrDefault;
						float num = ((vector2.LengthSquared() < 1E-06f) ? 0f : Math.Clamp(Vector2.Dot(pixel - valueOrDefault, vector2) / vector2.LengthSquared(), 0f, 1f));
						float num2 = Vector2.Distance(valueOrDefault + vector2 * num, pixel);
						if (num2 < bestDistance)
						{
							bestDistance = num2;
							best = new TrafficHover(TrafficHandle.Link, from, -1, to);
						}
					}
				}
			}
		}
	}

	internal static Vector3[] LinkCurve(TrafficLaneState from, TrafficLaneState to, TrafficLink link, float lift)
	{
		ImmutableArray<Vector3> outline = from.Outline;
		(Vector3, Vector2) tuple = Along(outline.AsSpan().ToArray(), (link.ExitPosition >= from.Length - 0.05f) ? Math.Max(0f, from.Length - 1.2f) : link.ExitPosition);
		outline = to.Outline;
		(Vector3, Vector2) tuple2 = Along(outline.AsSpan().ToArray(), Math.Min(to.Length, link.EntryPosition + 1.2f));
		Vector3 item = tuple.Item1;
		Vector3 item2 = tuple2.Item1;
		float num = Math.Clamp(Vector3.Distance(item, item2) * 0.45f, 0.4f, 12f);
		Vector3 vector = item + new Vector3(tuple.Item2, 0f) * num;
		Vector3 vector2 = item2 - new Vector3(tuple2.Item2, 0f) * num;
		Vector3[] array = new Vector3[10];
		for (int i = 0; i < array.Length; i++)
		{
			float num2 = (float)i / ((float)array.Length - 1f);
			float num3 = 1f - num2;
			array[i] = num3 * num3 * num3 * item + 3f * num3 * num3 * num2 * vector + 3f * num3 * num2 * num2 * vector2 + num2 * num2 * num2 * item2 + new Vector3(0f, 0f, lift);
		}
		return array;
	}

	public void UpdateTrafficHover(Vector2? pixel, Vector2 viewport)
	{
		if (Traffic != null && pixel.HasValue)
		{
			Vector2 valueOrDefault = pixel.GetValueOrDefault();
			if (TrafficDrawing)
			{
				_trafficCursor = RoadGroundPoint(valueOrDefault, viewport);
				HoverLabel = DrawLabel();
				TrafficHovered = default;
				return;
			}
			if (_drag != null)
			{
				HoverLabel = _drag.Message;
				return;
			}
			if (TrafficLinking.HasValue)
			{
				string text = TrafficLaneAt(valueOrDefault, viewport);
				TrafficHovered = ((text != null) ? new TrafficHover(TrafficHandle.Lane, text) : default(TrafficHover));
				HoverLabel = ((TrafficHovered.Lane == null) ? Loc.T("Click a lane (Esc cancels)") : Loc.T("Click to link"));
				return;
			}
			TrafficHover trafficHover = HitTraffic(valueOrDefault, viewport);
			if (trafficHover != TrafficHovered)
			{
				TrafficHovered = trafficHover;
			}
			string hoverLabel;
			switch (trafficHover.Kind)
			{
			case TrafficHandle.Point:
				hoverLabel = Loc.F("Point {0}: drag to move it flat (Ctrl: on the ground, Shift: height) · the gizmo moves it along one axis · Alt+click deletes it", trafficHover.Point + 1);
				break;
			case TrafficHandle.End:
				hoverLabel = Loc.F("{0}\nEnd: drag onto a lane to link, onto the ground to extend", Describe(trafficHover.Lane));
				break;
			case TrafficHandle.Start:
				hoverLabel = Loc.T("Start: drag onto the lane that should lead here, or onto the ground to extend backwards");
				break;
			case TrafficHandle.Link:
			{
				object[] array = new object[1];
				TrafficLaneState trafficLaneState = Lane(trafficHover.Target);
				array[0] = (((object)trafficLaneState != null) ? Loc.T(LaneKind(trafficLaneState.Flags)).ToLowerInvariant() : Loc.T("lane"));
				hoverLabel = Loc.F("Link -> {0} · Alt+click removes it", array);
				break;
			}
			case TrafficHandle.Lane:
				hoverLabel = Describe(trafficHover.Lane) + ((trafficHover.Lane == SelectedLane) ? Loc.T("\ndrag to move it · double-click adds a point") : "");
				break;
			default:
				hoverLabel = null;
				break;
			}
			HoverLabel = hoverLabel;
		}
		else
		{
			TrafficHovered = default;
			if (_drag == null)
			{
				HoverLabel = null;
			}
			_trafficCursor = null;
		}
	}

	private string DrawLabel()
	{
		if (_drawPoints.Count != 0)
		{
			object[] array = new object[2]
			{
				_drawPoints.Count + 1,
				null
			};
			List<Vector3> drawPoints = _drawPoints;
			int num = 0;
			Vector3[] array2 = new Vector3[1 + drawPoints.Count];
			Span<Vector3> span = CollectionsMarshal.AsSpan(drawPoints);
			span.CopyTo(new Span<Vector3>(array2).Slice(num, span.Length));
			num += span.Length;
			int num2 = num;
			Vector3? trafficCursor = _trafficCursor;
			Vector3 vector;
			if (!trafficCursor.HasValue)
			{
				List<Vector3> drawPoints2 = _drawPoints;
				vector = drawPoints2[drawPoints2.Count - 1];
			}
			else
			{
				vector = trafficCursor.GetValueOrDefault();
			}
			array2[num2] = vector;
			array[1] = TrafficGeometry.Length(new _003C_003Ez__ReadOnlyArray<Vector3>(array2));
			return Loc.F("Point {0} · {1:0} m · Enter finishes · Backspace undoes a point", array);
		}
		return Loc.T("Click the lane's first point (on a lane's end: it continues it)");
	}

	private string Describe(string key)
	{
		TrafficLaneState trafficLaneState = Lane(key);
		if ((object)trafficLaneState == null)
		{
			return key;
		}
		bool flag = trafficLaneState.Out.Length == 0 && (trafficLaneState.Flags & TrafficLaneFlags.NeverDeadEnd) == 0;
		return Loc.F("{0} · {1:0} m · {2:0} km/h · {3} out, {4} in{5}{6}", Loc.T(LaneKind(trafficLaneState.Flags)), trafficLaneState.Length, (double)(int)trafficLaneState.MaxSpeed * 3.6, trafficLaneState.Out.Length, trafficLaneState.In.Length, flag ? Loc.T(" · dead end") : "", IsLaneDeleted(key) ? Loc.T(" · deleted") : (TrafficKeys.IsCreated(key) ? Loc.T(" · drawn") : (TrafficEdits.ContainsKey(key) ? Loc.T(" · edited") : "")));
	}

	private Vector3? PlanePoint(Vector2 pixel, Vector2 viewport, float z, float reach = 5000f)
	{
		(Vector3, Vector3)? tuple = GameRay(pixel, viewport);
		if (tuple.HasValue)
		{
			(Vector3, Vector3) valueOrDefault = tuple.GetValueOrDefault();
			Vector3 item = valueOrDefault.Item1;
			Vector3 item2 = valueOrDefault.Item2;
			Vector2 value = new Vector2(item2.X, item2.Y);
			float num = ((MathF.Abs(item2.Z) < 0.0001f) ? (-1f) : ((z - item.Z) / item2.Z));
			if (num > 0f && value.Length() * num <= reach)
			{
				return item + item2 * num;
			}
			if (value.LengthSquared() < 1E-08f)
			{
				return null;
			}
			value = Vector2.Normalize(value) * reach;
			return new Vector3(item.X + value.X, item.Y + value.Y, z);
		}
		return null;
	}

	private Vector3 DragPoint(TrafficDrag d, Vector2 pixel, Vector2 viewport, bool ground)
	{
		return d.Last = (ground ? RoadGroundPoint(pixel, viewport) : (PlanePoint(pixel, viewport, d.PlaneZ, d.Reach) ?? d.Last));
	}

	public bool BeginTrafficDrag(Vector2 pixel, Vector2 viewport)
	{
		if (Traffic == null || TrafficDrawing || TrafficLinking.HasValue)
		{
			return false;
		}
		TrafficHover trafficHover = HitTraffic(pixel, viewport);
		DragKind dragKind;
		switch (trafficHover.Kind)
		{
		case TrafficHandle.Point:
			dragKind = DragKind.Point;
			break;
		case TrafficHandle.End:
			dragKind = DragKind.End;
			break;
		case TrafficHandle.Start:
			dragKind = DragKind.Start;
			break;
		case TrafficHandle.Lane:
			if (trafficHover.Lane == SelectedLane && !IsLaneDeleted(trafficHover.Lane))
			{
				dragKind = DragKind.Lane;
				break;
			}
			goto default;
		default:
			return false;
		}
		TrafficLaneState trafficLaneState = Lane(trafficHover.Lane);
		if ((object)trafficLaneState == null)
		{
			return false;
		}
		if (IsLocked(LaneEntryId(trafficHover.Lane)))
		{
			Status = Loc.T("This lane is locked: L or the outliner's lock unlocks it.");
			return false;
		}
		if (trafficHover.Lane != SelectedLane)
		{
			SelectLane(trafficHover.Lane);
		}
		if (dragKind == DragKind.Point)
		{
			SelectLanePoint(trafficHover.Point);
		}
		float num = ((trafficHover.Point >= 0 && trafficHover.Point < trafficLaneState.Outline.Length) ? trafficLaneState.Outline[trafficHover.Point].Z : trafficLaneState.Outline.Average((Vector3 p) => p.Z));
		Vector3 vector = trafficLaneState.Outline[Math.Clamp(trafficHover.Point, 0, trafficLaneState.Outline.Length - 1)];
		Vector3 vector2 = Coordinates.ViewToGame(Camera.Eye);
		float reach = Math.Max(60f, 4f * Vector2.Distance(new Vector2(vector2.X, vector2.Y), new Vector2(vector.X, vector.Y)));
		Vector3 vector3 = PlanePoint(pixel, viewport, num, reach) ?? vector;
		_drag = new TrafficDrag
		{
			Kind = dragKind,
			Lane = trafficHover.Lane,
			Point = trafficHover.Point,
			Press = pixel,
			Anchor = vector3,
			Ground = vector3,
			Last = vector3,
			PlaneZ = num,
			Reach = reach,
			StartZ = ((trafficHover.Point >= 0 && trafficHover.Point < trafficLaneState.Outline.Length) ? trafficLaneState.Outline[trafficHover.Point].Z : 0f)
		};
		TrafficDrag drag = _drag;
		drag.Message = dragKind switch
		{
			DragKind.End => Loc.T("Release on a lane to link · on the ground to extend"), 
			DragKind.Start => Loc.T("Release on the lane that leads here · on the ground to extend"), 
			_ => "", 
		};
		return true;
	}

	public void UpdateTrafficDrag(Vector2 pixel, Vector2 viewport, bool vertical, bool followGround = false)
	{
		TrafficDrag d = _drag;
		if (d == null)
		{
			return;
		}
		TrafficLaneState trafficLaneState = Lane(d.Lane);
		if ((object)trafficLaneState == null)
		{
			return;
		}
		Vector3 vector = (vertical ? d.Last : DragPoint(d, pixel, viewport, followGround));
		d.Ground = vector;
		switch (d.Kind)
		{
		case DragKind.Point:
		{
			Vector3 game;
			if (vertical)
			{
				float num3 = Vector3.Distance(Coordinates.ViewToGame(Camera.Eye), trafficLaneState.Outline[d.Point]) * 0.0025f;
				Vector3 vector2 = (_lanePreview ?? trafficLaneState).Outline[d.Point];
				vector2.Z = d.StartZ + (d.Press.Y - pixel.Y) * num3;
				game = vector2;
				d.Message = Loc.F("Height {0:+0.0;-0.0} m", game.Z - d.StartZ);
			}
			else
			{
				game = vector;
				string text2 = "";
				if (d.Point == 0 || d.Point == trafficLaneState.Outline.Length - 1)
				{
					foreach (string item in LanesNear(vector, 3f))
					{
						if (!(item != d.Lane) || !(item != TwinOf(d.Lane)))
						{
							continue;
						}
						TrafficLaneState trafficLaneState3 = Lane(item);
						if ((object)trafficLaneState3 == null || IsLaneDeleted(item))
						{
							continue;
						}
						Vector3[] array = new Vector3[2]
						{
							trafficLaneState3.Outline[0],
							default
						};
						ImmutableArray<Vector3> outline = trafficLaneState3.Outline;
						array[1] = outline[outline.Length - 1];
						Vector3[] array2 = array;
						foreach (Vector3 vector3 in array2)
						{
							if (Vector3.Distance(vector3, vector) < 1.2f)
							{
								game = vector3;
								text2 = Loc.T(" · snapped to a lane end");
							}
						}
					}
				}
				d.Message = Loc.F("Point {0}{1}{2}", d.Point + 1, text2, followGround ? Loc.T(" · on the ground") : Loc.F(" · height kept ({0:0.0} m), Ctrl: follow the ground, Shift: height", game.Z));
			}
			PreviewLanePoint(game);
			break;
		}
		case DragKind.Lane:
		{
			Vector3 delta = vector - d.Anchor;
			delta.Z = 0f;
			_lanePreview = trafficLaneState with
			{
				Outline = ImmutableCollectionsMarshal.AsImmutableArray(trafficLaneState.Outline.Select((Vector3 p) => p + delta).ToArray())
			};
			d.Message = Loc.F("Moved {0:0.0} m", new Vector2(delta.X, delta.Y).Length());
			TrafficVersion++;
			break;
		}
		default:
			{
				d.Target = null;
				d.Valid = false;
				string target = TrafficLaneAt(pixel, viewport, d.Lane);
				if (target != null)
				{
					TrafficLaneState trafficLaneState2 = Lane(target);
					if ((object)trafficLaneState2 != null && !IsLaneDeleted(target))
					{
						d.Target = target;
						float num = TrafficGeometry.Station(trafficLaneState2.Outline, vector);
						bool flag = d.Kind == DragKind.End;
						if (flag)
						{
							num = ((num < 2.5f) ? 0f : num);
						}
						else
						{
							num = ((num > trafficLaneState2.Length - 2.5f) ? trafficLaneState2.Length : num);
						}
						d.TargetStation = num;
						bool flag2 = (flag ? trafficLaneState.Out.Any((TrafficLink l) => l.Lane == target) : trafficLaneState2.Out.Any((TrafficLink l) => l.Lane == d.Lane));
						bool flag3 = TwinOf(d.Lane) == target;
						d.Valid = !flag2 && !flag3;
						ref string message = ref d.Message;
						string text;
						if (flag2)
						{
							text = Loc.T("Already linked");
						}
						else if (flag3)
						{
							text = Loc.T("That is this lane's other direction");
						}
						else
						{
							text = (flag ? Loc.F("Link -> {0}{1}", Loc.T(LaneKind(trafficLaneState2.Flags)).ToLowerInvariant(), (num > 0f) ? Loc.F(", joining it at {0:0} m", num) : Loc.T(", at its start")) : Loc.F("Link <- {0}{1}", Loc.T(LaneKind(trafficLaneState2.Flags)).ToLowerInvariant(), (num < trafficLaneState2.Length) ? Loc.F(", leaving it at {0:0} m", num) : Loc.T(", from its end")));
						}
						message = text;
						goto IL_06b6;
					}
				}
				Vector3 value;
				if (d.Kind != DragKind.End)
				{
					value = trafficLaneState.Outline[0];
				}
				else
				{
					ImmutableArray<Vector3> outline = trafficLaneState.Outline;
					value = outline[outline.Length - 1];
				}
				float num2 = Vector3.Distance(value, vector);
				d.Valid = num2 >= 1.5f;
				d.Message = (d.Valid ? Loc.F("Extend: new {0} lane, {1:0} m, linked", Loc.T(LaneKind(trafficLaneState.Flags)).ToLowerInvariant(), num2) : Loc.T("Release on a lane to link · on the ground to extend"));
				goto IL_06b6;
			}
			IL_06b6:
			HoverLabel = d.Message;
			TrafficVersion++;
			break;
		}
		HoverLabel = ((d.Message.Length > 0) ? d.Message : HoverLabel);
	}

	public void EndTrafficDrag()
	{
		TrafficDrag drag = _drag;
		if (drag == null)
		{
			return;
		}
		_drag = null;
		HoverLabel = null;
		TrafficLaneState trafficLaneState = Lane(drag.Lane);
		if ((object)trafficLaneState == null)
		{
			CancelLanePreview();
			return;
		}
		switch (drag.Kind)
		{
		case DragKind.Point:
			CommitLanePreview();
			Status = Loc.T("Point moved.");
			return;
		case DragKind.Lane:
		{
			TrafficLaneState lanePreview = _lanePreview;
			if ((object)lanePreview != null)
			{
				Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
				WithTwin(dictionary, drag.Lane, lanePreview);
				CommitTraffic(dictionary, Loc.T("Move lane"));
				Status = Loc.T("Lane moved (its links follow).");
			}
			return;
		}
		}
		TrafficVersion++;
		if (!drag.Valid)
		{
			Status = ((drag.Message == Loc.T("Release on a lane to link · on the ground to extend") || drag.Message == Loc.T("Release on the lane that leads here · on the ground to extend")) ? Loc.T("Nothing done: drag farther, onto a lane or the ground.") : (drag.Message + "."));
			return;
		}
		bool flag = drag.Kind == DragKind.End;
		string target = drag.Target;
		if (target != null)
		{
			bool flag2;
			if (!flag)
			{
				flag2 = LinkLanes(target, drag.Lane, null, drag.TargetStation);
			}
			else
			{
				string lane = drag.Lane;
				float? entry = drag.TargetStation;
				flag2 = LinkLanes(lane, target, null, null, entry);
			}
			if (flag2)
			{
				Status = (flag ? Loc.T("Linked: traffic continues into that lane.") : Loc.T("Linked: that lane now leads into this one."));
			}
		}
		else
		{
			ExtendLane(drag.Lane, trafficLaneState, drag.Ground, flag);
		}
	}

	public void CancelTrafficDrag()
	{
		if (_drag != null)
		{
			_drag = null;
			HoverLabel = null;
			_lanePreview = null;
			TrafficVersion++;
		}
	}

	private void ExtendLane(string key, TrafficLaneState lane, Vector3 to, bool forward)
	{
		Vector3 vector;
		if (!forward)
		{
			vector = lane.Outline[0];
		}
		else
		{
			ImmutableArray<Vector3> outline = lane.Outline;
			vector = outline[outline.Length - 1];
		}
		Vector3 vector2 = vector;
		Vector3[] source = ((!forward) ? new Vector3[2] { to, vector2 } : new Vector3[2] { vector2, to });
		string text = TrafficKeys.NewLane();
		TrafficLaneState value = new TrafficLaneState(ImmutableCollectionsMarshal.AsImmutableArray(source.ToArray()), lane.Width, lane.MaxSpeed, lane.Flags & ~(TrafficLaneFlags.Bidirectional | TrafficLaneFlags.TrafficDisabled));
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState> { [text] = value };
		if (forward)
		{
			float? entry = 0f;
			LinkLanes(key, text, dictionary, null, entry);
		}
		else
		{
			LinkLanes(text, key, dictionary);
		}
		int num = AutoConnect(text, dictionary);
		if (CommitTraffic(dictionary, Loc.T("Extend lane")))
		{
			SelectLane(text, forward ? 1 : 0);
			Status = Loc.F("New lane ({0:0} m) linked to the one it continues{1} Drag its end again to keep going.", Vector3.Distance(vector2, to), (num > 1) ? Loc.F(" and to {0} other{1} its end meets.", num - 1, (num == 2) ? "" : "s") : ".");
		}
	}

	private bool TrafficAltClick(Vector2 pixel, Vector2 viewport)
	{
		TrafficHover trafficHover = HitTraffic(pixel, viewport);
		if (trafficHover.Kind == TrafficHandle.Point && trafficHover.Lane == SelectedLane)
		{
			SelectLanePoint(trafficHover.Point);
			DeleteLanePoint();
			return true;
		}
		if (trafficHover.Kind == TrafficHandle.Link)
		{
			string target = trafficHover.Target;
			if (target != null)
			{
				if (UnlinkLanes(trafficHover.Lane, target))
				{
					Status = Loc.T("Link removed.");
				}
				return true;
			}
		}
		return false;
	}

	private bool TrafficDoubleClick(string? hit, Vector2 pixel, Vector2 viewport)
	{
		double num = (double)Environment.TickCount64 / 1000.0;
		int num2;
		if (hit != null)
		{
			(string, double, Vector2)? lastLaneClick = _lastLaneClick;
			if (lastLaneClick.HasValue)
			{
				(string, double, Vector2) valueOrDefault = lastLaneClick.GetValueOrDefault();
				if (valueOrDefault.Item1 == hit && num - valueOrDefault.Item2 < 0.4)
				{
					num2 = ((Vector2.Distance(valueOrDefault.Item3, pixel) < 8f) ? 1 : 0);
					goto IL_0063;
				}
			}
		}
		num2 = 0;
		goto IL_0063;
		IL_0063:
		_lastLaneClick = ((hit == null) ? (((string, double, Vector2)?)null) : new (string, double, Vector2)?((hit, num, pixel)));
		if (num2 == 0 || hit != SelectedLane)
		{
			return false;
		}
		_lastLaneClick = null;
		InsertLanePoint(RoadGroundPoint(pixel, viewport));
		Status = Loc.T("Point added: drag it to shape the lane.");
		return true;
	}

	public void AutoLinkSelected()
	{
		string selectedLane = SelectedLane;
		if (selectedLane == null)
		{
			return;
		}
		TrafficLaneState trafficLaneState = Lane(selectedLane);
		if ((object)trafficLaneState != null)
		{
			Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState> { [selectedLane] = trafficLaneState };
			int num = AutoConnect(selectedLane, dictionary);
			if (num == 0)
			{
				Status = Loc.T("No lane of its kind starts or ends within 3 m of its ends.");
			}
			else if (CommitTraffic(dictionary, Loc.T("Auto-link lane")))
			{
				Status = Loc.F("{0} link{1} added to the lanes its ends meet.", num, (num == 1) ? "" : "s");
			}
		}
	}

	public void ReverseSelectedLane()
	{
		string key = SelectedLane;
		if (key == null)
		{
			return;
		}
		TrafficLaneState trafficLaneState = Lane(key);
		if ((object)trafficLaneState == null)
		{
			return;
		}
		if (!TrafficKeys.IsCreated(key))
		{
			Status = Loc.T("Only lanes drawn in this project can be reversed (game lanes keep their direction; disable one and draw it again).");
			return;
		}
		Dictionary<string, TrafficLaneState> dictionary = new Dictionary<string, TrafficLaneState>();
		foreach (TrafficLink item in trafficLaneState.Out)
		{
			TrafficLaneState trafficLaneState2 = Lane(item.Lane);
			if ((object)trafficLaneState2 != null)
			{
				dictionary[item.Lane] = trafficLaneState2 with
				{
					In = trafficLaneState2.In.Remove(key)
				};
			}
		}
		foreach (string item2 in trafficLaneState.In)
		{
			TrafficLaneState trafficLaneState3 = Lane(item2);
			if ((object)trafficLaneState3 != null)
			{
				dictionary[item2] = trafficLaneState3 with
				{
					Out = trafficLaneState3.Out.RemoveAll((TrafficLink l) => l.Lane == key)
				};
			}
		}
		dictionary[key] = trafficLaneState with
		{
			Outline = ImmutableCollectionsMarshal.AsImmutableArray(trafficLaneState.Outline.Reverse().ToArray()),
			Out = ImmutableArray<TrafficLink>.Empty,
			In = ImmutableArray<string>.Empty
		};
		int num = AutoConnect(key, dictionary);
		if (CommitTraffic(dictionary, Loc.T("Reverse lane")))
		{
			Status = Loc.F("Lane reversed ({0} link{1} to the lanes its ends meet).", num, (num == 1) ? "" : "s");
		}
	}

	private void DrawTrafficFeedback()
	{
		List<DebugLine> overlayLines = _renderer.OverlayLines;
		List<DebugTriangle> overlayFills = _renderer.OverlayFills;
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		string lane = TrafficHovered.Lane;
		bool flag = lane != null;
		if (flag)
		{
			TrafficHandle kind = TrafficHovered.Kind;
			bool flag2 = ((kind == TrafficHandle.Lane || kind == TrafficHandle.End) ? true : false);
			flag = flag2;
		}
		if (flag && lane != SelectedLane)
		{
			TrafficLaneState trafficLaneState = Lane(lane);
			if ((object)trafficLaneState != null)
			{
				Ribbon(overlayFills, trafficLaneState, new Vector4(1f, 1f, 1f, 0.22f), 0.1f);
			}
		}
		string key = SelectedLane;
		ImmutableArray<Vector3> outline;
		if (key != null)
		{
			TrafficLaneState selectedLaneState = SelectedLaneState;
			if ((object)selectedLaneState != null)
			{
				foreach (TrafficLink item in selectedLaneState.Out)
				{
					TrafficLaneState trafficLaneState2 = Lane(item.Lane);
					if ((object)trafficLaneState2 == null)
					{
						continue;
					}
					(string, string)? highlightedLink = HighlightedLink;
					string text = key;
					string lane2 = item.Lane;
					flag = highlightedLink.HasValue;
					if (!flag)
					{
						goto IL_0172;
					}
					if (flag)
					{
						(string, string) valueOrDefault = highlightedLink.GetValueOrDefault();
						if (!(valueOrDefault.Item1 == text) || !(valueOrDefault.Item2 == lane2))
						{
							goto IL_0172;
						}
					}
					int num = 1;
					goto IL_01b1;
					IL_01b1:
					bool flag3 = (byte)num != 0;
					Vector4 outColor = OutColor;
					outColor.W = (flag3 ? 0.3f : 0.14f);
					Ribbon(overlayFills, trafficLaneState2, outColor, 0.12f);
					Vector3[] curve = LinkCurve(selectedLaneState, trafficLaneState2, item, 0.45f);
					Vector4 color = (flag3 ? HoverColor : OutColor);
					outline = trafficLaneState2.Outline;
					Arrow(overlayLines, curve, color, Scale(outline[0]));
					continue;
					IL_0172:
					TrafficHover trafficHovered = TrafficHovered;
					num = ((trafficHovered.Kind == TrafficHandle.Link && trafficHovered.Lane == key && trafficHovered.Target == item.Lane) ? 1 : 0);
					goto IL_01b1;
				}
				foreach (string item2 in selectedLaneState.In)
				{
					TrafficLaneState trafficLaneState3 = Lane(item2);
					if ((object)trafficLaneState3 == null)
					{
						continue;
					}
					TrafficLink trafficLink = trafficLaneState3.Out.FirstOrDefault((TrafficLink l) => l.Lane == key);
					if ((object)trafficLink == null)
					{
						continue;
					}
					(string, string)? highlightedLink = HighlightedLink;
					string lane2 = item2;
					string text = key;
					flag = highlightedLink.HasValue;
					if (!flag)
					{
						goto IL_02e7;
					}
					if (flag)
					{
						(string, string) valueOrDefault = highlightedLink.GetValueOrDefault();
						if (!(valueOrDefault.Item1 == lane2) || !(valueOrDefault.Item2 == text))
						{
							goto IL_02e7;
						}
					}
					int num2 = 1;
					goto IL_0321;
					IL_0321:
					bool flag4 = (byte)num2 != 0;
					Vector4 outColor = InColor;
					outColor.W = (flag4 ? 0.3f : 0.14f);
					Ribbon(overlayFills, trafficLaneState3, outColor, 0.12f);
					Vector3[] curve2 = LinkCurve(trafficLaneState3, selectedLaneState, trafficLink, 0.45f);
					Vector4 color2 = (flag4 ? HoverColor : InColor);
					outline = selectedLaneState.Outline;
					Arrow(overlayLines, curve2, color2, Scale(outline[0]));
					continue;
					IL_02e7:
					TrafficHover trafficHovered2 = TrafficHovered;
					num2 = ((trafficHovered2.Kind == TrafficHandle.Link && trafficHovered2.Lane == item2 && trafficHovered2.Target == key) ? 1 : 0);
					goto IL_0321;
				}
				outline = selectedLaneState.Outline;
				Vector3 at = outline[outline.Length - 1];
				Vector2 direction = TrafficGeometry.EndDirection(selectedLaneState.Outline);
				Vector4 outColor2 = OutColor;
				ImmutableArray<Vector3> outline2 = selectedLaneState.Outline;
				Knob(overlayLines, overlayFills, at, direction, outColor2, Scale(outline2[outline2.Length - 1]), TrafficHovered.Kind == TrafficHandle.End && TrafficHovered.Lane == key, end: true);
				outline = selectedLaneState.Outline;
				Vector3 at2 = outline[0];
				Vector2 direction2 = TrafficGeometry.StartDirection(selectedLaneState.Outline);
				Vector4 inColor = InColor;
				outline = selectedLaneState.Outline;
				Knob(overlayLines, overlayFills, at2, direction2, inColor, Scale(outline[0]), TrafficHovered.Kind == TrafficHandle.Start && TrafficHovered.Lane == key, end: false);
				if (selectedLaneState.Out.Length == 0 && (selectedLaneState.Flags & TrafficLaneFlags.NeverDeadEnd) == 0)
				{
					outline = selectedLaneState.Outline;
					DeadEnd(overlayLines, selectedLaneState, Scale(outline[outline.Length - 1]));
				}
				TrafficHover trafficHovered3 = TrafficHovered;
				if (trafficHovered3.Kind == TrafficHandle.Point && trafficHovered3.Lane == key)
				{
					int point = trafficHovered3.Point;
					outline = selectedLaneState.Outline;
					if (point < outline.Length)
					{
						outline = selectedLaneState.Outline;
						Vector3 at3 = outline[trafficHovered3.Point];
						outline = selectedLaneState.Outline;
						Ring(overlayLines, at3, Scale(outline[trafficHovered3.Point]) * 0.9f, HoverColor);
					}
				}
			}
		}
		TrafficHover trafficHovered4 = TrafficHovered;
		if (trafficHovered4.Kind == TrafficHandle.End && trafficHovered4.Lane != SelectedLane)
		{
			TrafficLaneState trafficLaneState4 = Lane(trafficHovered4.Lane);
			if ((object)trafficLaneState4 != null)
			{
				outline = trafficLaneState4.Outline;
				Vector3 at4 = outline[outline.Length - 1];
				Vector2 direction3 = TrafficGeometry.EndDirection(trafficLaneState4.Outline);
				Vector4 outColor3 = OutColor;
				ImmutableArray<Vector3> outline2 = trafficLaneState4.Outline;
				Knob(overlayLines, overlayFills, at4, direction3, outColor3, Scale(outline2[outline2.Length - 1]), hot: true, end: true);
			}
		}
		TrafficDrag drag = _drag;
		if (drag != null)
		{
			DragKind kind2 = drag.Kind;
			if ((uint)(kind2 - 2) <= 1u)
			{
				flag = true;
				goto IL_060b;
			}
		}
		flag = false;
		goto IL_060b;
		IL_060b:
		if (flag)
		{
			TrafficLaneState trafficLaneState5 = Lane(drag.Lane);
			if ((object)trafficLaneState5 != null)
			{
				bool flag5 = drag.Kind == DragKind.End;
				Vector3 vector;
				if (!flag5)
				{
					outline = trafficLaneState5.Outline;
					vector = outline[0];
				}
				else
				{
					outline = trafficLaneState5.Outline;
					vector = outline[outline.Length - 1];
				}
				Vector3 vector2 = vector;
				Vector4 vector3;
				if (drag.Valid)
				{
					vector3 = ((drag.Target == null) ? new Vector4(1f, 0.85f, 0.2f, 1f) : GoodColor);
				}
				else
				{
					vector3 = BadColor;
				}
				Vector3 vector4 = drag.Ground;
				string target = drag.Target;
				if (target != null)
				{
					TrafficLaneState trafficLaneState6 = Lane(target);
					if ((object)trafficLaneState6 != null)
					{
						outline = trafficLaneState6.Outline;
						vector4 = Along(outline.AsSpan().ToArray(), drag.TargetStation).Point;
						Vector4 outColor = vector3;
						outColor.W = 0.3f;
						Ribbon(overlayFills, trafficLaneState6, outColor, 0.14f);
					}
				}
				Vector3 a = vector2 + new Vector3(0f, 0f, 0.5f);
				Vector3 b = vector4 + new Vector3(0f, 0f, 0.5f);
				Vector2 value = (flag5 ? TrafficGeometry.EndDirection(trafficLaneState5.Outline) : (-TrafficGeometry.StartDirection(trafficLaneState5.Outline)));
				float num3 = Math.Clamp(Vector3.Distance(a, b) * 0.4f, 0.5f, 15f);
				Vector3 c1 = a + new Vector3(value, 0f) * num3;
				Vector3[] array = Enumerable.Range(0, 12).Select((int i) =>
				{
					float num4 = (float)i / 11f;
					float num5 = 1f - num4;
					return num5 * num5 * a + 2f * num5 * num4 * c1 + num4 * num4 * b;
				}).ToArray();
				Arrow(overlayLines, flag5 ? array : array.Reverse().ToArray(), vector3, Scale(vector4));
				Ring(overlayLines, vector4, Scale(vector4) * 0.8f, vector3);
			}
		}
		if (TrafficDrawing && _drawPoints.Count > 0)
		{
			Vector3? trafficCursor = _trafficCursor;
			if (trafficCursor.HasValue)
			{
				Vector3 valueOrDefault2 = trafficCursor.GetValueOrDefault();
				Vector4 color3 = new Vector4(1f, 0.85f, 0.2f, 0.8f);
				List<Vector3> drawPoints = _drawPoints;
				overlayLines.Add(new DebugLine(Coordinates.GameToView(drawPoints[drawPoints.Count - 1] + new Vector3(0f, 0f, 0.2f)), Coordinates.GameToView(valueOrDefault2 + new Vector3(0f, 0f, 0.2f)), color3));
				Ring(overlayLines, valueOrDefault2, Scale(valueOrDefault2) * 0.6f, color3);
			}
		}
		float Scale(Vector3 value2)
		{
			return Math.Clamp(Vector3.Distance(value2, eye) * 0.02f, 0.5f, 6f);
		}
	}

	private static void Ribbon(List<DebugTriangle> fills, TrafficLaneState lane, Vector4 color, float lift)
	{
		ImmutableArray<Vector3> outline = lane.Outline;
		int length = outline.Length;
		if (length >= 2)
		{
			Vector2[] array = TrafficGeometry.Polygon(outline, Math.Max(lane.Width, 1f));
			for (int i = 0; i + 1 < length; i++)
			{
				Vector3 a = V(array[i], outline[i].Z);
				Vector3 vector = V(array[i + 1], outline[i + 1].Z);
				Vector3 b = V(array[2 * length - 1 - i], outline[i].Z);
				Vector3 c = V(array[2 * length - 2 - i], outline[i + 1].Z);
				fills.Add(new DebugTriangle(a, b, vector, color));
				fills.Add(new DebugTriangle(vector, b, c, color));
			}
		}
		Vector3 V(Vector2 p, float z)
		{
			return Coordinates.GameToView(new Vector3(p.X, p.Y, z + lift));
		}
	}

	private static void Arrow(List<DebugLine> lines, Vector3[] curve, Vector4 color, float size)
	{
		for (int i = 1; i < curve.Length; i++)
		{
			lines.Add(new DebugLine(Coordinates.GameToView(curve[i - 1]), Coordinates.GameToView(curve[i]), color));
		}
		Vector3 vector = curve[^1];
		Vector3 vector2 = vector - curve[^2];
		Vector2 value = new Vector2(vector2.X, vector2.Y);
		if (!(value.LengthSquared() < 1E-08f))
		{
			value = Vector2.Normalize(value);
			Vector3 vector3 = new Vector3(value, 0f) * size * 0.7f;
			Vector3 vector4 = new Vector3(0f - value.Y, value.X, 0f) * size * 0.45f;
			lines.Add(new DebugLine(Coordinates.GameToView(vector), Coordinates.GameToView(vector - vector3 + vector4), color));
			lines.Add(new DebugLine(Coordinates.GameToView(vector), Coordinates.GameToView(vector - vector3 - vector4), color));
		}
	}

	private static void Knob(List<DebugLine> lines, List<DebugTriangle> fills, Vector3 at, Vector2 direction, Vector4 color, float size, bool hot, bool end)
	{
		float num = size * (hot ? 1.15f : 0.85f);
		Vector3 a = Coordinates.GameToView(at + new Vector3(0f, 0f, 0.3f));
		for (int i = 0; i < 20; i++)
		{
			float x = (float)i * ((float)Math.PI * 2f) / 20f;
			float x2 = (float)(i + 1) * ((float)Math.PI * 2f) / 20f;
			Vector3 vector = Coordinates.GameToView(at + new Vector3(MathF.Cos(x) * num, MathF.Sin(x) * num, 0.3f));
			Vector3 vector2 = Coordinates.GameToView(at + new Vector3(MathF.Cos(x2) * num, MathF.Sin(x2) * num, 0.3f));
			Vector4 color2 = color;
			color2.W = (hot ? 0.55f : 0.3f);
			fills.Add(new DebugTriangle(a, vector, vector2, color2));
			lines.Add(new DebugLine(vector, vector2, color));
		}
		if (!(direction.LengthSquared() < 1E-08f))
		{
			Vector3 vector3 = new Vector3(Vector2.Normalize(direction), 0f) * num * 0.7f;
			Vector3 vector4 = new Vector3(0f - vector3.Y, vector3.X, 0f) * 0.6f;
			Vector3 vector5 = (end ? vector3 : (vector3 * 0.2f));
			Vector3 vector6 = (end ? (-vector3 * 0.2f) : (-vector3));
			lines.Add(new DebugLine(Coordinates.GameToView(at + vector6 + new Vector3(0f, 0f, 0.32f)), Coordinates.GameToView(at + vector5 + new Vector3(0f, 0f, 0.32f)), HoverColor));
			lines.Add(new DebugLine(Coordinates.GameToView(at + vector5 + new Vector3(0f, 0f, 0.32f)), Coordinates.GameToView(at + vector5 - vector3 * 0.5f + vector4 + new Vector3(0f, 0f, 0.32f)), HoverColor));
			lines.Add(new DebugLine(Coordinates.GameToView(at + vector5 + new Vector3(0f, 0f, 0.32f)), Coordinates.GameToView(at + vector5 - vector3 * 0.5f - vector4 + new Vector3(0f, 0f, 0.32f)), HoverColor));
		}
	}

	private static void Ring(List<DebugLine> lines, Vector3 at, float r, Vector4 color)
	{
		for (int i = 0; i < 16; i++)
		{
			float x = (float)i * ((float)Math.PI * 2f) / 16f;
			float x2 = (float)(i + 1) * ((float)Math.PI * 2f) / 16f;
			lines.Add(new DebugLine(Coordinates.GameToView(at + new Vector3(MathF.Cos(x) * r, MathF.Sin(x) * r, 0.35f)), Coordinates.GameToView(at + new Vector3(MathF.Cos(x2) * r, MathF.Sin(x2) * r, 0.35f)), color));
		}
	}

	private static void DeadEnd(List<DebugLine> lines, TrafficLaneState lane, float size)
	{
		ImmutableArray<Vector3> outline = lane.Outline;
		Vector3 vector = outline[outline.Length - 1];
		Vector2 value = TrafficGeometry.EndDirection(lane.Outline);
		Vector3 vector2 = new Vector3(0f - value.Y, value.X, 0f) * Math.Max(lane.Width * 0.6f, size);
		Vector3 vector3 = new Vector3(value, 0f) * size * 0.5f;
		for (int i = 0; i < 2; i++)
		{
			Vector3 vector4 = new Vector3(0f, 0f, 0.3f + (float)i * 0.05f);
			lines.Add(new DebugLine(Coordinates.GameToView(vector + vector3 * i + vector2 + vector4), Coordinates.GameToView(vector + vector3 * i - vector2 + vector4), BadColor));
		}
	}

	public void UvTouch()
	{
		UvVersion++;
	}

	private ImmutableArray<PartIndices> ShownFaces(EditableMesh mesh)
	{
		ImmutableArray<PartIndices> immutableArray = (UvSync ? ImmutableArray<PartIndices>.Empty : MeshSelectedFaces);
		string material = UvMaterial;
		if (material != null)
		{
			UvMaterialEntry uvMaterialEntry = UvMaterials().FirstOrDefault((UvMaterialEntry m) => m.Name == material);
			if ((object)uvMaterialEntry != null)
			{
				int[] parts = uvMaterialEntry.Parts;
				ImmutableArray<PartIndices> result = (immutableArray.IsDefaultOrEmpty ? ImmutableArray<PartIndices>.Empty : immutableArray.Where((PartIndices f) => parts.Contains(f.Part)).ToImmutableArray());
				if (!result.IsEmpty)
				{
					return result;
				}
				return MeshSelection.Group(from f in MeshSelection.AllFaces(mesh)
					where parts.Contains(f.Part)
					select f);
			}
		}
		if (!immutableArray.IsDefaultOrEmpty)
		{
			return immutableArray;
		}
		return MeshSelection.Group(MeshSelection.AllFaces(mesh));
	}

	public IReadOnlyList<UvMaterialEntry> UvMaterials()
	{
		EditableMesh uvMesh = UvMesh;
		if (uvMesh != null)
		{
			string meshEditId = MeshEditId;
			if (meshEditId != null)
			{
				ScenePlacement scenePlacement = Document.TryGetObject(meshEditId);
				if ((object)scenePlacement != null)
				{
					EditableSource editableSource = EditedSource(meshEditId);
					(EditableMesh, MeshReference, EditableSource, IReadOnlyList<UvMaterialEntry>)? uvMaterials = _uvMaterials;
					if (uvMaterials.HasValue)
					{
						(EditableMesh, MeshReference, EditableSource, IReadOnlyList<UvMaterialEntry>) valueOrDefault = uvMaterials.GetValueOrDefault();
						if (valueOrDefault.Item1 == uvMesh && valueOrDefault.Item2 == scenePlacement.Mesh && (object)valueOrDefault.Item3 == editableSource)
						{
							return valueOrDefault.Item4;
						}
					}
					IReadOnlyList<UvMaterialEntry> readOnlyList = MaterialsOf(uvMesh, scenePlacement, editableSource);
					_uvMaterials = (uvMesh, scenePlacement.Mesh, editableSource, readOnlyList);
					return readOnlyList;
				}
			}
		}
		return Array.Empty<UvMaterialEntry>();
	}

	private IReadOnlyList<UvMaterialEntry> MaterialsOf(EditableMesh mesh, ScenePlacement item, EditableSource? source)
	{
		MeshReference mesh2 = item.Mesh;
		IReadOnlyDictionary<string, string[]> readOnlyDictionary = (((object)mesh2 == null) ? null : Index?.PartSlots(mesh2.Hash));
		string key = item.Mesh?.Appearance ?? "default";
		string[] array;
		string[] value;
		if (readOnlyDictionary == null)
		{
			array = null;
		}
		else if (readOnlyDictionary.TryGetValue(key, out value))
		{
			array = value;
		}
		else
		{
			array = (readOnlyDictionary.TryGetValue("default", out var value2) ? value2 : readOnlyDictionary.Values.FirstOrDefault());
		}
		List<(string, int, int)> list = new List<(string, int, int)>();
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			if (mesh.Parts[i].TriangleCount == 0)
			{
				continue;
			}
			int chunk = mesh.Parts[i].Chunk;
			int num = (((object)source != null && chunk >= 0 && chunk < source.SurfaceParts.Length) ? source.SurfaceParts[chunk] : (-1));
			string text2;
			if (array != null && num >= 0 && num < array.Length)
			{
				string text = array[num];
				if (text != null && text.Length > 0)
				{
					text2 = text;
					goto IL_0113;
				}
			}
			text2 = Loc.F("Part {0}", i);
			goto IL_0113;
			IL_0113:
			string item2 = text2;
			list.Add((item2, i, mesh.Parts[i].TriangleCount));
		}
		List<UvMaterialEntry> list2 = new List<UvMaterialEntry>();
		list2.AddRange(list.GroupBy(((string Name, int Part, int Faces) e) => e.Name).Select((IGrouping<string, (string Name, int Part, int Faces)> g) => new UvMaterialEntry(g.Key, g.Select(((string Name, int Part, int Faces) e) => e.Part).ToArray(), g.Sum(((string Name, int Part, int Faces) e) => e.Faces))));
		return new _003C_003Ez__ReadOnlyList<UvMaterialEntry>(list2);
	}

	public void UvShowPreview(Vector2[]? uv, string label = "")
	{
		UvPreview = uv;
		UvVersion++;
		(string, MeshEditOp)? meshEditPreview = _meshEditPreview;
		if (meshEditPreview.HasValue && meshEditPreview.GetValueOrDefault().Item2 is UvCornersOp)
		{
			_meshEditPreview = null;
			_editPreviewChanged = true;
		}
	}

	public bool UvCommit(Vector2[] uv, string label)
	{
		UvPreview = null;
		(string, MeshEditOp)? meshEditPreview = _meshEditPreview;
		if (meshEditPreview.HasValue)
		{
			_meshEditPreview = null;
			_editPreviewChanged = true;
		}
		UvMap uvMap = UvMap;
		if (uvMap == null)
		{
			Error = Loc.T("Edit a mesh first.");
			return false;
		}
		long timestamp = Stopwatch.GetTimestamp();
		UvCornersOp uvCornersOp = uvMap.ToOp(uv, label);
		if ((object)uvCornersOp == null)
		{
			UvVersion++;
			return false;
		}
		FrameProfile.Record("uv.toop", Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
		timestamp = Stopwatch.GetTimestamp();
		bool result = MeshEditDo(uvCornersOp, label);
		FrameProfile.Record("uv.do", Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
		UvVersion++;
		return result;
	}

	public bool UvRun(string label, Action<UvMap, Vector2[]> tool)
	{
		UvMap uvMap = UvMap;
		if (uvMap == null)
		{
			Error = Loc.T("Edit a mesh first.");
			return false;
		}
		Vector2[] array = (Vector2[])uvMap.Uv.Clone();
		try
		{
			tool(uvMap, array);
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is ArgumentException || ex is InvalidDataException) ? true : false)
		{
			Error = ex.Message;
			return false;
		}
		if (array.Any((Vector2 v) => !float.IsFinite(v.X) || !float.IsFinite(v.Y)))
		{
			Error = Loc.T("The tool gave no usable UVs here.");
			return false;
		}
		bool flag = UvCommit(array, label);
		if (flag)
		{
			Status = Loc.F("{0}: done (Ctrl+Z undoes it).", Loc.T(label));
		}
		return flag;
	}

	public List<int> UvTargetCorners(UvMap map)
	{
		if (UvSelected.Count <= 0)
		{
			return Enumerable.Range(0, map.CornerCount).ToList();
		}
		return UvSelected.Order().ToList();
	}

	public List<int> UvTargetFaces(UvMap map)
	{
		if (UvSelected.Count == 0)
		{
			return Enumerable.Range(0, map.FaceCount).ToList();
		}
		UvSelectMode uvSelectMode = UvSelectMode;
		bool flag = (uint)(uvSelectMode - 2) <= 1u;
		bool whole = flag;
		return Enumerable.Range(0, map.FaceCount).Where((int f) =>
		{
			if (!whole)
			{
				if (!UvSelected.Contains(f * 3) && !UvSelected.Contains(f * 3 + 1))
				{
					return UvSelected.Contains(f * 3 + 2);
				}
				return true;
			}
			return UvSelected.Contains(f * 3) && UvSelected.Contains(f * 3 + 1) && UvSelected.Contains(f * 3 + 2);
		}).ToList();
	}

	public Vector2 UvPivotOf(UvMap map, IReadOnlyCollection<int> corners, Vector2[] uv)
	{
		switch (UvPivot)
		{
		case UvPivot.Cursor:
			return UvCursor;
		case UvPivot.Median:
			if (corners.Count > 0)
			{
				return corners.Aggregate(Vector2.Zero, (Vector2 s, int c) => s + uv[c]) / corners.Count;
			}
			break;
		}
		object corners2;
		if (corners.Count <= 0)
		{
			corners2 = Enumerable.Range(0, map.CornerCount);
		}
		else
		{
			corners2 = corners;
		}
		return UvTools.Center((IEnumerable<int>)corners2, uv);
	}

	public void UvSelect(IEnumerable<int> corners, bool additive = false, bool subtract = false)
	{
		if (!additive && !subtract)
		{
			UvSelected.Clear();
		}
		foreach (int corner in corners)
		{
			if (subtract)
			{
				UvSelected.Remove(corner);
			}
			else
			{
				UvSelected.Add(corner);
			}
		}
		UvVersion++;
		UvSyncTo3D();
	}

	public void UvSelectAll(UvMap map)
	{
		UvSelected.Clear();
		for (int i = 0; i < map.CornerCount; i++)
		{
			UvSelected.Add(i);
		}
		UvVersion++;
		UvSyncTo3D();
	}

	public void UvSelectNone()
	{
		UvSelected.Clear();
		UvVersion++;
		UvSyncTo3D();
	}

	public void UvSelectInvert(UvMap map)
	{
		List<int> list = (from c in Enumerable.Range(0, map.CornerCount)
			where !UvSelected.Contains(c)
			select c).ToList();
		UvSelected.Clear();
		foreach (int item in list)
		{
			UvSelected.Add(item);
		}
		foreach (int item2 in map.Sticky(list))
		{
			UvSelected.Add(item2);
		}
		UvVersion++;
		UvSyncTo3D();
	}

	private void UvSyncTo3D()
	{
		if (!UvSync)
		{
			return;
		}
		(EditableMesh, ImmutableArray<PartIndices>, int, UvMap)? uvMap = _uvMap;
		if (uvMap.HasValue)
		{
			UvMap item = uvMap.GetValueOrDefault().Item4;
			IEnumerable<int> faces = from f in Enumerable.Range(0, item.FaceCount)
				where UvSelected.Contains(f * 3) && UvSelected.Contains(f * 3 + 1) && UvSelected.Contains(f * 3 + 2)
				select f;
			if (MeshSelectMode != MeshSelectMode.Face)
			{
				MeshSelectMode = MeshSelectMode.Face;
			}
			MeshSelected = item.MeshFaces(faces);
			MeshEditVersion++;
		}
	}

	public Matrix4x4? UvMeshToClip()
	{
		(Matrix4x4, Matrix4x4)? tuple = EditFrame();
		if (tuple.HasValue)
		{
			(Matrix4x4, Matrix4x4) valueOrDefault = tuple.GetValueOrDefault();
			CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
			if (renderedWorldCamera.HasValue)
			{
				CameraFrame valueOrDefault2 = renderedWorldCamera.GetValueOrDefault();
				return valueOrDefault.Item1 * Matrix4x4.CreateTranslation(-valueOrDefault2.Origin) * valueOrDefault2.ViewProjection;
			}
		}
		return null;
	}

	public SurfaceTexture? UvTexture(int part, out bool loading)
	{
		loading = false;
		string meshEditId = MeshEditId;
		GameArchiveIndex index;
		EditableSource editableSource;
		EditableMesh meshEditResult;
		string appearance;
		(ulong, string, Task<(MeshAsset, MeshSurface)>) tuple;
		if (meshEditId != null)
		{
			index = Index;
			if (index != null)
			{
				ScenePlacement scenePlacement = Document.TryGetObject(meshEditId);
				if ((object)scenePlacement != null)
				{
					MeshEditDefinition meshEditDefinition = scenePlacement.Added?.MeshEdit;
					if ((object)meshEditDefinition != null)
					{
						editableSource = EditedSource(meshEditId);
						if ((object)editableSource != null)
						{
							meshEditResult = MeshEditResult;
							if (meshEditResult != null && part >= 0 && part < meshEditResult.Parts.Count)
							{
								appearance = scenePlacement.Mesh?.Appearance ?? "default";
								string slot = UvMaterials().FirstOrDefault((UvMaterialEntry m) => m.Parts.Contains(part))?.Name;
								SlotMaterial slotMaterial = scenePlacement.Added.Materials.FirstOrDefault((SlotMaterial m) => m.Slot == slot);
								if ((object)slotMaterial != null && Document.Materials.TryGetValue(slotMaterial.Material, out ProjectMaterial value))
								{
									CustomMaterial material = value.Material;
									string text = material.BaseColorTexture ?? ((material.Kind != CustomMaterialKind.Instance || material.Parameters.IsDefault) ? null : material.Parameters.FirstOrDefault((MaterialParameter p) =>
									{
										switch (p.Name)
										{
										case "BaseColor":
										case "DiffuseTexture":
										case "DiffuseMap":
										case "Albedo":
											return true;
										default:
											return false;
										}
									})?.File);
									if (text != null)
									{
										string path = MaterialBank.TexturePath(text);
										if (path == null)
										{
											return null;
										}
										FileInfo fileInfo = new FileInfo(path);
										string key = path + ":" + fileInfo.LastWriteTimeUtc.Ticks + ":" + fileInfo.Length;
										if (!_uvOwnPictures.TryGetValue(key, out Task<SurfaceTexture> value2))
										{
											if (_uvOwnPictures.Count >= 32)
											{
												_uvOwnPictures.Clear();
											}
											value2 = (_uvOwnPictures[key] = Task.Run(() =>
											{
												try
												{
													RgbaImage rgbaImage = TextureFiles.Shrink(TextureFiles.Load(path), 2048);
													return new SurfaceTexture(path, rgbaImage.Width, rgbaImage.Height, rgbaImage.Pixels);
												}
												catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is NotSupportedException) ? true : false)
												{
													return (SurfaceTexture)null;
												}
											}));
										}
										loading = !value2.IsCompleted;
										if (!value2.IsCompletedSuccessfully)
										{
											return null;
										}
										return value2.Result;
									}
									CustomMaterialKind kind = material.Kind;
									if ((uint)kind <= 1u)
									{
										return null;
									}
								}
								(ulong, string, Task<(MeshAsset, MeshSurface)>)? uvSurfaces = _uvSurfaces;
								if (uvSurfaces.HasValue)
								{
									tuple = uvSurfaces.GetValueOrDefault();
									if (tuple.Item1 == meshEditDefinition.Source.Hash && !(tuple.Item2 != appearance))
									{
										goto IL_0340;
									}
								}
								ulong hash = meshEditDefinition.Source.Hash;
								_uvSurfaces = (tuple = (hash, appearance, Task.Run(async () =>
								{
									MeshAsset surfaced = null;
									MeshSurface surface = null;
									try
									{
										surfaced = await index.ReadSurfacedMeshAsync(hash, 1024, _shutdown.Token, appearance);
									}
									catch (Exception)
									{
									}
									try
									{
										surface = await index.ReadSurfaceAsync(hash, _shutdown.Token);
									}
									catch (Exception)
									{
									}
									return (surfaced: surfaced, surface: surface);
								})));
								goto IL_0340;
							}
						}
					}
				}
			}
		}
		return null;
		IL_0340:
		if (!tuple.Item3.IsCompleted)
		{
			loading = true;
			return null;
		}
		(MeshAsset, MeshSurface) result = tuple.Item3.Result;
		MeshAsset item = result.Item1;
		MeshSurface item2 = result.Item2;
		int chunk = meshEditResult.Parts[part].Chunk;
		int num = ((chunk >= 0 && chunk < editableSource.SurfaceParts.Length) ? editableSource.SurfaceParts[chunk] : (-1));
		if (num < 0)
		{
			return null;
		}
		SurfaceMaterial[] array = item2?.For(appearance);
		if (array != null && num < array.Length)
		{
			SurfaceMaterial layered = array[num];
			if ((object)layered != null && layered.Kind == SurfaceKind.Multilayer && layered.Mask != 0L && layered.Layers.Length > 0)
			{
				(ulong, int) key2 = (layered.Mask, layered.Layers.Length);
				if (!_uvMasks.TryGetValue(key2, out Task<SurfaceTexture> value3))
				{
					value3 = (_uvMasks[key2] = Task.Run(async () =>
					{
						MaskData maskData = await index.ReadMaskAsync(layered.Mask, 1024, _shutdown.Token);
						return ((object)maskData != null) ? LayerPicture(maskData, layered.Layers) : null;
					}));
				}
				if (!value3.IsCompleted)
				{
					loading = true;
					return null;
				}
				if (value3.IsCompletedSuccessfully)
				{
					SurfaceTexture result2 = value3.Result;
					if ((object)result2 != null)
					{
						return result2;
					}
				}
			}
		}
		IReadOnlyList<SurfaceTexture> readOnlyList = item?.PartTextures;
		if (readOnlyList == null || num >= readOnlyList.Count)
		{
			return null;
		}
		return readOnlyList[num];
	}

	private static SurfaceTexture LayerPicture(MaskData mask, ImmutableArray<MaterialLayer> layers)
	{
		int num = Math.Min(layers.Length, Math.Max(1, mask.Layers));
		int num2 = mask.Width * mask.Height;
		Vector3[] array = new Vector3[num];
		for (int i = 0; i < num; i++)
		{
			Vector3 vector = Vector3.Clamp(layers[i].ColorScale, Vector3.Zero, Vector3.One);
			Vector3 value = new Vector3(MathF.Pow(vector.X, 0.45454544f), MathF.Pow(vector.Y, 0.45454544f), MathF.Pow(vector.Z, 0.45454544f));
			float num3 = (float)i * 0.61803f % 1f;
			array[i] = Vector3.Lerp(value2: new Vector3(0.5f + 0.5f * MathF.Cos(6.2832f * num3), 0.5f + 0.5f * MathF.Cos(6.2832f * (num3 - 0.3333f)), 0.5f + 0.5f * MathF.Cos(6.2832f * (num3 - 0.6667f))), value1: Vector3.Max(value, new Vector3(0.18f)), amount: 0.35f);
		}
		byte[] array2 = new byte[num2 * 4];
		for (int j = 0; j < num2; j++)
		{
			Vector3 value2 = array[0];
			for (int k = 1; k < num && k < mask.Layers; k++)
			{
				value2 = Vector3.Lerp(value2, array[k], (float)(int)mask.Pixels[k * num2 + j] / 255f);
			}
			array2[j * 4] = (byte)(value2.X * 255f);
			array2[j * 4 + 1] = (byte)(value2.Y * 255f);
			array2[j * 4 + 2] = (byte)(value2.Z * 255f);
			array2[j * 4 + 3] = byte.MaxValue;
		}
		return new SurfaceTexture("uv-mask", mask.Width, mask.Height, array2);
	}

	public bool UvSeams(IReadOnlyList<UvSeam> edges, bool clear, string label)
	{
		if (edges.Count == 0)
		{
			Status = Loc.T("Select edges first: both ends of each edge.");
			return false;
		}
		bool flag = MeshEditDo(new UvSeamsOp(ImmutableCollectionsMarshal.AsImmutableArray(edges.ToArray()), clear), label);
		if (flag)
		{
			Status = Loc.F("{0}: {1} edges.", Loc.T(label), edges.Count);
		}
		return flag;
	}

	public bool UvPins(IEnumerable<Vector3> positions, bool clear, string label)
	{
		List<Vector3> list = positions.Distinct().ToList();
		if (list.Count == 0)
		{
			Status = Loc.T("Select UV vertices first.");
			return false;
		}
		return MeshEditDo(new UvPinsOp(ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray()), clear), label);
	}

	public void CustomVfxChanged()
	{
		foreach (string item in (from e in _effects
			where VfxPaths.IsCustom(e.Value.Resource)
			select e.Key).ToList())
		{
			_effects.Remove(item);
		}
		PlayingEffect effectPreview = _effectPreview;
		if (effectPreview != null && VfxPaths.IsCustom(effectPreview.Resource))
		{
			PreviewEffect(effectPreview.Resource, effectPreview.Position);
		}
		ElementVersion++;
	}

	public int CustomVfxUses(string id)
	{
		return Elements.Values.Count((AuthoredElement e) =>
		{
			ElementKind kind = e.Properties.Kind;
			return (uint)(kind - 1) <= 1u && string.Equals(VfxPaths.IdOf(e.Properties.Resource), id, StringComparison.OrdinalIgnoreCase);
		});
	}

	private (ProjectOutliner Source, IReadOnlySet<string> Hidden, IReadOnlySet<string> Locked) Flags()
	{
		ProjectOutliner outliner = Outliner;
		(ProjectOutliner, IReadOnlySet<string>, IReadOnlySet<string>)? flags = _flags;
		if (flags.HasValue)
		{
			(ProjectOutliner, IReadOnlySet<string>, IReadOnlySet<string>) valueOrDefault = flags.GetValueOrDefault();
			if ((object)valueOrDefault.Item1 == outliner)
			{
				return valueOrDefault;
			}
		}
		(ProjectOutliner, IReadOnlySet<string>, IReadOnlySet<string>) tuple = (outliner, outliner.Flagged(locked: false), outliner.Flagged(locked: true));
		_flags = tuple;
		return tuple;
	}

	public bool IsShown(string id)
	{
		if (!HiddenIds.Contains(id))
		{
			if (_isolated != null)
			{
				return _isolated.Contains(id);
			}
			return true;
		}
		return false;
	}

	public bool IsLocked(string id)
	{
		if (!LockedIds.Contains(id))
		{
			return RemoteLockOwner?.Invoke(id) != null;
		}
		return true;
	}

	public string LockedMessage(string id)
	{
		string text = RemoteLockOwner?.Invoke(id);
		if (text == null)
		{
			return Loc.T("Locked: unlock it to move it (L or the outliner).");
		}
		return Loc.F("{0} is editing it: wait until they select something else.", text);
	}

	public bool IsPickable(string id)
	{
		if (IsShown(id))
		{
			return !IsLocked(id);
		}
		return false;
	}

	private IReadOnlyList<ScenePlacement> EditableSelection(string action)
	{
		ScenePlacement[] array = (from o in SelectedObjects()
			where o.CanEdit && !o.Deleted
			select o).ToArray();
		ScenePlacement[] array2 = array.Where((ScenePlacement o) => !IsLocked(o.Id)).ToArray();
		if (array2.Length < array.Length)
		{
			string text = (from o in array
				where IsLocked(o.Id)
				select RemoteLockOwner?.Invoke(o.Id)).OfType<string>().FirstOrDefault();
			Status = ((text != null) ? Loc.F("{0} object{1} not {2}: {3} is editing {4}.", array.Length - array2.Length, (array.Length - array2.Length == 1) ? "" : "s", action, text, (array.Length - array2.Length == 1) ? Loc.T("it") : Loc.T("them")) : Loc.F("{0} locked object{1} not {2} (unlock: L or the outliner).", array.Length - array2.Length, (array.Length - array2.Length == 1) ? "" : "s", action));
		}
		return array2;
	}

	private bool EditVisibility(Func<ProjectOutliner, ProjectOutliner> change, string name)
	{
		bool flag = EditOutliner(change, name);
		if (flag)
		{
			VisibilityVersion++;
			_sceneDirty = true;
		}
		return flag;
	}

	public void HideSelected()
	{
		string[] ids = _selection.ToArray();
		string selectedRoadId = SelectedRoadId;
		if (selectedRoadId != null)
		{
			string[] array = ids;
			int num = 0;
			string[] array2 = new string[1 + array.Length];
			ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array);
			readOnlySpan.CopyTo(new Span<string>(array2).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array2[num] = selectedRoadId;
			ids = array2;
		}
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			string[] array2 = ids;
			int num = 0;
			string[] array = new string[1 + array2.Length];
			ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array2);
			readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array[num] = LaneEntryId(selectedLane);
			ids = array;
		}
		if (ids.Length == 0)
		{
			Status = Loc.T("Select what to hide first.");
		}
		else if (EditVisibility((ProjectOutliner o) => o.SetHidden(ids, Array.Empty<string>(), hidden: true), (ids.Length == 1) ? Loc.T("Hide") : Loc.F("Hide {0} objects", ids.Length)))
		{
			if (SelectedRoadId != null)
			{
				SelectRoad(null);
			}
			if (SelectedLane != null)
			{
				SelectLane(null);
			}
			Select(null, recordHistory: false);
			Status = Loc.F("{0} object{1} hidden · Alt+H shows everything again.", ids.Length, (ids.Length == 1) ? "" : "s");
		}
	}

	public bool SetHidden(IReadOnlyCollection<string> objects, IReadOnlyCollection<string> folders, bool hidden)
	{
		if (objects.Count + folders.Count == 0)
		{
			return false;
		}
		if (!EditVisibility((ProjectOutliner o) => o.SetHidden(objects, folders, hidden), hidden ? Loc.T("Hide") : Loc.T("Show")))
		{
			return false;
		}
		if (hidden)
		{
			IReadOnlySet<string> gone = HiddenIds;
			if (_selection.Any(gone.Contains))
			{
				SelectMany(_selection.Where((string id) => !gone.Contains(id)).ToArray(), recordHistory: false);
			}
			string selectedLane = SelectedLane;
			if (selectedLane != null && gone.Contains(LaneEntryId(selectedLane)))
			{
				SelectLane(null);
			}
		}
		return true;
	}

	public void RevealAll()
	{
		int num = HiddenIds.Count + Outliner.Folders.Values.Count((OutlinerFolder f) => f.Hidden);
		if (num == 0 && _isolated == null)
		{
			Status = Loc.T("Nothing is hidden.");
			return;
		}
		if (num != 0)
		{
			EditVisibility((ProjectOutliner o) => o.Revealed(hidden: true, locked: false), Loc.T("Show everything"));
		}
		if (_isolated != null)
		{
			ExitIsolation();
		}
		Status = Loc.T("Everything is shown again.");
	}

	public void ToggleIsolation()
	{
		if (_isolated != null)
		{
			ExitIsolation();
			Status = Loc.T("Isolation ended.");
			return;
		}
		HashSet<string> hashSet = _selection.ToHashSet(StringComparer.Ordinal);
		string selectedRoadId = SelectedRoadId;
		if (selectedRoadId != null)
		{
			hashSet.Add(selectedRoadId);
		}
		if (hashSet.Count == 0)
		{
			Status = Loc.T("Select what to isolate first.");
			return;
		}
		_isolated = hashSet;
		VisibilityVersion++;
		_sceneDirty = true;
		Status = Loc.F("Isolated: {0} object{1} · Shift+H to see everything.", hashSet.Count, (hashSet.Count == 1) ? "" : "s");
	}

	public void ExitIsolation()
	{
		if (_isolated != null)
		{
			_isolated = null;
			VisibilityVersion++;
			_sceneDirty = true;
		}
	}

	public void ToggleLockSelected()
	{
		string[] ids = _selection.ToArray();
		string selectedRoadId = SelectedRoadId;
		if (selectedRoadId != null)
		{
			string[] array = ids;
			int num = 0;
			string[] array2 = new string[1 + array.Length];
			ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array);
			readOnlySpan.CopyTo(new Span<string>(array2).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array2[num] = selectedRoadId;
			ids = array2;
		}
		string selectedLane = SelectedLane;
		if (selectedLane != null)
		{
			string[] array2 = ids;
			int num = 0;
			string[] array = new string[1 + array2.Length];
			ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array2);
			readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array[num] = LaneEntryId(selectedLane);
			ids = array;
		}
		if (ids.Length == 0)
		{
			Status = Loc.T("Select what to lock first.");
			return;
		}
		bool locking = !ids.All(IsLocked);
		if (EditVisibility((ProjectOutliner o) => o.SetLocked(ids, Array.Empty<string>(), locking), locking ? Loc.T("Lock") : Loc.T("Unlock")))
		{
			Status = (locking ? Loc.F("{0} object{1} locked: clicks go through, edits skip {2} · L again or Alt+L to unlock.", ids.Length, (ids.Length == 1) ? "" : "s", (ids.Length == 1) ? Loc.T("it") : Loc.T("them")) : Loc.F("{0} object{1} unlocked.", ids.Length, (ids.Length == 1) ? "" : "s"));
		}
	}

	public bool SetLocked(IReadOnlyCollection<string> objects, IReadOnlyCollection<string> folders, bool locked)
	{
		if (objects.Count + folders.Count != 0)
		{
			return EditVisibility((ProjectOutliner o) => o.SetLocked(objects, folders, locked), locked ? Loc.T("Lock") : Loc.T("Unlock"));
		}
		return false;
	}

	public void UnlockAll()
	{
		if (LockedIds.Count == 0 && !Outliner.Folders.Values.Any((OutlinerFolder f) => f.Locked))
		{
			Status = Loc.T("Nothing is locked.");
		}
		else if (EditVisibility((ProjectOutliner o) => o.Revealed(hidden: false, locked: true), Loc.T("Unlock everything")))
		{
			Status = Loc.T("Everything is unlocked.");
		}
	}

	public static bool RestrictsPlayer(ZoneSettings z)
	{
		if (z.Kind == ZoneKind.Rules)
		{
			if (!z.ForceWalk)
			{
				return z.Restrictions.Any((string r) => r != "GameplayRestriction.NoTimeSkip");
			}
			return true;
		}
		return false;
	}

	private bool GameZoneShown(ZoneSettings z)
	{
		if (z.Kind != ZoneKind.Security)
		{
			if (!RestrictsPlayer(z))
			{
				return ShowGameOtherZones;
			}
			return ShowGameRuleZones;
		}
		return ShowGameSecurityZones;
	}

	internal List<ZoneView> ZonesInRange(bool filtered = true)
	{
		List<ZoneView> list = new List<ZoneView>();
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		float range = ZoneRange;
		foreach (AuthoredElement projectZone in ProjectZones)
		{
			ZoneSettings zone = projectZone.Properties.Zone;
			if ((object)zone != null && IsShown(projectZone.Id))
			{
				PlacementTransform placementTransform = ((_previews != null && _previews.TryGetValue(projectZone.Id, out var value)) ? value : projectZone.Transform);
				if (Near(zone, placementTransform))
				{
					list.Add(new ZoneView(projectZone.Id, projectZone.Name, zone, placementTransform, Game: false));
				}
			}
		}
		foreach (SectorRender value3 in _sectorRender.Values)
		{
			MarkerEntry[] markers = value3.Markers;
			for (int i = 0; i < markers.Length; i++)
			{
				MarkerEntry markerEntry = markers[i];
				ZoneSettings zoneSettings = markerEntry.Properties?.Zone;
				if ((object)zoneSettings != null && (!filtered || GameZoneShown(zoneSettings) || _selectionSet.Contains(markerEntry.Id)) && (_isolated == null || _isolated.Contains(markerEntry.Id)))
				{
					PlacementTransform placementTransform2 = ((_previews != null && _previews.TryGetValue(markerEntry.Id, out var value2)) ? value2 : new PlacementTransform(Coordinates.ViewToGame(markerEntry.Position), (markerEntry.Rotation == default(Quaternion)) ? Quaternion.Identity : markerEntry.Rotation, (markerEntry.Scale == default(Vector3)) ? Vector3.One : markerEntry.Scale));
					if (Near(zoneSettings, placementTransform2))
					{
						list.Add(new ZoneView(markerEntry.Id, "", zoneSettings, placementTransform2, Game: true));
					}
				}
			}
		}
		return list;
		bool Near(ZoneSettings zoneSettings2, PlacementTransform t)
		{
			Vector3 vector = zoneSettings2.Size(t.Scale);
			float num = range + MathF.Max(vector.X, vector.Y) * 0.71f;
			return Vector3.DistanceSquared(Vector3.Transform(zoneSettings2.Centre, t.GameMatrix), eye) <= num * num;
		}
	}

	public string ZoneName(ZoneView view)
	{
		if (!view.Game)
		{
			return view.Name;
		}
		return Document.TryGetObject(view.Id)?.Name ?? "";
	}

	public string? AddZoneAt(Vector3 point, ZoneSettings? settings = null, Vector3? size = null, string? name = null)
	{
		ZoneSettings zoneSettings = settings ?? new ZoneSettings
		{
			Restrictions = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { "GameplayRestriction.NoCombat" })
		};
		string name2 = name ?? ((zoneSettings.Kind == ZoneKind.Security) ? Loc.T("Security area") : ((zoneSettings.Kind == ZoneKind.PoliceFree) ? Loc.T("Police-free area") : Loc.T("Zone")));
		AuthoredElement element = new AuthoredElement(AuthoredElement.NewId(), UniqueName(name2), new ElementProperties(ElementKind.Zone)
		{
			Zone = zoneSettings
		}, PlacementTransform.Identity with
		{
			Position = point,
			Scale = ((!zoneSettings.IsBox) ? Vector3.One : (size ?? DefaultZoneSize))
		});
		string id = null;
		if (Apply(() =>
		{
			id = Document.AddElement(element);
		}))
		{
			Select(id, recordHistory: false);
			ElementVersion++;
			Status = Loc.F("{0} added: size it with the Scale tool (4), then choose what it does in the Inspector.", element.Name);
		}
		return id;
	}

	public string? AddZoneAroundSelection(ZoneSettings? settings = null)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		foreach (ScenePlacement item in SelectedObjects())
		{
			if (!item.Deleted && (object)item.Mesh != null && _assets.TryGetValue(MeshKeyFor(item.Id, item.Mesh), out MeshAsset value))
			{
				Matrix4x4 viewMatrix = item.Transform.ViewMatrix;
				for (int i = 0; i < 8; i++)
				{
					Vector3 value2 = Coordinates.ViewToGame(Vector3.Transform(new Vector3(((i & 1) == 0) ? value.Bounds.Min.X : value.Bounds.Max.X, ((i & 2) == 0) ? value.Bounds.Min.Y : value.Bounds.Max.Y, ((i & 4) == 0) ? value.Bounds.Min.Z : value.Bounds.Max.Z), viewMatrix));
					vector = Vector3.Min(vector, value2);
					vector2 = Vector3.Max(vector2, value2);
				}
			}
		}
		if (!(vector2.X > vector.X))
		{
			Status = Loc.T("Select the walls or the floor of the place first: the zone takes their box.");
			return null;
		}
		Vector3 value3 = Vector3.Max(vector2 - vector + new Vector3(0.6f, 0.6f, 0.3f), new Vector3(0.2f));
		return AddZoneAt(new Vector3((vector.X + vector2.X) / 2f, (vector.Y + vector2.Y) / 2f, vector.Z - 0.15f), settings, value3);
	}

	public bool MakeSelectedZoneBox()
	{
		ScenePlacement selected = Selected;
		if ((object)selected != null)
		{
			ElementProperties elementProperties = selected.ElementProperties;
			if ((object)elementProperties != null)
			{
				ZoneSettings zone = elementProperties.Zone;
				if ((object)zone != null && !zone.IsBox)
				{
					var (zone2, value) = zone.AsBox(selected.Transform);
					return SetSelectedZone(zone2, value, Loc.T("Make the zone a box"));
				}
			}
		}
		return false;
	}

	public bool SetSelectedZone(ZoneSettings zone, PlacementTransform? transform, string undo)
	{
		ScenePlacement selected = Selected;
		if ((object)selected != null)
		{
			ElementProperties elementProperties = selected.ElementProperties;
			if ((object)elementProperties != null && elementProperties.Kind == ElementKind.Zone && selected.CanEdit && !selected.Deleted)
			{
				if (!transform.HasValue || (object)selected.Element == null)
				{
					if (!UpdateSelectedElement(elementProperties with
					{
						Zone = zone
					}, undo))
					{
						return false;
					}
					if (transform.HasValue)
					{
						AuthoredElement copy = Selected?.Element;
						if ((object)copy != null)
						{
							return Apply(() =>
							{
								Document.UpdateElement(copy with
								{
									Transform = transform.Value
								}, undo);
							});
						}
					}
					return true;
				}
				AuthoredElement element = selected.Element;
				ElementProperties validated;
				try
				{
					validated = (elementProperties with
					{
						Zone = zone
					}).Validated();
				}
				catch (InvalidDataException ex)
				{
					Error = ex.Message;
					return false;
				}
				if (!Apply(() =>
				{
					Document.UpdateElement(element with
					{
						Properties = validated,
						Transform = transform.Value
					}, undo);
				}))
				{
					return false;
				}
				ElementVersion++;
				return true;
			}
		}
		return false;
	}

	public static string DescribeZone(ZoneSettings z, Vector3 scale)
	{
		Vector3 vector = z.Size(scale);
		List<string> list = new List<string>();
		list.Add(Loc.F("{0:0.#} × {1:0.#} × {2:0.#} m", vector.X, vector.Y, vector.Z));
		List<string> list2 = list;
		switch (z.Kind)
		{
		case ZoneKind.Security:
			list2.Add(Loc.F("security area: {0}", Loc.T(SecurityName(z.Security))));
			if (z.AccessLevel > 0)
			{
				list2.Add(Loc.F("access {0}", ZoneSettings.AccessLevels[z.AccessLevel].Replace("ESL_", "")));
			}
			break;
		case ZoneKind.PoliceFree:
			list2.Add(Loc.T("no police"));
			break;
		default:
		{
			if (z.Restrictions.Length > 0)
			{
				list2.Add(string.Join(", ", z.Restrictions.Select(ShortRestriction)));
			}
			if (z.ForceWalk)
			{
				list2.Add(Loc.T("walking pace"));
			}
			if (z.Interior)
			{
				list2.Add(Loc.T("interior"));
			}
			ZoneVehicles vehicles = z.Vehicles;
			if ((object)vehicles != null)
			{
				list2.Add(vehicles.Dismount ? Loc.T("vehicles left outside") : Loc.F("vehicles at {0:0}", vehicles.SpeedLimit));
			}
			if (z.Police != ZonePolice.None)
			{
				list2.Add((z.Police == ZonePolice.Clear) ? Loc.T("police forgets") : Loc.T("police calms down"));
			}
			if (list2.Count == 1)
			{
				list2.Add(Loc.T("no rule"));
			}
			break;
		}
		}
		if (!z.Enabled)
		{
			list2.Add(Loc.T("switched off"));
		}
		return string.Join(" · ", list2);
	}

	public static string SecurityName(SecurityAreaKind kind)
	{
		return kind switch
		{
			SecurityAreaKind.Safe => "safe", 
			SecurityAreaKind.Restricted => "restricted", 
			SecurityAreaKind.Dangerous => "dangerous", 
			_ => "disabled", 
		};
	}

	public static string ShortRestriction(string id)
	{
		if (!id.StartsWith("GameplayRestriction.", StringComparison.Ordinal))
		{
			return id;
		}
		return id.Substring("GameplayRestriction.".Length);
	}

	private static ShapeMesh ZoneShape(ZoneSettings zone)
	{
		return ZoneShapes.GetValue(zone, (ZoneSettings z) =>
		{
			int length = z.Outline.Length;
			float baseZ = z.BaseZ;
			float z2 = baseZ + z.Height;
			Vector3[] array = new Vector3[length * 2];
			for (int i = 0; i < length; i++)
			{
				array[i] = new Vector3(z.Outline[i].X, z.Outline[i].Y, baseZ);
				array[length + i] = new Vector3(z.Outline[i].X, z.Outline[i].Y, z2);
			}
			List<int> list = new List<int>(length * 6);
			List<int> list2 = new List<int>(length * 12);
			for (int j = 0; j < length; j++)
			{
				int num = (j + 1) % length;
				list.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6]
				{
					j,
					num,
					length + j,
					length + num,
					j,
					length + j
				}));
				list2.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6]
				{
					j,
					num,
					length + num,
					j,
					length + num,
					length + j
				}));
			}
			foreach (var (num2, num3, num4) in Triangulate(z.Outline))
			{
				list2.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[3] { num2, num3, num4 }));
				list2.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[3]
				{
					length + num2,
					length + num3,
					length + num4
				}));
			}
			return new ShapeMesh(array, list2.ToArray(), list.ToArray());
		});
	}

	private static List<(int, int, int)> Triangulate(ImmutableArray<Vector3> outline)
	{
		List<(int, int, int)> list = new List<(int, int, int)>();
		List<int> list2 = Enumerable.Range(0, outline.Length).ToList();
		bool flag = ZoneSettings.Area(outline) > 0f;
		int num = outline.Length * outline.Length;
		while (list2.Count > 3 && num-- > 0)
		{
			bool flag2 = false;
			for (int i = 0; i < list2.Count; i++)
			{
				int num2 = list2[(i + list2.Count - 1) % list2.Count];
				int num3 = list2[i];
				int num4 = list2[(i + 1) % list2.Count];
				float num5 = Cross(num2, num3, num4);
				if (flag ? (num5 <= 0f) : (num5 >= 0f))
				{
					continue;
				}
				bool flag3 = false;
				foreach (int item in list2)
				{
					if (item == num2 || item == num3 || item == num4)
					{
						continue;
					}
					float num6 = Cross(num2, num3, item);
					float num7 = Cross(num3, num4, item);
					float num8 = Cross(num4, num2, item);
					bool num9;
					if (!flag)
					{
						if (!(num6 <= 0f) || !(num7 <= 0f))
						{
							continue;
						}
						num9 = num8 <= 0f;
					}
					else
					{
						if (!(num6 >= 0f) || !(num7 >= 0f))
						{
							continue;
						}
						num9 = num8 >= 0f;
					}
					if (num9)
					{
						flag3 = true;
						break;
					}
				}
				if (!flag3)
				{
					list.Add((num2, num3, num4));
					list2.RemoveAt(i);
					flag2 = true;
					break;
				}
			}
			if (!flag2)
			{
				break;
			}
		}
		for (int j = 1; j + 1 < list2.Count; j++)
		{
			list.Add((list2[0], list2[j], list2[j + 1]));
		}
		return list;
		float Cross(int a, int b, int c)
		{
			return (outline[b].X - outline[a].X) * (outline[c].Y - outline[a].Y) - (outline[b].Y - outline[a].Y) * (outline[c].X - outline[a].X);
		}
	}

	private void BuildZoneOverlay()
	{
		Vector3 eye = Coordinates.ViewToGame(Camera.Eye);
		if (!ZonesShown)
		{
			int count = _selection.Count;
			if ((count > 64 || count == 0) ? true : false)
			{
				return;
			}
			{
				foreach (ScenePlacement item in CachedSelection())
				{
					if (!item.Deleted)
					{
						ZoneSettings zoneSettings = item.ElementProperties?.Zone;
						if ((object)zoneSettings != null)
						{
							PlacementTransform placementTransform = ((_previews != null && _previews.TryGetValue(item.Id, out var value)) ? value : item.Transform);
							AddShape(_renderer.OverlayLines, _renderer.OverlayFills, ZoneShape(zoneSettings), placementTransform.GameMatrix, SelectedCollision, SelectedCollision, 0.228f, eye);
						}
					}
				}
				return;
			}
		}
		bool flag = FadeUnselected && Layer == EditLayer.Zone && _selectionSet.Count > 0;
		foreach (ZoneView item2 in ZonesInRange())
		{
			bool flag2 = _selectionSet.Contains(item2.Id);
			bool flag3 = Layer == EditLayer.Zone && _hoverShape == item2.Id && !flag2;
			Vector4 color = item2.Zone.Color;
			float num = (item2.Game ? 0.7f : 1f);
			Vector4 lineColor;
			if (flag2)
			{
				lineColor = SelectedCollision;
			}
			else
			{
				lineColor = (flag3 ? HoverOutline : Dimmed(color, (flag ? 0.35f : 0.95f) * num));
			}
			float num2;
			if (flag2)
			{
				num2 = 0.266f;
			}
			else if (flag3)
			{
				num2 = 0.22399999f;
			}
			else
			{
				num2 = (flag ? 0.05f : (0.2f * num));
			}
			AddShape(_renderer.OverlayLines, _renderer.OverlayFills, ZoneShape(item2.Zone), item2.Transform.GameMatrix, lineColor, flag2 ? SelectedCollision : color, item2.Zone.Enabled ? num2 : 0f, eye);
		}
	}

	private static float? Enter(ZoneSettings zone, Vector3 origin, Vector3 direction)
	{
		if (zone.Contains(origin))
		{
			return 0f;
		}
		float baseZ = zone.BaseZ;
		float num = baseZ + zone.Height;
		float num2 = float.PositiveInfinity;
		if (MathF.Abs(direction.Z) > 1E-09f)
		{
			float[] array = new float[2] { baseZ, num };
			for (int i = 0; i < array.Length; i++)
			{
				float num3 = (array[i] - origin.Z) / direction.Z;
				if (!(num3 <= 0f) && !(num3 >= num2))
				{
					Vector3 vector = origin + direction * num3;
					if (zone.Contains(new Vector3(vector.X, vector.Y, baseZ + zone.Height / 2f)))
					{
						num2 = num3;
					}
				}
			}
		}
		for (int j = 0; j < zone.Outline.Length; j++)
		{
			Vector3 vector2 = zone.Outline[j];
			Vector3 vector3 = zone.Outline[(j + 1) % zone.Outline.Length];
			float num4 = vector3.X - vector2.X;
			float num5 = vector3.Y - vector2.Y;
			float num6 = direction.X * num5 - direction.Y * num4;
			if (MathF.Abs(num6) < 1E-09f)
			{
				continue;
			}
			float num7 = ((vector2.X - origin.X) * num5 - (vector2.Y - origin.Y) * num4) / num6;
			if (num7 <= 0f || num7 >= num2)
			{
				continue;
			}
			float num8 = ((vector2.X - origin.X) * direction.Y - (vector2.Y - origin.Y) * direction.X) / num6;
			if (!(num8 < 0f) && !(num8 > 1f))
			{
				float num9 = origin.Z + direction.Z * num7;
				if (num9 >= baseZ && num9 <= num)
				{
					num2 = num7;
				}
			}
		}
		if (!float.IsFinite(num2))
		{
			return null;
		}
		return num2;
	}

	public string? PickZone(Vector2 pixel, Vector2 viewport)
	{
		CameraFrame? renderedWorldCamera = _renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Ray3 ray = ScenePicking.ViewRay(pixel, viewport, valueOrDefault.View, valueOrDefault.Projection);
			Vector3 vector = Coordinates.ViewToGame(ray.Origin + valueOrDefault.Origin);
			Vector3 normal = Vector3.Normalize(Coordinates.ViewToGame(ray.Direction));
			string text = null;
			string text2 = null;
			float num = float.PositiveInfinity;
			float num2 = float.PositiveInfinity;
			foreach (ZoneView item in ZonesInRange())
			{
				if (IsLocked(item.Id) || !Matrix4x4.Invert(item.Transform.GameMatrix, out var result))
				{
					continue;
				}
				Vector3 vector2 = Vector3.Transform(vector, result);
				Vector3 vector3 = Vector3.TransformNormal(normal, result);
				float? num3 = Enter(item.Zone, vector2, vector3);
				if (!num3.HasValue)
				{
					continue;
				}
				float valueOrDefault2 = num3.GetValueOrDefault();
				if (valueOrDefault2 > 0f)
				{
					float num4 = Vector3.Distance(Vector3.Transform(vector2 + vector3 * valueOrDefault2, item.Transform.GameMatrix), vector);
					if (num4 < num)
					{
						num = num4;
						text = item.Id;
					}
					continue;
				}
				Vector3 vector4 = item.Zone.Size(item.Transform.Scale);
				float num5 = vector4.X * vector4.Y * vector4.Z;
				if (num5 < num2)
				{
					num2 = num5;
					text2 = item.Id;
				}
			}
			return text ?? text2;
		}
		return null;
	}

	private List<string> ZonesInRectangle(Vector2 min, Vector2 max, CameraFrame frame, Vector2 viewport)
	{
		return (from z in ZonesInRange().Where((ZoneView z) =>
			{
				if (!IsLocked(z.Id))
				{
					Vector2? vector = ProjectView(Coordinates.GameToView(Vector3.Transform(z.Zone.Centre, z.Transform.GameMatrix)), frame, viewport);
					if (vector.HasValue)
					{
						Vector2 valueOrDefault = vector.GetValueOrDefault();
						if (valueOrDefault.X >= min.X && valueOrDefault.Y >= min.Y && valueOrDefault.X <= max.X)
						{
							return valueOrDefault.Y <= max.Y;
						}
					}
				}
				return false;
			})
			select z.Id).ToList();
	}

	private string? ZoneLabel(string id)
	{
		ScenePlacement scenePlacement = Document.TryGetObject(id);
		if ((object)scenePlacement != null)
		{
			ElementProperties elementProperties = scenePlacement.ElementProperties;
			if ((object)elementProperties != null)
			{
				ZoneSettings zone = elementProperties.Zone;
				if ((object)zone != null)
				{
					return scenePlacement.Name + (((object)scenePlacement.Element == null) ? (" · " + Loc.T("game")) : "") + "\n" + DescribeZone(zone, scenePlacement.Transform.Scale);
				}
			}
		}
		return null;
	}
}
