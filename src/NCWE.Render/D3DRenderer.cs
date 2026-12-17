// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Core.Puppets;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.DXGI;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.Mathematics;

namespace NCWE.Render;

public sealed class D3DRenderer : IDisposable
{
	private sealed record GpuPart(ID3D11Buffer Vertices, ID3D11Buffer Indices, uint Count, uint LodMask, int Index = 0, ID3D11Buffer? Uv = null, ID3D11ShaderResourceView? Surface = null) : IDisposable
	{
		public bool OneSided { get; init; }

		public byte ObjectType { get; init; }

		public void Dispose()
		{
			Vertices.Dispose();
			Indices.Dispose();
			Uv?.Dispose();
		}
	}

	private struct Constants
	{
		public Matrix4x4 Model;

		public Matrix4x4 ViewProjection;

		public Matrix4x4 Normal;

		public Vector4 Color;
	}

	private struct Lighting
	{
		public Matrix4x4 InverseViewProjection;

		public Vector4 EyeFog;

		public Vector4 Sun;

		public Vector4 Horizon;

		public Vector4 Zenith;

		public Vector4 Ground;

		public Vector4 LightInfo;
	}

	private struct LineVertex
	{
		public Vector3 Position;

		public Vector4 Color;
	}

	private sealed class PreparedDecal(RenderDecal source, Vector3 center, float radius, Matrix4x4 model, Matrix4x4 inverse, bool flipU)
	{
		public RenderDecal Source { get; } = source;

		public Vector3 Center { get; } = center;

		public float Radius { get; } = radius;

		public Matrix4x4 Model { get; } = model;

		public Matrix4x4 Inverse { get; } = inverse;

		public bool FlipU { get; } = flipU;
	}

	private sealed class PreparedDecals(PreparedDecal[] items, Vector3 center, float radius, float reach)
	{
		public PreparedDecal[] Items { get; } = items;

		public Vector3 Center { get; } = center;

		public float Radius { get; } = radius;

		public float Reach { get; } = reach;
	}

	private sealed class DecalEntry
	{
		public DecalMaterial? Material;

		public bool Loading = true;
	}

	private struct DecalGpu
	{
		public Vector4 M0;

		public Vector4 M1;

		public Vector4 M2;

		public Vector4 I0;

		public Vector4 I1;

		public Vector4 I2;

		public Vector4 Rect;

		public Vector4 Color;

		public Vector4 Params;

		public Vector4 Extra;
	}

	private struct TimestampDisjoint
	{
		public ulong Frequency;

		public int Disjoint;
	}

	private sealed class SurfaceEntry
	{
		public MeshSurface? Surface;

		public ID3D11Buffer?[] Uvs = Array.Empty<ID3D11Buffer>();

		public bool Ready;

		public bool Failed;

		public string? Problem;

		public long LastUsed;

		public readonly Dictionary<string, GpuMaterial?[]> Materials = new Dictionary<string, GpuMaterial[]>(StringComparer.Ordinal);

		public void Dispose()
		{
			ID3D11Buffer[] uvs = Uvs;
			for (int i = 0; i < uvs.Length; i++)
			{
				uvs[i]?.Dispose();
			}
			Uvs = Array.Empty<ID3D11Buffer>();
		}
	}

	private sealed class TextureEntry
	{
		public ID3D11ShaderResourceView? View;

		public long Bytes;

		public long LastUsed;

		public bool Loading;

		public bool Failed;
	}

	private sealed class GpuMaterial(SurfaceMaterial source)
	{
		public ID3D11Buffer? Constants;

		public ID3D11ShaderResourceView?[] Views = Array.Empty<ID3D11ShaderResourceView>();

		public uint Start = 4u;

		public long Arrival = -1L;

		public long Eviction = -1L;

		public int Missing = int.MaxValue;

		public TextureEntry[] Entries = Array.Empty<TextureEntry>();

		public long Touched = -1L;

		public SurfaceMaterial Source { get; } = source;
	}

	private struct MaterialFrame
	{
		public Vector4 TimeExposure;

		public Vector4 SunColor;
	}

	private enum DrawKind : byte
	{
		Flat,
		Baked,
		Material
	}

	private readonly record struct DrawItem(Batch Batch, GpuPart Part, DrawKind Kind, ID3D11Buffer? Uv, GpuMaterial? Material, ID3D11Buffer Color, ID3D11RasterizerState Raster, uint Stencil);

	private struct ParticleFrame
	{
		public Vector4 Right;

		public Vector4 Up;

		public Vector4 Forward;

		public Vector4 Info;
	}

	private struct ParticleMaterialGpu
	{
		public Vector4 A;

		public Vector4 B;

		public Vector4 C;

		public Vector4 D;

		public Vector4 E;

		public Vector4 F;

		public Vector4 G;

		public Vector4 H;

		public Vector4 I;

		public Vector4 J;

		public Vector4 K;

		public Vector4 L;

		public uint Mode;

		public uint Flags;

		public uint Drawer;

		public uint Pad;
	}

	private sealed class PreparedParticles
	{
		public ParticleMaterialGpu Constants;

		public ulong Texture0;

		public ulong Texture1;

		public ulong Texture2;

		public bool Blended;
	}

	private sealed class ParticleMesh
	{
		public ID3D11Buffer? Vertices;

		public ID3D11Buffer? Indices;

		public uint Count;

		public bool Loading = true;
	}

	public struct PreviewLight
	{
		public Vector3 Position;

		public float Radius;

		public Vector3 Color;

		public float Spot;

		public Vector3 Direction;

		public float CosOuter;

		public float CosInner;

		public Vector3 Padding;
	}

	private sealed record PuppetGpuPart(ID3D11Buffer Vertices, ID3D11Buffer Weights, ID3D11Buffer Indices, uint Count, Vector4 Color) : IDisposable
	{
		public void Dispose()
		{
			Vertices.Dispose();
			Weights.Dispose();
			Indices.Dispose();
		}
	}

	private sealed class PuppetGpuModel : IDisposable
	{
		public long Bytes;

		public List<PuppetGpuPart> Parts { get; } = new List<PuppetGpuPart>();

		public void Dispose()
		{
			foreach (PuppetGpuPart part in Parts)
			{
				part.Dispose();
			}
			Parts.Clear();
		}
	}

	private sealed class Upload(ulong hash, MeshAsset asset)
	{
		public long Bytes;

		public volatile bool Cancelled;

		public Exception? Error;

		public ulong Hash { get; } = hash;

		public MeshAsset Asset { get; } = asset;

		public List<GpuPart> Parts { get; } = new List<GpuPart>();
	}

	private sealed class PreparedPlacement(RenderPlacement source, InstanceBounds bounds, Matrix4x4 normal, int appearance = -1)
	{
		public uint? Lod;

		public uint DrawLod;

		public bool Detailed;

		public float Distance;

		public int Slot;

		public Batch? Batch;

		public uint BatchLod;

		public int BatchMode = -1;

		public RenderPlacement Source { get; } = source;

		public int Appearance { get; } = appearance;

		public InstanceBounds Bounds { get; } = bounds;

		public Matrix4x4 Normal { get; } = normal;

		public bool Mirrored { get; } = source.Transform.GetDeterminant() < 0f;
	}

	private struct InstanceGpu
	{
		public Vector4 Row0;

		public Vector4 Row1;

		public Vector4 Row2;

		public Vector4 Translation;

		public Vector4 N0;

		public Vector4 N1;

		public Vector4 N2;

		public Vector4 Color;
	}

	private sealed class Batch
	{
		public int[] Slots = new int[64];

		public int Count;

		public int Start;

		public GpuPart[] Parts = Array.Empty<GpuPart>();

		public long PartsVersion = -1L;

		public Vector4[]? Colors;

		public ID3D11Buffer?[]? ColorBuffers;

		public bool Detailed;

		public bool Mirrored;

		public bool Ground;

		public string? Appearance;

		public float Distance;

		public ulong Mesh;

		public void Add(int slot)
		{
			if (Count == Slots.Length)
			{
				Array.Resize(ref Slots, Slots.Length * 2);
			}
			Slots[Count++] = slot;
		}
	}

	private sealed class PreparedGroup(D3DRenderer owner, RenderGroup source, PreparedPlacement[] items, ulong mesh)
	{
		public int Generation;

		public int SlotStart = -1;

		public bool Visible;

		public bool Released;

		public PreparedSet? Set;

		public D3DRenderer Owner { get; } = owner;

		public RenderGroup Source { get; } = source;

		public PreparedPlacement[] Items { get; } = items;

		public ulong Mesh { get; } = mesh;

		public InstanceBounds Bounds { get; } = Union(items);

		private static InstanceBounds Union(PreparedPlacement[] items)
		{
			if (items.Length == 0)
			{
				return default;
			}
			Vector3 vector = new Vector3(float.PositiveInfinity);
			Vector3 vector2 = new Vector3(float.NegativeInfinity);
			foreach (PreparedPlacement preparedPlacement in items)
			{
				vector = Vector3.Min(vector, preparedPlacement.Bounds.Center - preparedPlacement.Bounds.Extents);
				vector2 = Vector3.Max(vector2, preparedPlacement.Bounds.Center + preparedPlacement.Bounds.Extents);
			}
			return new InstanceBounds((vector + vector2) * 0.5f, (vector2 - vector) * 0.5f);
		}
	}

	private sealed class PreparedSet(D3DRenderer owner, RenderGroupSet source)
	{
		public PreparedGroup[] Groups = Array.Empty<PreparedGroup>();

		public int Instances;

		public int Generation;

		public bool Released;

		public D3DRenderer Owner { get; } = owner;

		public RenderGroupSet Source { get; } = source;
	}

	private readonly record struct VisibleEntry(PreparedPlacement Instance, Batch? Batch, int Slot, uint Lod, bool Detailed, float Distance);

	private sealed class InstanceCount(int count) : IReadOnlyList<PreparedPlacement>, IEnumerable<PreparedPlacement>, IEnumerable, IReadOnlyCollection<PreparedPlacement>
	{
		public PreparedPlacement this[int index]
		{
			get
			{
				throw new NotSupportedException();
			}
		}

		public int Count { get; } = count;

		public IEnumerator<PreparedPlacement> GetEnumerator()
		{
			yield break;
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}
	}

	private readonly record struct CullContext(ViewFrustum Frustum, CameraFrame Frame, Vector3 Eye, int Height, bool Culling, bool AutomaticLod, bool DistantProxies, float DetailRange2, int Mode, float Far2, bool EditProxies);

	private struct InstanceFrame
	{
		public Matrix4x4 ViewProjection;

		public Vector4 Eye;

		public Vector4 Origin;
	}

	private enum Pipe
	{
		Flat,
		Baked,
		Material
	}

	private readonly IDXGIAdapter3? _adapter3;

	private readonly IDXGIFactory2 _factory;

	private readonly IDXGISwapChain1 _swap;

	private ID3D11Texture2D? _back;

	private ID3D11RenderTargetView? _backView;

	private ID3D11Texture2D? _scene;

	private ID3D11Texture2D? _depth;

	private ID3D11Texture2D? _multisampled;

	private ID3D11RenderTargetView? _sceneView;

	private ID3D11DepthStencilView? _depthView;

	private ID3D11DepthStencilView? _depthRead;

	private ID3D11ShaderResourceView? _depthSource;

	private ID3D11ShaderResourceView? _stencilSource;

	private const uint GroundStencil = 1u;

	private readonly ID3D11VertexShader _vs;

	private readonly ID3D11VertexShader _skyVs;

	private readonly ID3D11PixelShader _ps;

	private readonly ID3D11PixelShader _skyPs;

	private readonly ID3D11InputLayout _layout;

	private readonly ID3D11Buffer _constants;

	private readonly ID3D11Buffer _lighting;

	private readonly ID3D11RasterizerState _rasterizer;

	private readonly ID3D11RasterizerState _wireframe;

	private readonly ID3D11RasterizerState _cullBack;

	private readonly ID3D11RasterizerState _cullMirrored;

	private const bool FrontCounterClockwise = false;

	private readonly ID3D11DepthStencilState _depthState;

	private readonly ID3D11DepthStencilState _skyDepth;

	private readonly List<GpuPart> _parts = new List<GpuPart>();

	public Matrix4x4 Model = Matrix4x4.Identity;

	private Vector4[]? _singleColors;

	internal const string ClipFarFunction = "float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}";

	private const string ShadeFunction = "cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}";

	private const string PixelStage = "cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}struct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 PS(Output v, bool front:SV_IsFrontFace):SV_TARGET { return Shade(v.color.rgb, v.normal, v.world, front); }";

	private const string Shader = "cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}struct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 PS(Output v, bool front:SV_IsFrontFace):SV_TARGET { return Shade(v.color.rgb, v.normal, v.world, front); }Output VS(Input v) { Output o; float4 world=mul(float4(v.position,1),Model); o.position=mul(world,VP); o.normal=mul(float4(v.normal,0),Normal).xyz; o.color=Color; o.world=world.xyz; return o; }";

	private const string SkyShader = "cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; };\nstruct Sky { float4 position:SV_POSITION; float2 ndc:TEXCOORD0; };\nSky VS(uint id:SV_VertexID) { Sky o; float2 p=float2((id<<1)&2,id&2); o.ndc=p*float2(2,-2)+float2(-1,1); o.position=float4(o.ndc,0,1); return o; }\nfloat4 PS(Sky s):SV_TARGET {\n  float4 a=mul(float4(s.ndc,.5,1),InverseVP); float3 dir=normalize(a.xyz/a.w-EyeFog.xyz);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return float4(sky+sun*float3(1,.92,.78),1);\n}";

	private ID3D11VertexShader? _lineVs;

	private ID3D11PixelShader? _linePs;

	private ID3D11InputLayout? _lineLayout;

	private ID3D11Buffer? _lineBuffer;

	private ID3D11DepthStencilState? _lineDepth;

	private ID3D11DepthStencilState? _lineNoDepth;

	private ID3D11RasterizerState? _lineRasterizer;

	private ID3D11BlendState? _lineBlend;

	private ID3D11Buffer? _dimBuffer;

	private ID3D11Buffer? _dimFrame;

	private int _lineCapacity;

	private LineVertex[] _lineScratch = Array.Empty<LineVertex>();

	private readonly List<DebugLine>?[] _staticXray = new List<DebugLine>[5];

	private readonly long[] _staticVersion = new long[5];

	private readonly long[] _uploadedVersion = new long[5];

	private readonly bool[] _staticDimmed = new bool[5] { true, true, true, true, true };

	private int _xrayFaintCount;

	private ID3D11Buffer? _xrayBuffer;

	private int _xrayCapacity;

	private int _xrayCount;

	private Vector3 _xrayAnchor;

	private ID3D11Buffer? _xrayFrame;

	private const string LineShader = "cbuffer Frame : register(b0) { row_major float4x4 VP; };\nstruct Input { float3 position:POSITION; float4 color:COLOR; };\nstruct Output { float4 position:SV_POSITION; float4 color:COLOR; };\nOutput VS(Input v) { Output o; o.position=mul(float4(v.position,1),VP); o.color=v.color; return o; }\nfloat4 PS(Output v):SV_TARGET { return v.color; }";

	private PreparedDecals[] _decalGroups = Array.Empty<PreparedDecals>();

	private readonly Dictionary<ulong, DecalEntry> _decalEntries = new Dictionary<ulong, DecalEntry>();

	private readonly ConcurrentQueue<(ulong Hash, DecalMaterial? Material)> _decalArrivals = new ConcurrentQueue<(ulong, DecalMaterial)>();

	private int _decalLoads;

	private const int MaxDecalLoads = 8;

	private const int DecalStride = 160;

	private readonly List<(PreparedDecal Decal, DecalMaterial Material, float Fade)> _decalVisible = new List<(PreparedDecal, DecalMaterial, float)>();

	private readonly List<(DecalMaterial Material, int Start, int Count)> _decalRuns = new List<(DecalMaterial, int, int)>();

	private DecalGpu[] _decalScratch = new DecalGpu[256];

	private ID3D11Buffer? _decalInstances;

	private int _decalCapacity;

	private ID3D11VertexShader _decalVs;

	private ID3D11PixelShader _decalBoxPs;

	private ID3D11InputLayout _decalLayout;

	private ID3D11RasterizerState _decalBoxRasterizer;

	private ID3D11DepthStencilState _decalBoxDepth;

	private ID3D11SamplerState _decalSampler;

	private readonly ID3D11ShaderResourceView?[] _decalViews = new ID3D11ShaderResourceView[4];

	private const string DecalShader = "\n#ifdef DECAL_MSAA\nTexture2DMS<float> SceneDepth : register(t12);\nTexture2DMS<uint2> SceneStencil : register(t13);\n#else\nTexture2D<float> SceneDepth : register(t12);\nTexture2D<uint2> SceneStencil : register(t13);\n#endif\nSamplerState ClampS : register(s1);\n// m: box to camera-relative world (rows, translation in w); i: world to box (columns, offset in w).\n// rect: the picture's part (uv scale, offset); for ground paint: repeats per metre of the material\n// and of its wear, the wear's softness. color: linear tint, opacity. params: flags, tiling,\n// mask black and white points. extra: emissive intensity, debug view, objects painted, least facing.\nstruct DIn { float4 m0:DEC0; float4 m1:DEC1; float4 m2:DEC2; float4 i0:DEC3; float4 i1:DEC4; float4 i2:DEC5; float4 rect:DEC6; float4 color:DEC7; float4 params:DEC8; float4 extra:DEC9; uint vertex:SV_VertexID; };\nstruct DOut { float4 position:SV_POSITION; nointerpolation float4 i0:TEXCOORD0; nointerpolation float4 i1:TEXCOORD1; nointerpolation float4 i2:TEXCOORD2;\n  nointerpolation float4 rect:TEXCOORD3; nointerpolation float4 color:TEXCOORD4; nointerpolation float4 params:TEXCOORD5; nointerpolation float4 extra:TEXCOORD6; };\n// The unit cube, faces counter-clockwise seen from outside.\nstatic const uint DecalIndex[36] = { 1,3,7, 1,7,5, 0,6,2, 0,4,6, 2,7,3, 2,6,7, 0,1,5, 0,5,4, 4,5,7, 4,7,6, 0,3,1, 0,2,3 };\nDOut DecalVS(DIn v) {\n  uint c = DecalIndex[v.vertex];\n  float3 l = float3(c & 1, (c >> 1) & 1, (c >> 2) & 1) - .5;\n  float3 world = l.x*v.m0.xyz + l.y*v.m1.xyz + l.z*v.m2.xyz + float3(v.m0.w, v.m1.w, v.m2.w);\n  // Ground is drawn pushed away along the view ray (the instance shader): the box's faces go\n  // as far, on the same pixels, or a thin box seen from above would end in front of its ground.\n  float3 away = world - Eye.xyz; float distance = max(length(away), 1e-3); world += away/distance*(.35 + distance*.004);\n  DOut o; o.position = mul(float4(world, 1), VP);\n  o.i0 = v.i0; o.i1 = v.i1; o.i2 = v.i2; o.rect = v.rect; o.color = v.color; o.params = v.params; o.extra = v.extra;\n  return o;\n}\n// Gradients across a depth edge are meaningless: capped, so the edge samples a coarse mip, not noise.\nvoid CapGradients(inout float2 dx, inout float2 dy, float limit) {\n  float g = max(dot(dx, dx), dot(dy, dy));\n  if (g > limit*limit) { float s = limit*rsqrt(g); dx *= s; dy *= s; }\n}\nfloat4 DecalBoxPS(DOut v\n#ifdef DECAL_MSAA\n  , uint sampleIndex : SV_SampleIndex\n#endif\n) : SV_TARGET {\n  int2 pixel = int2(v.position.xy);\n#ifdef DECAL_MSAA\n  float depth = SceneDepth.Load(pixel, sampleIndex); uint mark = SceneStencil.Load(pixel, sampleIndex).g;\n#else\n  float depth = SceneDepth.Load(int3(pixel, 0)); uint mark = SceneStencil.Load(int3(pixel, 0)).g;\n#endif\n  // Nothing was drawn there (the sky).\n  if (depth <= 0) discard;\n  // The surface under the pixel, camera-relative (Eye.w, Origin.w: one over the view's size).\n  float2 ndc = v.position.xy*float2(Eye.w, Origin.w)*float2(2, -2) + float2(-1, 1);\n  float4 h = mul(float4(ndc, depth, 1), InverseVP);\n  float3 p = h.xyz/h.w;\n  // Ground (stencil 1) was drawn pushed away along the view ray (.35 m plus 0.4 % of its\n  // distance, see the instance shader): back to where its surface is.\n  bool ground = (mark & 1) != 0; uint kind = mark >> 1;\n  if (ground) { float3 d = p - Eye.xyz; float pushed = max(length(d), 1e-3); p = Eye.xyz + d/pushed*max((pushed - .35)/1.004, 0); }\n  float3 l = float3(dot(p, v.i0.xyz) + v.i0.w, dot(p, v.i1.xyz) + v.i1.w, dot(p, v.i2.xyz) + v.i2.w);\n  float3 dpx = ddx(p), dpy = ddy(p);\n  if (v.extra.y > 2.5) return ground ? float4(0, .5*saturate(1 - abs(l.z)), .5*saturate(abs(l.z) - 1), .5) : float4(.5, 0, .5*saturate(abs(l.z)), .5);\n  if (any(abs(l) > .5)) discard;\n  if (v.extra.y > 1.5) return ground ? float4(0, .5, 0, .5) : float4(.5, 0, .5, .5);\n  if (v.extra.y > .5) return float4(.5, 0, .5, .5);\n  uint flags = (uint)v.params.x;\n  // The objects it paints: the static ones (not what the game moves: characters 12-15 and 21,\n  // skinned 20, vehicles 24, weapons 25, enemies 27 and up), one type only, all, or the moved ones.\n  bool moved = (kind >= 12 && kind <= 15) || kind == 20 || kind == 21 || kind == 24 || kind == 25 || kind >= 27;\n  if (v.extra.z > .5 ? kind != (uint)(v.extra.z - .5) : v.extra.z > -.5 ? moved : v.extra.z < -1.5 && !moved) discard;\n  // The surface's own normal, from its neighbours on screen, facing the camera.\n  float3 n = normalize(cross(dpy, dpx));\n  if (dot(n, EyeFog.xyz - p) < 0) n = -n;\n  float a = v.color.a;\n  // The picture is seen from the box's +Z: a surface turned away from it (the other face of\n  // the wall) or, past the node's threshold, too much along the projection is left bare.\n  float turned = dot(n, normalize(v.i2.xyz));\n  if (v.extra.w > -1) a *= smoothstep(v.extra.w - .04, v.extra.w + .04, turned);\n  // A face along the projection would smear the picture into streaks: left bare.\n  float facing = abs(turned);\n  if (!(flags & 32)) a *= smoothstep(.12, .3, facing);\n  // The picture: u along the box's x, v along its y (game textures are stored bottom row first).\n  float2 base = float2(l.x + .5, l.y + .5);\n  float2 uv = base*v.rect.xy + v.rect.zw;\n  float2 dx = ddx(uv), dy = ddy(uv); CapGradients(dx, dy, .04);\n  float2 mdx = ddx(base), mdy = ddy(base); CapGradients(mdx, mdy, .04);\n  // A ground material (terrain decals), shaped by the mask below: laid like the ground's own,\n  // by where the point is in the world (the origin's part kept apart, for precision).\n  float2 flat = float2(p.x, p.z);\n  float2 tuv = flat*v.rect.x + frac(Origin.xz*v.rect.x); float2 tdx = ddx(flat)*v.rect.x, tdy = ddy(flat)*v.rect.x; CapGradients(tdx, tdy, .5);\n  float4 tex;\n  if (flags & 8) { tex = BaseTex.SampleGrad(S, tuv, tdx, tdy); tex.a = 1; tex.rgb *= 2; }\n  else tex = BaseTex.SampleGrad(ClampS, uv, dx, dy);\n  float3 albedo = tex.rgb;\n  if (flags & 4) albedo = RoughTex.SampleLevel(ClampS, float2(tex.r, .5), 0).rgb;\n  if (flags & 1) { a *= tex.r; albedo = 1; } else a *= tex.a;\n  float shape = 1;\n  if (flags & 2) {\n    float m = NormalTex.SampleGrad(ClampS, base, mdx, mdy).r;\n    shape = saturate((m - v.params.z)/max(v.params.w - v.params.z, 1e-3));\n  }\n  // Worn paint: where the mask is weak, only the heights of the wear texture keep it.\n  if (flags & 64) {\n    float2 wdx = ddx(flat)*v.rect.y, wdy = ddy(flat)*v.rect.y; CapGradients(wdx, wdy, .5);\n    float height = MetalTex.SampleGrad(S, flat*v.rect.y + frac(Origin.xz*v.rect.y), wdx, wdy).a;\n    shape = saturate((height - (1 - shape))/v.rect.z);\n  }\n  a *= shape;\n  if (a < .004) discard;\n  albedo *= v.color.rgb;\n  float3 c = Light(albedo, n, .8, 0, p);\n  if (v.extra.x > 0) c += albedo*v.extra.x*(LightInfo.y > .5 ? 1.6 : 1);\n  if (flags & 16) c = lerp(c, Lin(float3(1, .78, .18))*1.4, .4);\n  return float4(Display(Fog(c, p))*a, a);\n}";

	private readonly List<DebugTriangle>?[] _fills = new List<DebugTriangle>[5];

	private readonly long[] _fillVersions = new long[5];

	private readonly long[] _fillUploaded = new long[5];

	private ID3D11Buffer? _fillBuffer;

	private ID3D11Buffer? _fillFrame;

	private ID3D11Buffer? _overlayFillBuffer;

	private int _fillCapacity;

	private int _fillCount;

	private int _overlayFillCapacity;

	private Vector3 _fillAnchor;

	private ID3D11BlendState? _fillBlend;

	private ID3D11RasterizerState? _fillRasterizer;

	private LineVertex[] _overlayFillScratch = Array.Empty<LineVertex>();

	private const int GpuQueryFrames = 6;

	private readonly ID3D11Query?[] _gpuDisjoint = new ID3D11Query[6];

	private readonly ID3D11Query?[] _gpuStart = new ID3D11Query[6];

	private readonly ID3D11Query?[] _gpuScene = new ID3D11Query[6];

	private readonly ID3D11Query?[] _gpuEnd = new ID3D11Query[6];

	private readonly bool[] _gpuIssued = new bool[6];

	private int _gpuSlot;

	private bool _gpuOpen;

	private readonly List<(Batch Batch, GpuPart Part, ID3D11Buffer Uv, GpuMaterial Material)> _gradientDraws = new List<(Batch, GpuPart, ID3D11Buffer, GpuMaterial)>();

	private ID3D11PixelShader _gradientPs;

	private ID3D11BlendState _gradientBlend;

	private const string LightGradientShader = "\nfloat4 LightGradientPS(MOut v) : SV_TARGET {\n  float3 bottom = Layers[0].color.rgb, top = Layers[0].tile.rgb;\n  float blended = Layers[0].color.a, byShape = Layers[0].tile.a;\n  float multiplier = Layers[0].rough.x, nearRate = Layers[0].rough.y, facingRate = Layers[0].rough.z, fullFrom = Layers[0].rough.w;\n  float ground = Layers[0].metal.x, span = Layers[0].metal.y, direction = Layers[0].metal.z, roundAt = Layers[0].metal.w;\n  float roundScale = Layers[1].color.x;\n  float2 uv = v.uv; float back = 1 - uv.y;\n  // Its round shape, widest at roundAt along the plane.\n  float rx = (uv.x - .5)*2*roundScale;\n  float ry = roundScale*(1 - min(uv.y/max(roundAt, 1e-5), back/max(1 - roundAt, 1e-5)));\n  float shape = saturate(1 - sqrt(rx*rx + ry*ry));\n  // Bottom to top color: by the height above the ground position (the game's Z is this space's\n  // Y), or by the shape.\n  float height = max(0, v.world.y + Origin.y - ground)/max(span, 1e-5);\n  float3 color = lerp(bottom, top, saturate(lerp(height, shape, byShape)))*multiplier;\n  // How far behind the plane the scene is, along the view: the light dies out with it (faster\n  // when the plane faces the camera), so that nothing shows on the sky.\n  int2 pixel = int2(v.position.xy);\n#ifdef PARTICLE_MSAA\n  float depth = ParticleDepth.Load(pixel, 0);\n#else\n  float depth = ParticleDepth.Load(int3(pixel, 0));\n#endif\n  float behind = 1e5;\n  if (depth > 0) {\n    float2 ndc = v.position.xy*float2(Eye.w, Origin.w)*float2(2, -2) + float2(-1, 1);\n    float4 h = mul(float4(ndc, depth, 1), InverseVP);\n    behind = max(0, dot(h.xyz/h.w - v.world, CamForward.xyz));\n  }\n  float facing = saturate(dot(-normalize(v.normal), CamForward.xyz));\n  float reach = 1 - saturate(behind*lerp(nearRate, facingRate, facing));\n  float distance = length(v.world - Eye.xyz);\n  float mask = saturate(min(uv.y/max(direction, 1e-5), back/max(1 - direction, 1e-5))*shape*min(1, distance/max(fullFrom, 1e-3))*reach);\n  // The editor's distance haze dims it as it dims what it lights.\n  if (EyeFog.w > 0) mask *= exp(-distance*EyeFog.w);\n  // Selected: the plane itself shows, as a faint sheet of the selection's color.\n  if (v.color.w > 1.5) return float4(Display(color*ParticleInfo.z)*mask + pow(saturate(v.color.rgb), 1/2.2)*.2, saturate(blended*mask + .2));\n  clip(mask - .0005);\n  return float4(Display(color*ParticleInfo.z)*mask, saturate(blended*mask));\n}";

	private ID3D11Buffer? _ballVertices;

	private ID3D11Buffer? _ballIndices;

	private ID3D11Buffer? _ballUv;

	private ID3D11Buffer? _ballInstance;

	private ID3D11Buffer? _ballSlot;

	private ID3D11ShaderResourceView? _ballInstanceView;

	private uint _ballIndexCount;

	private float _sunYaw;

	private const int MaxLayers = 20;

	private const int MaxSurfaceLoads = 6;

	private const int MaxTextureLoads = 10;

	private readonly Dictionary<ulong, SurfaceEntry> _surfaceEntries = new Dictionary<ulong, SurfaceEntry>();

	private readonly ConcurrentQueue<(ulong Hash, MeshSurface? Surface, ID3D11Buffer?[] Uvs)> _surfaceArrivals = new ConcurrentQueue<(ulong, MeshSurface, ID3D11Buffer[])>();

	private readonly Dictionary<ulong, float> _surfaceWanted = new Dictionary<ulong, float>();

	private readonly Dictionary<ulong, ulong> _surfaceAliases = new Dictionary<ulong, ulong>();

	private readonly Dictionary<ulong, int[]> _worldVertexCounts = new Dictionary<ulong, int[]>();

	private int _surfaceLoads;

	private CancellationTokenSource _materialCancel = new CancellationTokenSource();

	private readonly Dictionary<(ulong Hash, bool Mask), TextureEntry> _textures = new Dictionary<(ulong, bool), TextureEntry>();

	private readonly ConcurrentQueue<((ulong, bool) Key, ID3D11ShaderResourceView? View, long Bytes)> _textureArrivals = new ConcurrentQueue<((ulong, bool), ID3D11ShaderResourceView, long)>();

	private readonly Queue<(ulong, bool)> _textureQueue = new Queue<(ulong, bool)>();

	private readonly HashSet<ulong> _wholeTextures = new HashSet<ulong>();

	private const int WholeTextureLimit = 4096;

	private int _textureLoads;

	private long _textureBytes;

	private long _arrivalGeneration;

	private long _evictionGeneration;

	private readonly Dictionary<string, GpuMaterial> _gpuMaterials = new Dictionary<string, GpuMaterial>(StringComparer.Ordinal);

	private readonly float[] _materialScratch = new float[432];

	private ID3D11VertexShader _materialVs;

	private ID3D11PixelShader _standardPs;

	private ID3D11PixelShader _multilayerPs;

	private ID3D11PixelShader _glassPs;

	private ID3D11PixelShader _waterPs;

	private ID3D11PixelShader _decalPs;

	private ID3D11PixelShader _windowPs;

	private ID3D11PixelShader _flatLitPs;

	private ID3D11PixelShader _surfaceLitPs;

	private ID3D11SamplerState _materialSampler;

	private ID3D11BlendState _premultiplied;

	private ID3D11DepthStencilState _transparentDepth;

	private ID3D11RasterizerState _decalRasterizer;

	private ID3D11RasterizerState _decalCullBack;

	private ID3D11RasterizerState _decalCullMirrored;

	private ID3D11Buffer _materialFrame;

	private readonly long _startTicks = Stopwatch.GetTimestamp();

	private readonly Queue<(long Frame, long Ticks)> _frameClock = new Queue<(long, long)>();

	private long _nextEviction;

	private GpuMaterial? _boundMaterial;

	private bool _bindOnce;

	private readonly List<TextureEntry> _entryScratch = new List<TextureEntry>();

	private const string MaterialShader = "cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Layer { float4 color; float4 tile; float4 rough; float4 metal; uint4 flags; };\n// Aux: multilayered, the global normal's UV scale and bias; others, the screen (atlas columns,\n// rows, frames per second, picture read top-down).\ncbuffer Material : register(b3) { float4 BaseScale; float4 UvXform; float4 RoughMetal; float4 Misc; float4 EmissiveColor; float4 Tint; uint4 Flags; float4 Aux; Layer Layers[20]; };\ncbuffer MaterialFrame : register(b4) { float4 TimeExposure; float4 SunColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nTexture2D Baked : register(t1);\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);\nTexture2D BaseTex : register(t4);\nTexture2D NormalTex : register(t5);\nTexture2D RoughTex : register(t6);\nTexture2D MetalTex : register(t7);\nTexture2D EmissiveTex : register(t8);\nTexture2D DetailColorTex : register(t9);\nTexture2D DetailNormalTex : register(t10);\nTexture2D DetailRoughTex : register(t11);\nTexture2DArray<float> MaskArray : register(t4);\nTexture2D GlobalNormalTex : register(t5);\nTexture2D TerrainTint : register(t6);\nTexture2D LayerColor[20] : register(t8);\nTexture2D LayerNormal[20] : register(t28);\nTexture2D LayerRough[20] : register(t48);\nTexture2D LayerMetal[20] : register(t68);\nSamplerState S : register(s0);\n\nstruct VSIn { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };\nstruct MOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nMOut VS(VSIn v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  MOut o; o.position=mul(float4(world,1),VP); o.world=world; o.uv=v.uv;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // Linear color: selection (w=2) / the part's flat color / the instance tint (display encoded).\n  o.color = i.color.w > 1.5 ? float4(pow(saturate(i.color.rgb),2.2),2) : PartColor.w > 0 ? float4(saturate(PartColor.rgb),1) : float4(pow(saturate(i.color.rgb),2.2),1);\n  return o;\n}\n\nstatic const float PI = 3.14159265;\nfloat3 Lin(float3 c) { return pow(saturate(c), 2.2); }\n// 0 while lighting the terrain: its sky reflection leaves the sun's disk out (a rough ground\n// mirrored it as white spots; its sun highlight is the GGX term's).\nstatic float SunDisk = 1;\nfloat3 SkyLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Lin(Horizon.rgb), Lin(Zenith.rgb), pow(saturate(up), .55)) : lerp(Lin(Horizon.rgb), Lin(Ground.rgb)*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  if (LightInfo.y < .5) sky += (pow(s, 600)*30*SunDisk + pow(s, 12)*.15) * float3(1,.92,.8);\n  return sky;\n}\nfloat D_GGX(float NoH, float a) { float a2=a*a; float d=NoH*NoH*(a2-1)+1; return a2/(PI*d*d+1e-7); }\nfloat V_Smith(float NoV, float NoL, float a) { float k=a*.5; return .25/((NoV*(1-k)+k)*(NoL*(1-k)+k)+1e-5); }\nfloat3 F_Schlick(float3 f0, float c) { return f0 + (1-f0)*pow(1-c, 5); }\nfloat3 EnvBRDF(float3 f0, float rough, float NoV) {\n  const float4 c0 = float4(-1, -.0275, -.572, .022); const float4 c1 = float4(1, .0425, 1.04, -.04);\n  float4 r = rough*c0 + c1; float a004 = min(r.x*r.x, exp2(-9.28*NoV))*r.x + r.y;\n  float2 ab = float2(-1.04, 1.04)*a004 + r.zw; return f0*ab.x + ab.y;\n}float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// The linear colour that Display() turns into the sky as SkyShader draws it in a direction\n// (the tone curve run backwards): what a surface nearing the draw distance goes to, so that\n// nothing shows where it stops.\nfloat3 BackdropLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Horizon.rgb, Zenith.rgb, pow(saturate(up), .55)) : lerp(Horizon.rgb, Ground.rgb*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  sky += (pow(s, 180)*.9 + pow(s, 12)*.12)*float3(1,.92,.78);\n  float3 y = pow(clamp(sky, 0, .995), 2.2);\n  float3 p = .59*y - .03, q = 2.43*y - 2.51;\n  return (-p - sqrt(max(p*p - .56*q*y, 0)))/(2*q)/TimeExposure.y;\n}\n// Every pixel stage ends here: the draw distance cuts first, then the distance fog; a\n// surface nearing the draw distance goes to the backdrop's colour whatever the fog.\nfloat3 Fog(float3 c, float3 world) {\n  ClipFar(world);\n  float3 view = world - EyeFog.xyz; float d = length(view);\n  float gone = ClipGone(d);\n  if (EyeFog.w <= 0 && gone <= 0) return c;\n  float3 dir = view/max(d,1e-3);\n  if (EyeFog.w > 0) c = lerp(c, SkyLinear(dir), saturate(1-exp(-d*EyeFog.w)));\n  return gone > 0 ? lerp(c, BackdropLinear(dir), gone) : c;\n}\n// Sun and sky by day; by night, a faint sky and the placed and game lights.\nfloat3 Light(float3 albedo, float3 n, float rough, float metal, float3 world) {\n  float3 V = normalize(EyeFog.xyz - world); float NoV = saturate(dot(n,V)) + 1e-4;\n  float3 diffuse = albedo*(1-metal); float3 f0 = lerp(.04, albedo, metal);\n  float a = max(rough*rough, .003);\n  float3 R = reflect(-V, n);\n  float3 c = 0;\n  if (LightInfo.y > .5) {\n    c = diffuse*float3(.02,.024,.035) + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*.5;\n    // The nearest 160 lights (sorted by the host), with a light Blinn-Phong highlight:\n    // every textured pixel runs this loop.\n    uint count=min((uint)LightInfo.x, 160u);\n    float power = clamp(2/(a*a) - 2, 1, 2048), norm = (power + 8)/(8*PI);\n    for (uint i=0;i<count;i++) {\n      PreviewLight l=PreviewLights[i];\n      float3 L=l.position-world; float d2=dot(L,L);\n      if (d2>=l.radius*l.radius) continue;\n      float d=sqrt(d2); L/=max(d,1e-3);\n      float w=saturate(1-d2*d2/(l.radius*l.radius*l.radius*l.radius)); w*=w;\n      float cone=1; if (l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n      float NoL=saturate(dot(n,L));\n      float spec=pow(saturate(dot(n,normalize(V+L))), power)*norm;\n      c += (diffuse/PI + f0*spec)*l.color*(w/(d2+1))*NoL*cone*PI;\n    }\n    return c;\n  }\n  float3 L = Sun.xyz; float NoL = saturate(dot(n,L)); float3 H = normalize(V+L);\n  float3 spec = D_GGX(saturate(dot(n,H)),a)*V_Smith(NoV,NoL,a)*F_Schlick(f0,saturate(dot(V,H)));\n  c = (diffuse/PI + spec)*SunColor.rgb*NoL;\n  float3 skyIrradiance = lerp(Lin(Ground.rgb)*.8, Lin(Zenith.rgb)*1.6 + Lin(Horizon.rgb)*.6, n.y*.5+.5);\n  c += diffuse*skyIrradiance + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*(1-rough*.5);\n  return c;\n}\nfloat3 Aces(float3 x) { return saturate((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14)); }\nfloat3 Display(float3 c) { return pow(Aces(c*TimeExposure.y), 1/2.2); }\nfloat3 Selected(float3 c, float4 color) { return color.w > 1.5 ? lerp(c, color.rgb*1.4, .55) : c; }\n\n// Tangent frame from screen-space derivatives (no tangents in the vertex data).\nfloat3 Perturb(float3 N, float3 p, float2 uv, float3 tn) {\n  float3 dp1 = ddx(p), dp2 = ddy(p); float2 duv1 = ddx(uv), duv2 = ddy(uv);\n  float3 dp2perp = cross(dp2, N), dp1perp = cross(N, dp1);\n  float3 T = dp2perp*duv1.x + dp1perp*duv2.x; float3 B = dp2perp*duv1.y + dp1perp*duv2.y;\n  float invmax = rsqrt(max(max(dot(T,T), dot(B,B)), 1e-20));\n  return normalize(T*invmax*tn.x - B*invmax*tn.y + N*tn.z);\n}\nfloat3 TangentNormal(float4 s, float strength) { float2 xy = (s.xy*2-1)*strength; return normalize(float3(xy, sqrt(saturate(1-dot(xy,xy))) + 1e-3)); }\n\n// Screens: the picture top-down; an atlas shows one frame at a time.\nfloat2 ScreenUv(float2 uv) {\n  if (Aux.w > .5) uv.y = 1 - uv.y;\n  if (Aux.x*Aux.y > 1.5) {\n    uint columns = max((uint)Aux.x, 1u), rows = max((uint)Aux.y, 1u);\n    uint frame = (uint)(TimeExposure.x*Aux.z) % (columns*rows);\n    uv = (frac(uv) + float2(frame % columns, frame / columns))/float2(columns, rows);\n  }\n  return uv;\n}\n\n// Multilayer levels: (In.x, In.y, Out.x, Out.y).\nfloat Level(float x, float4 l) { return lerp(l.w, l.z, saturate((x - l.y)/max(l.x - l.y, 1e-4))); }\n\nstruct Surface { float3 albedo; float alpha; float3 n; float rough; float metal; float3 emissive; };\nSurface Standard(MOut v, bool front) {\n  float2 uv = ScreenUv(v.uv*UvXform.xy + UvXform.zw);\n  uint f = Flags.x;\n  float4 base = (f & 1) ? BaseTex.Sample(S, uv) : float4(1,1,1,1);\n  if (f & 256) base.rgb = v.color.rgb;\n  Surface s;\n  s.alpha = base.a*BaseScale.a;\n  s.albedo = base.rgb*BaseScale.rgb;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (f & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x));\n  s.n = n;\n  s.rough = saturate(((f & 4) ? RoughTex.Sample(S, uv).r : .55)*RoughMetal.x + RoughMetal.y);\n  s.metal = saturate(((f & 8) ? MetalTex.Sample(S, uv).r : 0)*RoughMetal.z + RoughMetal.w);\n  // The Earth: its cloud cover (in the emissive map's place), white and matte over the ground.\n  if (f & 32768) { float cloud = saturate(EmissiveTex.Sample(S, uv).r*Misc.w); s.albedo = lerp(s.albedo, .92, cloud); s.rough = lerp(s.rough, .95, cloud); }\n  // Over a low-resolution bake (bent road pieces, road proxies): the street asphalt\n  // (Layers[0], tiled in world space at Layers[1].color.w metres per UV unit) is drawn where\n  // the bake shows its asphalt (Layers[1].color.rgb); the bake's departures from it (markings,\n  // curbs, sidewalks) brighten or tint it. Projected from above, it fades out on steep faces.\n  float flat = saturate(abs(normalize(v.normal).y)*3 - 2);\n  if ((f & 3584) && flat > 0) {\n    Layer l = Layers[0]; float4 d = Layers[1].color;\n    // Where a proxy's bake is cut out (alpha test), the game draws a generated junction or road\n    // mesh the archives do not ship: on the road's top faces it is plain asphalt here.\n    if (Misc.y > 0 && s.alpha < Misc.y && flat > .5) { s.albedo = d.rgb; s.alpha = 1; }\n    float2 duv = float2(v.world.x + Origin.x, -(v.world.z + Origin.z))/d.w*l.tile.x + l.tile.yz;\n    if (f & 512) {\n      float3 tex = DetailColorTex.Sample(S, duv).rgb, mean = DetailColorTex.SampleLevel(S, duv, 12).rgb;\n      float3 ratio = s.albedo/max(d.rgb, .004);\n      float bright = dot(ratio, float3(.3,.59,.11));\n      ratio = lerp(bright, ratio, .7);\n      // Far from asphalt (curbs, sidewalks, paint): the bake's own color, with the asphalt's grain.\n      float away = saturate((bright - 1.5)/1.5);\n      float3 asphalt = tex*l.color.rgb*min(ratio, 2.5), own = s.albedo*lerp(1, tex/max(mean, .02), .5);\n      s.albedo = lerp(s.albedo, lerp(asphalt, own, away), flat);\n    }\n    if (f & 1024) s.n = normalize(lerp(s.n, Perturb(s.n, v.world, duv, TangentNormal(DetailNormalTex.Sample(S, duv), l.tile.w)), flat));\n    // Real streets mix rougher layers (sand, patches) through their masks: matter than the bare layer.\n    if (f & 2048) s.rough = lerp(s.rough, lerp(saturate(Level(DetailRoughTex.Sample(S, duv).r, l.rough)), .85, .5), flat);\n  }\n  s.emissive = 0;\n  if (Misc.z > 0) {\n    float3 e = EmissiveColor.rgb*Misc.z;\n    if (Flags.z == 4) { e *= (f & 1) ? base.rgb : 1; s.albedo *= .15; }   // emissive kinds: the texture is the light\n    else if (f & 16) e *= EmissiveTex.Sample(S, uv).rgb;\n    s.emissive = e*(LightInfo.y > .5 ? 1.6 : 1);\n  }\n  return s;\n}\n\nfloat4 StandardPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  if (Misc.y > 0) clip(s.alpha - Misc.y);\n  // The sky of the orbital station (16384) stands outside the air: no haze, no draw distance.\n  // The stars are their picture alone, black until it arrives and beyond its edges where it\n  // does not span the sphere (the galaxy's band); the Earth is lit like the rest.\n  if (Flags.x & 16384) {\n    float along = v.uv.y*UvXform.y + UvXform.w;\n    float band = UvXform.y > 1.001 ? saturate(min(along, 1 - along)*12) : 1;\n    float3 sky = Flags.z == 4 ? ((Flags.x & 1) ? s.emissive*band : 0) : Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n    return float4(Display(Selected(sky, v.color)), 1);\n  }\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Decals: the surface's color over what is below, by its alpha.\nfloat4 DecalPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  float a = saturate(s.alpha*Misc.w);\n  if (a < .01) discard;\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color))*a, a);\n}\n\n// Multilayered: per layer, its mask weight (layer 0 covers all) blends its tiled, recolored\n// surface over the layers below. Explicit gradients: sampling happens in dynamic branches.\nstruct LayerSample { float3 c; float2 n; float r; float m; };\nLayerSample SampleLayer(Layer l, Texture2D color, Texture2D normal, Texture2D roughness, Texture2D metalness, float2 p, float2 pdx, float2 pdy) {\n  LayerSample s;\n  float2 luv = p*l.tile.x + l.tile.yz; float2 ldx = pdx*l.tile.x, ldy = pdy*l.tile.x;\n  uint lf = l.flags.x;\n  s.c = ((lf & 1) ? color.SampleGrad(S, luv, ldx, ldy).rgb : .5)*l.color.rgb;\n  s.n = (lf & 2) ? (normal.SampleGrad(S, luv, ldx, ldy).xy*2-1)*l.tile.w : 0;\n  s.r = Level((lf & 4) ? roughness.SampleGrad(S, luv, ldx, ldy).r : .5, l.rough);\n  s.m = Level((lf & 8) ? metalness.SampleGrad(S, luv, ldx, ldy).r : 0, l.metal);\n  return s;\n}\nvoid AddLayerSample(inout LayerSample a, LayerSample s, float w) { a.c += s.c*w; a.n += s.n*w; a.r += s.r*w; a.m += s.m*w; }\n\nfloat4 MultilayerPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv; float2 dx = ddx(uv), dy = ddy(uv);\n  float3 albedo = .5; float2 nxy = 0; float rough = .5, metal = 0;\n  // Terrain (UVs from the position, scale in UvXform.x): the layers seen from above, and from\n  // the sides where the ground is steep; UVs from above alone stretch them into streaks down\n  // slopes. Its detail normals are then bent in world space (dN), not by a UV tangent frame.\n  bool terrain = (Flags.x & 8192) != 0;\n  float3 tw = float3(0, 1, 0), dN = 0;\n  float h = (v.world.y + Origin.y)*UvXform.x;\n  float2 sx = float2(uv.y, -h), sz = float2(uv.x, -h);\n  float2 sxdx = ddx(sx), sxdy = ddy(sx), szdx = ddx(sz), szdy = ddy(sz);\n  if (terrain) { tw = max(abs(normalize(v.normal)) - .45, 0); tw /= tw.x + tw.y + tw.z; }      uint count = Flags.y;\n  [unroll] for (int i = 0; i < 20; i++) {\n    [branch] if ((uint)i < count) {\n      Layer l = Layers[i];\n      float w = i == 0 ? 1 : ((Flags.x & 32) ? MaskArray.SampleGrad(S, float3(uv, i), dx, dy) : 0);\n      w *= l.color.w;\n      [branch] if (w > .002) {\n        LayerSample s = (LayerSample)0, t; float3 d = 0;\n        [branch] if (tw.y > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], uv, dx, dy); AddLayerSample(s, t, tw.y); d += float3(t.n.x, 0, -t.n.y)*tw.y; }\n        [branch] if (tw.x > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sx, sxdx, sxdy); AddLayerSample(s, t, tw.x); d += float3(0, t.n.y, t.n.x)*tw.x; }\n        [branch] if (tw.z > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sz, szdx, szdy); AddLayerSample(s, t, tw.z); d += float3(t.n.x, t.n.y, 0)*tw.z; }\n        w = saturate(w);\n        albedo = lerp(albedo, s.c, w); nxy = lerp(nxy, s.n, w); dN = lerp(dN, d, w); rough = lerp(rough, s.r, w); metal = lerp(metal, s.m, w);\n      }\n    }\n  }\n  if (Flags.x & 4096) albedo *= TerrainTint.SampleGrad(S, uv, dx, dy).rgb*2;\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  if (Flags.x & 64) {\n    float2 g = GlobalNormalTex.SampleGrad(S, uv*Aux.xy + Aux.zw, dx*Aux.x, dy*Aux.y).xy*2-1;\n    // Terrain: the ground's own world normal (game x, y), not a detail over the mesh's slope.\n    if (Flags.x & 128) N = normalize(float3(g.x, sqrt(saturate(1 - dot(g, g))), -g.y));\n    else nxy += g*Misc.x;\n  }\n  // Ground is not metal, nor glossy: the terrain setup's metalness (0.3 to 0.5) and roughness\n  // levels (0.3 at places) gave it a silver, wet sheen the game does not show.\n  if (terrain) { N = normalize(N + dN - N*dot(dN, N)); metal = 0; rough = max(rough, .7); SunDisk = 0; }\n  else N = Perturb(N, v.world, uv, normalize(float3(nxy, 1)));\n  float3 c = Light(albedo, N, saturate(rough), saturate(metal), v.world);\n  SunDisk = 1;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Glass: the sky and the sun reflected (Fresnel), the tint over what is behind.\nfloat4 GlassPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.5));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(abs(dot(n,V)));\n  float F = .04 + .96*pow(1-NoV, 5);\n  float rough = (Flags.x & 4) ? saturate(RoughTex.Sample(S, uv).r*.5) : .05;\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), max(rough*rough,.002))*.25*SunColor.rgb*saturate(dot(n,Sun.xyz)); }\n  else refl *= .35;\n  float opacity = saturate(Misc.w);\n  float3 body = Light(Tint.rgb*.2, n, .2, 0, v.world);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + body*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Water: rolling waves (a few directional ripples), the sky reflected, a deep tint.\nfloat4 WaterPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float t = TimeExposure.x;\n  float3 p = v.world + Origin.xyz;\n  float2 q = p.xz;\n  float2 slope = 0;\n  const float2 dirs[4] = { float2(1,.3), float2(-.4,1), float2(.7,-.8), float2(-1,-.2) };\n  const float freq[4] = { .21, .37, .63, 1.13 };\n  [unroll] for (int i = 0; i < 4; i++) { float2 d = normalize(dirs[i]); float ph = dot(d, q)*freq[i] + t*(1.1 + i*.45); slope += d*cos(ph)*freq[i]*.06/(1+i*.6); }\n  float3 n = normalize(float3(-slope.x, 1, -slope.y));\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  n = normalize(N*n.y + float3(n.x, 0, n.z));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .02 + .98*pow(1-NoV, 5);\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb; }\n  else refl *= .4;\n  float3 deep = Light(Tint.rgb, N, .9, 0, v.world)*.6 + Tint.rgb*.05;\n  float opacity = saturate(Misc.w);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + deep*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Windows: reflective glass over a dim room; at night some rooms are lit (per window).\nfloat4 WindowPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 N = n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.4));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .04 + .96*pow(1-NoV, 5);\n  // The room: the atlas seen a little deeper than the glass (view parallax), blurred.\n  float3 room = float3(.012,.013,.016);\n  if (Flags.x & 16) {\n    float3 tv = float3(dot(-V, normalize(ddx(v.world))), dot(-V, normalize(ddy(v.world))), dot(-V, N));\n    float2 offset = tv.xy/max(abs(tv.z), .25)*.03;\n    room = EmissiveTex.SampleLevel(S, frac(uv*.5) + offset, 1.5).rgb*.35;\n  }\n  float3 cell = floor((v.world + Origin.xyz)*float3(.33,.3,.33));\n  float lit = frac(sin(dot(cell, float3(12.9898,78.233,37.719)))*43758.5453);\n  float3 c;\n  if (LightInfo.y > .5) c = room*(lit > .45 ? Tint.rgb*Misc.z*3 : float3(.05,.06,.08)) + SkyLinear(reflect(-V,n))*F*.4;\n  else {\n    float3 refl = SkyLinear(reflect(-V, n));\n    float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb*saturate(dot(n,Sun.xyz));\n    c = lerp(Light(room, N, .3, 0, v.world) + room*.5, refl, saturate(F + .18));\n  }\n  if (Flags.x & 1) { float4 w = BaseTex.Sample(S, uv); c = lerp(c, Light(w.rgb, n, .6, 0, v.world), w.a*.6); }\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Parts without a game material in Material shading: their flat color, lit the same way.\nstruct FlatIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 FlatPS(FlatIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(v.color.rgb);\n  float3 c = Light(albedo, n, .65, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\nstruct BakedIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 BakedPS(BakedIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  // Cut-out surfaces (custom meshes with alpha cut-out; road bakes are opaque), as SurfacePS.\n  float4 texel = Baked.Sample(S, v.uv);\n  clip(texel.a - .5);\n  float3 albedo = Lin(texel.rgb);\n  if (v.color.w > 1.5) albedo = lerp(albedo, Lin(v.color.rgb), .55);\n  float3 c = Light(albedo, n, .6, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}";

	private readonly List<DrawItem> _drawItems = new List<DrawItem>();

	private ID3D11DeviceContext[] _recorders = Array.Empty<ID3D11DeviceContext>();

	private ID3D11CommandList?[] _recorded = Array.Empty<ID3D11CommandList>();

	private readonly bool _drawParallel = PerfSwitches.On("parallel-draw");

	private const int ParallelDraws = 1500;

	private const int DrawsPerThread = 500;

	private const int MaximumRecorders = 12;

	private const int ParticleStride = 64;

	private ID3D11VertexShader _particleVs;

	private ID3D11VertexShader _particleMeshVs;

	private ID3D11PixelShader _particlePs;

	private ID3D11PixelShader _particleMeshPs;

	private ID3D11InputLayout _particleLayout;

	private ID3D11InputLayout _particleMeshLayout;

	private ID3D11Buffer _particleFrame;

	private ID3D11Buffer _particleMaterial;

	private ID3D11Buffer? _particleInstances;

	private int _particleCapacity;

	private ID3D11DepthStencilState _particleDepth;

	private ID3D11SamplerState _particleSampler;

	private ParticleInstance[] _particleScratch = new ParticleInstance[1024];

	private readonly List<(ParticleBatch Batch, PreparedParticles Prepared, int Start, int Count, float Distance)> _particleRuns = new List<(ParticleBatch, PreparedParticles, int, int, float)>();

	private readonly List<(ParticleBatch Batch, ParticleMesh Mesh, int Start, int Count)> _particleMeshRuns = new List<(ParticleBatch, ParticleMesh, int, int)>();

	private readonly ID3D11ShaderResourceView?[] _particleViews = new ID3D11ShaderResourceView[3];

	private readonly Dictionary<ulong, ParticleMesh> _particleMeshes = new Dictionary<ulong, ParticleMesh>();

	private readonly ConcurrentQueue<(ulong Hash, MeshAsset? Mesh)> _particleMeshArrivals = new ConcurrentQueue<(ulong, MeshAsset)>();

	private const string ParticleShader = "\ncbuffer ParticleFrame : register(b5) { float4 CamRight; float4 CamUp; float4 CamForward; float4 ParticleInfo; };\n// Blackbody: A additive-or-blended, temperature, sheet columns, rows; B heat exponent, heat as\n// opacity, opacity exponent, most opacity; C straight-or-eroded opacity, scatter amount and\n// exponent, hue shift; D hue spread, saturation, softness, rows as animation; E unlit share,\n// mask inverted, mask intensity, facing fade; F light smoke; G dark smoke; H mask tiling, speed.\n// Generic: A additive-or-blended, multiplier, columns, rows; B frame blending, desaturation,\n// power, distortion; C opacity, softness, fresnel power, fresnel on; D mask on, one channel,\n// contrast opacity, quarter turn; E exposure compensation; F tint; G, H uv scale and speed;\n// I, J distortion uv scale and speed. K, L: the plane of emitter-oriented quads.\n// Meshes: A roughness, metalness; F tint; G glow color and strength.\ncbuffer ParticleMaterial : register(b6) { float4 PA, PB, PC, PD, PE, PF, PG, PH, PI_, PJ, PK, PL; uint PMode; uint PFlags; uint PDrawer; uint PPad; };\n#ifdef PARTICLE_MSAA\nTexture2DMS<float> ParticleDepth : register(t12);\n#else\nTexture2D<float> ParticleDepth : register(t12);\n#endif\nTexture2D PTex0 : register(t4);\nTexture2D PTex1 : register(t5);\nTexture2D PTex2 : register(t6);\n\n// p0: position (camera-relative), rotation; p1: half size, frame, stretch; axis: heading, pivot.\n// Ribbon stretches: p0 start and the end's opacity, p1 half widths and picture coordinates at both ends, axis start to end.\nstruct PIn { float4 p0:PRT0; float4 p1:PRT1; float4 color:PRT2; float4 axis:PRT3; uint vertex:SV_VertexID; };\nstruct POut { float4 position:SV_POSITION; float4 uvFrame:TEXCOORD0; float4 color:TEXCOORD1; float3 world:TEXCOORD2; float3 normal:TEXCOORD3; };\nstatic const float2 ParticleCorner[6] = { float2(-1,-1), float2(1,-1), float2(1,1), float2(-1,-1), float2(1,1), float2(-1,1) };\n\nPOut ParticleVS(PIn v) {\n  float2 c = ParticleCorner[v.vertex];\n  float3 center = v.p0.xyz; float2 size = v.p1.xy;\n  float3 world; float3 normal = -CamForward.xyz;\n  if (PDrawer == 1) {\n    // Stretched along its motion, turned to the camera around it (the game's motion blur vertex stage).\n    float3 heading = v.axis.xyz; float speed = length(heading);\n    heading = speed > 1e-5 ? heading/speed : CamUp.xyz;\n    float3 toEye = normalize(Eye.xyz - center);\n    float3 side = cross(heading, -toEye); float sl = length(side); side = sl > 1e-5 ? side/sl : CamRight.xyz;\n    world = center + heading*(c.y*size.y*max(v.p1.w, 0) + v.axis.w*size.y) + side*(c.x*size.x);\n    normal = toEye;\n  } else if (PDrawer == 6 || PDrawer == 7) {\n    // A stretch of ribbon: along it from start to end, across it as wide as each end, turned to the camera.\n    float t = c.y*.5 + .5;\n    float3 along = v.axis.xyz; float l = length(along);\n    float3 p = center + along*t;\n    float3 toEye = normalize(Eye.xyz - p);\n    float3 side = l > 1e-5 ? cross(along/l, toEye) : CamRight.xyz; float sl = length(side); side = sl > 1e-5 ? side/sl : CamRight.xyz;\n    world = p + side*(c.x*lerp(size.x, size.y, t));\n    POut o; o.position = mul(float4(world, 1), VP);\n    o.uvFrame = float4(lerp(v.p1.z, v.p1.w, t), c.x*.5 + .5, 0, 0); o.color = float4(v.color.rgb, lerp(v.color.a, v.p0.w, t));\n    o.world = world; o.normal = toEye;\n    return o;\n  } else {\n    float cs = cos(v.p0.w), sn = sin(v.p0.w);\n    float2 d = float2(c.x*size.x, c.y*size.y + v.axis.w*size.y);\n    // The game's billboard vertex stage: the corner turned clockwise by the particle's rotation.\n    float2 r = float2(d.x*cs + d.y*sn, d.y*cs - d.x*sn);\n    float3 axisU = CamRight.xyz, axisV = CamUp.xyz;\n    if (PDrawer == 4) { axisU = PK.xyz; axisV = PL.xyz; normal = normalize(cross(axisU, axisV)); }\n    world = center + axisU*r.x + axisV*r.y;\n  }\n  POut o; o.position = mul(float4(world, 1), VP);\n  o.uvFrame = float4(c*.5 + .5, v.p1.z, 0); o.color = v.color; o.world = world; o.normal = normal;\n  return o;\n}\n\n// Krystek's fit of the black-body locus (CIE 1960 u, v), to linear sRGB at unit luminance.\nfloat3 BlackbodyColor(float T) {\n  float u = (((T*1.28641e-07) + 0.000154118)*T + 0.860118) / ((((T*7.08145e-07) + 0.00084242)*T) + 1);\n  float w = (((T*4.20482e-08) + 4.22806e-05)*T + 0.317399) / ((1 - T*2.89742e-05) + T*T*1.61456e-07);\n  float d = u*2 + 4 - w*8;\n  float x = u*3/d, y = w*2/d;\n  float X = x/y, Z = (1 - x - y)/y;\n  return float3(X*3.24045 - 1.53714 - 0.498531*Z, 1.87601 - X*0.969266 + 0.041556*Z, X*0.0556434 - 0.204026 + 1.05723*Z);\n}\n\n// How far behind the particle the scene's surface is, in metres (large on the sky).\nfloat SceneBehind(POut v) {\n  int2 pixel = int2(v.position.xy);\n#ifdef PARTICLE_MSAA\n  float depth = ParticleDepth.Load(pixel, 0);\n#else\n  float depth = ParticleDepth.Load(int3(pixel, 0));\n#endif\n  if (depth <= 0) return 1e4;\n  float2 ndc = v.position.xy*float2(Eye.w, Origin.w)*float2(2, -2) + float2(-1, 1);\n  float4 h = mul(float4(ndc, depth, 1), InverseVP);\n  return length(h.xyz/h.w - Eye.xyz) - length(v.world - Eye.xyz);\n}\n\n// What the editor's light does to smoke: sun and sky by day, the night preview's faint sky.\nfloat3 ParticleLight() {\n  if (LightInfo.y > .5) return float3(.05, .06, .085);\n  return SunColor.rgb*.32 + Lin(Zenith.rgb)*.9 + Lin(Horizon.rgb)*.5;\n}\n\n// One frame of a sheet: column from the frame number, rows counted from the picture's top\n// (the game adds one sheet width to the frame so that the row lands there after wrapping).\nfloat2 SheetUv(float2 uv, float frame, float columns, float rows) {\n  return float2((floor(frame) + uv.x)/columns, (uv.y - floor(frame/columns))/rows);\n}\n\nfloat4 ParticlePS(POut v) : SV_TARGET {\n  float2 uv = v.uvFrame.xy; float frame = v.uvFrame.z; float4 pc = v.color;\n  float time = TimeExposure.x;\n  float alpha; float3 color; float additive = PA.x;\n  if (PMode == 0) {\n    float W = PA.z, H = PA.w; bool rows = PD.w > .5;\n    float f0 = rows ? W*floor(frame) + (W - 1)*pc.b : W + frame;\n    float f1 = rows ? f0 + 1 : frame + 1 + W;\n    float blend = frac(rows ? (W - 1)*pc.b : frame + 1 + W);\n    float4 t0 = PTex0.Sample(S, SheetUv(uv, f0, W, H)), t1 = PTex0.Sample(S, SheetUv(uv, f1, W, H));\n    float4 t = lerp(t0, t1, blend);\n    float heat = t.r, opacity = lerp(t.a, t.r, PB.y);\n    float facing = 1;\n    if (PE.w >= .0001) { float f = saturate(abs(dot(normalize(v.normal), normalize(v.world - Eye.xyz)))/PE.w); facing = f*f; }\n    float mask = 1;\n    if (PFlags & 1) { float m = PTex1.Sample(S, uv*PH.xy + PH.zw*time).r; mask = m + (1 - 2*m)*PE.y; }\n    float straight = opacity*pc.a*PB.w;\n    float eaten = saturate(PB.w*(pc.a - 1 + opacity));\n    float a = lerp(eaten, straight, floor(PC.x));\n    a = saturate(pow(abs(a), PB.z));\n    float soft = 1;\n    if (PD.z != 0) { float s = saturate(SceneBehind(v)*abs(PD.z)); soft = PD.z < 0 ? (1 - s)*s : s; }\n    alpha = saturate(PE.z*facing*mask*a*soft);\n    clip(alpha - .001);\n    float3 smoke = lerp(PG.rgb, PF.rgb, t.b)*additive;\n    float scale = pc.r*120*facing*PA.y;\n    float scatterT = saturate(pow(abs(opacity*t.g), PC.z))*pc.g*PC.y*scale;\n    float heatT = scale*pow(abs(heat), PB.x);\n    float3 glow = pow(heatT*.0004, 4)*BlackbodyColor(heatT) + pow(scatterT*.0004, 4)*BlackbodyColor(scatterT);\n    float hi = max(glow.r, max(glow.g, glow.b)), lo = min(glow.r, min(glow.g, glow.b)), range = hi - lo;\n    float hue = 0, saturation = 0;\n    if (range != 0) {\n      hue = glow.r < hi ? (glow.g < hi ? (glow.r - glow.g)/range + 4 : (glow.b - glow.r)/range + 2) : (glow.g - glow.b)/range;\n      hue = frac(hue/6); saturation = range/hi;\n    }\n    float h6 = frac(PD.x*hue + PC.w)*6; float sat = PD.y + saturation;\n    float3 k = float3(saturate(abs(h6 - 3) - 1), saturate(2 - abs(h6 - 2)), saturate(2 - abs(h6 - 4)));\n    float unpremultiply = (1/(alpha + .009) - 1)*PB.y + 1;\n    float3 fire = max(0, ((k - 1)*sat + 1)*hi*2*unpremultiply);\n    float3 lit = PE.x < 1 ? lerp(ParticleLight(), 1, PE.x)*smoke : smoke;\n    color = lit + fire*ParticleInfo.x;\n    alpha -= .001;\n  } else {\n    if (PD.w > 0) uv = uv.yx;\n    float2 distort = 0;\n    if (PB.w > 0 && (PFlags & 2)) distort = (PTex2.Sample(S, uv*PI_.xy + PJ.xy*time).xy*2 - 1)*PB.w;\n    float2 base = uv*PG.xy + distort + PH.xy*time;\n    float W = PA.z, H = PA.w;\n    float4 t = PTex0.Sample(S, SheetUv(base, W + frame, W, H));\n    if (PB.x > 0) t = lerp(t, PTex0.Sample(S, SheetUv(base, frame + 1 + W, W, H)), frac(frame));\n    float straight = saturate(t.a*pc.a*PC.x);\n    float3 texel = PD.y > 0 ? t.rrr : t.rgb;\n    float3 c = float3(t.r, texel.g, texel.b)*pc.rgb;\n    if (PD.x > 0 && (PFlags & 1)) straight *= PTex1.Sample(S, uv).r;\n    float4 shaped = float4(t.r, texel.g, texel.b, t.a);\n    if (PC.w != 0) {\n      float rim = saturate(1 - abs(dot(normalize(v.normal), normalize(Eye.xyz - v.world))));\n      shaped *= saturate(pow(max(1 - rim*rim, 0), PC.z));\n    }\n    float a = PD.z > 0 ? saturate(PC.x*(pc.a - 1 + shaped.a)) : straight;\n    float soft = PC.y != 0 ? saturate(SceneBehind(v)*PC.y) : 1;\n    alpha = soft*a;\n    clip(alpha - .001);\n    float luminance = dot(c, float3(.299, .587, .114));\n    float3 tinted = PF.rgb*lerp(c, luminance, PB.y);\n    color = pow(max(0, PA.y*pow(abs(tinted), PB.z)), 2.2)*saturate(soft*shaped.rgb);\n    color *= (log(PE.x*100 + 1) + 1)*ParticleInfo.x*4;\n  }\n  // Premultiplied: additive emitters leave the background as it is, blended ones cover it.\n  return float4(Display(Fog(color, v.world))*alpha, saturate(additive*alpha));\n}\n\n// Mesh particles: p1 holds the scale on the mesh's axes, axis its orientation (a quaternion).\nstruct PMIn { float3 position:POSITION; float3 normal:NORMAL; float4 p0:PRT0; float4 p1:PRT1; float4 color:PRT2; float4 axis:PRT3; };\nstruct PMOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:TEXCOORD1; float3 world:TEXCOORD2; };\nfloat3 PTurn(float4 q, float3 p) { return p + 2*cross(q.xyz, cross(q.xyz, p) + q.w*p); }\nPMOut ParticleMeshVS(PMIn v) {\n  float3 scale = float3(v.p1.x, v.p1.y, v.p1.z);\n  float3 world = v.p0.xyz + PTurn(v.axis, v.position*scale);\n  PMOut o; o.position = mul(float4(world, 1), VP); o.normal = PTurn(v.axis, v.normal/max(abs(scale), 1e-4)); o.color = v.color; o.world = world;\n  return o;\n}\nfloat4 ParticleMeshPS(PMOut v, bool front : SV_IsFrontFace) : SV_TARGET {\n  clip(v.color.a - .05);\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(PF.rgb)*saturate(v.color.rgb);\n  float3 c = Light(albedo, n, PA.x, PA.y, v.world) + PG.rgb*PG.w;\n  return float4(Display(Fog(c, v.world)), 1);\n}";

	public const int MaximumPreviewLights = 256;

	private readonly PreviewLight[] _previewLights = new PreviewLight[256];

	private int _previewCount;

	private ID3D11Buffer _previewLightBuffer;

	private ID3D11ShaderResourceView _previewLightView;

	private readonly Dictionary<PuppetModel, PuppetGpuModel> _puppetModels = new Dictionary<PuppetModel, PuppetGpuModel>(ReferenceEqualityComparer.Instance);

	private ID3D11VertexShader? _puppetVs;

	private ID3D11PixelShader? _puppetPs;

	private ID3D11InputLayout? _puppetLayout;

	private ID3D11Buffer? _puppetBones;

	private ID3D11ShaderResourceView? _puppetBoneView;

	private ID3D11BlendState? _puppetBlend;

	private ID3D11DepthStencilState? _puppetTransparentDepth;

	private int _puppetBoneCapacity;

	private const string PuppetShader = "cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Bone { row_major float4x4 skin; };\nStructuredBuffer<Bone> Bones : register(t0);\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; float4 joints0:BLENDINDICES0; float4 weights0:BLENDWEIGHT0; float4 joints1:BLENDINDICES1; float4 weights1:BLENDWEIGHT1; };\nstruct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nOutput VS(Input v) {\n    float4 p=0; float3 n=0;\n    [unroll] for (uint k=0;k<4;k++) {\n        p += mul(float4(v.position,1),Bones[(uint)v.joints0[k]].skin)*v.weights0[k];\n        p += mul(float4(v.position,1),Bones[(uint)v.joints1[k]].skin)*v.weights1[k];\n        n += mul(float4(v.normal,0),Bones[(uint)v.joints0[k]].skin).xyz*v.weights0[k];\n        n += mul(float4(v.normal,0),Bones[(uint)v.joints1[k]].skin).xyz*v.weights1[k];\n    }\n    Output o; float4 world=mul(float4(p.xyz,1),Model); o.position=mul(world,VP);\n    o.normal=mul(float4(n,0),Normal).xyz; o.color=Color; o.world=world.xyz; return o;\n}cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}float4 PS(Output v, bool front:SV_IsFrontFace):SV_TARGET { float4 c=Shade(v.color.rgb,v.normal,v.world,front); c.a=v.color.a; return c; }";

	private ID3D11VertexShader _surfaceVs;

	private ID3D11VertexShader _surfaceInstanceVs;

	private ID3D11PixelShader _surfacePs;

	private ID3D11InputLayout _surfaceLayout;

	private ID3D11InputLayout _surfaceInstanceLayout;

	private ID3D11SamplerState _surfaceSampler;

	private readonly Dictionary<string, ID3D11ShaderResourceView> _surfaceViews = new Dictionary<string, ID3D11ShaderResourceView>(StringComparer.Ordinal);

	private const string SurfacePixel = "cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}Texture2D Surface : register(t1);\nSamplerState SurfaceSampler : register(s0);\nstruct SurfaceOutput { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 SurfacePS(SurfaceOutput v, bool front:SV_IsFrontFace):SV_TARGET {\n  // Cut-out surfaces (custom meshes with alpha cut-out; every other surface is opaque).\n  float4 texel=Surface.Sample(SurfaceSampler, v.uv);\n  clip(texel.a-.5);\n  float3 albedo=texel.rgb;\n  if(v.color.w>1.5) albedo=lerp(albedo, v.color.rgb, .55);\n  return Shade(albedo, v.normal, v.world, front);\n}";

	private const string SurfaceShader = "cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD1; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}Texture2D Surface : register(t1);\nSamplerState SurfaceSampler : register(s0);\nstruct SurfaceOutput { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 SurfacePS(SurfaceOutput v, bool front:SV_IsFrontFace):SV_TARGET {\n  // Cut-out surfaces (custom meshes with alpha cut-out; every other surface is opaque).\n  float4 texel=Surface.Sample(SurfaceSampler, v.uv);\n  clip(texel.a-.5);\n  float3 albedo=texel.rgb;\n  if(v.color.w>1.5) albedo=lerp(albedo, v.color.rgb, .55);\n  return Shade(albedo, v.normal, v.world, front);\n}SurfaceOutput VS(Input v) { SurfaceOutput o; float4 world=mul(float4(v.position,1),Model); o.position=mul(world,VP); o.normal=mul(float4(v.normal,0),Normal).xyz; o.color=float4(Color.rgb,1); o.world=world.xyz; o.uv=v.uv; return o; }";

	private const string SurfaceInstanceShader = "cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}Texture2D Surface : register(t1);\nSamplerState SurfaceSampler : register(s0);\nstruct SurfaceOutput { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 SurfacePS(SurfaceOutput v, bool front:SV_IsFrontFace):SV_TARGET {\n  // Cut-out surfaces (custom meshes with alpha cut-out; every other surface is opaque).\n  float4 texel=Surface.Sample(SurfaceSampler, v.uv);\n  clip(texel.a-.5);\n  float3 albedo=texel.rgb;\n  if(v.color.w>1.5) albedo=lerp(albedo, v.color.rgb, .55);\n  return Shade(albedo, v.normal, v.world, front);\n}SurfaceOutput VS(Input v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  SurfaceOutput o; o.position=mul(float4(world,1),VP); o.world=world;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  o.color = float4(i.color.rgb, i.color.w); o.uv = v.uv;\n  return o;\n}";

	private readonly ConcurrentQueue<((ulong, bool) Key, ID3D11ShaderResourceView? View, long Bytes)> _reloadArrivals = new ConcurrentQueue<((ulong, bool), ID3D11ShaderResourceView, long)>();

	private readonly Dictionary<(ulong, bool), bool> _reloading = new Dictionary<(ulong, bool), bool>();

	private readonly Dictionary<ulong, List<GpuPart>> _worldMeshes = new Dictionary<ulong, List<GpuPart>>();

	private readonly Dictionary<ulong, Bounds3> _worldBounds = new Dictionary<ulong, Bounds3>();

	private readonly Dictionary<ulong, uint[]> _worldLods = new Dictionary<ulong, uint[]>();

	private readonly Dictionary<(ulong Hash, uint Lod), GpuPart[]> _lodParts = new Dictionary<(ulong, uint), GpuPart[]>();

	private readonly Dictionary<ulong, (string[] Names, Vector4[][] Colors)> _appearances = new Dictionary<ulong, (string[], Vector4[][])>();

	private ID3D11Buffer? _partColor;

	private readonly Dictionary<ulong, Upload> _worldUploads = new Dictionary<ulong, Upload>();

	private readonly Dictionary<ulong, (string Fingerprint, long Bytes)> _worldIdentities = new Dictionary<ulong, (string, long)>();

	private readonly BlockingCollection<Upload> _uploadRequests = new BlockingCollection<Upload>(new ConcurrentQueue<Upload>());

	private readonly ConcurrentQueue<Upload> _uploadsDone = new ConcurrentQueue<Upload>();

	private Thread? _uploader;

	private const int InstanceStride = 128;

	public const int InstanceChunkCapacity = 4096;

	public const long InstanceBufferReservationBytes = 589824L;

	private ID3D11VertexShader _instanceVs;

	private ID3D11InputLayout _instanceLayout;

	private ID3D11Buffer _instanceFrame;

	private readonly Dictionary<(ulong Hash, uint Lod, int Appearance, bool Detailed, bool Mirrored, bool Ground), Batch> _batches = new Dictionary<(ulong, uint, int, bool, bool, bool), Batch>();

	private readonly List<Batch> _activeBatches = new List<Batch>();

	private IReadOnlyList<PreparedPlacement>? _worldInstances;

	private readonly List<DrawnPlacement> _drawnPlacements = new List<DrawnPlacement>();

	private readonly Dictionary<uint, int> _lodHistogram = new Dictionary<uint, int>();

	private readonly List<PreparedPlacement> _visible = new List<PreparedPlacement>();

	private long _frameNumber;

	private long _drawnFrame = -1L;

	private List<PreparedGroup> _worldGroups = new List<PreparedGroup>();

	private List<PreparedGroup> _spareGroups = new List<PreparedGroup>();

	private List<PreparedSet> _worldSets = new List<PreparedSet>();

	private List<PreparedSet> _spareSets = new List<PreparedSet>();

	private readonly List<RenderGroup> _freshGroups = new List<RenderGroup>();

	private int _groupGeneration;

	private (int Start, int End)[] _cullChunks = Array.Empty<(int, int)>();

	private List<VisibleEntry>[] _chunkVisible = Array.Empty<List<VisibleEntry>>();

	private bool _cullValid;

	private CameraFrame _cullFrame;

	private int _cullGeneration;

	private long _cullWorldVersion;

	private long _worldVersion;

	private (int Height, bool Culling, bool Lod, bool Proxies, bool Materials, float Range, SceneShading Shading, float Far, bool EditProxies) _cullOptions;

	private int _cullCulled;

	private int _cullUnbatched;

	private readonly List<(ulong Mesh, float Distance)> _cullWanted = new List<(ulong, float)>();

	private InstanceGpu[] _slots = Array.Empty<InstanceGpu>();

	private int _slotTop;

	private readonly List<(int Start, int Count)> _freeSlots = new List<(int, int)>();

	private readonly List<(int Start, int Count)> _dirtySlots = new List<(int, int)>();

	private bool _allSlotsDirty;

	private SceneShading _slotShading = (SceneShading)(-1);

	private ID3D11Buffer? _instanceStatic;

	private ID3D11ShaderResourceView? _instanceStaticView;

	private int _staticCapacity;

	private ID3D11Buffer? _slotStream;

	private int _slotStreamCapacity;

	private int[] _slotScratch = Array.Empty<int>();

	private readonly bool _growOnCard = PerfSwitches.On("instance-growth");

	private bool _drawFast = PerfSwitches.On("draw-state");

	private readonly Dictionary<Vector4, ID3D11Buffer> _colorBuffers = new Dictionary<Vector4, ID3D11Buffer>();

	private const int MaximumColorBuffers = 262144;

	private ID3D11Buffer? _defaultColor;

	private readonly List<(Batch Batch, GpuPart Part, ID3D11Buffer Uv, GpuMaterial Material, Vector4 Color)> _transparentDraws = new List<(Batch, GpuPart, ID3D11Buffer, GpuMaterial, Vector4)>();

	private const string InstanceShader = "cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; };\nstruct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nOutput VS(Input v) {\n  Instance i = Instances[v.slot];\n  // Camera-relative: subtract the origin from the absolute translation first (no\n  // precision loss at city coordinates), then add the rotated/scaled vertex.\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  // Ground: push away along the view ray (same pixel, larger depth) so roads, decals\n  // and props lying on the coarse display terrain win the depth test, as in the game.\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  Output o; o.position=mul(float4(world,1),VP); o.world=world;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // w=2: absolute (selection, placeholders); otherwise a known part color (linear) replaces the tint.\n  o.color = i.color.w > 1.5 ? float4(i.color.rgb,1) : PartColor.w > 0 ? float4(pow(saturate(PartColor.rgb), 1/2.2), 1) : float4(i.color.rgb,1);\n  return o;\n}";

	public ID3D11Device Device { get; }

	public ID3D11DeviceContext Context { get; }

	public string AdapterName { get; }

	public ulong DedicatedVideoMemory { get; }

	public IDXGISwapChain1 SwapChain => _swap;

	public int SampleCount { get; }

	public ID3D11ShaderResourceView? SceneTexture { get; private set; }

	public long MeshGpuBytes { get; private set; }

	public int MeshBufferCount => (_parts.Count + _worldMeshes.Values.Sum((List<GpuPart> p) => p.Count) + _worldUploads.Values.Sum((Upload u) => u.Parts.Count)) * 2;

	public int DrawCalls { get; private set; }

	public long DrawnTriangles { get; private set; }

	public int Width { get; private set; }

	public int Height { get; private set; }

	public int SceneWidth { get; private set; }

	public int SceneHeight { get; private set; }

	public bool Wireframe { get; set; }

	public bool Atmosphere { get; set; }

	public float FogDistance { get; set; } = 900f;

	public SceneShading Shading { get; set; }

	public float SceneDim { get; set; }

	public List<DebugLine> SceneLines { get; } = new List<DebugLine>();

	public List<DebugLine> OverlayLines { get; } = new List<DebugLine>();

	public List<DebugLine> XrayLines { get; } = new List<DebugLine>();

	public int StaticXrayCount => _staticXray.Sum((List<DebugLine> l) => l?.Count ?? 0);

	public bool ShowDecals { get; set; } = true;

	public float DecalRange { get; set; } = 250f;

	public int DecalDebug { get; set; }

	public int DecalCount { get; private set; }

	public int DecalsDrawn { get; private set; }

	public int DecalDraws { get; private set; }

	public int DecalMaterials => Enumerable.Count(_decalEntries, (KeyValuePair<ulong, DecalEntry> e) => (object)e.Value.Material != null);

	public List<DebugTriangle> OverlayFills { get; } = new List<DebugTriangle>();

	public int StaticFillCount => _fills.Sum((List<DebugTriangle> f) => f?.Count ?? 0);

	public double GpuSceneMilliseconds { get; private set; } = double.NaN;

	public double GpuFrameMilliseconds { get; private set; } = double.NaN;

	public bool GpuTimingFresh { get; private set; }

	public float LightGradientExposure { get; set; } = 1f;

	public int LightGradientDraws { get; private set; }

	public IMaterialSource? MaterialSource { get; set; }

	public float MaterialRange { get; set; } = 120f;

	public int TextureLimit { get; set; } = 1024;

	public long TextureBudget { get; set; } = 1610612736L;

	public long TextureBudgetNow { get; private set; } = 1610612736L;

	public bool GameMaterials
	{
		get
		{
			if (MaterialSource != null && MaterialRange > 0f)
			{
				return Shading == SceneShading.Material;
			}
			return false;
		}
	}

	public int SurfaceCount => Enumerable.Count(_surfaceEntries, (KeyValuePair<ulong, SurfaceEntry> e) => e.Value.Ready);

	public int TextureCount => Enumerable.Count(_textures, (KeyValuePair<(ulong Hash, bool Mask), TextureEntry> t) => (object)t.Value.View != null);

	public long TextureBytes => _textureBytes;

	public int MaterialLoads => _surfaceLoads + _textureLoads;

	public int MaterialDraws { get; private set; }

	public int MaterialBindsSkipped { get; private set; }

	public int DrawThreads { get; private set; }

	public bool ShowParticles { get; set; } = true;

	public IReadOnlyList<ParticleBatch> Particles { get; set; } = Array.Empty<ParticleBatch>();

	public int ParticlesDrawn { get; private set; }

	public int ParticleDraws { get; private set; }

	public float ParticleExposure { get; set; } = 0.18f;

	public Func<ulong, Task<MeshAsset?>>? ParticleMeshSource { get; set; }

	public bool NightPreview { get; set; }

	public bool GameFaces { get; set; } = true;

	public IReadOnlyList<PuppetRenderInstance> Puppets { get; set; } = Array.Empty<PuppetRenderInstance>();

	public long PuppetGpuBytes { get; private set; }

	public bool ShowSurfaces { get; set; } = true;

	public int SurfaceTextures
	{
		get
		{
			lock (_surfaceViews)
			{
				return _surfaceViews.Count;
			}
		}
	}

	public int PendingWorldUploads => _worldUploads.Count;

	public long WorldUploadBytesLastFrame { get; private set; }

	public double WorldUploadMillisecondsLastFrame { get; private set; }

	public long WorldUploadParts { get; private set; }

	public long InstanceGpuBytes => (long)_staticCapacity * 128L + (long)_slotStreamCapacity * 4L;

	public long WorldGpuBytes => MeshGpuBytes + InstanceGpuBytes;

	public IReadOnlyList<DrawnPlacement> DrawnPlacements
	{
		get
		{
			if (_drawnFrame != _frameNumber)
			{
				CameraFrame? renderedWorldCamera = RenderedWorldCamera;
				if (renderedWorldCamera.HasValue)
				{
					CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
					_drawnPlacements.Clear();
					foreach (PreparedPlacement item in _visible)
					{
						if (_worldIdentities.TryGetValue(item.Source.MeshHash, out (string, long) value))
						{
							_drawnPlacements.Add(new DrawnPlacement(item.Source.Id, item.Source.MeshHash, value.Item1, valueOrDefault.Relative(item.Source.Transform), item.DrawLod, item.Bounds));
						}
					}
					_drawnFrame = _frameNumber;
				}
			}
			return _drawnPlacements;
		}
	}

	public int VisibleCount => _visible.Count;

	public IReadOnlyDictionary<uint, int> LodHistogram => _lodHistogram;

	public CameraFrame? RenderedWorldCamera { get; private set; }

	public bool HardwareInstancing { get; set; } = true;

	public bool FrustumCulling { get; set; } = true;

	public bool AutomaticWorldLod { get; set; } = true;

	public bool CameraRelative { get; set; } = true;

	public bool ShowDistantProxies { get; set; } = true;

	public bool EditDistantProxies { get; set; }

	public float DrawDistance { get; set; }

	public int VisiblePlacements { get; private set; }

	public int CulledPlacements { get; private set; }

	public int UnbatchedDrawCalls { get; private set; }

	public int InstanceUploads { get; private set; }

	public double WorldRenderCpuMilliseconds { get; private set; }

	public double WorldCullMilliseconds { get; private set; }

	public double WorldParallelCullMilliseconds { get; private set; }

	public double WorldSubmitMilliseconds { get; private set; }

	public long FreshInstances { get; private set; }

	public int Repacks { get; private set; }

	public long MeshesGone { get; private set; }

	public long InstanceUploadBytes { get; private set; }

	public static Vector4 SelectionColor => new Vector4(1f, 0.78f, 0.18f, 2f);

	public void RenderAnimationScene(SceneCamera camera, Vector3 background)
	{
		if ((object)_sceneView != null)
		{
			Context.ClearState();
			Context.OMSetRenderTargets(_sceneView, _depthView);
			Context.ClearRenderTargetView(_sceneView, new Color4(background.X, background.Y, background.Z));
			Context.ClearDepthStencilView(_depthView, DepthStencilClearFlags.Depth | DepthStencilClearFlags.Stencil, 0f, 0);
			Context.RSSetViewport(0f, 0f, SceneWidth, SceneHeight);
			DrawCalls = 0;
			DrawnTriangles = 0L;
			CameraFrame frame = new CameraFrame(Vector3.Zero, camera.View, camera.Projection((float)SceneWidth / (float)SceneHeight));
			UpdateLighting(frame, atmosphere: false);
			BeginGeometry();
			DrawPuppets(frame);
			if (SceneLines.Count > 0 || OverlayLines.Count > 0)
			{
				DrawLines(frame);
			}
			if ((object)_multisampled != null)
			{
				Context.ResolveSubresource(_scene, 0u, _multisampled, 0u, Format.B8G8R8A8_UNorm);
			}
		}
	}

	public (long Budget, long Usage)? VideoMemory()
	{
		if ((object)_adapter3 == null)
		{
			return null;
		}
		try
		{
			QueryVideoMemoryInfo queryVideoMemoryInfo = _adapter3.QueryVideoMemoryInfo(0u, MemorySegmentGroup.Local);
			return ((long)queryVideoMemoryInfo.Budget, (long)queryVideoMemoryInfo.CurrentUsage);
		}
		catch (Exception ex) when ((ex is SharpGenException || ex is InvalidOperationException) ? true : false)
		{
			return null;
		}
	}

	private static uint ObjectStencil(byte objectType, bool ground)
	{
		return (uint)((((objectType == 0) & ground) ? 1 : objectType) << 1) | (ground ? 1u : 0u);
	}

	public D3DRenderer(nint window, int width, int height)
		: this(window, width, height, 1)
	{
	}

	public static D3DRenderer ForComposition(int width, int height, int samples = 4)
	{
		bool flag = int.TryParse(Environment.GetEnvironmentVariable("NCWE_MSAA"), out var result);
		if (flag)
		{
			bool flag2 = (((uint)(result - 1) <= 1u || result == 4 || result == 8) ? true : false);
			flag = flag2;
		}
		return new D3DRenderer(0, width, height, flag ? result : samples);
	}

	private D3DRenderer(nint window, int width, int height, int samples)
	{
		_factory = DXGI.CreateDXGIFactory1<IDXGIFactory2>();
		D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.BgraSupport, new FeatureLevel[2]
		{
			FeatureLevel.Level_11_1,
			FeatureLevel.Level_11_0
		}, out ID3D11Device device, out FeatureLevel _, out ID3D11DeviceContext immediateContext).CheckError();
		Device = device;
		Context = immediateContext;
		using (IDXGIDevice iDXGIDevice = Device.QueryInterface<IDXGIDevice>())
		{
			using IDXGIAdapter iDXGIAdapter = iDXGIDevice.GetAdapter();
			AdapterName = iDXGIAdapter.Description.Description;
			DedicatedVideoMemory = iDXGIAdapter.Description.DedicatedVideoMemory;
			_adapter3 = iDXGIAdapter.QueryInterfaceOrNull<IDXGIAdapter3>();
		}
		SampleCount = ((samples <= 1 || Device.CheckMultisampleQualityLevels(Format.B8G8R8A8_UNorm, (uint)samples) == 0 || Device.CheckMultisampleQualityLevels(Format.D32_Float_S8X24_UInt, (uint)samples) == 0) ? 1 : samples);
		SwapChainDescription1 desc = new SwapChainDescription1
		{
			Width = (uint)Math.Max(1, width),
			Height = (uint)Math.Max(1, height),
			Format = Format.B8G8R8A8_UNorm,
			BufferCount = 2u,
			BufferUsage = Usage.RenderTargetOutput,
			SampleDescription = new SampleDescription(1u, 0u),
			SwapEffect = SwapEffect.FlipDiscard,
			Scaling = Scaling.Stretch,
			AlphaMode = AlphaMode.Ignore
		};
		if (window != 0)
		{
			_swap = _factory.CreateSwapChainForHwnd(Device, window, desc);
			_factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAltEnter);
		}
		else
		{
			_swap = _factory.CreateSwapChainForComposition(Device, desc);
		}
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}struct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 PS(Output v, bool front:SV_IsFrontFace):SV_TARGET { return Shade(v.color.rgb, v.normal, v.world, front); }Output VS(Input v) { Output o; float4 world=mul(float4(v.position,1),Model); o.position=mul(world,VP); o.normal=mul(float4(v.normal,0),Normal).xyz; o.color=Color; o.world=world.xyz; return o; }", "VS", "NCWE.Clay", "vs_5_0");
		ReadOnlyMemory<byte> readOnlyMemory2 = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}struct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 PS(Output v, bool front:SV_IsFrontFace):SV_TARGET { return Shade(v.color.rgb, v.normal, v.world, front); }Output VS(Input v) { Output o; float4 world=mul(float4(v.position,1),Model); o.position=mul(world,VP); o.normal=mul(float4(v.normal,0),Normal).xyz; o.color=Color; o.world=world.xyz; return o; }", "PS", "NCWE.Clay", "ps_5_0");
		_vs = Device.CreateVertexShader(readOnlyMemory.Span);
		_ps = Device.CreatePixelShader(readOnlyMemory2.Span);
		ReadOnlyMemory<byte> readOnlyMemory3 = Compiler.Compile("cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; };\nstruct Sky { float4 position:SV_POSITION; float2 ndc:TEXCOORD0; };\nSky VS(uint id:SV_VertexID) { Sky o; float2 p=float2((id<<1)&2,id&2); o.ndc=p*float2(2,-2)+float2(-1,1); o.position=float4(o.ndc,0,1); return o; }\nfloat4 PS(Sky s):SV_TARGET {\n  float4 a=mul(float4(s.ndc,.5,1),InverseVP); float3 dir=normalize(a.xyz/a.w-EyeFog.xyz);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return float4(sky+sun*float3(1,.92,.78),1);\n}", "VS", "NCWE.Sky", "vs_5_0");
		ReadOnlyMemory<byte> readOnlyMemory4 = Compiler.Compile("cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; };\nstruct Sky { float4 position:SV_POSITION; float2 ndc:TEXCOORD0; };\nSky VS(uint id:SV_VertexID) { Sky o; float2 p=float2((id<<1)&2,id&2); o.ndc=p*float2(2,-2)+float2(-1,1); o.position=float4(o.ndc,0,1); return o; }\nfloat4 PS(Sky s):SV_TARGET {\n  float4 a=mul(float4(s.ndc,.5,1),InverseVP); float3 dir=normalize(a.xyz/a.w-EyeFog.xyz);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return float4(sky+sun*float3(1,.92,.78),1);\n}", "PS", "NCWE.Sky", "ps_5_0");
		_skyVs = Device.CreateVertexShader(readOnlyMemory3.Span);
		_skyPs = Device.CreatePixelShader(readOnlyMemory4.Span);
		_layout = Device.CreateInputLayout(new InputElementDescription[2]
		{
			new InputElementDescription("POSITION", 0u, Format.R32G32B32_Float, 0u, 0u),
			new InputElementDescription("NORMAL", 0u, Format.R32G32B32_Float, 12u, 0u)
		}, readOnlyMemory.Span);
		_constants = Device.CreateBuffer((uint)Marshal.SizeOf<Constants>(), BindFlags.ConstantBuffer);
		_lighting = Device.CreateBuffer((uint)Marshal.SizeOf<Lighting>(), BindFlags.ConstantBuffer);
		bool flag = SampleCount > 1;
		_rasterizer = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.None,
			DepthClipEnable = true,
			MultisampleEnable = flag
		});
		_wireframe = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Wireframe,
			CullMode = CullMode.None,
			DepthClipEnable = true,
			AntialiasedLineEnable = flag
		});
		_cullBack = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.Back,
			FrontCounterClockwise = false,
			DepthClipEnable = true,
			MultisampleEnable = flag
		});
		_cullMirrored = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.Front,
			FrontCounterClockwise = false,
			DepthClipEnable = true,
			MultisampleEnable = flag
		});
		DepthStencilOperationDescription depthStencilOperationDescription = new DepthStencilOperationDescription
		{
			StencilFailOp = StencilOperation.Keep,
			StencilDepthFailOp = StencilOperation.Keep,
			StencilPassOp = StencilOperation.Replace,
			StencilFunc = ComparisonFunction.Always
		};
		_depthState = Device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = true,
			DepthWriteMask = DepthWriteMask.All,
			DepthFunc = ComparisonFunction.GreaterEqual,
			StencilEnable = true,
			StencilReadMask = byte.MaxValue,
			StencilWriteMask = byte.MaxValue,
			FrontFace = depthStencilOperationDescription,
			BackFace = depthStencilOperationDescription
		});
		_skyDepth = Device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = false,
			DepthWriteMask = DepthWriteMask.Zero
		});
		CreateWorldPipeline();
		CreateSurfacePipeline();
		CreateMaterialPipeline();
		CreateDecalPipeline();
		CreateParticlePipeline();
		CreateLightGradientPipeline();
		_previewLightBuffer = Device.CreateBuffer(new BufferDescription((uint)(256 * Marshal.SizeOf<PreviewLight>()), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, (uint)Marshal.SizeOf<PreviewLight>()));
		_previewLightView = Device.CreateShaderResourceView(_previewLightBuffer);
		Resize(width, height);
	}

	public void Resize(int width, int height)
	{
		if (width > 0 && height > 0 && (width != Width || height != Height))
		{
			Context.ClearState();
			Context.Flush();
			_backView?.Dispose();
			_back?.Dispose();
			_swap.ResizeBuffers(2u, (uint)width, (uint)height, Format.B8G8R8A8_UNorm, SwapChainFlags.None).CheckError();
			_back = _swap.GetBuffer<ID3D11Texture2D>(0u);
			_backView = Device.CreateRenderTargetView(_back);
			Width = width;
			Height = height;
		}
	}

	public bool ResizeScene(int width, int height)
	{
		width = Math.Clamp(width, 1, 8192);
		height = Math.Clamp(height, 1, 8192);
		if (width == SceneWidth && height == SceneHeight)
		{
			return false;
		}
		Context.ClearState();
		SceneTexture?.Dispose();
		_sceneView?.Dispose();
		_scene?.Dispose();
		_multisampled?.Dispose();
		_multisampled = null;
		_depthView?.Dispose();
		_depthRead?.Dispose();
		_depthSource?.Dispose();
		_stencilSource?.Dispose();
		_depth?.Dispose();
		_scene = Device.CreateTexture2D(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1u, 1u, null, BindFlags.ShaderResource | BindFlags.RenderTarget);
		SceneTexture = Device.CreateShaderResourceView(_scene);
		SampleDescription sampleDescription = new SampleDescription((uint)SampleCount, 0u);
		if (SampleCount > 1)
		{
			ID3D11Device device = Device;
			Texture2DDescription description = new Texture2DDescription
			{
				Width = (uint)width,
				Height = (uint)height,
				MipLevels = 1u,
				ArraySize = 1u,
				Format = Format.B8G8R8A8_UNorm,
				SampleDescription = sampleDescription,
				BindFlags = BindFlags.RenderTarget
			};
			_multisampled = device.CreateTexture2D(in description);
			_sceneView = Device.CreateRenderTargetView(_multisampled);
		}
		else
		{
			_sceneView = Device.CreateRenderTargetView(_scene);
		}
		_depth = Device.CreateTexture2D(new Texture2DDescription
		{
			Width = (uint)width,
			Height = (uint)height,
			MipLevels = 1u,
			ArraySize = 1u,
			Format = Format.R32G8X24_Typeless,
			SampleDescription = sampleDescription,
			BindFlags = (BindFlags.ShaderResource | BindFlags.DepthStencil)
		});
		bool flag = SampleCount > 1;
		DepthStencilViewDimension viewDimension = (flag ? DepthStencilViewDimension.Texture2DMultisampled : DepthStencilViewDimension.Texture2D);
		ShaderResourceViewDimension viewDimension2 = (flag ? ShaderResourceViewDimension.Texture2DMultisampled : ShaderResourceViewDimension.Texture2D);
		_depthView = Device.CreateDepthStencilView(_depth, new DepthStencilViewDescription
		{
			Format = Format.D32_Float_S8X24_UInt,
			ViewDimension = viewDimension
		});
		_depthRead = Device.CreateDepthStencilView(_depth, new DepthStencilViewDescription
		{
			Format = Format.D32_Float_S8X24_UInt,
			ViewDimension = viewDimension,
			Flags = (DepthStencilViewFlags.ReadOnlyDepth | DepthStencilViewFlags.ReadOnlyStencil)
		});
		_depthSource = Device.CreateShaderResourceView(_depth, new ShaderResourceViewDescription
		{
			Format = Format.R32_Float_X8X24_Typeless,
			ViewDimension = viewDimension2,
			Texture2D = new Texture2DShaderResourceView
			{
				MostDetailedMip = 0u,
				MipLevels = 1u
			}
		});
		_stencilSource = Device.CreateShaderResourceView(_depth, new ShaderResourceViewDescription
		{
			Format = Format.X32_Typeless_G8X24_UInt,
			ViewDimension = viewDimension2,
			Texture2D = new Texture2DShaderResourceView
			{
				MostDetailedMip = 0u,
				MipLevels = 1u
			}
		});
		SceneWidth = width;
		SceneHeight = height;
		return true;
	}

	public void SetMesh(MeshAsset? mesh)
	{
		ClearWorld();
		_singleColors = mesh?.AppearanceColors?.GetValueOrDefault("default");
		Context.ClearState();
		foreach (GpuPart part in _parts)
		{
			part.Dispose();
		}
		_parts.Clear();
		MeshGpuBytes = 0L;
		Model = Matrix4x4.Identity;
		if ((object)mesh == null)
		{
			return;
		}
		try
		{
			MeshPart[] parts = mesh.Parts;
			foreach (MeshPart meshPart in parts)
			{
				meshPart.Validate();
				ID3D11Buffer iD3D11Buffer = Device.CreateBuffer(meshPart.Vertices, BindFlags.VertexBuffer);
				try
				{
					ID3D11Buffer indices = Device.CreateBuffer(meshPart.Indices, BindFlags.IndexBuffer);
					var (uv, surface) = SurfaceBuffers(mesh, _parts.Count);
					_parts.Add(new GpuPart(iD3D11Buffer, indices, (uint)meshPart.Indices.Length, meshPart.LodMask, _parts.Count, uv, surface)
					{
						OneSided = meshPart.OneSided
					});
				}
				catch
				{
					iD3D11Buffer.Dispose();
					throw;
				}
				MeshGpuBytes += meshPart.CpuBytes;
			}
		}
		catch
		{
			foreach (GpuPart part2 in _parts)
			{
				part2.Dispose();
			}
			_parts.Clear();
			MeshGpuBytes = 0L;
			throw;
		}
	}

	public void RenderScene(SceneCamera camera, uint lod, bool[] visible)
	{
		if ((object)_sceneView == null)
		{
			return;
		}
		Context.ClearState();
		Context.OMSetRenderTargets(_sceneView, _depthView);
		Context.ClearRenderTargetView(_sceneView, new Color4(0.047f, 0.063f, 0.085f));
		Context.ClearDepthStencilView(_depthView, DepthStencilClearFlags.Depth | DepthStencilClearFlags.Stencil, 0f, 0);
		Context.RSSetViewport(0f, 0f, SceneWidth, SceneHeight);
		if (_worldInstances != null)
		{
			CameraFrame frame = camera.GetFrame((float)SceneWidth / (float)SceneHeight, CameraRelative);
			UpdateLighting(frame, Atmosphere);
			UploadPreviewLights(frame);
			if (Atmosphere || GameMaterials)
			{
				DrawSky();
			}
			BeginGeometry();
			RenderWorld(frame);
			DrawPuppets(frame);
			DrawLines(frame);
		}
		else
		{
			Matrix4x4 viewProjection = camera.View * camera.Projection((float)SceneWidth / (float)SceneHeight);
			UpdateLighting(new CameraFrame(Vector3.Zero, camera.View, camera.Projection((float)SceneWidth / (float)SceneHeight)), atmosphere: false);
			BeginGeometry();
			Matrix4x4.Invert(Model, out var result);
			Constants value = new Constants
			{
				Model = Model,
				ViewProjection = viewProjection,
				Normal = Matrix4x4.Transpose(result),
				Color = new Vector4(0.56f, 0.68f, 0.73f, 1f)
			};
			Context.UpdateSubresource(in value, _constants);
			DrawCalls = 0;
			DrawnTriangles = 0L;
			bool surfaced = false;
			Vector4 color = value.Color;
			Vector4 vector = color;
			for (int i = 0; i < _parts.Count; i++)
			{
				GpuPart gpuPart = _parts[i];
				if (gpuPart.LodMask == lod && (i >= visible.Length || visible[i]))
				{
					Vector4[] singleColors = _singleColors;
					Vector4 vector2 = ((singleColors != null && gpuPart.Index < singleColors.Length && singleColors[gpuPart.Index].W > 0f) ? new Vector4(MathF.Pow(Math.Clamp(singleColors[gpuPart.Index].X, 0f, 1f), 0.45454544f), MathF.Pow(Math.Clamp(singleColors[gpuPart.Index].Y, 0f, 1f), 0.45454544f), MathF.Pow(Math.Clamp(singleColors[gpuPart.Index].Z, 0f, 1f), 0.45454544f), 1f) : color);
					if (vector2 != vector)
					{
						value.Color = vector2;
						Context.UpdateSubresource(in value, _constants);
						vector = vector2;
					}
					UseSurface(ref surfaced, ShowSurfaces ? gpuPart : null, instanced: false);
					Context.IASetVertexBuffer(0u, gpuPart.Vertices, 24u);
					Context.IASetIndexBuffer(gpuPart.Indices, Format.R32_UInt, 0u);
					Context.DrawIndexed(gpuPart.Count, 0u, 0);
					DrawCalls++;
					DrawnTriangles += (int)gpuPart.Count / 3;
				}
			}
			UseSurface(ref surfaced, null, instanced: false);
			if (Particles.Count > 0 && MaterialSource != null)
			{
				CameraFrame frame2 = new CameraFrame(Vector3.Zero, camera.View, camera.Projection((float)SceneWidth / (float)SceneHeight));
				Matrix4x4.Invert(frame2.View, out var result2);
				Vector3 translation = result2.Translation;
				_frameNumber++;
				PumpMaterials();
				ID3D11DeviceContext context = Context;
				InstanceFrame value2 = new InstanceFrame
				{
					ViewProjection = frame2.ViewProjection,
					Eye = new Vector4(translation, 1f / (float)Math.Max(1, SceneWidth)),
					Origin = new Vector4(Vector3.Zero, 1f / (float)Math.Max(1, SceneHeight))
				};
				context.UpdateSubresource(in value2, _instanceFrame);
				DrawParticles(frame2, translation);
			}
			CameraFrame frame3 = new CameraFrame(Vector3.Zero, camera.View, camera.Projection((float)SceneWidth / (float)SceneHeight));
			DrawPuppets(frame3);
			if (Puppets.Count > 0)
			{
				DrawLines(frame3);
			}
		}
		if ((object)_multisampled != null)
		{
			Context.ResolveSubresource(_scene, 0u, _multisampled, 0u, Format.B8G8R8A8_UNorm);
		}
	}

	private void BeginGeometry()
	{
		Context.RSSetState(Wireframe ? _wireframe : _rasterizer);
		Context.OMSetDepthStencilState(_depthState);
		Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		Context.IASetInputLayout(_layout);
		Context.VSSetShader(_vs);
		Context.PSSetShader(_ps);
		Context.VSSetConstantBuffer(0u, _constants);
		Context.PSSetConstantBuffer(1u, _lighting);
		Context.PSSetShaderResource(3u, _previewLightView);
	}

	private void UpdateLighting(CameraFrame frame, bool atmosphere)
	{
		Matrix4x4.Invert(frame.View, out var result);
		Matrix4x4.Invert(frame.ViewProjection, out var result2);
		Lighting value = new Lighting
		{
			InverseViewProjection = result2,
			EyeFog = new Vector4(result.Translation, atmosphere ? (1f / Math.Max(FogDistance, 1f)) : 0f),
			Sun = new Vector4(Vector3.Transform(Vector3.Normalize(new Vector3(0.45f, 0.78f, 0.42f)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, _sunYaw)), (Shading == SceneShading.Tinted) ? 1 : 0),
			Horizon = new Vector4(0.62f, 0.66f, 0.72f, 1f),
			Zenith = new Vector4(0.2f, 0.31f, 0.47f, 1f),
			Ground = new Vector4(0.2f, 0.19f, 0.19f, 1f),
			LightInfo = new Vector4(_previewCount, (NightPreview && _worldInstances != null) ? 1 : 0, Math.Max(0f, DrawDistance), 0f)
		};
		if (value.LightInfo.Y > 0.5f)
		{
			value.Horizon = new Vector4(0.035f, 0.04f, 0.06f, 1f);
			value.Zenith = new Vector4(0.01f, 0.013f, 0.025f, 1f);
			value.Ground = new Vector4(0.02f, 0.02f, 0.025f, 1f);
		}
		Context.UpdateSubresource(in value, _lighting);
	}

	private void DrawSky()
	{
		Context.RSSetState(_rasterizer);
		Context.OMSetDepthStencilState(_skyDepth);
		Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		Context.IASetInputLayout(null);
		Context.VSSetShader(_skyVs);
		Context.PSSetShader(_skyPs);
		Context.PSSetConstantBuffer(1u, _lighting);
		Context.Draw(3u, 0u);
	}

	public void BeginUi()
	{
		Context.ClearState();
		Context.OMSetRenderTargets(_backView);
		Context.ClearRenderTargetView(_backView, new Color4(0.035f, 0.045f, 0.06f));
	}

	public void PresentSceneAsBackground()
	{
		Context.ClearState();
		if ((object)_scene != null && (object)_back != null && SceneWidth == Width && SceneHeight == Height)
		{
			Context.CopyResource(_back, _scene);
		}
		else
		{
			Context.ClearRenderTargetView(_backView, new Color4(0.035f, 0.045f, 0.06f));
		}
		Context.OMSetRenderTargets(_backView);
	}

	public void Present()
	{
		_swap.Present(1u, PresentFlags.None).CheckError();
	}

	public string? RemovedReason()
	{
		try
		{
			Result deviceRemovedReason = Device.DeviceRemovedReason;
			if (deviceRemovedReason.Success)
			{
				return null;
			}
			string value = ((uint)deviceRemovedReason.Code) switch
			{
				2289696773u => "DXGI_ERROR_DEVICE_REMOVED", 
				2289696774u => "DXGI_ERROR_DEVICE_HUNG", 
				2289696775u => "DXGI_ERROR_DEVICE_RESET", 
				2289696800u => "DXGI_ERROR_DRIVER_INTERNAL_ERROR", 
				2289696769u => "DXGI_ERROR_INVALID_CALL", 
				_ => "device lost", 
			};
			return $"{value} 0x{(uint)deviceRemovedReason.Code:X8}";
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			return "device lost (" + ex.GetType().Name + ")";
		}
	}

	public unsafe (byte[] Pixels, int Width, int Height) Capture(bool sceneOnly = false)
	{
		ID3D11Texture2D iD3D11Texture2D = (sceneOnly ? _scene : _back) ?? throw new InvalidOperationException("No frame available.");
		Texture2DDescription description = iD3D11Texture2D.Description;
		description.BindFlags = BindFlags.None;
		description.Usage = ResourceUsage.Staging;
		description.CPUAccessFlags = CpuAccessFlags.Read;
		description.MiscFlags = ResourceOptionFlags.None;
		using ID3D11Texture2D iD3D11Texture2D2 = Device.CreateTexture2D(in description);
		Context.CopyResource(iD3D11Texture2D2, iD3D11Texture2D);
		MappedSubresource mappedSubresource = Context.Map(iD3D11Texture2D2, 0u);
		try
		{
			byte[] array = new byte[checked((int)(description.Width * description.Height * 4))];
			fixed (byte* ptr = array)
			{
				for (int i = 0; i < description.Height; i++)
				{
					Buffer.MemoryCopy((void*)(mappedSubresource.DataPointer + (nint)(i * mappedSubresource.RowPitch)), ptr + i * description.Width * 4, description.Width * 4, description.Width * 4);
				}
			}
			return (Pixels: array, Width: (int)description.Width, Height: (int)description.Height);
		}
		finally
		{
			Context.Unmap(iD3D11Texture2D2, 0u);
		}
	}

	public void Dispose()
	{
		ClearWorld();
		DisposeUploads();
		DisposeRecorders();
		DisposeGpuTiming();
		DisposePuppets();
		Context.ClearState();
		Context.Flush();
		foreach (GpuPart part in _parts)
		{
			part.Dispose();
		}
		_parts.Clear();
		SceneTexture?.Dispose();
		_sceneView?.Dispose();
		_scene?.Dispose();
		_multisampled?.Dispose();
		_depthView?.Dispose();
		_depthRead?.Dispose();
		_depthSource?.Dispose();
		_stencilSource?.Dispose();
		_depth?.Dispose();
		_constants.Dispose();
		_lighting.Dispose();
		_vs.Dispose();
		_ps.Dispose();
		_skyVs.Dispose();
		_skyPs.Dispose();
		_layout.Dispose();
		_rasterizer.Dispose();
		_wireframe.Dispose();
		_cullBack.Dispose();
		_cullMirrored.Dispose();
		_depthState.Dispose();
		_skyDepth.Dispose();
		_instanceVs.Dispose();
		_instanceLayout.Dispose();
		_instanceFrame.Dispose();
		_partColor?.Dispose();
		DisposeLines();
		DisposeSurfaces();
		DisposeMaterials();
		DisposeDecals();
		DisposeParticles();
		DisposeLightGradients();
		DisposeBall();
		_previewLightView.Dispose();
		_previewLightBuffer.Dispose();
		_backView?.Dispose();
		_back?.Dispose();
		_swap.Dispose();
		Context.Dispose();
		Device.Dispose();
		_factory.Dispose();
	}

	public void SetStaticXray(int slot, List<DebugLine>? lines, long version, bool dimmed = true)
	{
		_staticXray[slot] = lines;
		_staticVersion[slot] = ((lines == null) ? 0 : version);
		_staticDimmed[slot] = dimmed;
	}

	public int StaticXrayLines(int slot)
	{
		return _staticXray[slot]?.Count ?? 0;
	}

	private void CreateLinePipeline()
	{
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 VP; };\nstruct Input { float3 position:POSITION; float4 color:COLOR; };\nstruct Output { float4 position:SV_POSITION; float4 color:COLOR; };\nOutput VS(Input v) { Output o; o.position=mul(float4(v.position,1),VP); o.color=v.color; return o; }\nfloat4 PS(Output v):SV_TARGET { return v.color; }", "VS", "NCWE.Lines", "vs_5_0");
		ReadOnlyMemory<byte> readOnlyMemory2 = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 VP; };\nstruct Input { float3 position:POSITION; float4 color:COLOR; };\nstruct Output { float4 position:SV_POSITION; float4 color:COLOR; };\nOutput VS(Input v) { Output o; o.position=mul(float4(v.position,1),VP); o.color=v.color; return o; }\nfloat4 PS(Output v):SV_TARGET { return v.color; }", "PS", "NCWE.Lines", "ps_5_0");
		_lineVs = Device.CreateVertexShader(readOnlyMemory.Span);
		_linePs = Device.CreatePixelShader(readOnlyMemory2.Span);
		_lineLayout = Device.CreateInputLayout(new InputElementDescription[2]
		{
			new InputElementDescription("POSITION", 0u, Format.R32G32B32_Float, 0u, 0u),
			new InputElementDescription("COLOR", 0u, Format.R32G32B32A32_Float, 12u, 0u)
		}, readOnlyMemory.Span);
		_lineDepth = Device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = true,
			DepthWriteMask = DepthWriteMask.Zero,
			DepthFunc = ComparisonFunction.GreaterEqual
		});
		_lineNoDepth = Device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = false,
			DepthWriteMask = DepthWriteMask.Zero
		});
		_lineRasterizer = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.None,
			DepthClipEnable = true,
			AntialiasedLineEnable = true,
			DepthBias = 1500
		});
	}

	private void DrawLines(CameraFrame frame)
	{
		if ((object)_lineVs == null)
		{
			CreateLinePipeline();
		}
		if ((object)_lineBlend == null)
		{
			_lineBlend = Device.CreateBlendState(BlendDescription.NonPremultiplied);
		}
		DrawDim();
		DrawFills(frame);
		Context.OMSetBlendState(_lineBlend);
		DrawStaticXray(frame);
		DrawLineLists(frame);
		Context.OMSetBlendState(null);
	}

	private unsafe void DrawDim()
	{
		if (!(SceneDim <= 0f))
		{
			if ((object)_dimBuffer == null)
			{
				_dimBuffer = Device.CreateBuffer((uint)(3 * Marshal.SizeOf<LineVertex>()), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
			}
			if ((object)_dimFrame == null)
			{
				_dimFrame = Device.CreateBuffer((uint)Marshal.SizeOf<Matrix4x4>(), BindFlags.ConstantBuffer);
			}
			Vector4 color = new Vector4(0.02f, 0.025f, 0.035f, Math.Clamp(SceneDim, 0f, 1f));
			MappedSubresource mappedSubresource = Context.Map(_dimBuffer, 0u, MapMode.WriteDiscard);
			try
			{
				LineVertex* dataPointer = (LineVertex*)mappedSubresource.DataPointer;
				*dataPointer = new LineVertex
				{
					Position = new Vector3(-1f, -1f, 0.5f),
					Color = color
				};
				dataPointer[1] = new LineVertex
				{
					Position = new Vector3(-1f, 3f, 0.5f),
					Color = color
				};
				dataPointer[2] = new LineVertex
				{
					Position = new Vector3(3f, -1f, 0.5f),
					Color = color
				};
			}
			finally
			{
				Context.Unmap(_dimBuffer, 0u);
			}
			Context.UpdateSubresource<Matrix4x4>(Matrix4x4.Identity, _dimFrame);
			Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
			Context.IASetInputLayout(_lineLayout);
			Context.IASetVertexBuffer(0u, _dimBuffer, (uint)Marshal.SizeOf<LineVertex>());
			Context.VSSetShader(_lineVs);
			Context.VSSetConstantBuffer(0u, _dimFrame);
			Context.PSSetShader(_linePs);
			Context.RSSetState(_lineRasterizer);
			Context.OMSetBlendState(_lineBlend);
			Context.OMSetDepthStencilState(_lineNoDepth);
			Context.Draw(3u, 0u);
			Context.OMSetBlendState(null);
		}
	}

	private unsafe void DrawLineLists(CameraFrame frame)
	{
		if (SceneLines.Count == 0 && OverlayLines.Count == 0 && XrayLines.Count == 0)
		{
			return;
		}
		int num = (SceneLines.Count + OverlayLines.Count + XrayLines.Count * 2) * 2;
		if (num > _lineCapacity)
		{
			_lineBuffer?.Dispose();
			_lineCapacity = Math.Max(num, 4096);
			_lineBuffer = Device.CreateBuffer((uint)(_lineCapacity * Marshal.SizeOf<LineVertex>()), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
			_lineScratch = new LineVertex[_lineCapacity];
		}
		int num2 = 0;
		List<DebugLine>[] array = new List<DebugLine>[3] { SceneLines, OverlayLines, XrayLines };
		for (int i = 0; i < array.Length; i++)
		{
			foreach (DebugLine item in array[i])
			{
				_lineScratch[num2++] = new LineVertex
				{
					Position = item.A - frame.Origin,
					Color = item.Color
				};
				_lineScratch[num2++] = new LineVertex
				{
					Position = item.B - frame.Origin,
					Color = item.Color
				};
			}
		}
		foreach (DebugLine xrayLine in XrayLines)
		{
			Vector4 color = xrayLine.Color;
			color.W = xrayLine.Color.W * 0.3f;
			Vector4 color2 = color;
			_lineScratch[num2++] = new LineVertex
			{
				Position = xrayLine.A - frame.Origin,
				Color = color2
			};
			_lineScratch[num2++] = new LineVertex
			{
				Position = xrayLine.B - frame.Origin,
				Color = color2
			};
		}
		MappedSubresource mappedSubresource = Context.Map(_lineBuffer, 0u, MapMode.WriteDiscard);
		try
		{
			fixed (LineVertex* lineScratch = _lineScratch)
			{
				Buffer.MemoryCopy(lineScratch, (void*)mappedSubresource.DataPointer, (long)_lineCapacity * (long)sizeof(LineVertex), (long)num2 * (long)sizeof(LineVertex));
			}
		}
		finally
		{
			Context.Unmap(_lineBuffer, 0u);
		}
		Context.UpdateSubresource<Matrix4x4>(frame.ViewProjection, _instanceFrame);
		Context.IASetPrimitiveTopology(PrimitiveTopology.LineList);
		Context.IASetInputLayout(_lineLayout);
		Context.IASetVertexBuffer(0u, _lineBuffer, (uint)Marshal.SizeOf<LineVertex>());
		Context.VSSetShader(_lineVs);
		Context.VSSetConstantBuffer(0u, _instanceFrame);
		Context.PSSetShader(_linePs);
		Context.RSSetState(_lineRasterizer);
		uint num3 = (uint)(SceneLines.Count * 2);
		uint num4 = (uint)(OverlayLines.Count * 2);
		uint num5 = (uint)(XrayLines.Count * 2);
		if (num3 != 0)
		{
			Context.OMSetDepthStencilState(_lineDepth);
			Context.Draw(num3, 0u);
		}
		if (num5 != 0)
		{
			Context.OMSetDepthStencilState(_lineNoDepth);
			Context.Draw(num5, num3 + num4 + num5);
			Context.OMSetDepthStencilState(_lineDepth);
			Context.Draw(num5, num3 + num4);
		}
		if (num4 != 0)
		{
			Context.OMSetDepthStencilState(_lineNoDepth);
			Context.Draw(num4, num3);
		}
	}

	private unsafe void DrawStaticXray(CameraFrame frame)
	{
		if (!((ReadOnlySpan<long>)_staticVersion.AsSpan()).SequenceEqual((ReadOnlySpan<long>)_uploadedVersion))
		{
			_staticVersion.CopyTo(_uploadedVersion, 0);
			int staticXrayCount = StaticXrayCount;
			int num = (from i in Enumerable.Range(0, _staticXray.Length)
				where _staticDimmed[i]
				select i).Sum((int i) => _staticXray[i]?.Count ?? 0);
			int num2 = (staticXrayCount + num) * 2;
			_xrayCount = staticXrayCount * 2;
			_xrayFaintCount = num * 2;
			if (num2 == 0)
			{
				return;
			}
			if (num2 > _xrayCapacity)
			{
				_xrayBuffer?.Dispose();
				_xrayCapacity = Math.Max(num2 + num2 / 4, 65536);
				_xrayBuffer = Device.CreateBuffer((uint)(_xrayCapacity * Marshal.SizeOf<LineVertex>()), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
			}
			_xrayAnchor = frame.Origin;
			MappedSubresource mappedSubresource = Context.Map(_xrayBuffer, 0u, MapMode.WriteDiscard);
			try
			{
				LineVertex* dataPointer = (LineVertex*)mappedSubresource.DataPointer;
				LineVertex* ptr = dataPointer + staticXrayCount * 2;
				for (int num3 = 0; num3 < _staticXray.Length; num3++)
				{
					List<DebugLine> list = _staticXray[num3];
					if (list == null)
					{
						continue;
					}
					bool flag = _staticDimmed[num3];
					foreach (DebugLine item in list)
					{
						Vector3 position = item.A - _xrayAnchor;
						Vector3 position2 = item.B - _xrayAnchor;
						*(dataPointer++) = new LineVertex
						{
							Position = position,
							Color = item.Color
						};
						*(dataPointer++) = new LineVertex
						{
							Position = position2,
							Color = item.Color
						};
						if (flag)
						{
							Vector4 color = item.Color;
							color.W = item.Color.W * 0.3f;
							Vector4 color2 = color;
							*(ptr++) = new LineVertex
							{
								Position = position,
								Color = color2
							};
							*(ptr++) = new LineVertex
							{
								Position = position2,
								Color = color2
							};
						}
					}
				}
			}
			finally
			{
				Context.Unmap(_xrayBuffer, 0u);
			}
		}
		if (_xrayCount != 0 && (object)_xrayBuffer != null)
		{
			if ((object)_xrayFrame == null)
			{
				_xrayFrame = Device.CreateBuffer((uint)Marshal.SizeOf<Matrix4x4>(), BindFlags.ConstantBuffer);
			}
			Context.UpdateSubresource<Matrix4x4>(Matrix4x4.CreateTranslation(_xrayAnchor - frame.Origin) * frame.ViewProjection, _xrayFrame);
			Context.IASetPrimitiveTopology(PrimitiveTopology.LineList);
			Context.IASetInputLayout(_lineLayout);
			Context.IASetVertexBuffer(0u, _xrayBuffer, (uint)Marshal.SizeOf<LineVertex>());
			Context.VSSetShader(_lineVs);
			Context.VSSetConstantBuffer(0u, _xrayFrame);
			Context.PSSetShader(_linePs);
			Context.RSSetState(_lineRasterizer);
			if (_xrayFaintCount > 0)
			{
				Context.OMSetDepthStencilState(_lineNoDepth);
				Context.Draw((uint)_xrayFaintCount, (uint)_xrayCount);
			}
			Context.OMSetDepthStencilState(_lineDepth);
			Context.Draw((uint)_xrayCount, 0u);
		}
	}

	private void DisposeLines()
	{
		_xrayBuffer?.Dispose();
		_xrayFrame?.Dispose();
		_lineVs?.Dispose();
		_linePs?.Dispose();
		_lineLayout?.Dispose();
		_lineBuffer?.Dispose();
		_lineDepth?.Dispose();
		_lineNoDepth?.Dispose();
		_lineRasterizer?.Dispose();
		_lineBlend?.Dispose();
		_dimBuffer?.Dispose();
		_dimFrame?.Dispose();
		_fillBuffer?.Dispose();
		_fillFrame?.Dispose();
		_overlayFillBuffer?.Dispose();
		_fillBlend?.Dispose();
		_fillRasterizer?.Dispose();
	}

	public static void AddBox(List<DebugLine> lines, Bounds3 local, Matrix4x4 model, Vector4 color)
	{
		Span<Vector3> span = stackalloc Vector3[8];
		for (int i = 0; i < 8; i++)
		{
			span[i] = Vector3.Transform(new Vector3(((i & 1) == 0) ? local.Min.X : local.Max.X, ((i & 2) == 0) ? local.Min.Y : local.Max.Y, ((i & 4) == 0) ? local.Min.Z : local.Max.Z), model);
		}
		ReadOnlySpan<int> readOnlySpan = new int[24]
		{
			0, 1, 2, 3, 4, 5, 6, 7, 0, 2,
			1, 3, 4, 6, 5, 7, 0, 4, 1, 5,
			2, 6, 3, 7
		};
		for (int j = 0; j < readOnlySpan.Length; j += 2)
		{
			lines.Add(new DebugLine(span[readOnlySpan[j]], span[readOnlySpan[j + 1]], color));
		}
	}

	private void CreateDecalPipeline()
	{
		if (Marshal.SizeOf<DecalGpu>() != 160)
		{
			throw new InvalidOperationException("Invalid decal instance layout.");
		}
		string shaderSource = ((SampleCount > 1) ? "#define DECAL_MSAA 1\n" : "") + "cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Layer { float4 color; float4 tile; float4 rough; float4 metal; uint4 flags; };\n// Aux: multilayered, the global normal's UV scale and bias; others, the screen (atlas columns,\n// rows, frames per second, picture read top-down).\ncbuffer Material : register(b3) { float4 BaseScale; float4 UvXform; float4 RoughMetal; float4 Misc; float4 EmissiveColor; float4 Tint; uint4 Flags; float4 Aux; Layer Layers[20]; };\ncbuffer MaterialFrame : register(b4) { float4 TimeExposure; float4 SunColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nTexture2D Baked : register(t1);\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);\nTexture2D BaseTex : register(t4);\nTexture2D NormalTex : register(t5);\nTexture2D RoughTex : register(t6);\nTexture2D MetalTex : register(t7);\nTexture2D EmissiveTex : register(t8);\nTexture2D DetailColorTex : register(t9);\nTexture2D DetailNormalTex : register(t10);\nTexture2D DetailRoughTex : register(t11);\nTexture2DArray<float> MaskArray : register(t4);\nTexture2D GlobalNormalTex : register(t5);\nTexture2D TerrainTint : register(t6);\nTexture2D LayerColor[20] : register(t8);\nTexture2D LayerNormal[20] : register(t28);\nTexture2D LayerRough[20] : register(t48);\nTexture2D LayerMetal[20] : register(t68);\nSamplerState S : register(s0);\n\nstruct VSIn { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };\nstruct MOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nMOut VS(VSIn v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  MOut o; o.position=mul(float4(world,1),VP); o.world=world; o.uv=v.uv;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // Linear color: selection (w=2) / the part's flat color / the instance tint (display encoded).\n  o.color = i.color.w > 1.5 ? float4(pow(saturate(i.color.rgb),2.2),2) : PartColor.w > 0 ? float4(saturate(PartColor.rgb),1) : float4(pow(saturate(i.color.rgb),2.2),1);\n  return o;\n}\n\nstatic const float PI = 3.14159265;\nfloat3 Lin(float3 c) { return pow(saturate(c), 2.2); }\n// 0 while lighting the terrain: its sky reflection leaves the sun's disk out (a rough ground\n// mirrored it as white spots; its sun highlight is the GGX term's).\nstatic float SunDisk = 1;\nfloat3 SkyLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Lin(Horizon.rgb), Lin(Zenith.rgb), pow(saturate(up), .55)) : lerp(Lin(Horizon.rgb), Lin(Ground.rgb)*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  if (LightInfo.y < .5) sky += (pow(s, 600)*30*SunDisk + pow(s, 12)*.15) * float3(1,.92,.8);\n  return sky;\n}\nfloat D_GGX(float NoH, float a) { float a2=a*a; float d=NoH*NoH*(a2-1)+1; return a2/(PI*d*d+1e-7); }\nfloat V_Smith(float NoV, float NoL, float a) { float k=a*.5; return .25/((NoV*(1-k)+k)*(NoL*(1-k)+k)+1e-5); }\nfloat3 F_Schlick(float3 f0, float c) { return f0 + (1-f0)*pow(1-c, 5); }\nfloat3 EnvBRDF(float3 f0, float rough, float NoV) {\n  const float4 c0 = float4(-1, -.0275, -.572, .022); const float4 c1 = float4(1, .0425, 1.04, -.04);\n  float4 r = rough*c0 + c1; float a004 = min(r.x*r.x, exp2(-9.28*NoV))*r.x + r.y;\n  float2 ab = float2(-1.04, 1.04)*a004 + r.zw; return f0*ab.x + ab.y;\n}float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// The linear colour that Display() turns into the sky as SkyShader draws it in a direction\n// (the tone curve run backwards): what a surface nearing the draw distance goes to, so that\n// nothing shows where it stops.\nfloat3 BackdropLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Horizon.rgb, Zenith.rgb, pow(saturate(up), .55)) : lerp(Horizon.rgb, Ground.rgb*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  sky += (pow(s, 180)*.9 + pow(s, 12)*.12)*float3(1,.92,.78);\n  float3 y = pow(clamp(sky, 0, .995), 2.2);\n  float3 p = .59*y - .03, q = 2.43*y - 2.51;\n  return (-p - sqrt(max(p*p - .56*q*y, 0)))/(2*q)/TimeExposure.y;\n}\n// Every pixel stage ends here: the draw distance cuts first, then the distance fog; a\n// surface nearing the draw distance goes to the backdrop's colour whatever the fog.\nfloat3 Fog(float3 c, float3 world) {\n  ClipFar(world);\n  float3 view = world - EyeFog.xyz; float d = length(view);\n  float gone = ClipGone(d);\n  if (EyeFog.w <= 0 && gone <= 0) return c;\n  float3 dir = view/max(d,1e-3);\n  if (EyeFog.w > 0) c = lerp(c, SkyLinear(dir), saturate(1-exp(-d*EyeFog.w)));\n  return gone > 0 ? lerp(c, BackdropLinear(dir), gone) : c;\n}\n// Sun and sky by day; by night, a faint sky and the placed and game lights.\nfloat3 Light(float3 albedo, float3 n, float rough, float metal, float3 world) {\n  float3 V = normalize(EyeFog.xyz - world); float NoV = saturate(dot(n,V)) + 1e-4;\n  float3 diffuse = albedo*(1-metal); float3 f0 = lerp(.04, albedo, metal);\n  float a = max(rough*rough, .003);\n  float3 R = reflect(-V, n);\n  float3 c = 0;\n  if (LightInfo.y > .5) {\n    c = diffuse*float3(.02,.024,.035) + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*.5;\n    // The nearest 160 lights (sorted by the host), with a light Blinn-Phong highlight:\n    // every textured pixel runs this loop.\n    uint count=min((uint)LightInfo.x, 160u);\n    float power = clamp(2/(a*a) - 2, 1, 2048), norm = (power + 8)/(8*PI);\n    for (uint i=0;i<count;i++) {\n      PreviewLight l=PreviewLights[i];\n      float3 L=l.position-world; float d2=dot(L,L);\n      if (d2>=l.radius*l.radius) continue;\n      float d=sqrt(d2); L/=max(d,1e-3);\n      float w=saturate(1-d2*d2/(l.radius*l.radius*l.radius*l.radius)); w*=w;\n      float cone=1; if (l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n      float NoL=saturate(dot(n,L));\n      float spec=pow(saturate(dot(n,normalize(V+L))), power)*norm;\n      c += (diffuse/PI + f0*spec)*l.color*(w/(d2+1))*NoL*cone*PI;\n    }\n    return c;\n  }\n  float3 L = Sun.xyz; float NoL = saturate(dot(n,L)); float3 H = normalize(V+L);\n  float3 spec = D_GGX(saturate(dot(n,H)),a)*V_Smith(NoV,NoL,a)*F_Schlick(f0,saturate(dot(V,H)));\n  c = (diffuse/PI + spec)*SunColor.rgb*NoL;\n  float3 skyIrradiance = lerp(Lin(Ground.rgb)*.8, Lin(Zenith.rgb)*1.6 + Lin(Horizon.rgb)*.6, n.y*.5+.5);\n  c += diffuse*skyIrradiance + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*(1-rough*.5);\n  return c;\n}\nfloat3 Aces(float3 x) { return saturate((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14)); }\nfloat3 Display(float3 c) { return pow(Aces(c*TimeExposure.y), 1/2.2); }\nfloat3 Selected(float3 c, float4 color) { return color.w > 1.5 ? lerp(c, color.rgb*1.4, .55) : c; }\n\n// Tangent frame from screen-space derivatives (no tangents in the vertex data).\nfloat3 Perturb(float3 N, float3 p, float2 uv, float3 tn) {\n  float3 dp1 = ddx(p), dp2 = ddy(p); float2 duv1 = ddx(uv), duv2 = ddy(uv);\n  float3 dp2perp = cross(dp2, N), dp1perp = cross(N, dp1);\n  float3 T = dp2perp*duv1.x + dp1perp*duv2.x; float3 B = dp2perp*duv1.y + dp1perp*duv2.y;\n  float invmax = rsqrt(max(max(dot(T,T), dot(B,B)), 1e-20));\n  return normalize(T*invmax*tn.x - B*invmax*tn.y + N*tn.z);\n}\nfloat3 TangentNormal(float4 s, float strength) { float2 xy = (s.xy*2-1)*strength; return normalize(float3(xy, sqrt(saturate(1-dot(xy,xy))) + 1e-3)); }\n\n// Screens: the picture top-down; an atlas shows one frame at a time.\nfloat2 ScreenUv(float2 uv) {\n  if (Aux.w > .5) uv.y = 1 - uv.y;\n  if (Aux.x*Aux.y > 1.5) {\n    uint columns = max((uint)Aux.x, 1u), rows = max((uint)Aux.y, 1u);\n    uint frame = (uint)(TimeExposure.x*Aux.z) % (columns*rows);\n    uv = (frac(uv) + float2(frame % columns, frame / columns))/float2(columns, rows);\n  }\n  return uv;\n}\n\n// Multilayer levels: (In.x, In.y, Out.x, Out.y).\nfloat Level(float x, float4 l) { return lerp(l.w, l.z, saturate((x - l.y)/max(l.x - l.y, 1e-4))); }\n\nstruct Surface { float3 albedo; float alpha; float3 n; float rough; float metal; float3 emissive; };\nSurface Standard(MOut v, bool front) {\n  float2 uv = ScreenUv(v.uv*UvXform.xy + UvXform.zw);\n  uint f = Flags.x;\n  float4 base = (f & 1) ? BaseTex.Sample(S, uv) : float4(1,1,1,1);\n  if (f & 256) base.rgb = v.color.rgb;\n  Surface s;\n  s.alpha = base.a*BaseScale.a;\n  s.albedo = base.rgb*BaseScale.rgb;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (f & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x));\n  s.n = n;\n  s.rough = saturate(((f & 4) ? RoughTex.Sample(S, uv).r : .55)*RoughMetal.x + RoughMetal.y);\n  s.metal = saturate(((f & 8) ? MetalTex.Sample(S, uv).r : 0)*RoughMetal.z + RoughMetal.w);\n  // The Earth: its cloud cover (in the emissive map's place), white and matte over the ground.\n  if (f & 32768) { float cloud = saturate(EmissiveTex.Sample(S, uv).r*Misc.w); s.albedo = lerp(s.albedo, .92, cloud); s.rough = lerp(s.rough, .95, cloud); }\n  // Over a low-resolution bake (bent road pieces, road proxies): the street asphalt\n  // (Layers[0], tiled in world space at Layers[1].color.w metres per UV unit) is drawn where\n  // the bake shows its asphalt (Layers[1].color.rgb); the bake's departures from it (markings,\n  // curbs, sidewalks) brighten or tint it. Projected from above, it fades out on steep faces.\n  float flat = saturate(abs(normalize(v.normal).y)*3 - 2);\n  if ((f & 3584) && flat > 0) {\n    Layer l = Layers[0]; float4 d = Layers[1].color;\n    // Where a proxy's bake is cut out (alpha test), the game draws a generated junction or road\n    // mesh the archives do not ship: on the road's top faces it is plain asphalt here.\n    if (Misc.y > 0 && s.alpha < Misc.y && flat > .5) { s.albedo = d.rgb; s.alpha = 1; }\n    float2 duv = float2(v.world.x + Origin.x, -(v.world.z + Origin.z))/d.w*l.tile.x + l.tile.yz;\n    if (f & 512) {\n      float3 tex = DetailColorTex.Sample(S, duv).rgb, mean = DetailColorTex.SampleLevel(S, duv, 12).rgb;\n      float3 ratio = s.albedo/max(d.rgb, .004);\n      float bright = dot(ratio, float3(.3,.59,.11));\n      ratio = lerp(bright, ratio, .7);\n      // Far from asphalt (curbs, sidewalks, paint): the bake's own color, with the asphalt's grain.\n      float away = saturate((bright - 1.5)/1.5);\n      float3 asphalt = tex*l.color.rgb*min(ratio, 2.5), own = s.albedo*lerp(1, tex/max(mean, .02), .5);\n      s.albedo = lerp(s.albedo, lerp(asphalt, own, away), flat);\n    }\n    if (f & 1024) s.n = normalize(lerp(s.n, Perturb(s.n, v.world, duv, TangentNormal(DetailNormalTex.Sample(S, duv), l.tile.w)), flat));\n    // Real streets mix rougher layers (sand, patches) through their masks: matter than the bare layer.\n    if (f & 2048) s.rough = lerp(s.rough, lerp(saturate(Level(DetailRoughTex.Sample(S, duv).r, l.rough)), .85, .5), flat);\n  }\n  s.emissive = 0;\n  if (Misc.z > 0) {\n    float3 e = EmissiveColor.rgb*Misc.z;\n    if (Flags.z == 4) { e *= (f & 1) ? base.rgb : 1; s.albedo *= .15; }   // emissive kinds: the texture is the light\n    else if (f & 16) e *= EmissiveTex.Sample(S, uv).rgb;\n    s.emissive = e*(LightInfo.y > .5 ? 1.6 : 1);\n  }\n  return s;\n}\n\nfloat4 StandardPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  if (Misc.y > 0) clip(s.alpha - Misc.y);\n  // The sky of the orbital station (16384) stands outside the air: no haze, no draw distance.\n  // The stars are their picture alone, black until it arrives and beyond its edges where it\n  // does not span the sphere (the galaxy's band); the Earth is lit like the rest.\n  if (Flags.x & 16384) {\n    float along = v.uv.y*UvXform.y + UvXform.w;\n    float band = UvXform.y > 1.001 ? saturate(min(along, 1 - along)*12) : 1;\n    float3 sky = Flags.z == 4 ? ((Flags.x & 1) ? s.emissive*band : 0) : Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n    return float4(Display(Selected(sky, v.color)), 1);\n  }\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Decals: the surface's color over what is below, by its alpha.\nfloat4 DecalPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  float a = saturate(s.alpha*Misc.w);\n  if (a < .01) discard;\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color))*a, a);\n}\n\n// Multilayered: per layer, its mask weight (layer 0 covers all) blends its tiled, recolored\n// surface over the layers below. Explicit gradients: sampling happens in dynamic branches.\nstruct LayerSample { float3 c; float2 n; float r; float m; };\nLayerSample SampleLayer(Layer l, Texture2D color, Texture2D normal, Texture2D roughness, Texture2D metalness, float2 p, float2 pdx, float2 pdy) {\n  LayerSample s;\n  float2 luv = p*l.tile.x + l.tile.yz; float2 ldx = pdx*l.tile.x, ldy = pdy*l.tile.x;\n  uint lf = l.flags.x;\n  s.c = ((lf & 1) ? color.SampleGrad(S, luv, ldx, ldy).rgb : .5)*l.color.rgb;\n  s.n = (lf & 2) ? (normal.SampleGrad(S, luv, ldx, ldy).xy*2-1)*l.tile.w : 0;\n  s.r = Level((lf & 4) ? roughness.SampleGrad(S, luv, ldx, ldy).r : .5, l.rough);\n  s.m = Level((lf & 8) ? metalness.SampleGrad(S, luv, ldx, ldy).r : 0, l.metal);\n  return s;\n}\nvoid AddLayerSample(inout LayerSample a, LayerSample s, float w) { a.c += s.c*w; a.n += s.n*w; a.r += s.r*w; a.m += s.m*w; }\n\nfloat4 MultilayerPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv; float2 dx = ddx(uv), dy = ddy(uv);\n  float3 albedo = .5; float2 nxy = 0; float rough = .5, metal = 0;\n  // Terrain (UVs from the position, scale in UvXform.x): the layers seen from above, and from\n  // the sides where the ground is steep; UVs from above alone stretch them into streaks down\n  // slopes. Its detail normals are then bent in world space (dN), not by a UV tangent frame.\n  bool terrain = (Flags.x & 8192) != 0;\n  float3 tw = float3(0, 1, 0), dN = 0;\n  float h = (v.world.y + Origin.y)*UvXform.x;\n  float2 sx = float2(uv.y, -h), sz = float2(uv.x, -h);\n  float2 sxdx = ddx(sx), sxdy = ddy(sx), szdx = ddx(sz), szdy = ddy(sz);\n  if (terrain) { tw = max(abs(normalize(v.normal)) - .45, 0); tw /= tw.x + tw.y + tw.z; }      uint count = Flags.y;\n  [unroll] for (int i = 0; i < 20; i++) {\n    [branch] if ((uint)i < count) {\n      Layer l = Layers[i];\n      float w = i == 0 ? 1 : ((Flags.x & 32) ? MaskArray.SampleGrad(S, float3(uv, i), dx, dy) : 0);\n      w *= l.color.w;\n      [branch] if (w > .002) {\n        LayerSample s = (LayerSample)0, t; float3 d = 0;\n        [branch] if (tw.y > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], uv, dx, dy); AddLayerSample(s, t, tw.y); d += float3(t.n.x, 0, -t.n.y)*tw.y; }\n        [branch] if (tw.x > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sx, sxdx, sxdy); AddLayerSample(s, t, tw.x); d += float3(0, t.n.y, t.n.x)*tw.x; }\n        [branch] if (tw.z > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sz, szdx, szdy); AddLayerSample(s, t, tw.z); d += float3(t.n.x, t.n.y, 0)*tw.z; }\n        w = saturate(w);\n        albedo = lerp(albedo, s.c, w); nxy = lerp(nxy, s.n, w); dN = lerp(dN, d, w); rough = lerp(rough, s.r, w); metal = lerp(metal, s.m, w);\n      }\n    }\n  }\n  if (Flags.x & 4096) albedo *= TerrainTint.SampleGrad(S, uv, dx, dy).rgb*2;\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  if (Flags.x & 64) {\n    float2 g = GlobalNormalTex.SampleGrad(S, uv*Aux.xy + Aux.zw, dx*Aux.x, dy*Aux.y).xy*2-1;\n    // Terrain: the ground's own world normal (game x, y), not a detail over the mesh's slope.\n    if (Flags.x & 128) N = normalize(float3(g.x, sqrt(saturate(1 - dot(g, g))), -g.y));\n    else nxy += g*Misc.x;\n  }\n  // Ground is not metal, nor glossy: the terrain setup's metalness (0.3 to 0.5) and roughness\n  // levels (0.3 at places) gave it a silver, wet sheen the game does not show.\n  if (terrain) { N = normalize(N + dN - N*dot(dN, N)); metal = 0; rough = max(rough, .7); SunDisk = 0; }\n  else N = Perturb(N, v.world, uv, normalize(float3(nxy, 1)));\n  float3 c = Light(albedo, N, saturate(rough), saturate(metal), v.world);\n  SunDisk = 1;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Glass: the sky and the sun reflected (Fresnel), the tint over what is behind.\nfloat4 GlassPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.5));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(abs(dot(n,V)));\n  float F = .04 + .96*pow(1-NoV, 5);\n  float rough = (Flags.x & 4) ? saturate(RoughTex.Sample(S, uv).r*.5) : .05;\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), max(rough*rough,.002))*.25*SunColor.rgb*saturate(dot(n,Sun.xyz)); }\n  else refl *= .35;\n  float opacity = saturate(Misc.w);\n  float3 body = Light(Tint.rgb*.2, n, .2, 0, v.world);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + body*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Water: rolling waves (a few directional ripples), the sky reflected, a deep tint.\nfloat4 WaterPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float t = TimeExposure.x;\n  float3 p = v.world + Origin.xyz;\n  float2 q = p.xz;\n  float2 slope = 0;\n  const float2 dirs[4] = { float2(1,.3), float2(-.4,1), float2(.7,-.8), float2(-1,-.2) };\n  const float freq[4] = { .21, .37, .63, 1.13 };\n  [unroll] for (int i = 0; i < 4; i++) { float2 d = normalize(dirs[i]); float ph = dot(d, q)*freq[i] + t*(1.1 + i*.45); slope += d*cos(ph)*freq[i]*.06/(1+i*.6); }\n  float3 n = normalize(float3(-slope.x, 1, -slope.y));\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  n = normalize(N*n.y + float3(n.x, 0, n.z));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .02 + .98*pow(1-NoV, 5);\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb; }\n  else refl *= .4;\n  float3 deep = Light(Tint.rgb, N, .9, 0, v.world)*.6 + Tint.rgb*.05;\n  float opacity = saturate(Misc.w);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + deep*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Windows: reflective glass over a dim room; at night some rooms are lit (per window).\nfloat4 WindowPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 N = n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.4));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .04 + .96*pow(1-NoV, 5);\n  // The room: the atlas seen a little deeper than the glass (view parallax), blurred.\n  float3 room = float3(.012,.013,.016);\n  if (Flags.x & 16) {\n    float3 tv = float3(dot(-V, normalize(ddx(v.world))), dot(-V, normalize(ddy(v.world))), dot(-V, N));\n    float2 offset = tv.xy/max(abs(tv.z), .25)*.03;\n    room = EmissiveTex.SampleLevel(S, frac(uv*.5) + offset, 1.5).rgb*.35;\n  }\n  float3 cell = floor((v.world + Origin.xyz)*float3(.33,.3,.33));\n  float lit = frac(sin(dot(cell, float3(12.9898,78.233,37.719)))*43758.5453);\n  float3 c;\n  if (LightInfo.y > .5) c = room*(lit > .45 ? Tint.rgb*Misc.z*3 : float3(.05,.06,.08)) + SkyLinear(reflect(-V,n))*F*.4;\n  else {\n    float3 refl = SkyLinear(reflect(-V, n));\n    float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb*saturate(dot(n,Sun.xyz));\n    c = lerp(Light(room, N, .3, 0, v.world) + room*.5, refl, saturate(F + .18));\n  }\n  if (Flags.x & 1) { float4 w = BaseTex.Sample(S, uv); c = lerp(c, Light(w.rgb, n, .6, 0, v.world), w.a*.6); }\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Parts without a game material in Material shading: their flat color, lit the same way.\nstruct FlatIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 FlatPS(FlatIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(v.color.rgb);\n  float3 c = Light(albedo, n, .65, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\nstruct BakedIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 BakedPS(BakedIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  // Cut-out surfaces (custom meshes with alpha cut-out; road bakes are opaque), as SurfacePS.\n  float4 texel = Baked.Sample(S, v.uv);\n  clip(texel.a - .5);\n  float3 albedo = Lin(texel.rgb);\n  if (v.color.w > 1.5) albedo = lerp(albedo, Lin(v.color.rgb), .55);\n  float3 c = Light(albedo, n, .6, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\n#ifdef DECAL_MSAA\nTexture2DMS<float> SceneDepth : register(t12);\nTexture2DMS<uint2> SceneStencil : register(t13);\n#else\nTexture2D<float> SceneDepth : register(t12);\nTexture2D<uint2> SceneStencil : register(t13);\n#endif\nSamplerState ClampS : register(s1);\n// m: box to camera-relative world (rows, translation in w); i: world to box (columns, offset in w).\n// rect: the picture's part (uv scale, offset); for ground paint: repeats per metre of the material\n// and of its wear, the wear's softness. color: linear tint, opacity. params: flags, tiling,\n// mask black and white points. extra: emissive intensity, debug view, objects painted, least facing.\nstruct DIn { float4 m0:DEC0; float4 m1:DEC1; float4 m2:DEC2; float4 i0:DEC3; float4 i1:DEC4; float4 i2:DEC5; float4 rect:DEC6; float4 color:DEC7; float4 params:DEC8; float4 extra:DEC9; uint vertex:SV_VertexID; };\nstruct DOut { float4 position:SV_POSITION; nointerpolation float4 i0:TEXCOORD0; nointerpolation float4 i1:TEXCOORD1; nointerpolation float4 i2:TEXCOORD2;\n  nointerpolation float4 rect:TEXCOORD3; nointerpolation float4 color:TEXCOORD4; nointerpolation float4 params:TEXCOORD5; nointerpolation float4 extra:TEXCOORD6; };\n// The unit cube, faces counter-clockwise seen from outside.\nstatic const uint DecalIndex[36] = { 1,3,7, 1,7,5, 0,6,2, 0,4,6, 2,7,3, 2,6,7, 0,1,5, 0,5,4, 4,5,7, 4,7,6, 0,3,1, 0,2,3 };\nDOut DecalVS(DIn v) {\n  uint c = DecalIndex[v.vertex];\n  float3 l = float3(c & 1, (c >> 1) & 1, (c >> 2) & 1) - .5;\n  float3 world = l.x*v.m0.xyz + l.y*v.m1.xyz + l.z*v.m2.xyz + float3(v.m0.w, v.m1.w, v.m2.w);\n  // Ground is drawn pushed away along the view ray (the instance shader): the box's faces go\n  // as far, on the same pixels, or a thin box seen from above would end in front of its ground.\n  float3 away = world - Eye.xyz; float distance = max(length(away), 1e-3); world += away/distance*(.35 + distance*.004);\n  DOut o; o.position = mul(float4(world, 1), VP);\n  o.i0 = v.i0; o.i1 = v.i1; o.i2 = v.i2; o.rect = v.rect; o.color = v.color; o.params = v.params; o.extra = v.extra;\n  return o;\n}\n// Gradients across a depth edge are meaningless: capped, so the edge samples a coarse mip, not noise.\nvoid CapGradients(inout float2 dx, inout float2 dy, float limit) {\n  float g = max(dot(dx, dx), dot(dy, dy));\n  if (g > limit*limit) { float s = limit*rsqrt(g); dx *= s; dy *= s; }\n}\nfloat4 DecalBoxPS(DOut v\n#ifdef DECAL_MSAA\n  , uint sampleIndex : SV_SampleIndex\n#endif\n) : SV_TARGET {\n  int2 pixel = int2(v.position.xy);\n#ifdef DECAL_MSAA\n  float depth = SceneDepth.Load(pixel, sampleIndex); uint mark = SceneStencil.Load(pixel, sampleIndex).g;\n#else\n  float depth = SceneDepth.Load(int3(pixel, 0)); uint mark = SceneStencil.Load(int3(pixel, 0)).g;\n#endif\n  // Nothing was drawn there (the sky).\n  if (depth <= 0) discard;\n  // The surface under the pixel, camera-relative (Eye.w, Origin.w: one over the view's size).\n  float2 ndc = v.position.xy*float2(Eye.w, Origin.w)*float2(2, -2) + float2(-1, 1);\n  float4 h = mul(float4(ndc, depth, 1), InverseVP);\n  float3 p = h.xyz/h.w;\n  // Ground (stencil 1) was drawn pushed away along the view ray (.35 m plus 0.4 % of its\n  // distance, see the instance shader): back to where its surface is.\n  bool ground = (mark & 1) != 0; uint kind = mark >> 1;\n  if (ground) { float3 d = p - Eye.xyz; float pushed = max(length(d), 1e-3); p = Eye.xyz + d/pushed*max((pushed - .35)/1.004, 0); }\n  float3 l = float3(dot(p, v.i0.xyz) + v.i0.w, dot(p, v.i1.xyz) + v.i1.w, dot(p, v.i2.xyz) + v.i2.w);\n  float3 dpx = ddx(p), dpy = ddy(p);\n  if (v.extra.y > 2.5) return ground ? float4(0, .5*saturate(1 - abs(l.z)), .5*saturate(abs(l.z) - 1), .5) : float4(.5, 0, .5*saturate(abs(l.z)), .5);\n  if (any(abs(l) > .5)) discard;\n  if (v.extra.y > 1.5) return ground ? float4(0, .5, 0, .5) : float4(.5, 0, .5, .5);\n  if (v.extra.y > .5) return float4(.5, 0, .5, .5);\n  uint flags = (uint)v.params.x;\n  // The objects it paints: the static ones (not what the game moves: characters 12-15 and 21,\n  // skinned 20, vehicles 24, weapons 25, enemies 27 and up), one type only, all, or the moved ones.\n  bool moved = (kind >= 12 && kind <= 15) || kind == 20 || kind == 21 || kind == 24 || kind == 25 || kind >= 27;\n  if (v.extra.z > .5 ? kind != (uint)(v.extra.z - .5) : v.extra.z > -.5 ? moved : v.extra.z < -1.5 && !moved) discard;\n  // The surface's own normal, from its neighbours on screen, facing the camera.\n  float3 n = normalize(cross(dpy, dpx));\n  if (dot(n, EyeFog.xyz - p) < 0) n = -n;\n  float a = v.color.a;\n  // The picture is seen from the box's +Z: a surface turned away from it (the other face of\n  // the wall) or, past the node's threshold, too much along the projection is left bare.\n  float turned = dot(n, normalize(v.i2.xyz));\n  if (v.extra.w > -1) a *= smoothstep(v.extra.w - .04, v.extra.w + .04, turned);\n  // A face along the projection would smear the picture into streaks: left bare.\n  float facing = abs(turned);\n  if (!(flags & 32)) a *= smoothstep(.12, .3, facing);\n  // The picture: u along the box's x, v along its y (game textures are stored bottom row first).\n  float2 base = float2(l.x + .5, l.y + .5);\n  float2 uv = base*v.rect.xy + v.rect.zw;\n  float2 dx = ddx(uv), dy = ddy(uv); CapGradients(dx, dy, .04);\n  float2 mdx = ddx(base), mdy = ddy(base); CapGradients(mdx, mdy, .04);\n  // A ground material (terrain decals), shaped by the mask below: laid like the ground's own,\n  // by where the point is in the world (the origin's part kept apart, for precision).\n  float2 flat = float2(p.x, p.z);\n  float2 tuv = flat*v.rect.x + frac(Origin.xz*v.rect.x); float2 tdx = ddx(flat)*v.rect.x, tdy = ddy(flat)*v.rect.x; CapGradients(tdx, tdy, .5);\n  float4 tex;\n  if (flags & 8) { tex = BaseTex.SampleGrad(S, tuv, tdx, tdy); tex.a = 1; tex.rgb *= 2; }\n  else tex = BaseTex.SampleGrad(ClampS, uv, dx, dy);\n  float3 albedo = tex.rgb;\n  if (flags & 4) albedo = RoughTex.SampleLevel(ClampS, float2(tex.r, .5), 0).rgb;\n  if (flags & 1) { a *= tex.r; albedo = 1; } else a *= tex.a;\n  float shape = 1;\n  if (flags & 2) {\n    float m = NormalTex.SampleGrad(ClampS, base, mdx, mdy).r;\n    shape = saturate((m - v.params.z)/max(v.params.w - v.params.z, 1e-3));\n  }\n  // Worn paint: where the mask is weak, only the heights of the wear texture keep it.\n  if (flags & 64) {\n    float2 wdx = ddx(flat)*v.rect.y, wdy = ddy(flat)*v.rect.y; CapGradients(wdx, wdy, .5);\n    float height = MetalTex.SampleGrad(S, flat*v.rect.y + frac(Origin.xz*v.rect.y), wdx, wdy).a;\n    shape = saturate((height - (1 - shape))/v.rect.z);\n  }\n  a *= shape;\n  if (a < .004) discard;\n  albedo *= v.color.rgb;\n  float3 c = Light(albedo, n, .8, 0, p);\n  if (v.extra.x > 0) c += albedo*v.extra.x*(LightInfo.y > .5 ? 1.6 : 1);\n  if (flags & 16) c = lerp(c, Lin(float3(1, .78, .18))*1.4, .4);\n  return float4(Display(Fog(c, p))*a, a);\n}";
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile(shaderSource, "DecalVS", "NCWE.Decal", "vs_5_0");
		_decalVs = Device.CreateVertexShader(readOnlyMemory.Span);
		_decalBoxPs = Device.CreatePixelShader(Compiler.Compile(shaderSource, "DecalBoxPS", "NCWE.Decal", "ps_5_0").Span);
		InputElementDescription[] array = new InputElementDescription[10];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = new InputElementDescription("DEC", (uint)i, Format.R32G32B32A32_Float, (uint)(i * 16), 0u, InputClassification.PerInstanceData, 1u);
		}
		_decalLayout = Device.CreateInputLayout(array, readOnlyMemory.Span);
		_decalBoxRasterizer = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.Front,
			FrontCounterClockwise = true,
			DepthClipEnable = true,
			MultisampleEnable = (SampleCount > 1)
		});
		_decalBoxDepth = Device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = true,
			DepthWriteMask = DepthWriteMask.Zero,
			DepthFunc = ComparisonFunction.LessEqual
		});
		_decalSampler = Device.CreateSamplerState(new SamplerDescription
		{
			Filter = Filter.Anisotropic,
			AddressU = TextureAddressMode.Clamp,
			AddressV = TextureAddressMode.Clamp,
			AddressW = TextureAddressMode.Clamp,
			MaxAnisotropy = 8u,
			ComparisonFunc = ComparisonFunction.Never,
			MinLOD = 0f,
			MaxLOD = float.MaxValue
		});
	}

	private void DisposeDecals()
	{
		_decalInstances?.Dispose();
		_decalVs?.Dispose();
		_decalBoxPs?.Dispose();
		_decalLayout?.Dispose();
		_decalBoxRasterizer?.Dispose();
		_decalBoxDepth?.Dispose();
		_decalSampler?.Dispose();
	}

	public void SetDecals(IReadOnlyList<RenderDecalGroup> groups)
	{
		PreparedDecals[] array = new PreparedDecals[groups.Count];
		int num = 0;
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (groups[i].Prepared as PreparedDecals) ?? ((PreparedDecals)(groups[i].Prepared = Prepare(groups[i].Items)));
			num += array[i].Items.Length;
		}
		_decalGroups = array;
		DecalCount = num;
	}

	private PreparedDecals Prepare(RenderDecal[] decals)
	{
		List<PreparedDecal> list = new List<PreparedDecal>(decals.Length);
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		float num = 0f;
		foreach (RenderDecal renderDecal in decals)
		{
			Matrix4x4 transform = renderDecal.Transform;
			bool flag = renderDecal.FlipHorizontal;
			if (transform.GetDeterminant() < 0f)
			{
				transform.M11 = 0f - transform.M11;
				transform.M12 = 0f - transform.M12;
				transform.M13 = 0f - transform.M13;
				flag = !flag;
			}
			if (Matrix4x4.Invert(transform, out var result) && float.IsFinite(result.M11))
			{
				Vector3 value = new Vector3(transform.M11, transform.M12, transform.M13);
				Vector3 value2 = new Vector3(transform.M21, transform.M22, transform.M23);
				Vector3 value3 = new Vector3(transform.M31, transform.M32, transform.M33);
				float num2 = (Vector3.Abs(value) + Vector3.Abs(value2) + Vector3.Abs(value3)).Length() * 0.5f;
				if (num2 > 0.0001f && float.IsFinite(num2))
				{
					Vector3 translation = transform.Translation;
					list.Add(new PreparedDecal(renderDecal, translation, num2, transform, result, flag));
					vector = Vector3.Min(vector, translation - new Vector3(num2));
					vector2 = Vector3.Max(vector2, translation + new Vector3(num2));
					num = MathF.Max(num, (renderDecal.HideDistance > 0f) ? renderDecal.HideDistance : float.MaxValue);
				}
			}
		}
		if (list.Count != 0)
		{
			return new PreparedDecals(list.ToArray(), (vector + vector2) * 0.5f, (vector2 - vector).Length() * 0.5f, num);
		}
		return new PreparedDecals(Array.Empty<PreparedDecal>(), default, 0f, 0f);
	}

	private DecalMaterial? DecalMaterialFor(ulong hash, IMaterialSource source)
	{
		if (_decalEntries.TryGetValue(hash, out DecalEntry value))
		{
			return value.Material;
		}
		if (_decalLoads >= 8)
		{
			return null;
		}
		_decalEntries[hash] = new DecalEntry();
		_decalLoads++;
		CancellationToken token = _materialCancel.Token;
		Task.Run(async () =>
		{
			DecalMaterial item;
			try
			{
				item = await source.ReadDecalAsync(hash, token).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception)
			{
				item = null;
			}
			_decalArrivals.Enqueue((hash, item));
		});
		return null;
	}

	private unsafe bool DrawDecals(CameraFrame frame, Vector3 eye)
	{
		DecalsDrawn = 0;
		DecalDraws = 0;
		(ulong, DecalMaterial) result;
		while (_decalArrivals.TryDequeue(out result))
		{
			_decalLoads--;
			if (_decalEntries.TryGetValue(result.Item1, out DecalEntry value))
			{
				value.Material = result.Item2;
				value.Loading = false;
			}
		}
		if (ShowDecals && !Wireframe)
		{
			IMaterialSource materialSource = MaterialSource;
			if (materialSource != null && _decalGroups.Length != 0 && (object)_depthRead != null && (object)_depthSource != null && (object)_stencilSource != null && !(DecalRange <= 0f))
			{
				Vector3 value2 = eye + frame.Origin;
				ViewFrustum viewFrustum = new ViewFrustum(frame.ViewProjection);
				float num = ((DrawDistance > 0f) ? MathF.Min(DecalRange, DrawDistance) : DecalRange);
				_decalVisible.Clear();
				PreparedDecals[] decalGroups = _decalGroups;
				foreach (PreparedDecals preparedDecals in decalGroups)
				{
					if (preparedDecals.Items.Length == 0 || Vector3.Distance(value2, preparedDecals.Center) - preparedDecals.Radius > MathF.Min(num, preparedDecals.Reach))
					{
						continue;
					}
					PreparedDecal[] items = preparedDecals.Items;
					foreach (PreparedDecal preparedDecal in items)
					{
						float num2 = ((preparedDecal.Source.HideDistance > 0f) ? MathF.Min(num, preparedDecal.Source.HideDistance) : num);
						float num3 = Vector3.Distance(value2, preparedDecal.Center) - preparedDecal.Radius;
						if (!(num3 > num2) && viewFrustum.Intersects(new InstanceBounds(preparedDecal.Center, new Vector3(preparedDecal.Radius)), frame.Origin))
						{
							DecalMaterial decalMaterial = DecalMaterialFor(preparedDecal.Source.Material, materialSource);
							if ((object)decalMaterial != null)
							{
								_decalVisible.Add((preparedDecal, decalMaterial, Math.Clamp((num2 - num3) / MathF.Max(num2 * 0.1f, 0.5f), 0f, 1f)));
							}
						}
					}
				}
				if (_decalVisible.Count == 0)
				{
					return false;
				}
				_decalVisible.Sort(((PreparedDecal Decal, DecalMaterial Material, float Fade) a, (PreparedDecal Decal, DecalMaterial Material, float Fade) b) =>
				{
					int num8 = a.Decal.Source.Order.CompareTo(b.Decal.Source.Order);
					return (num8 == 0) ? string.CompareOrdinal(a.Material.Key, b.Material.Key) : num8;
				});
				if (_decalScratch.Length < _decalVisible.Count)
				{
					_decalScratch = new DecalGpu[Math.Max(_decalVisible.Count, _decalScratch.Length * 2)];
				}
				List<(DecalMaterial, int, int)> decalRuns = _decalRuns;
				decalRuns.Clear();
				int num4 = 0;
				DecalMaterial decalMaterial2 = null;
				bool flag = false;
				Vector3 origin = frame.Origin;
				bool pending;
				foreach (var (preparedDecal2, decalMaterial3, num5) in _decalVisible)
				{
					if ((object)decalMaterial3 != decalMaterial2)
					{
						decalMaterial2 = decalMaterial3;
						ID3D11ShaderResourceView? iD3D11ShaderResourceView = TextureView(decalMaterial3.Diffuse, mask: false, out pending);
						ID3D11ShaderResourceView iD3D11ShaderResourceView2 = TextureView(decalMaterial3.Mask, mask: false, out var pending2);
						ID3D11ShaderResourceView iD3D11ShaderResourceView3 = TextureView(decalMaterial3.Gradient, mask: false, out var pending3);
						flag = (object)iD3D11ShaderResourceView != null && !((decalMaterial3.Mask != 0L && (object)iD3D11ShaderResourceView2 == null) & pending2) && !((decalMaterial3.Gradient != 0L && (object)iD3D11ShaderResourceView3 == null) & pending3);
						if (flag)
						{
							decalRuns.Add((decalMaterial3, num4, 0));
						}
					}
					if (flag)
					{
						RenderDecal source = preparedDecal2.Source;
						Matrix4x4 model = preparedDecal2.Model;
						Matrix4x4 inverse = preparedDecal2.Inverse;
						Vector3 vector = model.Translation - origin;
						Vector3 vector2 = Vector3.TransformNormal(origin - model.Translation, inverse);
						Vector4 rect = decalMaterial3.UvRect;
						if (preparedDecal2.FlipU)
						{
							rect.Z += rect.X;
							rect.X = 0f - rect.X;
						}
						if (source.FlipVertical)
						{
							rect.W += rect.Y;
							rect.Y = 0f - rect.Y;
						}
						bool flag2 = decalMaterial3.Tiling > 0f && decalMaterial3.Microblend != 0L && (object)TextureView(decalMaterial3.Microblend, mask: false, out pending) != null;
						if (decalMaterial3.Tiling > 0f)
						{
							rect = new Vector4(decalMaterial3.Tiling / 128f, decalMaterial3.Tiling * decalMaterial3.MicroblendTiling / 128f, MathF.Max(decalMaterial3.MicroblendContrast, 0.02f), 0f);
						}
						uint num6 = (decalMaterial3.DiffuseAsMask ? 1u : 0u) | (uint)((decalMaterial3.Mask != 0L && (object)TextureView(decalMaterial3.Mask, mask: false, out pending) != null) ? 2 : 0) | (uint)((decalMaterial3.Gradient != 0L && (object)TextureView(decalMaterial3.Gradient, mask: false, out pending) != null) ? 4 : 0) | (uint)((decalMaterial3.Tiling > 0f) ? 8 : 0) | (uint)(source.Selected ? 16 : 0) | (uint)(source.Stretch ? 32 : 0) | (uint)(flag2 ? 64 : 0);
						DecalGpu[] decalScratch = _decalScratch;
						int i = num4++;
						DecalGpu decalGpu = new DecalGpu
						{
							M0 = new Vector4(model.M11, model.M12, model.M13, vector.X),
							M1 = new Vector4(model.M21, model.M22, model.M23, vector.Y),
							M2 = new Vector4(model.M31, model.M32, model.M33, vector.Z),
							I0 = new Vector4(inverse.M11, inverse.M21, inverse.M31, vector2.X),
							I1 = new Vector4(inverse.M12, inverse.M22, inverse.M32, vector2.Y),
							I2 = new Vector4(inverse.M13, inverse.M23, inverse.M33, vector2.Z),
							Rect = rect,
							Color = new Vector4(decalMaterial3.Color * source.Tint, Math.Clamp(decalMaterial3.Alpha * source.Alpha, 0f, 1f) * num5),
							Params = new Vector4(num6, decalMaterial3.Tiling, decalMaterial3.MaskLevels.X, decalMaterial3.MaskLevels.Y)
						};
						float emissive = decalMaterial3.Emissive;
						float y = DecalDebug;
						decalGpu.Extra = new Vector4(emissive, y, source.Objects switch
						{
							DecalObjects.OfType => 1 + source.ObjectType, 
							DecalObjects.All => -1, 
							DecalObjects.Dynamic => -2, 
							_ => 0, 
						}, (source.NormalThreshold < 0f) ? (-2f) : MathF.Sin(Math.Clamp(source.NormalThreshold, 0f, 90f) * (float)Math.PI / 180f));
						decalScratch[i] = decalGpu;
						(DecalMaterial, int, int) tuple2 = decalRuns[decalRuns.Count - 1];
						decalRuns[decalRuns.Count - 1] = (tuple2.Item1, tuple2.Item2, tuple2.Item3 + 1);
					}
				}
				if (num4 == 0)
				{
					return false;
				}
				if (num4 > _decalCapacity)
				{
					_decalInstances?.Dispose();
					_decalCapacity = Math.Max(512, num4 * 3 / 2);
					_decalInstances = Device.CreateBuffer((uint)(_decalCapacity * 160), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
				}
				MappedSubresource mappedSubresource = Context.Map(_decalInstances, 0u, MapMode.WriteDiscard);
				try
				{
					fixed (DecalGpu* decalScratch2 = _decalScratch)
					{
						Buffer.MemoryCopy(decalScratch2, (void*)mappedSubresource.DataPointer, (long)_decalCapacity * 160L, (long)num4 * 160L);
					}
				}
				finally
				{
					Context.Unmap(_decalInstances, 0u);
				}
				Context.OMSetRenderTargets(_sceneView, _depthRead);
				Context.OMSetBlendState(_premultiplied);
				Context.OMSetDepthStencilState(_decalBoxDepth);
				Context.RSSetState(_decalBoxRasterizer);
				Context.IASetInputLayout(_decalLayout);
				Context.IASetVertexBuffer(0u, _decalInstances, 160u);
				Context.VSSetShader(_decalVs);
				Context.PSSetShader(_decalBoxPs);
				Context.PSSetSampler(1u, _decalSampler);
				Context.PSSetShaderResource(12u, _depthSource);
				Context.PSSetShaderResource(13u, _stencilSource);
				foreach (var (decalMaterial4, startInstanceLocation, num7) in decalRuns)
				{
					if (num7 != 0)
					{
						_decalViews[0] = TextureView(decalMaterial4.Diffuse, mask: false, out pending);
						_decalViews[1] = TextureView(decalMaterial4.Mask, mask: false, out pending);
						_decalViews[2] = TextureView(decalMaterial4.Gradient, mask: false, out pending);
						_decalViews[3] = ((decalMaterial4.Tiling > 0f) ? TextureView(decalMaterial4.Microblend, mask: false, out pending) : null);
						Context.PSSetShaderResources(4u, 4u, _decalViews);
						Context.DrawInstanced(36u, (uint)num7, 0u, (uint)startInstanceLocation);
						DrawCalls++;
						DecalDraws++;
						DecalsDrawn += num7;
						DrawnTriangles += 12L * (long)num7;
					}
				}
				Context.PSSetShaderResource(12u, null);
				Context.PSSetShaderResource(13u, null);
				Context.OMSetRenderTargets(_sceneView, _depthView);
				Context.OMSetBlendState(null);
				Context.OMSetDepthStencilState(_depthState);
				Context.RSSetState(_rasterizer);
				return true;
			}
		}
		return false;
	}

	public void ForgetDecalMaterial(ulong hash)
	{
		_decalEntries.Remove(hash);
	}

	public object[] DecalMaterialStates(bool waitingOnly)
	{
		return (from e in _decalEntries
			where (object)e.Value.Material != null
			select e.Value.Material into m
			where !waitingOnly || State(m.Diffuse) != "in" || (m.Mask != 0L && State(m.Mask) != "in") || (m.Gradient != 0L && State(m.Gradient) != "in")
			select m).Select((Func<DecalMaterial, object>)((DecalMaterial m) => new
		{
			key = m.Key,
			diffuse = $"{m.Diffuse:x16} {State(m.Diffuse)}",
			mask = $"{m.Mask:x16} {State(m.Mask)}",
			gradient = $"{m.Gradient:x16} {State(m.Gradient)}",
			tiling = m.Tiling
		})).ToArray();
		string State(ulong hash)
		{
			if (hash != 0L)
			{
				if (_textures.TryGetValue((hash, false), out TextureEntry value))
				{
					if ((object)value.View == null)
					{
						if (!value.Loading)
						{
							return "failed";
						}
						return "loading";
					}
					return "in";
				}
				return "not asked";
			}
			return "none";
		}
	}

	public object DecalDiagnostic()
	{
		return new
		{
			decals = DecalCount,
			drawn = DecalsDrawn,
			draws = DecalDraws,
			materials = DecalMaterials,
			loading = Enumerable.Count(_decalEntries, (KeyValuePair<ulong, DecalEntry> e) => e.Value.Loading),
			unreadable = Enumerable.Count(_decalEntries, (KeyValuePair<ulong, DecalEntry> e) => !e.Value.Loading && (object)e.Value.Material == null),
			range = DecalRange,
			shown = ShowDecals
		};
	}

	public void RenderEffectScene(SceneCamera camera, Vector3 background)
	{
		if ((object)_sceneView != null)
		{
			Context.ClearState();
			Context.OMSetRenderTargets(_sceneView, _depthView);
			Context.ClearRenderTargetView(_sceneView, new Color4(background.X, background.Y, background.Z));
			Context.ClearDepthStencilView(_depthView, DepthStencilClearFlags.Depth | DepthStencilClearFlags.Stencil, 0f, 0);
			Context.RSSetViewport(0f, 0f, SceneWidth, SceneHeight);
			DrawCalls = 0;
			DrawnTriangles = 0L;
			CameraFrame frame = new CameraFrame(Vector3.Zero, camera.View, camera.Projection((float)SceneWidth / (float)SceneHeight));
			UpdateLighting(frame, atmosphere: false);
			BeginGeometry();
			if (SceneLines.Count > 0 || OverlayLines.Count > 0)
			{
				DrawLines(frame);
			}
			if (Particles.Count > 0 && MaterialSource != null)
			{
				Matrix4x4.Invert(frame.View, out var result);
				Vector3 translation = result.Translation;
				_frameNumber++;
				PumpMaterials();
				ID3D11DeviceContext context = Context;
				InstanceFrame value = new InstanceFrame
				{
					ViewProjection = frame.ViewProjection,
					Eye = new Vector4(translation, 1f / (float)Math.Max(1, SceneWidth)),
					Origin = new Vector4(Vector3.Zero, 1f / (float)Math.Max(1, SceneHeight))
				};
				context.UpdateSubresource(in value, _instanceFrame);
				DrawParticles(frame, translation);
			}
			if ((object)_multisampled != null)
			{
				Context.ResolveSubresource(_scene, 0u, _multisampled, 0u, Format.B8G8R8A8_UNorm);
			}
		}
	}

	public void SetStaticFill(int slot, List<DebugTriangle>? triangles, long version)
	{
		_fills[slot] = triangles;
		_fillVersions[slot] = ((triangles == null) ? 0 : version);
	}

	public void SetStaticFill(List<DebugTriangle>? triangles, long version)
	{
		SetStaticFill(0, triangles, version);
	}

	private unsafe void DrawFills(CameraFrame frame)
	{
		if (!((ReadOnlySpan<long>)_fillVersions.AsSpan()).SequenceEqual((ReadOnlySpan<long>)_fillUploaded))
		{
			_fillVersions.CopyTo(_fillUploaded, 0);
			int num = (_fillCount = StaticFillCount * 3);
			if (num > 0)
			{
				if (num > _fillCapacity)
				{
					_fillBuffer?.Dispose();
					_fillCapacity = Math.Max(num + num / 4, 49152);
					_fillBuffer = Device.CreateBuffer((uint)(_fillCapacity * Marshal.SizeOf<LineVertex>()), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
				}
				_fillAnchor = frame.Origin;
				MappedSubresource mappedSubresource = Context.Map(_fillBuffer, 0u, MapMode.WriteDiscard);
				try
				{
					LineVertex* dataPointer = (LineVertex*)mappedSubresource.DataPointer;
					List<DebugTriangle>[] fills = _fills;
					foreach (List<DebugTriangle> list in fills)
					{
						if (list == null)
						{
							continue;
						}
						foreach (DebugTriangle item in list)
						{
							*(dataPointer++) = new LineVertex
							{
								Position = item.A - _fillAnchor,
								Color = item.Color
							};
							*(dataPointer++) = new LineVertex
							{
								Position = item.B - _fillAnchor,
								Color = item.Color
							};
							*(dataPointer++) = new LineVertex
							{
								Position = item.C - _fillAnchor,
								Color = item.Color
							};
						}
					}
				}
				finally
				{
					Context.Unmap(_fillBuffer, 0u);
				}
			}
		}
		if ((_fillCount == 0 || (object)_fillBuffer == null) && OverlayFills.Count == 0)
		{
			return;
		}
		if ((object)_fillFrame == null)
		{
			_fillFrame = Device.CreateBuffer((uint)Marshal.SizeOf<Matrix4x4>(), BindFlags.ConstantBuffer);
		}
		if ((object)_fillBlend == null)
		{
			_fillBlend = Device.CreateBlendState(BlendDescription.NonPremultiplied);
		}
		if ((object)_fillRasterizer == null)
		{
			_fillRasterizer = Device.CreateRasterizerState(new RasterizerDescription
			{
				FillMode = FillMode.Solid,
				CullMode = CullMode.None,
				DepthClipEnable = true,
				DepthBias = 64,
				SlopeScaledDepthBias = 1.5f
			});
		}
		Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		Context.IASetInputLayout(_lineLayout);
		Context.VSSetShader(_lineVs);
		Context.PSSetShader(_linePs);
		Context.RSSetState(_fillRasterizer);
		Context.OMSetBlendState(_fillBlend);
		Context.OMSetDepthStencilState(_lineDepth);
		if (_fillCount > 0 && (object)_fillBuffer != null)
		{
			Context.UpdateSubresource<Matrix4x4>(Matrix4x4.CreateTranslation(_fillAnchor - frame.Origin) * frame.ViewProjection, _fillFrame);
			Context.VSSetConstantBuffer(0u, _fillFrame);
			Context.IASetVertexBuffer(0u, _fillBuffer, (uint)Marshal.SizeOf<LineVertex>());
			Context.Draw((uint)_fillCount, 0u);
		}
		if (OverlayFills.Count > 0)
		{
			int num2 = OverlayFills.Count * 3;
			if (num2 > _overlayFillCapacity)
			{
				_overlayFillBuffer?.Dispose();
				_overlayFillCapacity = Math.Max(num2 + num2 / 2, 4096);
				_overlayFillBuffer = Device.CreateBuffer((uint)(_overlayFillCapacity * Marshal.SizeOf<LineVertex>()), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
				_overlayFillScratch = new LineVertex[_overlayFillCapacity];
			}
			int num3 = 0;
			foreach (DebugTriangle overlayFill in OverlayFills)
			{
				_overlayFillScratch[num3++] = new LineVertex
				{
					Position = overlayFill.A - frame.Origin,
					Color = overlayFill.Color
				};
				_overlayFillScratch[num3++] = new LineVertex
				{
					Position = overlayFill.B - frame.Origin,
					Color = overlayFill.Color
				};
				_overlayFillScratch[num3++] = new LineVertex
				{
					Position = overlayFill.C - frame.Origin,
					Color = overlayFill.Color
				};
			}
			MappedSubresource mappedSubresource2 = Context.Map(_overlayFillBuffer, 0u, MapMode.WriteDiscard);
			try
			{
				fixed (LineVertex* overlayFillScratch = _overlayFillScratch)
				{
					Buffer.MemoryCopy(overlayFillScratch, (void*)mappedSubresource2.DataPointer, (long)_overlayFillCapacity * (long)sizeof(LineVertex), (long)num3 * (long)sizeof(LineVertex));
				}
			}
			finally
			{
				Context.Unmap(_overlayFillBuffer, 0u);
			}
			Context.UpdateSubresource<Matrix4x4>(frame.ViewProjection, _instanceFrame);
			Context.VSSetConstantBuffer(0u, _instanceFrame);
			Context.IASetVertexBuffer(0u, _overlayFillBuffer, (uint)Marshal.SizeOf<LineVertex>());
			Context.Draw((uint)num3, 0u);
		}
		Context.OMSetBlendState(null);
	}

	public void BeginGpuFrame()
	{
		GpuTimingFresh = false;
		int gpuSlot = _gpuSlot;
		if ((object)_gpuDisjoint[gpuSlot] == null)
		{
			_gpuDisjoint[gpuSlot] = Device.CreateQuery(new QueryDescription(QueryType.TimestampDisjoint));
			_gpuStart[gpuSlot] = Device.CreateQuery(new QueryDescription(QueryType.Timestamp));
			_gpuScene[gpuSlot] = Device.CreateQuery(new QueryDescription(QueryType.Timestamp));
			_gpuEnd[gpuSlot] = Device.CreateQuery(new QueryDescription(QueryType.Timestamp));
		}
		else if (_gpuIssued[gpuSlot])
		{
			ReadGpuSlot(gpuSlot);
		}
		Context.Begin(_gpuDisjoint[gpuSlot]);
		Context.End(_gpuStart[gpuSlot]);
		_gpuOpen = true;
	}

	public void MarkGpuSceneDone()
	{
		if (_gpuOpen)
		{
			Context.End(_gpuScene[_gpuSlot]);
		}
	}

	public void EndGpuFrame()
	{
		if (_gpuOpen)
		{
			int gpuSlot = _gpuSlot;
			Context.End(_gpuEnd[gpuSlot]);
			Context.End(_gpuDisjoint[gpuSlot]);
			_gpuIssued[gpuSlot] = true;
			_gpuOpen = false;
			_gpuSlot = (gpuSlot + 1) % 6;
		}
	}

	private unsafe void ReadGpuSlot(int slot)
	{
		_gpuIssued[slot] = false;
		TimestampDisjoint timestampDisjoint = default;
		ulong num = default;
		ulong num2 = default;
		ulong num3 = default;
		if (Context.GetData(_gpuDisjoint[slot], (nint)(&timestampDisjoint), (uint)sizeof(TimestampDisjoint), AsyncGetDataFlags.DoNotFlush).Code == 0 && timestampDisjoint.Disjoint == 0 && timestampDisjoint.Frequency != 0L && Context.GetData(_gpuStart[slot], (nint)(&num), 8u, AsyncGetDataFlags.DoNotFlush).Code == 0 && Context.GetData(_gpuScene[slot], (nint)(&num2), 8u, AsyncGetDataFlags.DoNotFlush).Code == 0 && Context.GetData(_gpuEnd[slot], (nint)(&num3), 8u, AsyncGetDataFlags.DoNotFlush).Code == 0)
		{
			double num4 = 1000.0 / (double)timestampDisjoint.Frequency;
			GpuSceneMilliseconds = (double)(num2 - num) * num4;
			GpuFrameMilliseconds = (double)(num3 - num) * num4;
			GpuTimingFresh = true;
		}
	}

	private void DisposeGpuTiming()
	{
		for (int i = 0; i < 6; i++)
		{
			_gpuDisjoint[i]?.Dispose();
			_gpuStart[i]?.Dispose();
			_gpuScene[i]?.Dispose();
			_gpuEnd[i]?.Dispose();
			_gpuDisjoint[i] = (_gpuStart[i] = (_gpuScene[i] = (_gpuEnd[i] = null)));
			_gpuIssued[i] = false;
		}
	}

	private void CreateLightGradientPipeline()
	{
		string shaderSource = ((SampleCount > 1) ? "#define PARTICLE_MSAA 1\n" : "") + "cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Layer { float4 color; float4 tile; float4 rough; float4 metal; uint4 flags; };\n// Aux: multilayered, the global normal's UV scale and bias; others, the screen (atlas columns,\n// rows, frames per second, picture read top-down).\ncbuffer Material : register(b3) { float4 BaseScale; float4 UvXform; float4 RoughMetal; float4 Misc; float4 EmissiveColor; float4 Tint; uint4 Flags; float4 Aux; Layer Layers[20]; };\ncbuffer MaterialFrame : register(b4) { float4 TimeExposure; float4 SunColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nTexture2D Baked : register(t1);\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);\nTexture2D BaseTex : register(t4);\nTexture2D NormalTex : register(t5);\nTexture2D RoughTex : register(t6);\nTexture2D MetalTex : register(t7);\nTexture2D EmissiveTex : register(t8);\nTexture2D DetailColorTex : register(t9);\nTexture2D DetailNormalTex : register(t10);\nTexture2D DetailRoughTex : register(t11);\nTexture2DArray<float> MaskArray : register(t4);\nTexture2D GlobalNormalTex : register(t5);\nTexture2D TerrainTint : register(t6);\nTexture2D LayerColor[20] : register(t8);\nTexture2D LayerNormal[20] : register(t28);\nTexture2D LayerRough[20] : register(t48);\nTexture2D LayerMetal[20] : register(t68);\nSamplerState S : register(s0);\n\nstruct VSIn { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };\nstruct MOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nMOut VS(VSIn v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  MOut o; o.position=mul(float4(world,1),VP); o.world=world; o.uv=v.uv;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // Linear color: selection (w=2) / the part's flat color / the instance tint (display encoded).\n  o.color = i.color.w > 1.5 ? float4(pow(saturate(i.color.rgb),2.2),2) : PartColor.w > 0 ? float4(saturate(PartColor.rgb),1) : float4(pow(saturate(i.color.rgb),2.2),1);\n  return o;\n}\n\nstatic const float PI = 3.14159265;\nfloat3 Lin(float3 c) { return pow(saturate(c), 2.2); }\n// 0 while lighting the terrain: its sky reflection leaves the sun's disk out (a rough ground\n// mirrored it as white spots; its sun highlight is the GGX term's).\nstatic float SunDisk = 1;\nfloat3 SkyLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Lin(Horizon.rgb), Lin(Zenith.rgb), pow(saturate(up), .55)) : lerp(Lin(Horizon.rgb), Lin(Ground.rgb)*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  if (LightInfo.y < .5) sky += (pow(s, 600)*30*SunDisk + pow(s, 12)*.15) * float3(1,.92,.8);\n  return sky;\n}\nfloat D_GGX(float NoH, float a) { float a2=a*a; float d=NoH*NoH*(a2-1)+1; return a2/(PI*d*d+1e-7); }\nfloat V_Smith(float NoV, float NoL, float a) { float k=a*.5; return .25/((NoV*(1-k)+k)*(NoL*(1-k)+k)+1e-5); }\nfloat3 F_Schlick(float3 f0, float c) { return f0 + (1-f0)*pow(1-c, 5); }\nfloat3 EnvBRDF(float3 f0, float rough, float NoV) {\n  const float4 c0 = float4(-1, -.0275, -.572, .022); const float4 c1 = float4(1, .0425, 1.04, -.04);\n  float4 r = rough*c0 + c1; float a004 = min(r.x*r.x, exp2(-9.28*NoV))*r.x + r.y;\n  float2 ab = float2(-1.04, 1.04)*a004 + r.zw; return f0*ab.x + ab.y;\n}float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// The linear colour that Display() turns into the sky as SkyShader draws it in a direction\n// (the tone curve run backwards): what a surface nearing the draw distance goes to, so that\n// nothing shows where it stops.\nfloat3 BackdropLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Horizon.rgb, Zenith.rgb, pow(saturate(up), .55)) : lerp(Horizon.rgb, Ground.rgb*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  sky += (pow(s, 180)*.9 + pow(s, 12)*.12)*float3(1,.92,.78);\n  float3 y = pow(clamp(sky, 0, .995), 2.2);\n  float3 p = .59*y - .03, q = 2.43*y - 2.51;\n  return (-p - sqrt(max(p*p - .56*q*y, 0)))/(2*q)/TimeExposure.y;\n}\n// Every pixel stage ends here: the draw distance cuts first, then the distance fog; a\n// surface nearing the draw distance goes to the backdrop's colour whatever the fog.\nfloat3 Fog(float3 c, float3 world) {\n  ClipFar(world);\n  float3 view = world - EyeFog.xyz; float d = length(view);\n  float gone = ClipGone(d);\n  if (EyeFog.w <= 0 && gone <= 0) return c;\n  float3 dir = view/max(d,1e-3);\n  if (EyeFog.w > 0) c = lerp(c, SkyLinear(dir), saturate(1-exp(-d*EyeFog.w)));\n  return gone > 0 ? lerp(c, BackdropLinear(dir), gone) : c;\n}\n// Sun and sky by day; by night, a faint sky and the placed and game lights.\nfloat3 Light(float3 albedo, float3 n, float rough, float metal, float3 world) {\n  float3 V = normalize(EyeFog.xyz - world); float NoV = saturate(dot(n,V)) + 1e-4;\n  float3 diffuse = albedo*(1-metal); float3 f0 = lerp(.04, albedo, metal);\n  float a = max(rough*rough, .003);\n  float3 R = reflect(-V, n);\n  float3 c = 0;\n  if (LightInfo.y > .5) {\n    c = diffuse*float3(.02,.024,.035) + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*.5;\n    // The nearest 160 lights (sorted by the host), with a light Blinn-Phong highlight:\n    // every textured pixel runs this loop.\n    uint count=min((uint)LightInfo.x, 160u);\n    float power = clamp(2/(a*a) - 2, 1, 2048), norm = (power + 8)/(8*PI);\n    for (uint i=0;i<count;i++) {\n      PreviewLight l=PreviewLights[i];\n      float3 L=l.position-world; float d2=dot(L,L);\n      if (d2>=l.radius*l.radius) continue;\n      float d=sqrt(d2); L/=max(d,1e-3);\n      float w=saturate(1-d2*d2/(l.radius*l.radius*l.radius*l.radius)); w*=w;\n      float cone=1; if (l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n      float NoL=saturate(dot(n,L));\n      float spec=pow(saturate(dot(n,normalize(V+L))), power)*norm;\n      c += (diffuse/PI + f0*spec)*l.color*(w/(d2+1))*NoL*cone*PI;\n    }\n    return c;\n  }\n  float3 L = Sun.xyz; float NoL = saturate(dot(n,L)); float3 H = normalize(V+L);\n  float3 spec = D_GGX(saturate(dot(n,H)),a)*V_Smith(NoV,NoL,a)*F_Schlick(f0,saturate(dot(V,H)));\n  c = (diffuse/PI + spec)*SunColor.rgb*NoL;\n  float3 skyIrradiance = lerp(Lin(Ground.rgb)*.8, Lin(Zenith.rgb)*1.6 + Lin(Horizon.rgb)*.6, n.y*.5+.5);\n  c += diffuse*skyIrradiance + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*(1-rough*.5);\n  return c;\n}\nfloat3 Aces(float3 x) { return saturate((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14)); }\nfloat3 Display(float3 c) { return pow(Aces(c*TimeExposure.y), 1/2.2); }\nfloat3 Selected(float3 c, float4 color) { return color.w > 1.5 ? lerp(c, color.rgb*1.4, .55) : c; }\n\n// Tangent frame from screen-space derivatives (no tangents in the vertex data).\nfloat3 Perturb(float3 N, float3 p, float2 uv, float3 tn) {\n  float3 dp1 = ddx(p), dp2 = ddy(p); float2 duv1 = ddx(uv), duv2 = ddy(uv);\n  float3 dp2perp = cross(dp2, N), dp1perp = cross(N, dp1);\n  float3 T = dp2perp*duv1.x + dp1perp*duv2.x; float3 B = dp2perp*duv1.y + dp1perp*duv2.y;\n  float invmax = rsqrt(max(max(dot(T,T), dot(B,B)), 1e-20));\n  return normalize(T*invmax*tn.x - B*invmax*tn.y + N*tn.z);\n}\nfloat3 TangentNormal(float4 s, float strength) { float2 xy = (s.xy*2-1)*strength; return normalize(float3(xy, sqrt(saturate(1-dot(xy,xy))) + 1e-3)); }\n\n// Screens: the picture top-down; an atlas shows one frame at a time.\nfloat2 ScreenUv(float2 uv) {\n  if (Aux.w > .5) uv.y = 1 - uv.y;\n  if (Aux.x*Aux.y > 1.5) {\n    uint columns = max((uint)Aux.x, 1u), rows = max((uint)Aux.y, 1u);\n    uint frame = (uint)(TimeExposure.x*Aux.z) % (columns*rows);\n    uv = (frac(uv) + float2(frame % columns, frame / columns))/float2(columns, rows);\n  }\n  return uv;\n}\n\n// Multilayer levels: (In.x, In.y, Out.x, Out.y).\nfloat Level(float x, float4 l) { return lerp(l.w, l.z, saturate((x - l.y)/max(l.x - l.y, 1e-4))); }\n\nstruct Surface { float3 albedo; float alpha; float3 n; float rough; float metal; float3 emissive; };\nSurface Standard(MOut v, bool front) {\n  float2 uv = ScreenUv(v.uv*UvXform.xy + UvXform.zw);\n  uint f = Flags.x;\n  float4 base = (f & 1) ? BaseTex.Sample(S, uv) : float4(1,1,1,1);\n  if (f & 256) base.rgb = v.color.rgb;\n  Surface s;\n  s.alpha = base.a*BaseScale.a;\n  s.albedo = base.rgb*BaseScale.rgb;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (f & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x));\n  s.n = n;\n  s.rough = saturate(((f & 4) ? RoughTex.Sample(S, uv).r : .55)*RoughMetal.x + RoughMetal.y);\n  s.metal = saturate(((f & 8) ? MetalTex.Sample(S, uv).r : 0)*RoughMetal.z + RoughMetal.w);\n  // The Earth: its cloud cover (in the emissive map's place), white and matte over the ground.\n  if (f & 32768) { float cloud = saturate(EmissiveTex.Sample(S, uv).r*Misc.w); s.albedo = lerp(s.albedo, .92, cloud); s.rough = lerp(s.rough, .95, cloud); }\n  // Over a low-resolution bake (bent road pieces, road proxies): the street asphalt\n  // (Layers[0], tiled in world space at Layers[1].color.w metres per UV unit) is drawn where\n  // the bake shows its asphalt (Layers[1].color.rgb); the bake's departures from it (markings,\n  // curbs, sidewalks) brighten or tint it. Projected from above, it fades out on steep faces.\n  float flat = saturate(abs(normalize(v.normal).y)*3 - 2);\n  if ((f & 3584) && flat > 0) {\n    Layer l = Layers[0]; float4 d = Layers[1].color;\n    // Where a proxy's bake is cut out (alpha test), the game draws a generated junction or road\n    // mesh the archives do not ship: on the road's top faces it is plain asphalt here.\n    if (Misc.y > 0 && s.alpha < Misc.y && flat > .5) { s.albedo = d.rgb; s.alpha = 1; }\n    float2 duv = float2(v.world.x + Origin.x, -(v.world.z + Origin.z))/d.w*l.tile.x + l.tile.yz;\n    if (f & 512) {\n      float3 tex = DetailColorTex.Sample(S, duv).rgb, mean = DetailColorTex.SampleLevel(S, duv, 12).rgb;\n      float3 ratio = s.albedo/max(d.rgb, .004);\n      float bright = dot(ratio, float3(.3,.59,.11));\n      ratio = lerp(bright, ratio, .7);\n      // Far from asphalt (curbs, sidewalks, paint): the bake's own color, with the asphalt's grain.\n      float away = saturate((bright - 1.5)/1.5);\n      float3 asphalt = tex*l.color.rgb*min(ratio, 2.5), own = s.albedo*lerp(1, tex/max(mean, .02), .5);\n      s.albedo = lerp(s.albedo, lerp(asphalt, own, away), flat);\n    }\n    if (f & 1024) s.n = normalize(lerp(s.n, Perturb(s.n, v.world, duv, TangentNormal(DetailNormalTex.Sample(S, duv), l.tile.w)), flat));\n    // Real streets mix rougher layers (sand, patches) through their masks: matter than the bare layer.\n    if (f & 2048) s.rough = lerp(s.rough, lerp(saturate(Level(DetailRoughTex.Sample(S, duv).r, l.rough)), .85, .5), flat);\n  }\n  s.emissive = 0;\n  if (Misc.z > 0) {\n    float3 e = EmissiveColor.rgb*Misc.z;\n    if (Flags.z == 4) { e *= (f & 1) ? base.rgb : 1; s.albedo *= .15; }   // emissive kinds: the texture is the light\n    else if (f & 16) e *= EmissiveTex.Sample(S, uv).rgb;\n    s.emissive = e*(LightInfo.y > .5 ? 1.6 : 1);\n  }\n  return s;\n}\n\nfloat4 StandardPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  if (Misc.y > 0) clip(s.alpha - Misc.y);\n  // The sky of the orbital station (16384) stands outside the air: no haze, no draw distance.\n  // The stars are their picture alone, black until it arrives and beyond its edges where it\n  // does not span the sphere (the galaxy's band); the Earth is lit like the rest.\n  if (Flags.x & 16384) {\n    float along = v.uv.y*UvXform.y + UvXform.w;\n    float band = UvXform.y > 1.001 ? saturate(min(along, 1 - along)*12) : 1;\n    float3 sky = Flags.z == 4 ? ((Flags.x & 1) ? s.emissive*band : 0) : Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n    return float4(Display(Selected(sky, v.color)), 1);\n  }\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Decals: the surface's color over what is below, by its alpha.\nfloat4 DecalPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  float a = saturate(s.alpha*Misc.w);\n  if (a < .01) discard;\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color))*a, a);\n}\n\n// Multilayered: per layer, its mask weight (layer 0 covers all) blends its tiled, recolored\n// surface over the layers below. Explicit gradients: sampling happens in dynamic branches.\nstruct LayerSample { float3 c; float2 n; float r; float m; };\nLayerSample SampleLayer(Layer l, Texture2D color, Texture2D normal, Texture2D roughness, Texture2D metalness, float2 p, float2 pdx, float2 pdy) {\n  LayerSample s;\n  float2 luv = p*l.tile.x + l.tile.yz; float2 ldx = pdx*l.tile.x, ldy = pdy*l.tile.x;\n  uint lf = l.flags.x;\n  s.c = ((lf & 1) ? color.SampleGrad(S, luv, ldx, ldy).rgb : .5)*l.color.rgb;\n  s.n = (lf & 2) ? (normal.SampleGrad(S, luv, ldx, ldy).xy*2-1)*l.tile.w : 0;\n  s.r = Level((lf & 4) ? roughness.SampleGrad(S, luv, ldx, ldy).r : .5, l.rough);\n  s.m = Level((lf & 8) ? metalness.SampleGrad(S, luv, ldx, ldy).r : 0, l.metal);\n  return s;\n}\nvoid AddLayerSample(inout LayerSample a, LayerSample s, float w) { a.c += s.c*w; a.n += s.n*w; a.r += s.r*w; a.m += s.m*w; }\n\nfloat4 MultilayerPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv; float2 dx = ddx(uv), dy = ddy(uv);\n  float3 albedo = .5; float2 nxy = 0; float rough = .5, metal = 0;\n  // Terrain (UVs from the position, scale in UvXform.x): the layers seen from above, and from\n  // the sides where the ground is steep; UVs from above alone stretch them into streaks down\n  // slopes. Its detail normals are then bent in world space (dN), not by a UV tangent frame.\n  bool terrain = (Flags.x & 8192) != 0;\n  float3 tw = float3(0, 1, 0), dN = 0;\n  float h = (v.world.y + Origin.y)*UvXform.x;\n  float2 sx = float2(uv.y, -h), sz = float2(uv.x, -h);\n  float2 sxdx = ddx(sx), sxdy = ddy(sx), szdx = ddx(sz), szdy = ddy(sz);\n  if (terrain) { tw = max(abs(normalize(v.normal)) - .45, 0); tw /= tw.x + tw.y + tw.z; }      uint count = Flags.y;\n  [unroll] for (int i = 0; i < 20; i++) {\n    [branch] if ((uint)i < count) {\n      Layer l = Layers[i];\n      float w = i == 0 ? 1 : ((Flags.x & 32) ? MaskArray.SampleGrad(S, float3(uv, i), dx, dy) : 0);\n      w *= l.color.w;\n      [branch] if (w > .002) {\n        LayerSample s = (LayerSample)0, t; float3 d = 0;\n        [branch] if (tw.y > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], uv, dx, dy); AddLayerSample(s, t, tw.y); d += float3(t.n.x, 0, -t.n.y)*tw.y; }\n        [branch] if (tw.x > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sx, sxdx, sxdy); AddLayerSample(s, t, tw.x); d += float3(0, t.n.y, t.n.x)*tw.x; }\n        [branch] if (tw.z > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sz, szdx, szdy); AddLayerSample(s, t, tw.z); d += float3(t.n.x, t.n.y, 0)*tw.z; }\n        w = saturate(w);\n        albedo = lerp(albedo, s.c, w); nxy = lerp(nxy, s.n, w); dN = lerp(dN, d, w); rough = lerp(rough, s.r, w); metal = lerp(metal, s.m, w);\n      }\n    }\n  }\n  if (Flags.x & 4096) albedo *= TerrainTint.SampleGrad(S, uv, dx, dy).rgb*2;\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  if (Flags.x & 64) {\n    float2 g = GlobalNormalTex.SampleGrad(S, uv*Aux.xy + Aux.zw, dx*Aux.x, dy*Aux.y).xy*2-1;\n    // Terrain: the ground's own world normal (game x, y), not a detail over the mesh's slope.\n    if (Flags.x & 128) N = normalize(float3(g.x, sqrt(saturate(1 - dot(g, g))), -g.y));\n    else nxy += g*Misc.x;\n  }\n  // Ground is not metal, nor glossy: the terrain setup's metalness (0.3 to 0.5) and roughness\n  // levels (0.3 at places) gave it a silver, wet sheen the game does not show.\n  if (terrain) { N = normalize(N + dN - N*dot(dN, N)); metal = 0; rough = max(rough, .7); SunDisk = 0; }\n  else N = Perturb(N, v.world, uv, normalize(float3(nxy, 1)));\n  float3 c = Light(albedo, N, saturate(rough), saturate(metal), v.world);\n  SunDisk = 1;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Glass: the sky and the sun reflected (Fresnel), the tint over what is behind.\nfloat4 GlassPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.5));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(abs(dot(n,V)));\n  float F = .04 + .96*pow(1-NoV, 5);\n  float rough = (Flags.x & 4) ? saturate(RoughTex.Sample(S, uv).r*.5) : .05;\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), max(rough*rough,.002))*.25*SunColor.rgb*saturate(dot(n,Sun.xyz)); }\n  else refl *= .35;\n  float opacity = saturate(Misc.w);\n  float3 body = Light(Tint.rgb*.2, n, .2, 0, v.world);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + body*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Water: rolling waves (a few directional ripples), the sky reflected, a deep tint.\nfloat4 WaterPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float t = TimeExposure.x;\n  float3 p = v.world + Origin.xyz;\n  float2 q = p.xz;\n  float2 slope = 0;\n  const float2 dirs[4] = { float2(1,.3), float2(-.4,1), float2(.7,-.8), float2(-1,-.2) };\n  const float freq[4] = { .21, .37, .63, 1.13 };\n  [unroll] for (int i = 0; i < 4; i++) { float2 d = normalize(dirs[i]); float ph = dot(d, q)*freq[i] + t*(1.1 + i*.45); slope += d*cos(ph)*freq[i]*.06/(1+i*.6); }\n  float3 n = normalize(float3(-slope.x, 1, -slope.y));\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  n = normalize(N*n.y + float3(n.x, 0, n.z));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .02 + .98*pow(1-NoV, 5);\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb; }\n  else refl *= .4;\n  float3 deep = Light(Tint.rgb, N, .9, 0, v.world)*.6 + Tint.rgb*.05;\n  float opacity = saturate(Misc.w);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + deep*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Windows: reflective glass over a dim room; at night some rooms are lit (per window).\nfloat4 WindowPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 N = n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.4));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .04 + .96*pow(1-NoV, 5);\n  // The room: the atlas seen a little deeper than the glass (view parallax), blurred.\n  float3 room = float3(.012,.013,.016);\n  if (Flags.x & 16) {\n    float3 tv = float3(dot(-V, normalize(ddx(v.world))), dot(-V, normalize(ddy(v.world))), dot(-V, N));\n    float2 offset = tv.xy/max(abs(tv.z), .25)*.03;\n    room = EmissiveTex.SampleLevel(S, frac(uv*.5) + offset, 1.5).rgb*.35;\n  }\n  float3 cell = floor((v.world + Origin.xyz)*float3(.33,.3,.33));\n  float lit = frac(sin(dot(cell, float3(12.9898,78.233,37.719)))*43758.5453);\n  float3 c;\n  if (LightInfo.y > .5) c = room*(lit > .45 ? Tint.rgb*Misc.z*3 : float3(.05,.06,.08)) + SkyLinear(reflect(-V,n))*F*.4;\n  else {\n    float3 refl = SkyLinear(reflect(-V, n));\n    float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb*saturate(dot(n,Sun.xyz));\n    c = lerp(Light(room, N, .3, 0, v.world) + room*.5, refl, saturate(F + .18));\n  }\n  if (Flags.x & 1) { float4 w = BaseTex.Sample(S, uv); c = lerp(c, Light(w.rgb, n, .6, 0, v.world), w.a*.6); }\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Parts without a game material in Material shading: their flat color, lit the same way.\nstruct FlatIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 FlatPS(FlatIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(v.color.rgb);\n  float3 c = Light(albedo, n, .65, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\nstruct BakedIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 BakedPS(BakedIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  // Cut-out surfaces (custom meshes with alpha cut-out; road bakes are opaque), as SurfacePS.\n  float4 texel = Baked.Sample(S, v.uv);\n  clip(texel.a - .5);\n  float3 albedo = Lin(texel.rgb);\n  if (v.color.w > 1.5) albedo = lerp(albedo, Lin(v.color.rgb), .55);\n  float3 c = Light(albedo, n, .6, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\ncbuffer ParticleFrame : register(b5) { float4 CamRight; float4 CamUp; float4 CamForward; float4 ParticleInfo; };\n// Blackbody: A additive-or-blended, temperature, sheet columns, rows; B heat exponent, heat as\n// opacity, opacity exponent, most opacity; C straight-or-eroded opacity, scatter amount and\n// exponent, hue shift; D hue spread, saturation, softness, rows as animation; E unlit share,\n// mask inverted, mask intensity, facing fade; F light smoke; G dark smoke; H mask tiling, speed.\n// Generic: A additive-or-blended, multiplier, columns, rows; B frame blending, desaturation,\n// power, distortion; C opacity, softness, fresnel power, fresnel on; D mask on, one channel,\n// contrast opacity, quarter turn; E exposure compensation; F tint; G, H uv scale and speed;\n// I, J distortion uv scale and speed. K, L: the plane of emitter-oriented quads.\n// Meshes: A roughness, metalness; F tint; G glow color and strength.\ncbuffer ParticleMaterial : register(b6) { float4 PA, PB, PC, PD, PE, PF, PG, PH, PI_, PJ, PK, PL; uint PMode; uint PFlags; uint PDrawer; uint PPad; };\n#ifdef PARTICLE_MSAA\nTexture2DMS<float> ParticleDepth : register(t12);\n#else\nTexture2D<float> ParticleDepth : register(t12);\n#endif\nTexture2D PTex0 : register(t4);\nTexture2D PTex1 : register(t5);\nTexture2D PTex2 : register(t6);\n\n// p0: position (camera-relative), rotation; p1: half size, frame, stretch; axis: heading, pivot.\n// Ribbon stretches: p0 start and the end's opacity, p1 half widths and picture coordinates at both ends, axis start to end.\nstruct PIn { float4 p0:PRT0; float4 p1:PRT1; float4 color:PRT2; float4 axis:PRT3; uint vertex:SV_VertexID; };\nstruct POut { float4 position:SV_POSITION; float4 uvFrame:TEXCOORD0; float4 color:TEXCOORD1; float3 world:TEXCOORD2; float3 normal:TEXCOORD3; };\nstatic const float2 ParticleCorner[6] = { float2(-1,-1), float2(1,-1), float2(1,1), float2(-1,-1), float2(1,1), float2(-1,1) };\n\nPOut ParticleVS(PIn v) {\n  float2 c = ParticleCorner[v.vertex];\n  float3 center = v.p0.xyz; float2 size = v.p1.xy;\n  float3 world; float3 normal = -CamForward.xyz;\n  if (PDrawer == 1) {\n    // Stretched along its motion, turned to the camera around it (the game's motion blur vertex stage).\n    float3 heading = v.axis.xyz; float speed = length(heading);\n    heading = speed > 1e-5 ? heading/speed : CamUp.xyz;\n    float3 toEye = normalize(Eye.xyz - center);\n    float3 side = cross(heading, -toEye); float sl = length(side); side = sl > 1e-5 ? side/sl : CamRight.xyz;\n    world = center + heading*(c.y*size.y*max(v.p1.w, 0) + v.axis.w*size.y) + side*(c.x*size.x);\n    normal = toEye;\n  } else if (PDrawer == 6 || PDrawer == 7) {\n    // A stretch of ribbon: along it from start to end, across it as wide as each end, turned to the camera.\n    float t = c.y*.5 + .5;\n    float3 along = v.axis.xyz; float l = length(along);\n    float3 p = center + along*t;\n    float3 toEye = normalize(Eye.xyz - p);\n    float3 side = l > 1e-5 ? cross(along/l, toEye) : CamRight.xyz; float sl = length(side); side = sl > 1e-5 ? side/sl : CamRight.xyz;\n    world = p + side*(c.x*lerp(size.x, size.y, t));\n    POut o; o.position = mul(float4(world, 1), VP);\n    o.uvFrame = float4(lerp(v.p1.z, v.p1.w, t), c.x*.5 + .5, 0, 0); o.color = float4(v.color.rgb, lerp(v.color.a, v.p0.w, t));\n    o.world = world; o.normal = toEye;\n    return o;\n  } else {\n    float cs = cos(v.p0.w), sn = sin(v.p0.w);\n    float2 d = float2(c.x*size.x, c.y*size.y + v.axis.w*size.y);\n    // The game's billboard vertex stage: the corner turned clockwise by the particle's rotation.\n    float2 r = float2(d.x*cs + d.y*sn, d.y*cs - d.x*sn);\n    float3 axisU = CamRight.xyz, axisV = CamUp.xyz;\n    if (PDrawer == 4) { axisU = PK.xyz; axisV = PL.xyz; normal = normalize(cross(axisU, axisV)); }\n    world = center + axisU*r.x + axisV*r.y;\n  }\n  POut o; o.position = mul(float4(world, 1), VP);\n  o.uvFrame = float4(c*.5 + .5, v.p1.z, 0); o.color = v.color; o.world = world; o.normal = normal;\n  return o;\n}\n\n// Krystek's fit of the black-body locus (CIE 1960 u, v), to linear sRGB at unit luminance.\nfloat3 BlackbodyColor(float T) {\n  float u = (((T*1.28641e-07) + 0.000154118)*T + 0.860118) / ((((T*7.08145e-07) + 0.00084242)*T) + 1);\n  float w = (((T*4.20482e-08) + 4.22806e-05)*T + 0.317399) / ((1 - T*2.89742e-05) + T*T*1.61456e-07);\n  float d = u*2 + 4 - w*8;\n  float x = u*3/d, y = w*2/d;\n  float X = x/y, Z = (1 - x - y)/y;\n  return float3(X*3.24045 - 1.53714 - 0.498531*Z, 1.87601 - X*0.969266 + 0.041556*Z, X*0.0556434 - 0.204026 + 1.05723*Z);\n}\n\n// How far behind the particle the scene's surface is, in metres (large on the sky).\nfloat SceneBehind(POut v) {\n  int2 pixel = int2(v.position.xy);\n#ifdef PARTICLE_MSAA\n  float depth = ParticleDepth.Load(pixel, 0);\n#else\n  float depth = ParticleDepth.Load(int3(pixel, 0));\n#endif\n  if (depth <= 0) return 1e4;\n  float2 ndc = v.position.xy*float2(Eye.w, Origin.w)*float2(2, -2) + float2(-1, 1);\n  float4 h = mul(float4(ndc, depth, 1), InverseVP);\n  return length(h.xyz/h.w - Eye.xyz) - length(v.world - Eye.xyz);\n}\n\n// What the editor's light does to smoke: sun and sky by day, the night preview's faint sky.\nfloat3 ParticleLight() {\n  if (LightInfo.y > .5) return float3(.05, .06, .085);\n  return SunColor.rgb*.32 + Lin(Zenith.rgb)*.9 + Lin(Horizon.rgb)*.5;\n}\n\n// One frame of a sheet: column from the frame number, rows counted from the picture's top\n// (the game adds one sheet width to the frame so that the row lands there after wrapping).\nfloat2 SheetUv(float2 uv, float frame, float columns, float rows) {\n  return float2((floor(frame) + uv.x)/columns, (uv.y - floor(frame/columns))/rows);\n}\n\nfloat4 ParticlePS(POut v) : SV_TARGET {\n  float2 uv = v.uvFrame.xy; float frame = v.uvFrame.z; float4 pc = v.color;\n  float time = TimeExposure.x;\n  float alpha; float3 color; float additive = PA.x;\n  if (PMode == 0) {\n    float W = PA.z, H = PA.w; bool rows = PD.w > .5;\n    float f0 = rows ? W*floor(frame) + (W - 1)*pc.b : W + frame;\n    float f1 = rows ? f0 + 1 : frame + 1 + W;\n    float blend = frac(rows ? (W - 1)*pc.b : frame + 1 + W);\n    float4 t0 = PTex0.Sample(S, SheetUv(uv, f0, W, H)), t1 = PTex0.Sample(S, SheetUv(uv, f1, W, H));\n    float4 t = lerp(t0, t1, blend);\n    float heat = t.r, opacity = lerp(t.a, t.r, PB.y);\n    float facing = 1;\n    if (PE.w >= .0001) { float f = saturate(abs(dot(normalize(v.normal), normalize(v.world - Eye.xyz)))/PE.w); facing = f*f; }\n    float mask = 1;\n    if (PFlags & 1) { float m = PTex1.Sample(S, uv*PH.xy + PH.zw*time).r; mask = m + (1 - 2*m)*PE.y; }\n    float straight = opacity*pc.a*PB.w;\n    float eaten = saturate(PB.w*(pc.a - 1 + opacity));\n    float a = lerp(eaten, straight, floor(PC.x));\n    a = saturate(pow(abs(a), PB.z));\n    float soft = 1;\n    if (PD.z != 0) { float s = saturate(SceneBehind(v)*abs(PD.z)); soft = PD.z < 0 ? (1 - s)*s : s; }\n    alpha = saturate(PE.z*facing*mask*a*soft);\n    clip(alpha - .001);\n    float3 smoke = lerp(PG.rgb, PF.rgb, t.b)*additive;\n    float scale = pc.r*120*facing*PA.y;\n    float scatterT = saturate(pow(abs(opacity*t.g), PC.z))*pc.g*PC.y*scale;\n    float heatT = scale*pow(abs(heat), PB.x);\n    float3 glow = pow(heatT*.0004, 4)*BlackbodyColor(heatT) + pow(scatterT*.0004, 4)*BlackbodyColor(scatterT);\n    float hi = max(glow.r, max(glow.g, glow.b)), lo = min(glow.r, min(glow.g, glow.b)), range = hi - lo;\n    float hue = 0, saturation = 0;\n    if (range != 0) {\n      hue = glow.r < hi ? (glow.g < hi ? (glow.r - glow.g)/range + 4 : (glow.b - glow.r)/range + 2) : (glow.g - glow.b)/range;\n      hue = frac(hue/6); saturation = range/hi;\n    }\n    float h6 = frac(PD.x*hue + PC.w)*6; float sat = PD.y + saturation;\n    float3 k = float3(saturate(abs(h6 - 3) - 1), saturate(2 - abs(h6 - 2)), saturate(2 - abs(h6 - 4)));\n    float unpremultiply = (1/(alpha + .009) - 1)*PB.y + 1;\n    float3 fire = max(0, ((k - 1)*sat + 1)*hi*2*unpremultiply);\n    float3 lit = PE.x < 1 ? lerp(ParticleLight(), 1, PE.x)*smoke : smoke;\n    color = lit + fire*ParticleInfo.x;\n    alpha -= .001;\n  } else {\n    if (PD.w > 0) uv = uv.yx;\n    float2 distort = 0;\n    if (PB.w > 0 && (PFlags & 2)) distort = (PTex2.Sample(S, uv*PI_.xy + PJ.xy*time).xy*2 - 1)*PB.w;\n    float2 base = uv*PG.xy + distort + PH.xy*time;\n    float W = PA.z, H = PA.w;\n    float4 t = PTex0.Sample(S, SheetUv(base, W + frame, W, H));\n    if (PB.x > 0) t = lerp(t, PTex0.Sample(S, SheetUv(base, frame + 1 + W, W, H)), frac(frame));\n    float straight = saturate(t.a*pc.a*PC.x);\n    float3 texel = PD.y > 0 ? t.rrr : t.rgb;\n    float3 c = float3(t.r, texel.g, texel.b)*pc.rgb;\n    if (PD.x > 0 && (PFlags & 1)) straight *= PTex1.Sample(S, uv).r;\n    float4 shaped = float4(t.r, texel.g, texel.b, t.a);\n    if (PC.w != 0) {\n      float rim = saturate(1 - abs(dot(normalize(v.normal), normalize(Eye.xyz - v.world))));\n      shaped *= saturate(pow(max(1 - rim*rim, 0), PC.z));\n    }\n    float a = PD.z > 0 ? saturate(PC.x*(pc.a - 1 + shaped.a)) : straight;\n    float soft = PC.y != 0 ? saturate(SceneBehind(v)*PC.y) : 1;\n    alpha = soft*a;\n    clip(alpha - .001);\n    float luminance = dot(c, float3(.299, .587, .114));\n    float3 tinted = PF.rgb*lerp(c, luminance, PB.y);\n    color = pow(max(0, PA.y*pow(abs(tinted), PB.z)), 2.2)*saturate(soft*shaped.rgb);\n    color *= (log(PE.x*100 + 1) + 1)*ParticleInfo.x*4;\n  }\n  // Premultiplied: additive emitters leave the background as it is, blended ones cover it.\n  return float4(Display(Fog(color, v.world))*alpha, saturate(additive*alpha));\n}\n\n// Mesh particles: p1 holds the scale on the mesh's axes, axis its orientation (a quaternion).\nstruct PMIn { float3 position:POSITION; float3 normal:NORMAL; float4 p0:PRT0; float4 p1:PRT1; float4 color:PRT2; float4 axis:PRT3; };\nstruct PMOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:TEXCOORD1; float3 world:TEXCOORD2; };\nfloat3 PTurn(float4 q, float3 p) { return p + 2*cross(q.xyz, cross(q.xyz, p) + q.w*p); }\nPMOut ParticleMeshVS(PMIn v) {\n  float3 scale = float3(v.p1.x, v.p1.y, v.p1.z);\n  float3 world = v.p0.xyz + PTurn(v.axis, v.position*scale);\n  PMOut o; o.position = mul(float4(world, 1), VP); o.normal = PTurn(v.axis, v.normal/max(abs(scale), 1e-4)); o.color = v.color; o.world = world;\n  return o;\n}\nfloat4 ParticleMeshPS(PMOut v, bool front : SV_IsFrontFace) : SV_TARGET {\n  clip(v.color.a - .05);\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(PF.rgb)*saturate(v.color.rgb);\n  float3 c = Light(albedo, n, PA.x, PA.y, v.world) + PG.rgb*PG.w;\n  return float4(Display(Fog(c, v.world)), 1);\n}\nfloat4 LightGradientPS(MOut v) : SV_TARGET {\n  float3 bottom = Layers[0].color.rgb, top = Layers[0].tile.rgb;\n  float blended = Layers[0].color.a, byShape = Layers[0].tile.a;\n  float multiplier = Layers[0].rough.x, nearRate = Layers[0].rough.y, facingRate = Layers[0].rough.z, fullFrom = Layers[0].rough.w;\n  float ground = Layers[0].metal.x, span = Layers[0].metal.y, direction = Layers[0].metal.z, roundAt = Layers[0].metal.w;\n  float roundScale = Layers[1].color.x;\n  float2 uv = v.uv; float back = 1 - uv.y;\n  // Its round shape, widest at roundAt along the plane.\n  float rx = (uv.x - .5)*2*roundScale;\n  float ry = roundScale*(1 - min(uv.y/max(roundAt, 1e-5), back/max(1 - roundAt, 1e-5)));\n  float shape = saturate(1 - sqrt(rx*rx + ry*ry));\n  // Bottom to top color: by the height above the ground position (the game's Z is this space's\n  // Y), or by the shape.\n  float height = max(0, v.world.y + Origin.y - ground)/max(span, 1e-5);\n  float3 color = lerp(bottom, top, saturate(lerp(height, shape, byShape)))*multiplier;\n  // How far behind the plane the scene is, along the view: the light dies out with it (faster\n  // when the plane faces the camera), so that nothing shows on the sky.\n  int2 pixel = int2(v.position.xy);\n#ifdef PARTICLE_MSAA\n  float depth = ParticleDepth.Load(pixel, 0);\n#else\n  float depth = ParticleDepth.Load(int3(pixel, 0));\n#endif\n  float behind = 1e5;\n  if (depth > 0) {\n    float2 ndc = v.position.xy*float2(Eye.w, Origin.w)*float2(2, -2) + float2(-1, 1);\n    float4 h = mul(float4(ndc, depth, 1), InverseVP);\n    behind = max(0, dot(h.xyz/h.w - v.world, CamForward.xyz));\n  }\n  float facing = saturate(dot(-normalize(v.normal), CamForward.xyz));\n  float reach = 1 - saturate(behind*lerp(nearRate, facingRate, facing));\n  float distance = length(v.world - Eye.xyz);\n  float mask = saturate(min(uv.y/max(direction, 1e-5), back/max(1 - direction, 1e-5))*shape*min(1, distance/max(fullFrom, 1e-3))*reach);\n  // The editor's distance haze dims it as it dims what it lights.\n  if (EyeFog.w > 0) mask *= exp(-distance*EyeFog.w);\n  // Selected: the plane itself shows, as a faint sheet of the selection's color.\n  if (v.color.w > 1.5) return float4(Display(color*ParticleInfo.z)*mask + pow(saturate(v.color.rgb), 1/2.2)*.2, saturate(blended*mask + .2));\n  clip(mask - .0005);\n  return float4(Display(color*ParticleInfo.z)*mask, saturate(blended*mask));\n}";
		_gradientPs = Device.CreatePixelShader(Compiler.Compile(shaderSource, "LightGradientPS", "NCWE.LightGradient", "ps_5_0").Span);
		BlendDescription blendStateDesc = default;
		blendStateDesc.RenderTarget[0] = new RenderTargetBlendDescription
		{
			BlendEnable = true,
			SourceBlend = Blend.InverseDestinationColor,
			DestinationBlend = Blend.InverseSourceAlpha,
			BlendOperation = BlendOperation.Add,
			SourceBlendAlpha = Blend.One,
			DestinationBlendAlpha = Blend.InverseSourceAlpha,
			BlendOperationAlpha = BlendOperation.Add,
			RenderTargetWriteMask = ColorWriteEnable.All
		};
		_gradientBlend = Device.CreateBlendState(blendStateDesc);
	}

	private void DisposeLightGradients()
	{
		_gradientPs?.Dispose();
		_gradientBlend?.Dispose();
		_gradientDraws.Clear();
	}

	private bool DrawLightGradients(CameraFrame frame)
	{
		LightGradientDraws = 0;
		if (_gradientDraws.Count == 0)
		{
			return false;
		}
		if (Wireframe || (object)_depthRead == null || (object)_depthSource == null || (object)_slotStream == null)
		{
			_gradientDraws.Clear();
			return false;
		}
		UpdateParticleFrame(frame);
		UpdateMaterialFrame();
		Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		Context.IASetInputLayout(_surfaceInstanceLayout);
		Context.VSSetShader(_materialVs);
		Context.PSSetShader(_gradientPs);
		Context.VSSetConstantBuffer(0u, _instanceFrame);
		Context.PSSetConstantBuffer(0u, _instanceFrame);
		Context.PSSetConstantBuffer(1u, _lighting);
		Context.PSSetConstantBuffer(5u, _particleFrame);
		Context.VSSetShaderResource(0u, _instanceStaticView);
		Context.IASetVertexBuffer(1u, _slotStream, 4u);
		Context.OMSetRenderTargets(_sceneView, _depthRead);
		Context.OMSetBlendState(_gradientBlend);
		Context.OMSetDepthStencilState(_particleDepth);
		Context.RSSetState(_rasterizer);
		Context.PSSetShaderResource(12u, _depthSource);
		_gradientDraws.Sort(((Batch Batch, GpuPart Part, ID3D11Buffer Uv, GpuMaterial Material) a, (Batch Batch, GpuPart Part, ID3D11Buffer Uv, GpuMaterial Material) b) => b.Batch.Distance.CompareTo(a.Batch.Distance));
		foreach (var (batch, gpuPart, buffer, m) in _gradientDraws)
		{
			BindMaterial(m);
			Context.IASetVertexBuffer(2u, buffer, 8u);
			Context.IASetVertexBuffer(0u, gpuPart.Vertices, 24u);
			Context.IASetIndexBuffer(gpuPart.Indices, Format.R32_UInt, 0u);
			Context.DrawIndexedInstanced(gpuPart.Count, (uint)batch.Count, 0u, 0, (uint)batch.Start);
			DrawCalls++;
			LightGradientDraws++;
			DrawnTriangles += (long)gpuPart.Count / 3L * batch.Count;
		}
		_gradientDraws.Clear();
		Context.PSSetShaderResource(12u, null);
		Context.OMSetRenderTargets(_sceneView, _depthView);
		Context.OMSetBlendState(null);
		Context.OMSetDepthStencilState(_depthState);
		Context.RSSetState(Wireframe ? _wireframe : _rasterizer);
		return true;
	}

	public bool RenderMaterialBall(SurfaceMaterial material, float yaw, float pitch, float distance = 2.9f, float lightYaw = 0f)
	{
		if ((object)_sceneView == null)
		{
			return true;
		}
		PumpMaterials();
		EnsureBall();
		Context.ClearState();
		Context.OMSetRenderTargets(_sceneView, _depthView);
		Context.ClearRenderTargetView(_sceneView, new Color4(0.047f, 0.063f, 0.085f));
		Context.ClearDepthStencilView(_depthView, DepthStencilClearFlags.Depth | DepthStencilClearFlags.Stencil, 0f, 0);
		Context.RSSetViewport(0f, 0f, SceneWidth, SceneHeight);
		Vector3 vector = distance * new Vector3(MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch), MathF.Cos(pitch) * MathF.Cos(yaw));
		Matrix4x4 view = Matrix4x4.CreateLookAt(vector, Vector3.Zero, Vector3.UnitY);
		float num = (float)SceneWidth / (float)SceneHeight;
		float num2 = 0.05f;
		float num3 = 100f;
		float num4 = Math.Min(1f, num) / MathF.Tan((float)Math.PI / 10f);
		CameraFrame frame = new CameraFrame(Projection: new Matrix4x4(num4 / num, 0f, 0f, 0f, 0f, num4, 0f, 0f, 0f, 0f, num2 / (num3 - num2), -1f, 0f, 0f, num2 * num3 / (num3 - num2), 0f), Origin: Vector3.Zero, View: view);
		bool nightPreview = NightPreview;
		NightPreview = false;
		_sunYaw = lightYaw;
		UpdateLighting(frame, atmosphere: false);
		NightPreview = nightPreview;
		_sunYaw = 0f;
		DrawSky();
		UpdateMaterialFrame();
		Context.RSSetState(_rasterizer);
		Context.OMSetDepthStencilState(_depthState);
		Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		Context.IASetInputLayout(_surfaceInstanceLayout);
		Context.IASetVertexBuffer(0u, _ballVertices, 24u);
		Context.IASetVertexBuffer(1u, _ballSlot, 4u);
		Context.IASetVertexBuffer(2u, _ballUv, 8u);
		Context.IASetIndexBuffer(_ballIndices, Format.R32_UInt, 0u);
		Context.UpdateSubresource<InstanceFrame>(new InstanceFrame
		{
			ViewProjection = frame.ViewProjection,
			Eye = new Vector4(vector, 0f),
			Origin = default
		}, _instanceFrame);
		Context.VSSetShader(_materialVs);
		Context.VSSetConstantBuffer(0u, _instanceFrame);
		Context.VSSetShaderResource(0u, _ballInstanceView);
		if ((object)_partColor == null)
		{
			_partColor = Device.CreateBuffer(16u, BindFlags.ConstantBuffer);
		}
		Context.UpdateSubresource<Vector4>(new Vector4(0.35f, 0.35f, 0.35f, 1f), _partColor);
		Context.VSSetConstantBuffer(2u, _partColor);
		Context.PSSetConstantBuffer(0u, _instanceFrame);
		Context.PSSetConstantBuffer(1u, _lighting);
		Context.PSSetShaderResource(3u, _previewLightView);
		Context.PSSetSampler(0u, _materialSampler);
		GpuMaterial gpuMaterial3;
		if (!_gpuMaterials.TryGetValue(material.Key, out GpuMaterial value))
		{
			GpuMaterial gpuMaterial = (_gpuMaterials[material.Key] = new GpuMaterial(material));
			gpuMaterial3 = gpuMaterial;
		}
		else
		{
			gpuMaterial3 = value;
		}
		GpuMaterial gpuMaterial4 = gpuMaterial3;
		if (material.Kind != SurfaceKind.Hidden)
		{
			if (material.Transparent)
			{
				SurfaceMaterial surfaceMaterial = new SurfaceMaterial("preview:core", SurfaceKind.Standard)
				{
					BaseColorScale = new Vector4(0.08f, 0.08f, 0.09f, 1f),
					RoughnessScale = 0f,
					RoughnessBias = 0.6f
				};
				GpuMaterial gpuMaterial6;
				if (!_gpuMaterials.TryGetValue(surfaceMaterial.Key, out GpuMaterial value2))
				{
					GpuMaterial gpuMaterial = (_gpuMaterials[surfaceMaterial.Key] = new GpuMaterial(surfaceMaterial));
					gpuMaterial6 = gpuMaterial;
				}
				else
				{
					gpuMaterial6 = value2;
				}
				GpuMaterial m = gpuMaterial6;
				Context.PSSetShader(_standardPs);
				BindMaterial(m);
				Context.DrawIndexedInstanced(_ballIndexCount, 1u, 0u, 0, 0u);
				Context.OMSetBlendState(_premultiplied);
				Context.OMSetDepthStencilState(_transparentDepth);
			}
			Context.PSSetShader(PixelShaderFor(material.Kind));
			BindMaterial(gpuMaterial4);
			Context.DrawIndexedInstanced(_ballIndexCount, 1u, 0u, 0, 0u);
			Context.OMSetBlendState(null);
		}
		if ((object)_multisampled != null)
		{
			Context.ResolveSubresource(_scene, 0u, _multisampled, 0u, Format.B8G8R8A8_UNorm);
		}
		_frameNumber++;
		if (gpuMaterial4.Missing == 0)
		{
			return _textureLoads == 0;
		}
		return false;
	}

	private void EnsureBall()
	{
		if ((object)_ballVertices != null)
		{
			return;
		}
		List<MeshVertex> list = new List<MeshVertex>();
		List<Vector2> list2 = new List<Vector2>();
		List<uint> list3 = new List<uint>();
		for (int i = 0; i <= 32; i++)
		{
			float num = (float)i / 32f;
			float x = num * (float)Math.PI;
			for (int j = 0; j <= 64; j++)
			{
				float num2 = (float)j / 64f;
				float x2 = num2 * ((float)Math.PI * 2f);
				Vector3 vector = new Vector3(MathF.Sin(x) * MathF.Cos(x2), MathF.Cos(x), MathF.Sin(x) * MathF.Sin(x2));
				list.Add(new MeshVertex(vector, vector));
				list2.Add(new Vector2(num2 * 2f, num));
			}
		}
		for (int k = 0; k < 32; k++)
		{
			for (int l = 0; l < 64; l++)
			{
				uint num3 = (uint)(k * 65 + l);
				uint num4 = num3 + 1;
				uint num5 = num3 + 64 + 1;
				uint num6 = num5 + 1;
				list3.AddRange(new _003C_003Ez__ReadOnlyArray<uint>(new uint[6] { num3, num5, num4, num4, num5, num6 }));
			}
		}
		_ballVertices = Device.CreateBuffer(list.ToArray(), BindFlags.VertexBuffer);
		_ballUv = Device.CreateBuffer(list2.ToArray(), BindFlags.VertexBuffer);
		_ballIndices = Device.CreateBuffer(list3.ToArray(), BindFlags.IndexBuffer);
		_ballIndexCount = (uint)list3.Count;
		_ballSlot = Device.CreateBuffer(new uint[1], BindFlags.VertexBuffer);
		InstanceGpu instanceGpu = new InstanceGpu
		{
			Row0 = new Vector4(1f, 0f, 0f, 0f),
			Row1 = new Vector4(0f, 1f, 0f, 0f),
			Row2 = new Vector4(0f, 0f, 1f, 0f),
			Translation = new Vector4(0f, 0f, 0f, 1f),
			N0 = new Vector4(1f, 0f, 0f, 0f),
			N1 = new Vector4(0f, 1f, 0f, 0f),
			N2 = new Vector4(0f, 0f, 1f, 0f),
			Color = new Vector4(0.6f, 0.6f, 0.6f, 1f)
		};
		_ballInstance = Device.CreateBuffer(new InstanceGpu[1] { instanceGpu }, new BufferDescription(128u, BindFlags.ShaderResource, ResourceUsage.Immutable, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 128u));
		_ballInstanceView = Device.CreateShaderResourceView(_ballInstance, new ShaderResourceViewDescription
		{
			Format = Format.Unknown,
			ViewDimension = ShaderResourceViewDimension.Buffer,
			Buffer = new BufferShaderResourceView
			{
				FirstElement = 0u,
				NumElements = 1u
			}
		});
	}

	private void DisposeBall()
	{
		_ballVertices?.Dispose();
		_ballIndices?.Dispose();
		_ballUv?.Dispose();
		_ballSlot?.Dispose();
		_ballInstanceView?.Dispose();
		_ballInstance?.Dispose();
	}

	private void CreateMaterialPipeline()
	{
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Layer { float4 color; float4 tile; float4 rough; float4 metal; uint4 flags; };\n// Aux: multilayered, the global normal's UV scale and bias; others, the screen (atlas columns,\n// rows, frames per second, picture read top-down).\ncbuffer Material : register(b3) { float4 BaseScale; float4 UvXform; float4 RoughMetal; float4 Misc; float4 EmissiveColor; float4 Tint; uint4 Flags; float4 Aux; Layer Layers[20]; };\ncbuffer MaterialFrame : register(b4) { float4 TimeExposure; float4 SunColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nTexture2D Baked : register(t1);\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);\nTexture2D BaseTex : register(t4);\nTexture2D NormalTex : register(t5);\nTexture2D RoughTex : register(t6);\nTexture2D MetalTex : register(t7);\nTexture2D EmissiveTex : register(t8);\nTexture2D DetailColorTex : register(t9);\nTexture2D DetailNormalTex : register(t10);\nTexture2D DetailRoughTex : register(t11);\nTexture2DArray<float> MaskArray : register(t4);\nTexture2D GlobalNormalTex : register(t5);\nTexture2D TerrainTint : register(t6);\nTexture2D LayerColor[20] : register(t8);\nTexture2D LayerNormal[20] : register(t28);\nTexture2D LayerRough[20] : register(t48);\nTexture2D LayerMetal[20] : register(t68);\nSamplerState S : register(s0);\n\nstruct VSIn { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };\nstruct MOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nMOut VS(VSIn v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  MOut o; o.position=mul(float4(world,1),VP); o.world=world; o.uv=v.uv;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // Linear color: selection (w=2) / the part's flat color / the instance tint (display encoded).\n  o.color = i.color.w > 1.5 ? float4(pow(saturate(i.color.rgb),2.2),2) : PartColor.w > 0 ? float4(saturate(PartColor.rgb),1) : float4(pow(saturate(i.color.rgb),2.2),1);\n  return o;\n}\n\nstatic const float PI = 3.14159265;\nfloat3 Lin(float3 c) { return pow(saturate(c), 2.2); }\n// 0 while lighting the terrain: its sky reflection leaves the sun's disk out (a rough ground\n// mirrored it as white spots; its sun highlight is the GGX term's).\nstatic float SunDisk = 1;\nfloat3 SkyLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Lin(Horizon.rgb), Lin(Zenith.rgb), pow(saturate(up), .55)) : lerp(Lin(Horizon.rgb), Lin(Ground.rgb)*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  if (LightInfo.y < .5) sky += (pow(s, 600)*30*SunDisk + pow(s, 12)*.15) * float3(1,.92,.8);\n  return sky;\n}\nfloat D_GGX(float NoH, float a) { float a2=a*a; float d=NoH*NoH*(a2-1)+1; return a2/(PI*d*d+1e-7); }\nfloat V_Smith(float NoV, float NoL, float a) { float k=a*.5; return .25/((NoV*(1-k)+k)*(NoL*(1-k)+k)+1e-5); }\nfloat3 F_Schlick(float3 f0, float c) { return f0 + (1-f0)*pow(1-c, 5); }\nfloat3 EnvBRDF(float3 f0, float rough, float NoV) {\n  const float4 c0 = float4(-1, -.0275, -.572, .022); const float4 c1 = float4(1, .0425, 1.04, -.04);\n  float4 r = rough*c0 + c1; float a004 = min(r.x*r.x, exp2(-9.28*NoV))*r.x + r.y;\n  float2 ab = float2(-1.04, 1.04)*a004 + r.zw; return f0*ab.x + ab.y;\n}float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// The linear colour that Display() turns into the sky as SkyShader draws it in a direction\n// (the tone curve run backwards): what a surface nearing the draw distance goes to, so that\n// nothing shows where it stops.\nfloat3 BackdropLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Horizon.rgb, Zenith.rgb, pow(saturate(up), .55)) : lerp(Horizon.rgb, Ground.rgb*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  sky += (pow(s, 180)*.9 + pow(s, 12)*.12)*float3(1,.92,.78);\n  float3 y = pow(clamp(sky, 0, .995), 2.2);\n  float3 p = .59*y - .03, q = 2.43*y - 2.51;\n  return (-p - sqrt(max(p*p - .56*q*y, 0)))/(2*q)/TimeExposure.y;\n}\n// Every pixel stage ends here: the draw distance cuts first, then the distance fog; a\n// surface nearing the draw distance goes to the backdrop's colour whatever the fog.\nfloat3 Fog(float3 c, float3 world) {\n  ClipFar(world);\n  float3 view = world - EyeFog.xyz; float d = length(view);\n  float gone = ClipGone(d);\n  if (EyeFog.w <= 0 && gone <= 0) return c;\n  float3 dir = view/max(d,1e-3);\n  if (EyeFog.w > 0) c = lerp(c, SkyLinear(dir), saturate(1-exp(-d*EyeFog.w)));\n  return gone > 0 ? lerp(c, BackdropLinear(dir), gone) : c;\n}\n// Sun and sky by day; by night, a faint sky and the placed and game lights.\nfloat3 Light(float3 albedo, float3 n, float rough, float metal, float3 world) {\n  float3 V = normalize(EyeFog.xyz - world); float NoV = saturate(dot(n,V)) + 1e-4;\n  float3 diffuse = albedo*(1-metal); float3 f0 = lerp(.04, albedo, metal);\n  float a = max(rough*rough, .003);\n  float3 R = reflect(-V, n);\n  float3 c = 0;\n  if (LightInfo.y > .5) {\n    c = diffuse*float3(.02,.024,.035) + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*.5;\n    // The nearest 160 lights (sorted by the host), with a light Blinn-Phong highlight:\n    // every textured pixel runs this loop.\n    uint count=min((uint)LightInfo.x, 160u);\n    float power = clamp(2/(a*a) - 2, 1, 2048), norm = (power + 8)/(8*PI);\n    for (uint i=0;i<count;i++) {\n      PreviewLight l=PreviewLights[i];\n      float3 L=l.position-world; float d2=dot(L,L);\n      if (d2>=l.radius*l.radius) continue;\n      float d=sqrt(d2); L/=max(d,1e-3);\n      float w=saturate(1-d2*d2/(l.radius*l.radius*l.radius*l.radius)); w*=w;\n      float cone=1; if (l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n      float NoL=saturate(dot(n,L));\n      float spec=pow(saturate(dot(n,normalize(V+L))), power)*norm;\n      c += (diffuse/PI + f0*spec)*l.color*(w/(d2+1))*NoL*cone*PI;\n    }\n    return c;\n  }\n  float3 L = Sun.xyz; float NoL = saturate(dot(n,L)); float3 H = normalize(V+L);\n  float3 spec = D_GGX(saturate(dot(n,H)),a)*V_Smith(NoV,NoL,a)*F_Schlick(f0,saturate(dot(V,H)));\n  c = (diffuse/PI + spec)*SunColor.rgb*NoL;\n  float3 skyIrradiance = lerp(Lin(Ground.rgb)*.8, Lin(Zenith.rgb)*1.6 + Lin(Horizon.rgb)*.6, n.y*.5+.5);\n  c += diffuse*skyIrradiance + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*(1-rough*.5);\n  return c;\n}\nfloat3 Aces(float3 x) { return saturate((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14)); }\nfloat3 Display(float3 c) { return pow(Aces(c*TimeExposure.y), 1/2.2); }\nfloat3 Selected(float3 c, float4 color) { return color.w > 1.5 ? lerp(c, color.rgb*1.4, .55) : c; }\n\n// Tangent frame from screen-space derivatives (no tangents in the vertex data).\nfloat3 Perturb(float3 N, float3 p, float2 uv, float3 tn) {\n  float3 dp1 = ddx(p), dp2 = ddy(p); float2 duv1 = ddx(uv), duv2 = ddy(uv);\n  float3 dp2perp = cross(dp2, N), dp1perp = cross(N, dp1);\n  float3 T = dp2perp*duv1.x + dp1perp*duv2.x; float3 B = dp2perp*duv1.y + dp1perp*duv2.y;\n  float invmax = rsqrt(max(max(dot(T,T), dot(B,B)), 1e-20));\n  return normalize(T*invmax*tn.x - B*invmax*tn.y + N*tn.z);\n}\nfloat3 TangentNormal(float4 s, float strength) { float2 xy = (s.xy*2-1)*strength; return normalize(float3(xy, sqrt(saturate(1-dot(xy,xy))) + 1e-3)); }\n\n// Screens: the picture top-down; an atlas shows one frame at a time.\nfloat2 ScreenUv(float2 uv) {\n  if (Aux.w > .5) uv.y = 1 - uv.y;\n  if (Aux.x*Aux.y > 1.5) {\n    uint columns = max((uint)Aux.x, 1u), rows = max((uint)Aux.y, 1u);\n    uint frame = (uint)(TimeExposure.x*Aux.z) % (columns*rows);\n    uv = (frac(uv) + float2(frame % columns, frame / columns))/float2(columns, rows);\n  }\n  return uv;\n}\n\n// Multilayer levels: (In.x, In.y, Out.x, Out.y).\nfloat Level(float x, float4 l) { return lerp(l.w, l.z, saturate((x - l.y)/max(l.x - l.y, 1e-4))); }\n\nstruct Surface { float3 albedo; float alpha; float3 n; float rough; float metal; float3 emissive; };\nSurface Standard(MOut v, bool front) {\n  float2 uv = ScreenUv(v.uv*UvXform.xy + UvXform.zw);\n  uint f = Flags.x;\n  float4 base = (f & 1) ? BaseTex.Sample(S, uv) : float4(1,1,1,1);\n  if (f & 256) base.rgb = v.color.rgb;\n  Surface s;\n  s.alpha = base.a*BaseScale.a;\n  s.albedo = base.rgb*BaseScale.rgb;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (f & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x));\n  s.n = n;\n  s.rough = saturate(((f & 4) ? RoughTex.Sample(S, uv).r : .55)*RoughMetal.x + RoughMetal.y);\n  s.metal = saturate(((f & 8) ? MetalTex.Sample(S, uv).r : 0)*RoughMetal.z + RoughMetal.w);\n  // The Earth: its cloud cover (in the emissive map's place), white and matte over the ground.\n  if (f & 32768) { float cloud = saturate(EmissiveTex.Sample(S, uv).r*Misc.w); s.albedo = lerp(s.albedo, .92, cloud); s.rough = lerp(s.rough, .95, cloud); }\n  // Over a low-resolution bake (bent road pieces, road proxies): the street asphalt\n  // (Layers[0], tiled in world space at Layers[1].color.w metres per UV unit) is drawn where\n  // the bake shows its asphalt (Layers[1].color.rgb); the bake's departures from it (markings,\n  // curbs, sidewalks) brighten or tint it. Projected from above, it fades out on steep faces.\n  float flat = saturate(abs(normalize(v.normal).y)*3 - 2);\n  if ((f & 3584) && flat > 0) {\n    Layer l = Layers[0]; float4 d = Layers[1].color;\n    // Where a proxy's bake is cut out (alpha test), the game draws a generated junction or road\n    // mesh the archives do not ship: on the road's top faces it is plain asphalt here.\n    if (Misc.y > 0 && s.alpha < Misc.y && flat > .5) { s.albedo = d.rgb; s.alpha = 1; }\n    float2 duv = float2(v.world.x + Origin.x, -(v.world.z + Origin.z))/d.w*l.tile.x + l.tile.yz;\n    if (f & 512) {\n      float3 tex = DetailColorTex.Sample(S, duv).rgb, mean = DetailColorTex.SampleLevel(S, duv, 12).rgb;\n      float3 ratio = s.albedo/max(d.rgb, .004);\n      float bright = dot(ratio, float3(.3,.59,.11));\n      ratio = lerp(bright, ratio, .7);\n      // Far from asphalt (curbs, sidewalks, paint): the bake's own color, with the asphalt's grain.\n      float away = saturate((bright - 1.5)/1.5);\n      float3 asphalt = tex*l.color.rgb*min(ratio, 2.5), own = s.albedo*lerp(1, tex/max(mean, .02), .5);\n      s.albedo = lerp(s.albedo, lerp(asphalt, own, away), flat);\n    }\n    if (f & 1024) s.n = normalize(lerp(s.n, Perturb(s.n, v.world, duv, TangentNormal(DetailNormalTex.Sample(S, duv), l.tile.w)), flat));\n    // Real streets mix rougher layers (sand, patches) through their masks: matter than the bare layer.\n    if (f & 2048) s.rough = lerp(s.rough, lerp(saturate(Level(DetailRoughTex.Sample(S, duv).r, l.rough)), .85, .5), flat);\n  }\n  s.emissive = 0;\n  if (Misc.z > 0) {\n    float3 e = EmissiveColor.rgb*Misc.z;\n    if (Flags.z == 4) { e *= (f & 1) ? base.rgb : 1; s.albedo *= .15; }   // emissive kinds: the texture is the light\n    else if (f & 16) e *= EmissiveTex.Sample(S, uv).rgb;\n    s.emissive = e*(LightInfo.y > .5 ? 1.6 : 1);\n  }\n  return s;\n}\n\nfloat4 StandardPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  if (Misc.y > 0) clip(s.alpha - Misc.y);\n  // The sky of the orbital station (16384) stands outside the air: no haze, no draw distance.\n  // The stars are their picture alone, black until it arrives and beyond its edges where it\n  // does not span the sphere (the galaxy's band); the Earth is lit like the rest.\n  if (Flags.x & 16384) {\n    float along = v.uv.y*UvXform.y + UvXform.w;\n    float band = UvXform.y > 1.001 ? saturate(min(along, 1 - along)*12) : 1;\n    float3 sky = Flags.z == 4 ? ((Flags.x & 1) ? s.emissive*band : 0) : Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n    return float4(Display(Selected(sky, v.color)), 1);\n  }\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Decals: the surface's color over what is below, by its alpha.\nfloat4 DecalPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  float a = saturate(s.alpha*Misc.w);\n  if (a < .01) discard;\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color))*a, a);\n}\n\n// Multilayered: per layer, its mask weight (layer 0 covers all) blends its tiled, recolored\n// surface over the layers below. Explicit gradients: sampling happens in dynamic branches.\nstruct LayerSample { float3 c; float2 n; float r; float m; };\nLayerSample SampleLayer(Layer l, Texture2D color, Texture2D normal, Texture2D roughness, Texture2D metalness, float2 p, float2 pdx, float2 pdy) {\n  LayerSample s;\n  float2 luv = p*l.tile.x + l.tile.yz; float2 ldx = pdx*l.tile.x, ldy = pdy*l.tile.x;\n  uint lf = l.flags.x;\n  s.c = ((lf & 1) ? color.SampleGrad(S, luv, ldx, ldy).rgb : .5)*l.color.rgb;\n  s.n = (lf & 2) ? (normal.SampleGrad(S, luv, ldx, ldy).xy*2-1)*l.tile.w : 0;\n  s.r = Level((lf & 4) ? roughness.SampleGrad(S, luv, ldx, ldy).r : .5, l.rough);\n  s.m = Level((lf & 8) ? metalness.SampleGrad(S, luv, ldx, ldy).r : 0, l.metal);\n  return s;\n}\nvoid AddLayerSample(inout LayerSample a, LayerSample s, float w) { a.c += s.c*w; a.n += s.n*w; a.r += s.r*w; a.m += s.m*w; }\n\nfloat4 MultilayerPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv; float2 dx = ddx(uv), dy = ddy(uv);\n  float3 albedo = .5; float2 nxy = 0; float rough = .5, metal = 0;\n  // Terrain (UVs from the position, scale in UvXform.x): the layers seen from above, and from\n  // the sides where the ground is steep; UVs from above alone stretch them into streaks down\n  // slopes. Its detail normals are then bent in world space (dN), not by a UV tangent frame.\n  bool terrain = (Flags.x & 8192) != 0;\n  float3 tw = float3(0, 1, 0), dN = 0;\n  float h = (v.world.y + Origin.y)*UvXform.x;\n  float2 sx = float2(uv.y, -h), sz = float2(uv.x, -h);\n  float2 sxdx = ddx(sx), sxdy = ddy(sx), szdx = ddx(sz), szdy = ddy(sz);\n  if (terrain) { tw = max(abs(normalize(v.normal)) - .45, 0); tw /= tw.x + tw.y + tw.z; }      uint count = Flags.y;\n  [unroll] for (int i = 0; i < 20; i++) {\n    [branch] if ((uint)i < count) {\n      Layer l = Layers[i];\n      float w = i == 0 ? 1 : ((Flags.x & 32) ? MaskArray.SampleGrad(S, float3(uv, i), dx, dy) : 0);\n      w *= l.color.w;\n      [branch] if (w > .002) {\n        LayerSample s = (LayerSample)0, t; float3 d = 0;\n        [branch] if (tw.y > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], uv, dx, dy); AddLayerSample(s, t, tw.y); d += float3(t.n.x, 0, -t.n.y)*tw.y; }\n        [branch] if (tw.x > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sx, sxdx, sxdy); AddLayerSample(s, t, tw.x); d += float3(0, t.n.y, t.n.x)*tw.x; }\n        [branch] if (tw.z > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sz, szdx, szdy); AddLayerSample(s, t, tw.z); d += float3(t.n.x, t.n.y, 0)*tw.z; }\n        w = saturate(w);\n        albedo = lerp(albedo, s.c, w); nxy = lerp(nxy, s.n, w); dN = lerp(dN, d, w); rough = lerp(rough, s.r, w); metal = lerp(metal, s.m, w);\n      }\n    }\n  }\n  if (Flags.x & 4096) albedo *= TerrainTint.SampleGrad(S, uv, dx, dy).rgb*2;\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  if (Flags.x & 64) {\n    float2 g = GlobalNormalTex.SampleGrad(S, uv*Aux.xy + Aux.zw, dx*Aux.x, dy*Aux.y).xy*2-1;\n    // Terrain: the ground's own world normal (game x, y), not a detail over the mesh's slope.\n    if (Flags.x & 128) N = normalize(float3(g.x, sqrt(saturate(1 - dot(g, g))), -g.y));\n    else nxy += g*Misc.x;\n  }\n  // Ground is not metal, nor glossy: the terrain setup's metalness (0.3 to 0.5) and roughness\n  // levels (0.3 at places) gave it a silver, wet sheen the game does not show.\n  if (terrain) { N = normalize(N + dN - N*dot(dN, N)); metal = 0; rough = max(rough, .7); SunDisk = 0; }\n  else N = Perturb(N, v.world, uv, normalize(float3(nxy, 1)));\n  float3 c = Light(albedo, N, saturate(rough), saturate(metal), v.world);\n  SunDisk = 1;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Glass: the sky and the sun reflected (Fresnel), the tint over what is behind.\nfloat4 GlassPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.5));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(abs(dot(n,V)));\n  float F = .04 + .96*pow(1-NoV, 5);\n  float rough = (Flags.x & 4) ? saturate(RoughTex.Sample(S, uv).r*.5) : .05;\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), max(rough*rough,.002))*.25*SunColor.rgb*saturate(dot(n,Sun.xyz)); }\n  else refl *= .35;\n  float opacity = saturate(Misc.w);\n  float3 body = Light(Tint.rgb*.2, n, .2, 0, v.world);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + body*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Water: rolling waves (a few directional ripples), the sky reflected, a deep tint.\nfloat4 WaterPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float t = TimeExposure.x;\n  float3 p = v.world + Origin.xyz;\n  float2 q = p.xz;\n  float2 slope = 0;\n  const float2 dirs[4] = { float2(1,.3), float2(-.4,1), float2(.7,-.8), float2(-1,-.2) };\n  const float freq[4] = { .21, .37, .63, 1.13 };\n  [unroll] for (int i = 0; i < 4; i++) { float2 d = normalize(dirs[i]); float ph = dot(d, q)*freq[i] + t*(1.1 + i*.45); slope += d*cos(ph)*freq[i]*.06/(1+i*.6); }\n  float3 n = normalize(float3(-slope.x, 1, -slope.y));\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  n = normalize(N*n.y + float3(n.x, 0, n.z));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .02 + .98*pow(1-NoV, 5);\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb; }\n  else refl *= .4;\n  float3 deep = Light(Tint.rgb, N, .9, 0, v.world)*.6 + Tint.rgb*.05;\n  float opacity = saturate(Misc.w);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + deep*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Windows: reflective glass over a dim room; at night some rooms are lit (per window).\nfloat4 WindowPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 N = n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.4));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .04 + .96*pow(1-NoV, 5);\n  // The room: the atlas seen a little deeper than the glass (view parallax), blurred.\n  float3 room = float3(.012,.013,.016);\n  if (Flags.x & 16) {\n    float3 tv = float3(dot(-V, normalize(ddx(v.world))), dot(-V, normalize(ddy(v.world))), dot(-V, N));\n    float2 offset = tv.xy/max(abs(tv.z), .25)*.03;\n    room = EmissiveTex.SampleLevel(S, frac(uv*.5) + offset, 1.5).rgb*.35;\n  }\n  float3 cell = floor((v.world + Origin.xyz)*float3(.33,.3,.33));\n  float lit = frac(sin(dot(cell, float3(12.9898,78.233,37.719)))*43758.5453);\n  float3 c;\n  if (LightInfo.y > .5) c = room*(lit > .45 ? Tint.rgb*Misc.z*3 : float3(.05,.06,.08)) + SkyLinear(reflect(-V,n))*F*.4;\n  else {\n    float3 refl = SkyLinear(reflect(-V, n));\n    float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb*saturate(dot(n,Sun.xyz));\n    c = lerp(Light(room, N, .3, 0, v.world) + room*.5, refl, saturate(F + .18));\n  }\n  if (Flags.x & 1) { float4 w = BaseTex.Sample(S, uv); c = lerp(c, Light(w.rgb, n, .6, 0, v.world), w.a*.6); }\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Parts without a game material in Material shading: their flat color, lit the same way.\nstruct FlatIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 FlatPS(FlatIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(v.color.rgb);\n  float3 c = Light(albedo, n, .65, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\nstruct BakedIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 BakedPS(BakedIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  // Cut-out surfaces (custom meshes with alpha cut-out; road bakes are opaque), as SurfacePS.\n  float4 texel = Baked.Sample(S, v.uv);\n  clip(texel.a - .5);\n  float3 albedo = Lin(texel.rgb);\n  if (v.color.w > 1.5) albedo = lerp(albedo, Lin(v.color.rgb), .55);\n  float3 c = Light(albedo, n, .6, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}", "VS", "NCWE.Material", "vs_5_0");
		_materialVs = Device.CreateVertexShader(readOnlyMemory.Span);
		_standardPs = Ps("StandardPS");
		_multilayerPs = Ps("MultilayerPS");
		_glassPs = Ps("GlassPS");
		_waterPs = Ps("WaterPS");
		_decalPs = Ps("DecalPS");
		_windowPs = Ps("WindowPS");
		_flatLitPs = Ps("FlatPS");
		_surfaceLitPs = Ps("BakedPS");
		_materialSampler = Device.CreateSamplerState(new SamplerDescription
		{
			Filter = Filter.Anisotropic,
			AddressU = TextureAddressMode.Wrap,
			AddressV = TextureAddressMode.Wrap,
			AddressW = TextureAddressMode.Wrap,
			MaxAnisotropy = 8u,
			ComparisonFunc = ComparisonFunction.Never,
			MinLOD = 0f,
			MaxLOD = float.MaxValue
		});
		BlendDescription blendStateDesc = default;
		blendStateDesc.RenderTarget[0] = new RenderTargetBlendDescription
		{
			BlendEnable = true,
			SourceBlend = Blend.One,
			DestinationBlend = Blend.InverseSourceAlpha,
			BlendOperation = BlendOperation.Add,
			SourceBlendAlpha = Blend.One,
			DestinationBlendAlpha = Blend.InverseSourceAlpha,
			BlendOperationAlpha = BlendOperation.Add,
			RenderTargetWriteMask = ColorWriteEnable.All
		};
		_premultiplied = Device.CreateBlendState(blendStateDesc);
		_transparentDepth = Device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = true,
			DepthWriteMask = DepthWriteMask.Zero,
			DepthFunc = ComparisonFunction.GreaterEqual
		});
		_decalRasterizer = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.None,
			DepthClipEnable = true,
			MultisampleEnable = (SampleCount > 1),
			DepthBias = 48,
			SlopeScaledDepthBias = 1.5f
		});
		_decalCullBack = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.Back,
			FrontCounterClockwise = false,
			DepthClipEnable = true,
			MultisampleEnable = (SampleCount > 1),
			DepthBias = 48,
			SlopeScaledDepthBias = 1.5f
		});
		_decalCullMirrored = Device.CreateRasterizerState(new RasterizerDescription
		{
			FillMode = FillMode.Solid,
			CullMode = CullMode.Front,
			FrontCounterClockwise = false,
			DepthClipEnable = true,
			MultisampleEnable = (SampleCount > 1),
			DepthBias = 48,
			SlopeScaledDepthBias = 1.5f
		});
		_materialFrame = Device.CreateBuffer((uint)Marshal.SizeOf<MaterialFrame>(), BindFlags.ConstantBuffer);
		TextureBudget = Math.Clamp((long)DedicatedVideoMemory / 4L, 268435456L, PerfSwitches.On("texture-budget") ? 4294967296L : 1610612736);
		ID3D11PixelShader Ps(string entry)
		{
			return Device.CreatePixelShader(Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Layer { float4 color; float4 tile; float4 rough; float4 metal; uint4 flags; };\n// Aux: multilayered, the global normal's UV scale and bias; others, the screen (atlas columns,\n// rows, frames per second, picture read top-down).\ncbuffer Material : register(b3) { float4 BaseScale; float4 UvXform; float4 RoughMetal; float4 Misc; float4 EmissiveColor; float4 Tint; uint4 Flags; float4 Aux; Layer Layers[20]; };\ncbuffer MaterialFrame : register(b4) { float4 TimeExposure; float4 SunColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nTexture2D Baked : register(t1);\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);\nTexture2D BaseTex : register(t4);\nTexture2D NormalTex : register(t5);\nTexture2D RoughTex : register(t6);\nTexture2D MetalTex : register(t7);\nTexture2D EmissiveTex : register(t8);\nTexture2D DetailColorTex : register(t9);\nTexture2D DetailNormalTex : register(t10);\nTexture2D DetailRoughTex : register(t11);\nTexture2DArray<float> MaskArray : register(t4);\nTexture2D GlobalNormalTex : register(t5);\nTexture2D TerrainTint : register(t6);\nTexture2D LayerColor[20] : register(t8);\nTexture2D LayerNormal[20] : register(t28);\nTexture2D LayerRough[20] : register(t48);\nTexture2D LayerMetal[20] : register(t68);\nSamplerState S : register(s0);\n\nstruct VSIn { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };\nstruct MOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nMOut VS(VSIn v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  MOut o; o.position=mul(float4(world,1),VP); o.world=world; o.uv=v.uv;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // Linear color: selection (w=2) / the part's flat color / the instance tint (display encoded).\n  o.color = i.color.w > 1.5 ? float4(pow(saturate(i.color.rgb),2.2),2) : PartColor.w > 0 ? float4(saturate(PartColor.rgb),1) : float4(pow(saturate(i.color.rgb),2.2),1);\n  return o;\n}\n\nstatic const float PI = 3.14159265;\nfloat3 Lin(float3 c) { return pow(saturate(c), 2.2); }\n// 0 while lighting the terrain: its sky reflection leaves the sun's disk out (a rough ground\n// mirrored it as white spots; its sun highlight is the GGX term's).\nstatic float SunDisk = 1;\nfloat3 SkyLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Lin(Horizon.rgb), Lin(Zenith.rgb), pow(saturate(up), .55)) : lerp(Lin(Horizon.rgb), Lin(Ground.rgb)*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  if (LightInfo.y < .5) sky += (pow(s, 600)*30*SunDisk + pow(s, 12)*.15) * float3(1,.92,.8);\n  return sky;\n}\nfloat D_GGX(float NoH, float a) { float a2=a*a; float d=NoH*NoH*(a2-1)+1; return a2/(PI*d*d+1e-7); }\nfloat V_Smith(float NoV, float NoL, float a) { float k=a*.5; return .25/((NoV*(1-k)+k)*(NoL*(1-k)+k)+1e-5); }\nfloat3 F_Schlick(float3 f0, float c) { return f0 + (1-f0)*pow(1-c, 5); }\nfloat3 EnvBRDF(float3 f0, float rough, float NoV) {\n  const float4 c0 = float4(-1, -.0275, -.572, .022); const float4 c1 = float4(1, .0425, 1.04, -.04);\n  float4 r = rough*c0 + c1; float a004 = min(r.x*r.x, exp2(-9.28*NoV))*r.x + r.y;\n  float2 ab = float2(-1.04, 1.04)*a004 + r.zw; return f0*ab.x + ab.y;\n}float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// The linear colour that Display() turns into the sky as SkyShader draws it in a direction\n// (the tone curve run backwards): what a surface nearing the draw distance goes to, so that\n// nothing shows where it stops.\nfloat3 BackdropLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Horizon.rgb, Zenith.rgb, pow(saturate(up), .55)) : lerp(Horizon.rgb, Ground.rgb*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  sky += (pow(s, 180)*.9 + pow(s, 12)*.12)*float3(1,.92,.78);\n  float3 y = pow(clamp(sky, 0, .995), 2.2);\n  float3 p = .59*y - .03, q = 2.43*y - 2.51;\n  return (-p - sqrt(max(p*p - .56*q*y, 0)))/(2*q)/TimeExposure.y;\n}\n// Every pixel stage ends here: the draw distance cuts first, then the distance fog; a\n// surface nearing the draw distance goes to the backdrop's colour whatever the fog.\nfloat3 Fog(float3 c, float3 world) {\n  ClipFar(world);\n  float3 view = world - EyeFog.xyz; float d = length(view);\n  float gone = ClipGone(d);\n  if (EyeFog.w <= 0 && gone <= 0) return c;\n  float3 dir = view/max(d,1e-3);\n  if (EyeFog.w > 0) c = lerp(c, SkyLinear(dir), saturate(1-exp(-d*EyeFog.w)));\n  return gone > 0 ? lerp(c, BackdropLinear(dir), gone) : c;\n}\n// Sun and sky by day; by night, a faint sky and the placed and game lights.\nfloat3 Light(float3 albedo, float3 n, float rough, float metal, float3 world) {\n  float3 V = normalize(EyeFog.xyz - world); float NoV = saturate(dot(n,V)) + 1e-4;\n  float3 diffuse = albedo*(1-metal); float3 f0 = lerp(.04, albedo, metal);\n  float a = max(rough*rough, .003);\n  float3 R = reflect(-V, n);\n  float3 c = 0;\n  if (LightInfo.y > .5) {\n    c = diffuse*float3(.02,.024,.035) + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*.5;\n    // The nearest 160 lights (sorted by the host), with a light Blinn-Phong highlight:\n    // every textured pixel runs this loop.\n    uint count=min((uint)LightInfo.x, 160u);\n    float power = clamp(2/(a*a) - 2, 1, 2048), norm = (power + 8)/(8*PI);\n    for (uint i=0;i<count;i++) {\n      PreviewLight l=PreviewLights[i];\n      float3 L=l.position-world; float d2=dot(L,L);\n      if (d2>=l.radius*l.radius) continue;\n      float d=sqrt(d2); L/=max(d,1e-3);\n      float w=saturate(1-d2*d2/(l.radius*l.radius*l.radius*l.radius)); w*=w;\n      float cone=1; if (l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n      float NoL=saturate(dot(n,L));\n      float spec=pow(saturate(dot(n,normalize(V+L))), power)*norm;\n      c += (diffuse/PI + f0*spec)*l.color*(w/(d2+1))*NoL*cone*PI;\n    }\n    return c;\n  }\n  float3 L = Sun.xyz; float NoL = saturate(dot(n,L)); float3 H = normalize(V+L);\n  float3 spec = D_GGX(saturate(dot(n,H)),a)*V_Smith(NoV,NoL,a)*F_Schlick(f0,saturate(dot(V,H)));\n  c = (diffuse/PI + spec)*SunColor.rgb*NoL;\n  float3 skyIrradiance = lerp(Lin(Ground.rgb)*.8, Lin(Zenith.rgb)*1.6 + Lin(Horizon.rgb)*.6, n.y*.5+.5);\n  c += diffuse*skyIrradiance + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*(1-rough*.5);\n  return c;\n}\nfloat3 Aces(float3 x) { return saturate((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14)); }\nfloat3 Display(float3 c) { return pow(Aces(c*TimeExposure.y), 1/2.2); }\nfloat3 Selected(float3 c, float4 color) { return color.w > 1.5 ? lerp(c, color.rgb*1.4, .55) : c; }\n\n// Tangent frame from screen-space derivatives (no tangents in the vertex data).\nfloat3 Perturb(float3 N, float3 p, float2 uv, float3 tn) {\n  float3 dp1 = ddx(p), dp2 = ddy(p); float2 duv1 = ddx(uv), duv2 = ddy(uv);\n  float3 dp2perp = cross(dp2, N), dp1perp = cross(N, dp1);\n  float3 T = dp2perp*duv1.x + dp1perp*duv2.x; float3 B = dp2perp*duv1.y + dp1perp*duv2.y;\n  float invmax = rsqrt(max(max(dot(T,T), dot(B,B)), 1e-20));\n  return normalize(T*invmax*tn.x - B*invmax*tn.y + N*tn.z);\n}\nfloat3 TangentNormal(float4 s, float strength) { float2 xy = (s.xy*2-1)*strength; return normalize(float3(xy, sqrt(saturate(1-dot(xy,xy))) + 1e-3)); }\n\n// Screens: the picture top-down; an atlas shows one frame at a time.\nfloat2 ScreenUv(float2 uv) {\n  if (Aux.w > .5) uv.y = 1 - uv.y;\n  if (Aux.x*Aux.y > 1.5) {\n    uint columns = max((uint)Aux.x, 1u), rows = max((uint)Aux.y, 1u);\n    uint frame = (uint)(TimeExposure.x*Aux.z) % (columns*rows);\n    uv = (frac(uv) + float2(frame % columns, frame / columns))/float2(columns, rows);\n  }\n  return uv;\n}\n\n// Multilayer levels: (In.x, In.y, Out.x, Out.y).\nfloat Level(float x, float4 l) { return lerp(l.w, l.z, saturate((x - l.y)/max(l.x - l.y, 1e-4))); }\n\nstruct Surface { float3 albedo; float alpha; float3 n; float rough; float metal; float3 emissive; };\nSurface Standard(MOut v, bool front) {\n  float2 uv = ScreenUv(v.uv*UvXform.xy + UvXform.zw);\n  uint f = Flags.x;\n  float4 base = (f & 1) ? BaseTex.Sample(S, uv) : float4(1,1,1,1);\n  if (f & 256) base.rgb = v.color.rgb;\n  Surface s;\n  s.alpha = base.a*BaseScale.a;\n  s.albedo = base.rgb*BaseScale.rgb;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (f & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x));\n  s.n = n;\n  s.rough = saturate(((f & 4) ? RoughTex.Sample(S, uv).r : .55)*RoughMetal.x + RoughMetal.y);\n  s.metal = saturate(((f & 8) ? MetalTex.Sample(S, uv).r : 0)*RoughMetal.z + RoughMetal.w);\n  // The Earth: its cloud cover (in the emissive map's place), white and matte over the ground.\n  if (f & 32768) { float cloud = saturate(EmissiveTex.Sample(S, uv).r*Misc.w); s.albedo = lerp(s.albedo, .92, cloud); s.rough = lerp(s.rough, .95, cloud); }\n  // Over a low-resolution bake (bent road pieces, road proxies): the street asphalt\n  // (Layers[0], tiled in world space at Layers[1].color.w metres per UV unit) is drawn where\n  // the bake shows its asphalt (Layers[1].color.rgb); the bake's departures from it (markings,\n  // curbs, sidewalks) brighten or tint it. Projected from above, it fades out on steep faces.\n  float flat = saturate(abs(normalize(v.normal).y)*3 - 2);\n  if ((f & 3584) && flat > 0) {\n    Layer l = Layers[0]; float4 d = Layers[1].color;\n    // Where a proxy's bake is cut out (alpha test), the game draws a generated junction or road\n    // mesh the archives do not ship: on the road's top faces it is plain asphalt here.\n    if (Misc.y > 0 && s.alpha < Misc.y && flat > .5) { s.albedo = d.rgb; s.alpha = 1; }\n    float2 duv = float2(v.world.x + Origin.x, -(v.world.z + Origin.z))/d.w*l.tile.x + l.tile.yz;\n    if (f & 512) {\n      float3 tex = DetailColorTex.Sample(S, duv).rgb, mean = DetailColorTex.SampleLevel(S, duv, 12).rgb;\n      float3 ratio = s.albedo/max(d.rgb, .004);\n      float bright = dot(ratio, float3(.3,.59,.11));\n      ratio = lerp(bright, ratio, .7);\n      // Far from asphalt (curbs, sidewalks, paint): the bake's own color, with the asphalt's grain.\n      float away = saturate((bright - 1.5)/1.5);\n      float3 asphalt = tex*l.color.rgb*min(ratio, 2.5), own = s.albedo*lerp(1, tex/max(mean, .02), .5);\n      s.albedo = lerp(s.albedo, lerp(asphalt, own, away), flat);\n    }\n    if (f & 1024) s.n = normalize(lerp(s.n, Perturb(s.n, v.world, duv, TangentNormal(DetailNormalTex.Sample(S, duv), l.tile.w)), flat));\n    // Real streets mix rougher layers (sand, patches) through their masks: matter than the bare layer.\n    if (f & 2048) s.rough = lerp(s.rough, lerp(saturate(Level(DetailRoughTex.Sample(S, duv).r, l.rough)), .85, .5), flat);\n  }\n  s.emissive = 0;\n  if (Misc.z > 0) {\n    float3 e = EmissiveColor.rgb*Misc.z;\n    if (Flags.z == 4) { e *= (f & 1) ? base.rgb : 1; s.albedo *= .15; }   // emissive kinds: the texture is the light\n    else if (f & 16) e *= EmissiveTex.Sample(S, uv).rgb;\n    s.emissive = e*(LightInfo.y > .5 ? 1.6 : 1);\n  }\n  return s;\n}\n\nfloat4 StandardPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  if (Misc.y > 0) clip(s.alpha - Misc.y);\n  // The sky of the orbital station (16384) stands outside the air: no haze, no draw distance.\n  // The stars are their picture alone, black until it arrives and beyond its edges where it\n  // does not span the sphere (the galaxy's band); the Earth is lit like the rest.\n  if (Flags.x & 16384) {\n    float along = v.uv.y*UvXform.y + UvXform.w;\n    float band = UvXform.y > 1.001 ? saturate(min(along, 1 - along)*12) : 1;\n    float3 sky = Flags.z == 4 ? ((Flags.x & 1) ? s.emissive*band : 0) : Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n    return float4(Display(Selected(sky, v.color)), 1);\n  }\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Decals: the surface's color over what is below, by its alpha.\nfloat4 DecalPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  float a = saturate(s.alpha*Misc.w);\n  if (a < .01) discard;\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color))*a, a);\n}\n\n// Multilayered: per layer, its mask weight (layer 0 covers all) blends its tiled, recolored\n// surface over the layers below. Explicit gradients: sampling happens in dynamic branches.\nstruct LayerSample { float3 c; float2 n; float r; float m; };\nLayerSample SampleLayer(Layer l, Texture2D color, Texture2D normal, Texture2D roughness, Texture2D metalness, float2 p, float2 pdx, float2 pdy) {\n  LayerSample s;\n  float2 luv = p*l.tile.x + l.tile.yz; float2 ldx = pdx*l.tile.x, ldy = pdy*l.tile.x;\n  uint lf = l.flags.x;\n  s.c = ((lf & 1) ? color.SampleGrad(S, luv, ldx, ldy).rgb : .5)*l.color.rgb;\n  s.n = (lf & 2) ? (normal.SampleGrad(S, luv, ldx, ldy).xy*2-1)*l.tile.w : 0;\n  s.r = Level((lf & 4) ? roughness.SampleGrad(S, luv, ldx, ldy).r : .5, l.rough);\n  s.m = Level((lf & 8) ? metalness.SampleGrad(S, luv, ldx, ldy).r : 0, l.metal);\n  return s;\n}\nvoid AddLayerSample(inout LayerSample a, LayerSample s, float w) { a.c += s.c*w; a.n += s.n*w; a.r += s.r*w; a.m += s.m*w; }\n\nfloat4 MultilayerPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv; float2 dx = ddx(uv), dy = ddy(uv);\n  float3 albedo = .5; float2 nxy = 0; float rough = .5, metal = 0;\n  // Terrain (UVs from the position, scale in UvXform.x): the layers seen from above, and from\n  // the sides where the ground is steep; UVs from above alone stretch them into streaks down\n  // slopes. Its detail normals are then bent in world space (dN), not by a UV tangent frame.\n  bool terrain = (Flags.x & 8192) != 0;\n  float3 tw = float3(0, 1, 0), dN = 0;\n  float h = (v.world.y + Origin.y)*UvXform.x;\n  float2 sx = float2(uv.y, -h), sz = float2(uv.x, -h);\n  float2 sxdx = ddx(sx), sxdy = ddy(sx), szdx = ddx(sz), szdy = ddy(sz);\n  if (terrain) { tw = max(abs(normalize(v.normal)) - .45, 0); tw /= tw.x + tw.y + tw.z; }      uint count = Flags.y;\n  [unroll] for (int i = 0; i < 20; i++) {\n    [branch] if ((uint)i < count) {\n      Layer l = Layers[i];\n      float w = i == 0 ? 1 : ((Flags.x & 32) ? MaskArray.SampleGrad(S, float3(uv, i), dx, dy) : 0);\n      w *= l.color.w;\n      [branch] if (w > .002) {\n        LayerSample s = (LayerSample)0, t; float3 d = 0;\n        [branch] if (tw.y > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], uv, dx, dy); AddLayerSample(s, t, tw.y); d += float3(t.n.x, 0, -t.n.y)*tw.y; }\n        [branch] if (tw.x > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sx, sxdx, sxdy); AddLayerSample(s, t, tw.x); d += float3(0, t.n.y, t.n.x)*tw.x; }\n        [branch] if (tw.z > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sz, szdx, szdy); AddLayerSample(s, t, tw.z); d += float3(t.n.x, t.n.y, 0)*tw.z; }\n        w = saturate(w);\n        albedo = lerp(albedo, s.c, w); nxy = lerp(nxy, s.n, w); dN = lerp(dN, d, w); rough = lerp(rough, s.r, w); metal = lerp(metal, s.m, w);\n      }\n    }\n  }\n  if (Flags.x & 4096) albedo *= TerrainTint.SampleGrad(S, uv, dx, dy).rgb*2;\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  if (Flags.x & 64) {\n    float2 g = GlobalNormalTex.SampleGrad(S, uv*Aux.xy + Aux.zw, dx*Aux.x, dy*Aux.y).xy*2-1;\n    // Terrain: the ground's own world normal (game x, y), not a detail over the mesh's slope.\n    if (Flags.x & 128) N = normalize(float3(g.x, sqrt(saturate(1 - dot(g, g))), -g.y));\n    else nxy += g*Misc.x;\n  }\n  // Ground is not metal, nor glossy: the terrain setup's metalness (0.3 to 0.5) and roughness\n  // levels (0.3 at places) gave it a silver, wet sheen the game does not show.\n  if (terrain) { N = normalize(N + dN - N*dot(dN, N)); metal = 0; rough = max(rough, .7); SunDisk = 0; }\n  else N = Perturb(N, v.world, uv, normalize(float3(nxy, 1)));\n  float3 c = Light(albedo, N, saturate(rough), saturate(metal), v.world);\n  SunDisk = 1;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Glass: the sky and the sun reflected (Fresnel), the tint over what is behind.\nfloat4 GlassPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.5));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(abs(dot(n,V)));\n  float F = .04 + .96*pow(1-NoV, 5);\n  float rough = (Flags.x & 4) ? saturate(RoughTex.Sample(S, uv).r*.5) : .05;\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), max(rough*rough,.002))*.25*SunColor.rgb*saturate(dot(n,Sun.xyz)); }\n  else refl *= .35;\n  float opacity = saturate(Misc.w);\n  float3 body = Light(Tint.rgb*.2, n, .2, 0, v.world);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + body*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Water: rolling waves (a few directional ripples), the sky reflected, a deep tint.\nfloat4 WaterPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float t = TimeExposure.x;\n  float3 p = v.world + Origin.xyz;\n  float2 q = p.xz;\n  float2 slope = 0;\n  const float2 dirs[4] = { float2(1,.3), float2(-.4,1), float2(.7,-.8), float2(-1,-.2) };\n  const float freq[4] = { .21, .37, .63, 1.13 };\n  [unroll] for (int i = 0; i < 4; i++) { float2 d = normalize(dirs[i]); float ph = dot(d, q)*freq[i] + t*(1.1 + i*.45); slope += d*cos(ph)*freq[i]*.06/(1+i*.6); }\n  float3 n = normalize(float3(-slope.x, 1, -slope.y));\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  n = normalize(N*n.y + float3(n.x, 0, n.z));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .02 + .98*pow(1-NoV, 5);\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb; }\n  else refl *= .4;\n  float3 deep = Light(Tint.rgb, N, .9, 0, v.world)*.6 + Tint.rgb*.05;\n  float opacity = saturate(Misc.w);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + deep*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Windows: reflective glass over a dim room; at night some rooms are lit (per window).\nfloat4 WindowPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 N = n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.4));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .04 + .96*pow(1-NoV, 5);\n  // The room: the atlas seen a little deeper than the glass (view parallax), blurred.\n  float3 room = float3(.012,.013,.016);\n  if (Flags.x & 16) {\n    float3 tv = float3(dot(-V, normalize(ddx(v.world))), dot(-V, normalize(ddy(v.world))), dot(-V, N));\n    float2 offset = tv.xy/max(abs(tv.z), .25)*.03;\n    room = EmissiveTex.SampleLevel(S, frac(uv*.5) + offset, 1.5).rgb*.35;\n  }\n  float3 cell = floor((v.world + Origin.xyz)*float3(.33,.3,.33));\n  float lit = frac(sin(dot(cell, float3(12.9898,78.233,37.719)))*43758.5453);\n  float3 c;\n  if (LightInfo.y > .5) c = room*(lit > .45 ? Tint.rgb*Misc.z*3 : float3(.05,.06,.08)) + SkyLinear(reflect(-V,n))*F*.4;\n  else {\n    float3 refl = SkyLinear(reflect(-V, n));\n    float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb*saturate(dot(n,Sun.xyz));\n    c = lerp(Light(room, N, .3, 0, v.world) + room*.5, refl, saturate(F + .18));\n  }\n  if (Flags.x & 1) { float4 w = BaseTex.Sample(S, uv); c = lerp(c, Light(w.rgb, n, .6, 0, v.world), w.a*.6); }\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Parts without a game material in Material shading: their flat color, lit the same way.\nstruct FlatIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 FlatPS(FlatIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(v.color.rgb);\n  float3 c = Light(albedo, n, .65, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\nstruct BakedIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 BakedPS(BakedIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  // Cut-out surfaces (custom meshes with alpha cut-out; road bakes are opaque), as SurfacePS.\n  float4 texel = Baked.Sample(S, v.uv);\n  clip(texel.a - .5);\n  float3 albedo = Lin(texel.rgb);\n  if (v.color.w > 1.5) albedo = lerp(albedo, Lin(v.color.rgb), .55);\n  float3 c = Light(albedo, n, .6, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}", entry, "NCWE.Material", "ps_5_0").Span);
		}
	}

	private void UpdateMaterialFrame()
	{
		double totalSeconds = Stopwatch.GetElapsedTime(_startTicks).TotalSeconds;
		bool flag = NightPreview && _worldInstances != null;
		Context.UpdateSubresource<MaterialFrame>(new MaterialFrame
		{
			TimeExposure = new Vector4((float)(totalSeconds % 3600.0), flag ? 1.6f : 1f, flag ? 1 : 0, 0f),
			SunColor = new Vector4(2.7f, 2.58f, 2.38f, 0f)
		}, _materialFrame);
		Context.PSSetConstantBuffer(4u, _materialFrame);
	}

	public void AliasSurface(ulong mesh, ulong source)
	{
		_surfaceAliases[mesh] = source;
	}

	private void WantSurface(ulong mesh, float distance)
	{
		if (!_surfaceWanted.TryGetValue(mesh, out var value) || !(value <= distance))
		{
			_surfaceWanted[mesh] = distance;
		}
	}

	private SurfaceEntry? ReadySurface(ulong mesh)
	{
		if (!_surfaceEntries.TryGetValue(mesh, out SurfaceEntry value) || !value.Ready)
		{
			return null;
		}
		value.LastUsed = _frameNumber;
		return value;
	}

	private void PumpMaterials()
	{
		(ulong, MeshSurface, ID3D11Buffer[]) result;
		while (_surfaceArrivals.TryDequeue(out result))
		{
			_surfaceLoads--;
			if (!_surfaceEntries.TryGetValue(result.Item1, out SurfaceEntry value))
			{
				ID3D11Buffer[] item = result.Item3;
				for (int i = 0; i < item.Length; i++)
				{
					item[i]?.Dispose();
				}
				continue;
			}
			MeshSurface item2 = result.Item2;
			if ((object)item2 == null || !_worldVertexCounts.TryGetValue(result.Item1, out int[] value2) || !((ReadOnlySpan<int>)value2.AsSpan()).SequenceEqual((ReadOnlySpan<int>)item2.VertexCounts))
			{
				ID3D11Buffer[] item = result.Item3;
				for (int i = 0; i < item.Length; i++)
				{
					item[i]?.Dispose();
				}
				value.Failed = true;
				value.Problem = (((object)result.Item2 == null) ? "no surface (not in the archives, or unreadable)" : $"parts differ: world [{string.Join(",", _worldVertexCounts.GetValueOrDefault(result.Item1) ?? Array.Empty<int>())}] surface [{string.Join(",", result.Item2.VertexCounts)}]");
			}
			else
			{
				value.Surface = result.Item2 with
				{
					Uvs = Array.Empty<Vector2[]>()
				};
				value.Uvs = result.Item3;
				value.Ready = true;
				value.LastUsed = _frameNumber;
			}
		}
		((ulong, bool), ID3D11ShaderResourceView, long) result2;
		while (_textureArrivals.TryDequeue(out result2))
		{
			_textureLoads--;
			if (!_textures.TryGetValue(result2.Item1, out TextureEntry value3))
			{
				result2.Item2?.Dispose();
				continue;
			}
			value3.Loading = false;
			if ((object)result2.Item2 == null)
			{
				value3.Failed = true;
				_arrivalGeneration++;
				continue;
			}
			value3.View = result2.Item2;
			value3.Bytes = result2.Item3;
			value3.LastUsed = _frameNumber;
			_textureBytes += result2.Item3;
			_arrivalGeneration++;
		}
		IMaterialSource source = MaterialSource;
		if (source != null && _surfaceWanted.Count > 0)
		{
			foreach (KeyValuePair<ulong, float> item3 in _surfaceWanted.OrderBy((KeyValuePair<ulong, float> w) => w.Value))
			{
				var (hash, _) = item3;
				if (_surfaceLoads >= 6)
				{
					break;
				}
				if (_surfaceEntries.ContainsKey(hash))
				{
					continue;
				}
				_surfaceEntries[hash] = new SurfaceEntry
				{
					LastUsed = _frameNumber
				};
				_surfaceLoads++;
				CancellationToken token = _materialCancel.Token;
				ulong read = _surfaceAliases.GetValueOrDefault(hash, hash);
				Task.Run(async () =>
				{
					ID3D11Buffer?[] uvs = Array.Empty<ID3D11Buffer>();
					MeshSurface meshSurface;
					try
					{
						meshSurface = await source.ReadSurfaceAsync(read, token).ConfigureAwait(continueOnCapturedContext: false);
						if ((object)meshSurface != null)
						{
							uvs = meshSurface.Uvs.Select((Vector2[] uv) => (uv == null || uv.Length <= 0) ? null : Device.CreateBuffer(uv, BindFlags.VertexBuffer)).ToArray();
						}
					}
					catch (Exception)
					{
						meshSurface = null;
					}
					_surfaceArrivals.Enqueue((hash, meshSurface, uvs));
				});
			}
		}
		_surfaceWanted.Clear();
		IMaterialSource textures = MaterialSource;
		if (textures != null)
		{
			while (true)
			{
				if (_textureLoads >= 10 || !_textureQueue.TryDequeue(out var key))
				{
					break;
				}
				if (!_textures.TryGetValue(key, out TextureEntry value4) || !value4.Loading || (object)value4.View != null)
				{
					continue;
				}
				_textureLoads++;
				int limit = (_wholeTextures.Contains(key.Item1) ? 4096 : TextureLimit);
				CancellationToken token2 = _materialCancel.Token;
				Task.Run(async () =>
				{
					ID3D11ShaderResourceView view = null;
					long bytes = 0L;
					try
					{
						if (key.Item2)
						{
							MaskData maskData = await textures.ReadMaskAsync(key.Item1, Math.Min(limit, 512), token2).ConfigureAwait(continueOnCapturedContext: false);
							if ((object)maskData != null)
							{
								(view, bytes) = CreateMaskTexture(maskData);
							}
						}
						else
						{
							TextureData textureData = await textures.ReadTextureAsync(key.Item1, limit, token2).ConfigureAwait(continueOnCapturedContext: false);
							if ((object)textureData != null)
							{
								(view, bytes) = CreateGameTexture(textureData);
							}
						}
					}
					catch (Exception)
					{
						view?.Dispose();
						view = null;
					}
					_textureArrivals.Enqueue((key, view, bytes));
				});
			}
		}
		EvictMaterials();
	}

	private long FrameSecondsAgo(double seconds)
	{
		long num = Stopwatch.GetTimestamp() - (long)(seconds * (double)Stopwatch.Frequency);
		long result = long.MinValue;
		foreach (var item in _frameClock)
		{
			var (num2, _) = item;
			if (item.Ticks > num)
			{
				break;
			}
			result = num2;
		}
		return result;
	}

	private void EvictMaterials()
	{
		long timestamp = Stopwatch.GetTimestamp();
		_frameClock.Enqueue((_frameNumber, timestamp));
		while (_frameClock.Count > 2 && timestamp - _frameClock.Peek().Ticks > 90 * Stopwatch.Frequency)
		{
			_frameClock.Dequeue();
		}
		if (!PerfSwitches.On("texture-eviction"))
		{
			EvictMaterialsByFrames();
		}
		else
		{
			if (timestamp < _nextEviction)
			{
				return;
			}
			_nextEviction = timestamp + Stopwatch.Frequency / 2;
			long num = TextureBudget;
			if (PerfSwitches.On("texture-budget"))
			{
				(long, long)? tuple = VideoMemory();
				if (tuple.HasValue)
				{
					num = Math.Clamp(tuple.GetValueOrDefault().Item1 - WorldGpuBytes - 805306368, Math.Min(TextureBudget, 805306368L), TextureBudget);
				}
			}
			TextureBudgetNow = num;
			if (_textureBytes > num)
			{
				long num2 = FrameSecondsAgo(10.0);
				long recent = FrameSecondsAgo(1.0);
				long num3 = num / 10 * 9;
				long num4 = num / 4 * 5;
				bool flag = false;
				KeyValuePair<(ulong, bool), TextureEntry>[] array = (from t in _textures
					where (object)t.Value.View != null && t.Value.LastUsed < recent
					orderby t.Value.LastUsed
					select t).ToArray();
				for (int num5 = 0; num5 < array.Length; num5++)
				{
					var (key, textureEntry2) = array[num5];
					if (_textureBytes <= num3 || (textureEntry2.LastUsed >= num2 && _textureBytes <= num4))
					{
						break;
					}
					textureEntry2.View.Dispose();
					_textureBytes -= textureEntry2.Bytes;
					_textures.Remove(key);
					flag = true;
				}
				if (flag)
				{
					_evictionGeneration++;
				}
			}
			int num6 = (int)Math.Clamp((long)DedicatedVideoMemory / 1073741824L * 600, 2500L, 12000L);
			if (_surfaceEntries.Count > num6)
			{
				long unused = FrameSecondsAgo(60.0);
				KeyValuePair<ulong, SurfaceEntry>[] array2 = (from e in _surfaceEntries
					where e.Value.Ready && e.Value.LastUsed < unused
					orderby e.Value.LastUsed
					select e).Take(_surfaceEntries.Count - num6 * 4 / 5).ToArray();
				for (int num5 = 0; num5 < array2.Length; num5++)
				{
					var (key2, surfaceEntry2) = array2[num5];
					surfaceEntry2.Dispose();
					_surfaceEntries.Remove(key2);
				}
			}
		}
	}

	private void EvictMaterialsByFrames()
	{
		if (_textureBytes > TextureBudget)
		{
			long num = TextureBudget / 10 * 9;
			KeyValuePair<(ulong, bool), TextureEntry>[] array = (from t in _textures
				where (object)t.Value.View != null && t.Value.LastUsed < _frameNumber - 30
				orderby t.Value.LastUsed
				select t).ToArray();
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				var (key, textureEntry2) = array[num2];
				if (_textureBytes <= num)
				{
					break;
				}
				textureEntry2.View.Dispose();
				_textureBytes -= textureEntry2.Bytes;
				_textures.Remove(key);
			}
			_evictionGeneration++;
		}
		if (_surfaceEntries.Count > 2500 && _frameNumber % 60 == 0L)
		{
			KeyValuePair<ulong, SurfaceEntry>[] array2 = (from e in _surfaceEntries
				where e.Value.Ready && e.Value.LastUsed < _frameNumber - 600
				orderby e.Value.LastUsed
				select e).Take(_surfaceEntries.Count - 2000).ToArray();
			for (int num2 = 0; num2 < array2.Length; num2++)
			{
				var (key2, surfaceEntry2) = array2[num2];
				surfaceEntry2.Dispose();
				_surfaceEntries.Remove(key2);
			}
		}
	}

	private ID3D11ShaderResourceView? TextureView(ulong hash, bool mask, out bool pending, bool whole = false)
	{
		pending = false;
		if (hash == 0L)
		{
			return null;
		}
		if (_textures.TryGetValue((hash, mask), out TextureEntry value))
		{
			if ((object)value.View != null)
			{
				value.LastUsed = _frameNumber;
				return value.View;
			}
			pending = value.Loading;
			return null;
		}
		if (MaterialSource == null)
		{
			return null;
		}
		_textures[(hash, mask)] = new TextureEntry
		{
			Loading = true,
			LastUsed = _frameNumber
		};
		if (whole)
		{
			_wholeTextures.Add(hash);
		}
		_textureQueue.Enqueue((hash, mask));
		pending = true;
		return null;
	}

	private (ID3D11ShaderResourceView, long) CreateGameTexture(TextureData data)
	{
		Format format = data.Encoding switch
		{
			TextureEncoding.BC1 => data.Srgb ? Format.BC1_UNorm_SRgb : Format.BC1_UNorm, 
			TextureEncoding.BC2 => data.Srgb ? Format.BC2_UNorm_SRgb : Format.BC2_UNorm, 
			TextureEncoding.BC3 => data.Srgb ? Format.BC3_UNorm_SRgb : Format.BC3_UNorm, 
			TextureEncoding.BC4 => Format.BC4_UNorm, 
			TextureEncoding.BC5 => Format.BC5_UNorm, 
			TextureEncoding.BC7 => data.Srgb ? Format.BC7_UNorm_SRgb : Format.BC7_UNorm, 
			TextureEncoding.R8 => Format.R8_UNorm, 
			_ => data.Srgb ? Format.R8G8B8A8_UNorm_SRgb : Format.R8G8B8A8_UNorm, 
		};
		GCHandle[] handles = data.Mips.Select((byte[] m) => GCHandle.Alloc(m, GCHandleType.Pinned)).ToArray();
		try
		{
			SubresourceData[] array = data.Mips.Select((byte[] m, int i) => new SubresourceData(handles[i].AddrOfPinnedObject(), (uint)data.RowPitches[i])).ToArray();
			ID3D11Device device = Device;
			Texture2DDescription description = new Texture2DDescription
			{
				Width = (uint)data.Width,
				Height = (uint)data.Height,
				MipLevels = (uint)data.Mips.Length,
				ArraySize = 1u,
				Format = format,
				SampleDescription = new SampleDescription(1u, 0u),
				Usage = ResourceUsage.Immutable,
				BindFlags = BindFlags.ShaderResource
			};
			using ID3D11Texture2D resource = device.CreateTexture2D(in description, array);
			return (Device.CreateShaderResourceView(resource), data.Bytes);
		}
		finally
		{
			GCHandle[] array2 = handles;
			foreach (GCHandle gCHandle in array2)
			{
				gCHandle.Free();
			}
		}
	}

	private (ID3D11ShaderResourceView, long) CreateMaskTexture(MaskData mask)
	{
		int num = 1;
		for (int num2 = Math.Max(mask.Width, mask.Height); num2 > 1; num2 /= 2)
		{
			num++;
		}
		List<byte[]> list = new List<byte[]>();
		List<int> pitches = new List<int>();
		long num3 = 0L;
		for (int i = 0; i < mask.Layers; i++)
		{
			int num4 = mask.Width;
			int num5 = mask.Height;
			byte[] array = mask.Pixels.AsSpan(i * num4 * num5, num4 * num5).ToArray();
			for (int j = 0; j < num; j++)
			{
				list.Add(array);
				pitches.Add(num4);
				num3 += array.Length;
				int num6 = Math.Max(1, num4 / 2);
				int num7 = Math.Max(1, num5 / 2);
				byte[] array2 = new byte[num6 * num7];
				for (int k = 0; k < num7; k++)
				{
					for (int l = 0; l < num6; l++)
					{
						int num8 = Math.Min(l * 2, num4 - 1);
						int num9 = Math.Min(l * 2 + 1, num4 - 1);
						int num10 = Math.Min(k * 2, num5 - 1);
						int num11 = Math.Min(k * 2 + 1, num5 - 1);
						array2[k * num6 + l] = (byte)((array[num10 * num4 + num8] + array[num10 * num4 + num9] + array[num11 * num4 + num8] + array[num11 * num4 + num9] + 2) / 4);
					}
				}
				array = array2;
				num4 = num6;
				num5 = num7;
			}
		}
		GCHandle[] handles = list.Select((byte[] m) => GCHandle.Alloc(m, GCHandleType.Pinned)).ToArray();
		try
		{
			SubresourceData[] array3 = list.Select((byte[] m, int num13) => new SubresourceData(handles[num13].AddrOfPinnedObject(), (uint)pitches[num13])).ToArray();
			ID3D11Device device = Device;
			Texture2DDescription description = new Texture2DDescription
			{
				Width = (uint)mask.Width,
				Height = (uint)mask.Height,
				MipLevels = (uint)num,
				ArraySize = (uint)mask.Layers,
				Format = Format.R8_UNorm,
				SampleDescription = new SampleDescription(1u, 0u),
				Usage = ResourceUsage.Immutable,
				BindFlags = BindFlags.ShaderResource
			};
			using ID3D11Texture2D resource = device.CreateTexture2D(in description, array3);
			return (Device.CreateShaderResourceView(resource), num3);
		}
		finally
		{
			GCHandle[] array4 = handles;
			foreach (GCHandle gCHandle in array4)
			{
				gCHandle.Free();
			}
		}
	}

	private GpuMaterial?[] MaterialsFor(SurfaceEntry entry, string? appearance)
	{
		string text = appearance ?? "default";
		if (entry.Materials.TryGetValue(text, out GpuMaterial[] value))
		{
			return value;
		}
		SurfaceMaterial[] array = entry.Surface.For(text) ?? Array.Empty<SurfaceMaterial>();
		GpuMaterial[] array2 = new GpuMaterial[array.Length];
		for (int i = 0; i < array.Length; i++)
		{
			SurfaceMaterial surfaceMaterial = array[i];
			if ((object)surfaceMaterial != null)
			{
				int num = i;
				GpuMaterial gpuMaterial3;
				if (!_gpuMaterials.TryGetValue(surfaceMaterial.Key, out GpuMaterial value2))
				{
					GpuMaterial gpuMaterial = (_gpuMaterials[surfaceMaterial.Key] = new GpuMaterial(surfaceMaterial));
					gpuMaterial3 = gpuMaterial;
				}
				else
				{
					gpuMaterial3 = value2;
				}
				array2[num] = gpuMaterial3;
			}
		}
		return entry.Materials[text] = array2;
	}

	private void PrepareMaterial(GpuMaterial m)
	{
		if (m.Eviction != _evictionGeneration || (m.Missing > 0 && m.Arrival != _arrivalGeneration))
		{
			RefreshMaterial(m);
			m.Touched = _frameNumber;
		}
		else if (m.Touched != _frameNumber)
		{
			m.Touched = _frameNumber;
			TextureEntry[] entries = m.Entries;
			for (int i = 0; i < entries.Length; i++)
			{
				entries[i].LastUsed = _frameNumber;
			}
		}
	}

	private void BindMaterial(GpuMaterial m)
	{
		if (m.Eviction != _evictionGeneration || (m.Missing > 0 && m.Arrival != _arrivalGeneration))
		{
			RefreshMaterial(m);
			m.Touched = _frameNumber;
			_boundMaterial = null;
		}
		else if (!_bindOnce)
		{
			TouchTextures(m);
		}
		else if (m.Touched != _frameNumber)
		{
			m.Touched = _frameNumber;
			TextureEntry[] entries = m.Entries;
			for (int i = 0; i < entries.Length; i++)
			{
				entries[i].LastUsed = _frameNumber;
			}
		}
		if (_bindOnce && _boundMaterial == m)
		{
			MaterialBindsSkipped++;
			return;
		}
		_boundMaterial = m;
		Context.PSSetConstantBuffer(3u, m.Constants);
		Context.PSSetShaderResources(m.Start, (uint)m.Views.Length, m.Views);
	}

	private void TouchTextures(GpuMaterial m)
	{
		SurfaceMaterial source = m.Source;
		if (source.Kind == SurfaceKind.Multilayer)
		{
			Touch(source.Mask, mask: true);
			Touch(source.GlobalNormal, mask: false);
			Touch(source.BaseColor, mask: false);
			foreach (MaterialLayer layer in source.Layers)
			{
				Touch(layer.Color, mask: false);
				Touch(layer.Normal, mask: false);
				Touch(layer.Roughness, mask: false);
				Touch(layer.Metalness, mask: false);
			}
			return;
		}
		Touch(source.BaseColor, mask: false);
		Touch(source.Normal, mask: false);
		Touch(source.Roughness, mask: false);
		Touch(source.Metalness, mask: false);
		Touch(source.Emissive, mask: false);
		Touch(source.Clouds, mask: false);
		if (source.DetailSize > 0f && source.Layers.Length > 0)
		{
			Touch(source.Layers[0].Color, mask: false);
			Touch(source.Layers[0].Normal, mask: false);
			Touch(source.Layers[0].Roughness, mask: false);
		}
		void Touch(ulong hash, bool mask)
		{
			if (hash != 0L && _textures.TryGetValue((hash, mask), out TextureEntry value))
			{
				value.LastUsed = _frameNumber;
			}
		}
	}

	private void RefreshMaterial(GpuMaterial m)
	{
		SurfaceMaterial s = m.Source;
		m.Arrival = _arrivalGeneration;
		m.Eviction = _evictionGeneration;
		int missing = 0;
		_entryScratch.Clear();
		float[] f = _materialScratch;
		Array.Clear(f);
		Span<uint> span = MemoryMarshal.Cast<float, uint>(f.AsSpan());
		uint flags = 0u;
		if (s.Kind == SurfaceKind.Multilayer)
		{
			int num = Math.Min(s.Layers.Length, 20);
			if (m.Views.Length != 84)
			{
				m.Views = new ID3D11ShaderResourceView[84];
			}
			Array.Clear(m.Views);
			m.Views[0] = View(s.Mask, mask: true, 32u, ref flags);
			m.Views[1] = View(s.GlobalNormal, mask: false, 64u, ref flags);
			if (s.GeneratedUv != default(Vector4))
			{
				if ((flags & 0x40) != 0)
				{
					flags |= 0x80;
				}
				m.Views[2] = View(s.BaseColor, mask: false, 4096u, ref flags);
				flags |= 0x2000;
				Set(1, s.GeneratedUv);
			}
			for (int i = 0; i < num; i++)
			{
				MaterialLayer materialLayer = s.Layers[i];
				uint flags2 = 0u;
				m.Views[4 + i] = View(materialLayer.Color, mask: false, 1u, ref flags2);
				m.Views[24 + i] = View(materialLayer.Normal, mask: false, 2u, ref flags2);
				m.Views[44 + i] = View(materialLayer.Roughness, mask: false, 4u, ref flags2);
				m.Views[64 + i] = View(materialLayer.Metalness, mask: false, 8u, ref flags2);
				int num2 = 8 + i * 5;
				Set(num2, new Vector4(materialLayer.ColorScale, materialLayer.Opacity));
				Set(num2 + 1, new Vector4(materialLayer.Tile, materialLayer.Offset.X, materialLayer.Offset.Y, materialLayer.NormalStrength));
				Set(num2 + 2, materialLayer.RoughLevels);
				Set(num2 + 3, materialLayer.MetalLevels);
				span[(num2 + 4) * 4] = flags2;
			}
			span[25] = (uint)num;
			Set(3, new Vector4(s.NormalStrength, 0f, 0f, 1f));
			Set(7, s.GlobalNormalTransform);
		}
		else
		{
			bool flag = s.DetailSize > 0f && s.Layers.Length > 0;
			if (m.Views.Length != (flag ? 8 : 5))
			{
				m.Views = new ID3D11ShaderResourceView[flag ? 8 : 5];
			}
			m.Views[0] = View(s.BaseColor, mask: false, 1u, ref flags, 256u);
			m.Views[1] = View(s.Normal, mask: false, 2u, ref flags);
			m.Views[2] = View(s.Roughness, mask: false, 4u, ref flags);
			m.Views[3] = View(s.Metalness, mask: false, 8u, ref flags);
			m.Views[4] = ((s.Clouds != 0L) ? View(s.Clouds, mask: false, 32768u, ref flags) : View(s.Emissive, mask: false, 16u, ref flags));
			if (s.Backdrop)
			{
				flags |= 0x4000;
			}
			if (flag)
			{
				MaterialLayer materialLayer2 = s.Layers[0];
				m.Views[5] = View(materialLayer2.Color, mask: false, 512u, ref flags);
				m.Views[6] = View(materialLayer2.Normal, mask: false, 1024u, ref flags);
				m.Views[7] = View(materialLayer2.Roughness, mask: false, 2048u, ref flags);
				Set(8, new Vector4(materialLayer2.ColorScale, materialLayer2.Opacity));
				Set(9, new Vector4(materialLayer2.Tile, materialLayer2.Offset.X, materialLayer2.Offset.Y, materialLayer2.NormalStrength));
				Set(10, materialLayer2.RoughLevels);
				Set(11, materialLayer2.MetalLevels);
				Set(13, new Vector4(s.DetailBase, s.DetailSize));
			}
			Set(0, s.BaseColorScale);
			Set(1, s.UvTransform);
			Set(2, new Vector4(s.RoughnessScale, s.RoughnessBias, s.MetalnessScale, s.MetalnessBias));
			Set(3, new Vector4(s.NormalStrength, s.AlphaThreshold, s.EmissiveIntensity, s.Opacity));
			Set(4, new Vector4(s.EmissiveColor, 0f));
			Set(5, new Vector4(s.Tint, 0f));
			Set(7, s.Screen);
			if (s.BaseColor == 0L)
			{
				flags &= 0xFFFFFEFFu;
			}
			LightGradient gradient = s.Gradient;
			if ((object)gradient != null)
			{
				Set(8, new Vector4(gradient.Bottom, gradient.AdditiveAlphaBlend));
				Set(9, new Vector4(gradient.Top, gradient.LerpGradient));
				Set(10, new Vector4(gradient.Multiplier, gradient.MinProximityAlpha, gradient.MaxProximityAlpha, gradient.DistanceToSurface));
				Set(11, new Vector4(gradient.GroundPosition, gradient.TopPosition, gradient.GradientDirection, gradient.RoundGradientPosition));
				Set(13, new Vector4(gradient.RoundGradientScale, 0f, 0f, 0f));
			}
		}
		span[24] = flags;
		span[26] = (uint)((s.Kind == SurfaceKind.LightGradient) ? SurfaceKind.Emissive : s.Kind);
		m.Missing = missing;
		m.Entries = ((_entryScratch.Count == m.Entries.Length && _entryScratch.SequenceEqual(m.Entries)) ? m.Entries : _entryScratch.ToArray());
		if ((object)m.Constants == null)
		{
			m.Constants = Device.CreateBuffer((uint)(f.Length * 4), BindFlags.ConstantBuffer);
		}
		Context.UpdateSubresource(f.AsSpan(), m.Constants);
		void Set(int index, Vector4 v)
		{
			f[index * 4] = v.X;
			f[index * 4 + 1] = v.Y;
			f[index * 4 + 2] = v.Z;
			f[index * 4 + 3] = v.W;
		}
		ID3D11ShaderResourceView? View(ulong hash, bool mask, uint bit, ref uint reference, uint pendingBit = 0u)
		{
			ID3D11ShaderResourceView? iD3D11ShaderResourceView = TextureView(hash, mask, out var pending, s.Backdrop);
			if (pending)
			{
				missing++;
				reference |= pendingBit;
			}
			if ((object)iD3D11ShaderResourceView != null)
			{
				reference |= bit;
				if (_textures.TryGetValue((hash, mask), out TextureEntry value))
				{
					_entryScratch.Add(value);
				}
			}
			return iD3D11ShaderResourceView;
		}
	}

	private ID3D11PixelShader PixelShaderFor(SurfaceKind kind)
	{
		return kind switch
		{
			SurfaceKind.Multilayer => _multilayerPs, 
			SurfaceKind.Glass => _glassPs, 
			SurfaceKind.Water => _waterPs, 
			SurfaceKind.Decal => _decalPs, 
			SurfaceKind.Window => _windowPs, 
			_ => _standardPs, 
		};
	}

	private void DisposeMaterials()
	{
		_materialCancel.Cancel();
		foreach (SurfaceEntry value in _surfaceEntries.Values)
		{
			value.Dispose();
		}
		_surfaceEntries.Clear();
		foreach (TextureEntry value2 in _textures.Values)
		{
			value2.View?.Dispose();
		}
		_textures.Clear();
		_textureBytes = 0L;
		foreach (GpuMaterial value3 in _gpuMaterials.Values)
		{
			value3.Constants?.Dispose();
		}
		_gpuMaterials.Clear();
		(ulong, MeshSurface, ID3D11Buffer[]) result;
		while (_surfaceArrivals.TryDequeue(out result))
		{
			ID3D11Buffer[] item = result.Item3;
			for (int i = 0; i < item.Length; i++)
			{
				item[i]?.Dispose();
			}
		}
		((ulong, bool), ID3D11ShaderResourceView, long) result2;
		while (_textureArrivals.TryDequeue(out result2))
		{
			result2.Item2?.Dispose();
		}
		_materialVs?.Dispose();
		_standardPs?.Dispose();
		_multilayerPs?.Dispose();
		_glassPs?.Dispose();
		_waterPs?.Dispose();
		_decalPs?.Dispose();
		_windowPs?.Dispose();
		_flatLitPs?.Dispose();
		_surfaceLitPs?.Dispose();
		_materialSampler?.Dispose();
		_premultiplied?.Dispose();
		_transparentDepth?.Dispose();
		_decalRasterizer?.Dispose();
		_decalCullBack?.Dispose();
		_decalCullMirrored?.Dispose();
		_materialFrame?.Dispose();
	}

	public void ResetMaterials()
	{
		_materialCancel.Cancel();
		_materialCancel = new CancellationTokenSource();
		foreach (SurfaceEntry value in _surfaceEntries.Values)
		{
			value.Dispose();
		}
		_surfaceEntries.Clear();
		foreach (TextureEntry value2 in _textures.Values)
		{
			value2.View?.Dispose();
		}
		_textures.Clear();
		_textureBytes = 0L;
		_textureQueue.Clear();
		foreach (GpuMaterial value3 in _gpuMaterials.Values)
		{
			value3.Constants?.Dispose();
		}
		_gpuMaterials.Clear();
		ulong[] array = (from e in _decalEntries
			where !e.Value.Loading
			select e.Key).ToArray();
		foreach (ulong key in array)
		{
			_decalEntries.Remove(key);
		}
		_evictionGeneration++;
	}

	public object SurfaceDiagnostic(ulong mesh, string? appearance)
	{
		if (!_surfaceEntries.TryGetValue(mesh, out SurfaceEntry entry))
		{
			return new
			{
				state = (_worldVertexCounts.ContainsKey(mesh) ? "not requested (out of range, or never drawn in Material shading)" : "mesh not in the world")
			};
		}
		if (entry.Failed)
		{
			return new
			{
				state = "failed",
				problem = entry.Problem
			};
		}
		if (!entry.Ready)
		{
			return new
			{
				state = "loading"
			};
		}
		GpuMaterial[] source = MaterialsFor(entry, appearance);
		return new
		{
			state = "ready",
			parts = entry.Surface.VertexCounts.Length,
			appearances = entry.Surface.Appearances.Keys.ToArray(),
			materials = source.Select((GpuMaterial m, int i) => (m != null) ? new
			{
				part = i,
				kind = m.Source.Kind.ToString(),
				key = m.Source.Key,
				baseColor = m.Source.BaseColor.ToString("x16"),
				missing = ((m.Missing == int.MaxValue) ? (-1) : m.Missing),
				uv = (i < entry.Uvs.Length && (object)entry.Uvs[i] != null)
			} : new
			{
				part = i,
				kind = "none",
				key = "",
				baseColor = "",
				missing = 0,
				uv = (i < entry.Uvs.Length && (object)entry.Uvs[i] != null)
			}).ToArray()
		};
	}

	private void ForgetSurface(ulong hash)
	{
		_worldVertexCounts.Remove(hash);
		if (_surfaceEntries.Remove(hash, out SurfaceEntry value))
		{
			value.Dispose();
		}
	}

	private bool DrawOpaqueParallel(ID3D11PixelShader flatPs, bool surfaces, bool materials, bool sides)
	{
		DrawThreads = 0;
		if (!_drawParallel || !_drawFast || Wireframe || (object)_slotStream == null || (object)_instanceStaticView == null || (object)_sceneView == null)
		{
			return false;
		}
		int num = 0;
		foreach (Batch activeBatch in _activeBatches)
		{
			num += activeBatch.Parts.Length;
		}
		if (num < 1500)
		{
			return false;
		}
		List<DrawItem> items = _drawItems;
		items.Clear();
		if ((object)_defaultColor == null)
		{
			_defaultColor = PartColorBuffer(default);
		}
		foreach (Batch activeBatch2 in _activeBatches)
		{
			uint stencil = ObjectStencil((byte)((activeBatch2.Parts.Length != 0) ? activeBatch2.Parts[0].ObjectType : 0), activeBatch2.Ground);
			SurfaceEntry surfaceEntry = ((materials && activeBatch2.Detailed) ? ReadySurface(activeBatch2.Mesh) : null);
			GpuMaterial[] array = ((surfaceEntry != null) ? MaterialsFor(surfaceEntry, activeBatch2.Appearance) : null);
			GpuPart[] parts;
			if (Shading == SceneShading.Material && LightGradient.IsMesh(activeBatch2.Mesh))
			{
				parts = activeBatch2.Parts;
				foreach (GpuPart gpuPart in parts)
				{
					if (array == null || gpuPart.Index >= array.Length)
					{
						continue;
					}
					GpuMaterial gpuMaterial = array[gpuPart.Index];
					if (gpuMaterial == null)
					{
						continue;
					}
					SurfaceMaterial source = gpuMaterial.Source;
					if ((object)source != null && (object)source.Gradient != null && gpuPart.Index < surfaceEntry.Uvs.Length)
					{
						ID3D11Buffer iD3D11Buffer = surfaceEntry.Uvs[gpuPart.Index];
						if ((object)iD3D11Buffer != null)
						{
							_gradientDraws.Add((activeBatch2, gpuPart, iD3D11Buffer, gpuMaterial));
						}
					}
				}
				continue;
			}
			parts = activeBatch2.Parts;
			foreach (GpuPart gpuPart2 in parts)
			{
				ID3D11RasterizerState raster;
				if (!sides || !gpuPart2.OneSided)
				{
					raster = _rasterizer;
				}
				else
				{
					raster = (activeBatch2.Mirrored ? _cullMirrored : _cullBack);
				}
				Vector4[] colors = activeBatch2.Colors;
				Vector4 vector = ((colors != null && gpuPart2.Index < colors.Length) ? colors[gpuPart2.Index] : default(Vector4));
				GpuMaterial gpuMaterial2 = ((array != null && gpuPart2.Index < array.Length) ? array[gpuPart2.Index] : null);
				ID3D11Buffer iD3D11Buffer2 = ((gpuMaterial2 != null && gpuPart2.Index < surfaceEntry.Uvs.Length) ? surfaceEntry.Uvs[gpuPart2.Index] : null);
				ID3D11Buffer color = PartColor(activeBatch2, gpuPart2.Index, vector);
				if (gpuMaterial2 != null && (object)iD3D11Buffer2 != null)
				{
					if (gpuMaterial2.Source.Kind == SurfaceKind.Hidden)
					{
						continue;
					}
					if (gpuMaterial2.Source.Transparent)
					{
						_transparentDraws.Add((activeBatch2, gpuPart2, iD3D11Buffer2, gpuMaterial2, vector));
						continue;
					}
					PrepareMaterial(gpuMaterial2);
					items.Add(new DrawItem(activeBatch2, gpuPart2, DrawKind.Material, iD3D11Buffer2, gpuMaterial2, color, raster, stencil));
					MaterialDraws++;
				}
				else if (surfaces && (object)gpuPart2 != null && (object)gpuPart2.Surface != null && (object)gpuPart2.Uv != null)
				{
					items.Add(new DrawItem(activeBatch2, gpuPart2, DrawKind.Baked, gpuPart2.Uv, null, color, raster, stencil));
				}
				else
				{
					items.Add(new DrawItem(activeBatch2, gpuPart2, DrawKind.Flat, null, null, color, raster, stencil));
				}
				DrawCalls++;
				DrawnTriangles += (long)gpuPart2.Count / 3L * activeBatch2.Count;
			}
		}
		if (items.Count == 0)
		{
			return true;
		}
		int num2 = Math.Clamp(Math.Min(Math.Max(1, Environment.ProcessorCount / 2), items.Count / 500), 1, 12);
		if (_recorders.Length < num2)
		{
			ID3D11DeviceContext[] array2 = new ID3D11DeviceContext[num2];
			for (int j = 0; j < num2; j++)
			{
				array2[j] = ((j < _recorders.Length) ? _recorders[j] : Device.CreateDeferredContext());
			}
			_recorders = array2;
			_recorded = new ID3D11CommandList[num2];
		}
		int per = (items.Count + num2 - 1) / num2;
		ID3D11CommandList?[] recorded = _recorded;
		ID3D11DeviceContext[] recorders = _recorders;
		UiParallel.For(num2, (int t) =>
		{
			recorded[t] = Record(recorders[t], items, t * per, Math.Min(items.Count, (t + 1) * per), flatPs);
		}, num2);
		for (int num3 = 0; num3 < num2; num3++)
		{
			ID3D11CommandList iD3D11CommandList = recorded[num3];
			if ((object)iD3D11CommandList != null)
			{
				Context.ExecuteCommandList(iD3D11CommandList, true);
				iD3D11CommandList.Dispose();
				recorded[num3] = null;
			}
		}
		DrawThreads = num2;
		return true;
	}

	private ID3D11Buffer PartColor(Batch batch, int part, Vector4 color)
	{
		Vector4[] colors = batch.Colors;
		if (colors != null && part < colors.Length)
		{
			ID3D11Buffer[] array = batch.ColorBuffers;
			if (array == null || array.Length != colors.Length)
			{
				array = (batch.ColorBuffers = new ID3D11Buffer[colors.Length]);
			}
			ID3D11Buffer[] array2 = array;
			return (array2[part] ?? (array2[part] = PartColorBuffer(color))) ?? _defaultColor;
		}
		return _defaultColor;
	}

	private ID3D11CommandList Record(ID3D11DeviceContext context, List<DrawItem> items, int start, int end, ID3D11PixelShader flatPs)
	{
		context.OMSetRenderTargets(_sceneView, _depthView);
		context.RSSetViewport(0f, 0f, SceneWidth, SceneHeight);
		context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		context.IASetInputLayout(_instanceLayout);
		context.VSSetShader(_instanceVs);
		context.VSSetConstantBuffer(0u, _instanceFrame);
		context.VSSetShaderResource(0u, _instanceStaticView);
		context.IASetVertexBuffer(1u, _slotStream, 4u);
		context.PSSetConstantBuffer(0u, _instanceFrame);
		context.PSSetConstantBuffer(1u, _lighting);
		context.PSSetShaderResource(3u, _previewLightView);
		if (Shading == SceneShading.Material)
		{
			context.PSSetConstantBuffer(4u, _materialFrame);
		}
		context.PSSetShader(flatPs);
		context.PSSetSampler(0u, _materialSampler);
		ID3D11RasterizerState iD3D11RasterizerState = _rasterizer;
		context.RSSetState(iD3D11RasterizerState);
		uint num = 0u;
		context.OMSetDepthStencilState(_depthState);
		DrawKind drawKind = DrawKind.Flat;
		ID3D11PixelShader iD3D11PixelShader = flatPs;
		ID3D11Buffer iD3D11Buffer = null;
		GpuMaterial gpuMaterial = null;
		for (int i = start; i < end; i++)
		{
			DrawItem drawItem = items[i];
			if (drawItem.Stencil != num)
			{
				num = drawItem.Stencil;
				context.OMSetDepthStencilState(_depthState, num);
			}
			if ((object)drawItem.Raster != iD3D11RasterizerState)
			{
				iD3D11RasterizerState = drawItem.Raster;
				context.RSSetState(iD3D11RasterizerState);
			}
			if ((object)drawItem.Color != iD3D11Buffer)
			{
				iD3D11Buffer = drawItem.Color;
				context.VSSetConstantBuffer(2u, iD3D11Buffer);
			}
			ID3D11PixelShader iD3D11PixelShader2 = drawItem.Kind switch
			{
				DrawKind.Material => PixelShaderFor(drawItem.Material.Source.Kind), 
				DrawKind.Baked => _surfaceLitPs, 
				_ => flatPs, 
			};
			if (drawItem.Kind != drawKind)
			{
				if (drawItem.Kind == DrawKind.Flat)
				{
					context.IASetInputLayout(_instanceLayout);
					context.VSSetShader(_instanceVs);
				}
				else
				{
					context.IASetInputLayout(_surfaceInstanceLayout);
					context.VSSetShader((drawItem.Kind == DrawKind.Baked) ? _surfaceInstanceVs : _materialVs);
				}
				drawKind = drawItem.Kind;
			}
			if ((object)iD3D11PixelShader2 != iD3D11PixelShader)
			{
				context.PSSetShader(iD3D11PixelShader2);
				iD3D11PixelShader = iD3D11PixelShader2;
			}
			GpuPart part = drawItem.Part;
			if (drawItem.Kind == DrawKind.Material)
			{
				GpuMaterial material = drawItem.Material;
				if (material != gpuMaterial)
				{
					gpuMaterial = material;
					context.PSSetConstantBuffer(3u, material.Constants);
					context.PSSetShaderResources(material.Start, (uint)material.Views.Length, material.Views);
				}
				context.IASetVertexBuffer(2u, drawItem.Uv, 8u);
			}
			else if (drawItem.Kind == DrawKind.Baked)
			{
				context.IASetVertexBuffer(2u, drawItem.Uv, 8u);
				context.PSSetShaderResource(1u, part.Surface);
			}
			context.IASetVertexBuffer(0u, part.Vertices, 24u);
			context.IASetIndexBuffer(part.Indices, Format.R32_UInt, 0u);
			context.DrawIndexedInstanced(part.Count, (uint)drawItem.Batch.Count, 0u, 0, (uint)drawItem.Batch.Start);
		}
		return context.FinishCommandList(restoreState: false);
	}

	private void DisposeRecorders()
	{
		ID3D11CommandList[] recorded = _recorded;
		for (int i = 0; i < recorded.Length; i++)
		{
			recorded[i]?.Dispose();
		}
		ID3D11DeviceContext[] recorders = _recorders;
		for (int i = 0; i < recorders.Length; i++)
		{
			recorders[i].Dispose();
		}
		_recorders = Array.Empty<ID3D11DeviceContext>();
		_recorded = Array.Empty<ID3D11CommandList>();
	}

	private void CreateParticlePipeline()
	{
		if (Marshal.SizeOf<ParticleInstance>() != 64)
		{
			throw new InvalidOperationException("Invalid particle instance layout.");
		}
		string shaderSource = ((SampleCount > 1) ? "#define PARTICLE_MSAA 1\n" : "") + "cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Layer { float4 color; float4 tile; float4 rough; float4 metal; uint4 flags; };\n// Aux: multilayered, the global normal's UV scale and bias; others, the screen (atlas columns,\n// rows, frames per second, picture read top-down).\ncbuffer Material : register(b3) { float4 BaseScale; float4 UvXform; float4 RoughMetal; float4 Misc; float4 EmissiveColor; float4 Tint; uint4 Flags; float4 Aux; Layer Layers[20]; };\ncbuffer MaterialFrame : register(b4) { float4 TimeExposure; float4 SunColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nTexture2D Baked : register(t1);\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);\nTexture2D BaseTex : register(t4);\nTexture2D NormalTex : register(t5);\nTexture2D RoughTex : register(t6);\nTexture2D MetalTex : register(t7);\nTexture2D EmissiveTex : register(t8);\nTexture2D DetailColorTex : register(t9);\nTexture2D DetailNormalTex : register(t10);\nTexture2D DetailRoughTex : register(t11);\nTexture2DArray<float> MaskArray : register(t4);\nTexture2D GlobalNormalTex : register(t5);\nTexture2D TerrainTint : register(t6);\nTexture2D LayerColor[20] : register(t8);\nTexture2D LayerNormal[20] : register(t28);\nTexture2D LayerRough[20] : register(t48);\nTexture2D LayerMetal[20] : register(t68);\nSamplerState S : register(s0);\n\nstruct VSIn { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };\nstruct MOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nMOut VS(VSIn v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  MOut o; o.position=mul(float4(world,1),VP); o.world=world; o.uv=v.uv;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // Linear color: selection (w=2) / the part's flat color / the instance tint (display encoded).\n  o.color = i.color.w > 1.5 ? float4(pow(saturate(i.color.rgb),2.2),2) : PartColor.w > 0 ? float4(saturate(PartColor.rgb),1) : float4(pow(saturate(i.color.rgb),2.2),1);\n  return o;\n}\n\nstatic const float PI = 3.14159265;\nfloat3 Lin(float3 c) { return pow(saturate(c), 2.2); }\n// 0 while lighting the terrain: its sky reflection leaves the sun's disk out (a rough ground\n// mirrored it as white spots; its sun highlight is the GGX term's).\nstatic float SunDisk = 1;\nfloat3 SkyLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Lin(Horizon.rgb), Lin(Zenith.rgb), pow(saturate(up), .55)) : lerp(Lin(Horizon.rgb), Lin(Ground.rgb)*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  if (LightInfo.y < .5) sky += (pow(s, 600)*30*SunDisk + pow(s, 12)*.15) * float3(1,.92,.8);\n  return sky;\n}\nfloat D_GGX(float NoH, float a) { float a2=a*a; float d=NoH*NoH*(a2-1)+1; return a2/(PI*d*d+1e-7); }\nfloat V_Smith(float NoV, float NoL, float a) { float k=a*.5; return .25/((NoV*(1-k)+k)*(NoL*(1-k)+k)+1e-5); }\nfloat3 F_Schlick(float3 f0, float c) { return f0 + (1-f0)*pow(1-c, 5); }\nfloat3 EnvBRDF(float3 f0, float rough, float NoV) {\n  const float4 c0 = float4(-1, -.0275, -.572, .022); const float4 c1 = float4(1, .0425, 1.04, -.04);\n  float4 r = rough*c0 + c1; float a004 = min(r.x*r.x, exp2(-9.28*NoV))*r.x + r.y;\n  float2 ab = float2(-1.04, 1.04)*a004 + r.zw; return f0*ab.x + ab.y;\n}float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// The linear colour that Display() turns into the sky as SkyShader draws it in a direction\n// (the tone curve run backwards): what a surface nearing the draw distance goes to, so that\n// nothing shows where it stops.\nfloat3 BackdropLinear(float3 dir) {\n  float up = dir.y;\n  float3 sky = up >= 0 ? lerp(Horizon.rgb, Zenith.rgb, pow(saturate(up), .55)) : lerp(Horizon.rgb, Ground.rgb*1.2, saturate(-up*3));\n  float s = saturate(dot(dir, Sun.xyz));\n  sky += (pow(s, 180)*.9 + pow(s, 12)*.12)*float3(1,.92,.78);\n  float3 y = pow(clamp(sky, 0, .995), 2.2);\n  float3 p = .59*y - .03, q = 2.43*y - 2.51;\n  return (-p - sqrt(max(p*p - .56*q*y, 0)))/(2*q)/TimeExposure.y;\n}\n// Every pixel stage ends here: the draw distance cuts first, then the distance fog; a\n// surface nearing the draw distance goes to the backdrop's colour whatever the fog.\nfloat3 Fog(float3 c, float3 world) {\n  ClipFar(world);\n  float3 view = world - EyeFog.xyz; float d = length(view);\n  float gone = ClipGone(d);\n  if (EyeFog.w <= 0 && gone <= 0) return c;\n  float3 dir = view/max(d,1e-3);\n  if (EyeFog.w > 0) c = lerp(c, SkyLinear(dir), saturate(1-exp(-d*EyeFog.w)));\n  return gone > 0 ? lerp(c, BackdropLinear(dir), gone) : c;\n}\n// Sun and sky by day; by night, a faint sky and the placed and game lights.\nfloat3 Light(float3 albedo, float3 n, float rough, float metal, float3 world) {\n  float3 V = normalize(EyeFog.xyz - world); float NoV = saturate(dot(n,V)) + 1e-4;\n  float3 diffuse = albedo*(1-metal); float3 f0 = lerp(.04, albedo, metal);\n  float a = max(rough*rough, .003);\n  float3 R = reflect(-V, n);\n  float3 c = 0;\n  if (LightInfo.y > .5) {\n    c = diffuse*float3(.02,.024,.035) + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*.5;\n    // The nearest 160 lights (sorted by the host), with a light Blinn-Phong highlight:\n    // every textured pixel runs this loop.\n    uint count=min((uint)LightInfo.x, 160u);\n    float power = clamp(2/(a*a) - 2, 1, 2048), norm = (power + 8)/(8*PI);\n    for (uint i=0;i<count;i++) {\n      PreviewLight l=PreviewLights[i];\n      float3 L=l.position-world; float d2=dot(L,L);\n      if (d2>=l.radius*l.radius) continue;\n      float d=sqrt(d2); L/=max(d,1e-3);\n      float w=saturate(1-d2*d2/(l.radius*l.radius*l.radius*l.radius)); w*=w;\n      float cone=1; if (l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n      float NoL=saturate(dot(n,L));\n      float spec=pow(saturate(dot(n,normalize(V+L))), power)*norm;\n      c += (diffuse/PI + f0*spec)*l.color*(w/(d2+1))*NoL*cone*PI;\n    }\n    return c;\n  }\n  float3 L = Sun.xyz; float NoL = saturate(dot(n,L)); float3 H = normalize(V+L);\n  float3 spec = D_GGX(saturate(dot(n,H)),a)*V_Smith(NoV,NoL,a)*F_Schlick(f0,saturate(dot(V,H)));\n  c = (diffuse/PI + spec)*SunColor.rgb*NoL;\n  float3 skyIrradiance = lerp(Lin(Ground.rgb)*.8, Lin(Zenith.rgb)*1.6 + Lin(Horizon.rgb)*.6, n.y*.5+.5);\n  c += diffuse*skyIrradiance + SkyLinear(R)*EnvBRDF(f0, rough, NoV)*(1-rough*.5);\n  return c;\n}\nfloat3 Aces(float3 x) { return saturate((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14)); }\nfloat3 Display(float3 c) { return pow(Aces(c*TimeExposure.y), 1/2.2); }\nfloat3 Selected(float3 c, float4 color) { return color.w > 1.5 ? lerp(c, color.rgb*1.4, .55) : c; }\n\n// Tangent frame from screen-space derivatives (no tangents in the vertex data).\nfloat3 Perturb(float3 N, float3 p, float2 uv, float3 tn) {\n  float3 dp1 = ddx(p), dp2 = ddy(p); float2 duv1 = ddx(uv), duv2 = ddy(uv);\n  float3 dp2perp = cross(dp2, N), dp1perp = cross(N, dp1);\n  float3 T = dp2perp*duv1.x + dp1perp*duv2.x; float3 B = dp2perp*duv1.y + dp1perp*duv2.y;\n  float invmax = rsqrt(max(max(dot(T,T), dot(B,B)), 1e-20));\n  return normalize(T*invmax*tn.x - B*invmax*tn.y + N*tn.z);\n}\nfloat3 TangentNormal(float4 s, float strength) { float2 xy = (s.xy*2-1)*strength; return normalize(float3(xy, sqrt(saturate(1-dot(xy,xy))) + 1e-3)); }\n\n// Screens: the picture top-down; an atlas shows one frame at a time.\nfloat2 ScreenUv(float2 uv) {\n  if (Aux.w > .5) uv.y = 1 - uv.y;\n  if (Aux.x*Aux.y > 1.5) {\n    uint columns = max((uint)Aux.x, 1u), rows = max((uint)Aux.y, 1u);\n    uint frame = (uint)(TimeExposure.x*Aux.z) % (columns*rows);\n    uv = (frac(uv) + float2(frame % columns, frame / columns))/float2(columns, rows);\n  }\n  return uv;\n}\n\n// Multilayer levels: (In.x, In.y, Out.x, Out.y).\nfloat Level(float x, float4 l) { return lerp(l.w, l.z, saturate((x - l.y)/max(l.x - l.y, 1e-4))); }\n\nstruct Surface { float3 albedo; float alpha; float3 n; float rough; float metal; float3 emissive; };\nSurface Standard(MOut v, bool front) {\n  float2 uv = ScreenUv(v.uv*UvXform.xy + UvXform.zw);\n  uint f = Flags.x;\n  float4 base = (f & 1) ? BaseTex.Sample(S, uv) : float4(1,1,1,1);\n  if (f & 256) base.rgb = v.color.rgb;\n  Surface s;\n  s.alpha = base.a*BaseScale.a;\n  s.albedo = base.rgb*BaseScale.rgb;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (f & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x));\n  s.n = n;\n  s.rough = saturate(((f & 4) ? RoughTex.Sample(S, uv).r : .55)*RoughMetal.x + RoughMetal.y);\n  s.metal = saturate(((f & 8) ? MetalTex.Sample(S, uv).r : 0)*RoughMetal.z + RoughMetal.w);\n  // The Earth: its cloud cover (in the emissive map's place), white and matte over the ground.\n  if (f & 32768) { float cloud = saturate(EmissiveTex.Sample(S, uv).r*Misc.w); s.albedo = lerp(s.albedo, .92, cloud); s.rough = lerp(s.rough, .95, cloud); }\n  // Over a low-resolution bake (bent road pieces, road proxies): the street asphalt\n  // (Layers[0], tiled in world space at Layers[1].color.w metres per UV unit) is drawn where\n  // the bake shows its asphalt (Layers[1].color.rgb); the bake's departures from it (markings,\n  // curbs, sidewalks) brighten or tint it. Projected from above, it fades out on steep faces.\n  float flat = saturate(abs(normalize(v.normal).y)*3 - 2);\n  if ((f & 3584) && flat > 0) {\n    Layer l = Layers[0]; float4 d = Layers[1].color;\n    // Where a proxy's bake is cut out (alpha test), the game draws a generated junction or road\n    // mesh the archives do not ship: on the road's top faces it is plain asphalt here.\n    if (Misc.y > 0 && s.alpha < Misc.y && flat > .5) { s.albedo = d.rgb; s.alpha = 1; }\n    float2 duv = float2(v.world.x + Origin.x, -(v.world.z + Origin.z))/d.w*l.tile.x + l.tile.yz;\n    if (f & 512) {\n      float3 tex = DetailColorTex.Sample(S, duv).rgb, mean = DetailColorTex.SampleLevel(S, duv, 12).rgb;\n      float3 ratio = s.albedo/max(d.rgb, .004);\n      float bright = dot(ratio, float3(.3,.59,.11));\n      ratio = lerp(bright, ratio, .7);\n      // Far from asphalt (curbs, sidewalks, paint): the bake's own color, with the asphalt's grain.\n      float away = saturate((bright - 1.5)/1.5);\n      float3 asphalt = tex*l.color.rgb*min(ratio, 2.5), own = s.albedo*lerp(1, tex/max(mean, .02), .5);\n      s.albedo = lerp(s.albedo, lerp(asphalt, own, away), flat);\n    }\n    if (f & 1024) s.n = normalize(lerp(s.n, Perturb(s.n, v.world, duv, TangentNormal(DetailNormalTex.Sample(S, duv), l.tile.w)), flat));\n    // Real streets mix rougher layers (sand, patches) through their masks: matter than the bare layer.\n    if (f & 2048) s.rough = lerp(s.rough, lerp(saturate(Level(DetailRoughTex.Sample(S, duv).r, l.rough)), .85, .5), flat);\n  }\n  s.emissive = 0;\n  if (Misc.z > 0) {\n    float3 e = EmissiveColor.rgb*Misc.z;\n    if (Flags.z == 4) { e *= (f & 1) ? base.rgb : 1; s.albedo *= .15; }   // emissive kinds: the texture is the light\n    else if (f & 16) e *= EmissiveTex.Sample(S, uv).rgb;\n    s.emissive = e*(LightInfo.y > .5 ? 1.6 : 1);\n  }\n  return s;\n}\n\nfloat4 StandardPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  if (Misc.y > 0) clip(s.alpha - Misc.y);\n  // The sky of the orbital station (16384) stands outside the air: no haze, no draw distance.\n  // The stars are their picture alone, black until it arrives and beyond its edges where it\n  // does not span the sphere (the galaxy's band); the Earth is lit like the rest.\n  if (Flags.x & 16384) {\n    float along = v.uv.y*UvXform.y + UvXform.w;\n    float band = UvXform.y > 1.001 ? saturate(min(along, 1 - along)*12) : 1;\n    float3 sky = Flags.z == 4 ? ((Flags.x & 1) ? s.emissive*band : 0) : Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n    return float4(Display(Selected(sky, v.color)), 1);\n  }\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Decals: the surface's color over what is below, by its alpha.\nfloat4 DecalPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  Surface s = Standard(v, front);\n  float a = saturate(s.alpha*Misc.w);\n  if (a < .01) discard;\n  float3 c = Light(s.albedo, s.n, s.rough, s.metal, v.world) + s.emissive;\n  return float4(Display(Selected(Fog(c, v.world), v.color))*a, a);\n}\n\n// Multilayered: per layer, its mask weight (layer 0 covers all) blends its tiled, recolored\n// surface over the layers below. Explicit gradients: sampling happens in dynamic branches.\nstruct LayerSample { float3 c; float2 n; float r; float m; };\nLayerSample SampleLayer(Layer l, Texture2D color, Texture2D normal, Texture2D roughness, Texture2D metalness, float2 p, float2 pdx, float2 pdy) {\n  LayerSample s;\n  float2 luv = p*l.tile.x + l.tile.yz; float2 ldx = pdx*l.tile.x, ldy = pdy*l.tile.x;\n  uint lf = l.flags.x;\n  s.c = ((lf & 1) ? color.SampleGrad(S, luv, ldx, ldy).rgb : .5)*l.color.rgb;\n  s.n = (lf & 2) ? (normal.SampleGrad(S, luv, ldx, ldy).xy*2-1)*l.tile.w : 0;\n  s.r = Level((lf & 4) ? roughness.SampleGrad(S, luv, ldx, ldy).r : .5, l.rough);\n  s.m = Level((lf & 8) ? metalness.SampleGrad(S, luv, ldx, ldy).r : 0, l.metal);\n  return s;\n}\nvoid AddLayerSample(inout LayerSample a, LayerSample s, float w) { a.c += s.c*w; a.n += s.n*w; a.r += s.r*w; a.m += s.m*w; }\n\nfloat4 MultilayerPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv; float2 dx = ddx(uv), dy = ddy(uv);\n  float3 albedo = .5; float2 nxy = 0; float rough = .5, metal = 0;\n  // Terrain (UVs from the position, scale in UvXform.x): the layers seen from above, and from\n  // the sides where the ground is steep; UVs from above alone stretch them into streaks down\n  // slopes. Its detail normals are then bent in world space (dN), not by a UV tangent frame.\n  bool terrain = (Flags.x & 8192) != 0;\n  float3 tw = float3(0, 1, 0), dN = 0;\n  float h = (v.world.y + Origin.y)*UvXform.x;\n  float2 sx = float2(uv.y, -h), sz = float2(uv.x, -h);\n  float2 sxdx = ddx(sx), sxdy = ddy(sx), szdx = ddx(sz), szdy = ddy(sz);\n  if (terrain) { tw = max(abs(normalize(v.normal)) - .45, 0); tw /= tw.x + tw.y + tw.z; }      uint count = Flags.y;\n  [unroll] for (int i = 0; i < 20; i++) {\n    [branch] if ((uint)i < count) {\n      Layer l = Layers[i];\n      float w = i == 0 ? 1 : ((Flags.x & 32) ? MaskArray.SampleGrad(S, float3(uv, i), dx, dy) : 0);\n      w *= l.color.w;\n      [branch] if (w > .002) {\n        LayerSample s = (LayerSample)0, t; float3 d = 0;\n        [branch] if (tw.y > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], uv, dx, dy); AddLayerSample(s, t, tw.y); d += float3(t.n.x, 0, -t.n.y)*tw.y; }\n        [branch] if (tw.x > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sx, sxdx, sxdy); AddLayerSample(s, t, tw.x); d += float3(0, t.n.y, t.n.x)*tw.x; }\n        [branch] if (tw.z > 0) { t = SampleLayer(l, LayerColor[i], LayerNormal[i], LayerRough[i], LayerMetal[i], sz, szdx, szdy); AddLayerSample(s, t, tw.z); d += float3(t.n.x, t.n.y, 0)*tw.z; }\n        w = saturate(w);\n        albedo = lerp(albedo, s.c, w); nxy = lerp(nxy, s.n, w); dN = lerp(dN, d, w); rough = lerp(rough, s.r, w); metal = lerp(metal, s.m, w);\n      }\n    }\n  }\n  if (Flags.x & 4096) albedo *= TerrainTint.SampleGrad(S, uv, dx, dy).rgb*2;\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  if (Flags.x & 64) {\n    float2 g = GlobalNormalTex.SampleGrad(S, uv*Aux.xy + Aux.zw, dx*Aux.x, dy*Aux.y).xy*2-1;\n    // Terrain: the ground's own world normal (game x, y), not a detail over the mesh's slope.\n    if (Flags.x & 128) N = normalize(float3(g.x, sqrt(saturate(1 - dot(g, g))), -g.y));\n    else nxy += g*Misc.x;\n  }\n  // Ground is not metal, nor glossy: the terrain setup's metalness (0.3 to 0.5) and roughness\n  // levels (0.3 at places) gave it a silver, wet sheen the game does not show.\n  if (terrain) { N = normalize(N + dN - N*dot(dN, N)); metal = 0; rough = max(rough, .7); SunDisk = 0; }\n  else N = Perturb(N, v.world, uv, normalize(float3(nxy, 1)));\n  float3 c = Light(albedo, N, saturate(rough), saturate(metal), v.world);\n  SunDisk = 1;\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Glass: the sky and the sun reflected (Fresnel), the tint over what is behind.\nfloat4 GlassPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.5));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(abs(dot(n,V)));\n  float F = .04 + .96*pow(1-NoV, 5);\n  float rough = (Flags.x & 4) ? saturate(RoughTex.Sample(S, uv).r*.5) : .05;\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), max(rough*rough,.002))*.25*SunColor.rgb*saturate(dot(n,Sun.xyz)); }\n  else refl *= .35;\n  float opacity = saturate(Misc.w);\n  float3 body = Light(Tint.rgb*.2, n, .2, 0, v.world);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + body*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Water: rolling waves (a few directional ripples), the sky reflected, a deep tint.\nfloat4 WaterPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float t = TimeExposure.x;\n  float3 p = v.world + Origin.xyz;\n  float2 q = p.xz;\n  float2 slope = 0;\n  const float2 dirs[4] = { float2(1,.3), float2(-.4,1), float2(.7,-.8), float2(-1,-.2) };\n  const float freq[4] = { .21, .37, .63, 1.13 };\n  [unroll] for (int i = 0; i < 4; i++) { float2 d = normalize(dirs[i]); float ph = dot(d, q)*freq[i] + t*(1.1 + i*.45); slope += d*cos(ph)*freq[i]*.06/(1+i*.6); }\n  float3 n = normalize(float3(-slope.x, 1, -slope.y));\n  float3 N = normalize(v.normal); if (!front) N = -N;\n  n = normalize(N*n.y + float3(n.x, 0, n.z));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .02 + .98*pow(1-NoV, 5);\n  float3 refl = SkyLinear(reflect(-V, n));\n  if (LightInfo.y < .5) { float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb; }\n  else refl *= .4;\n  float3 deep = Light(Tint.rgb, N, .9, 0, v.world)*.6 + Tint.rgb*.05;\n  float opacity = saturate(Misc.w);\n  float a = saturate(opacity + F*(1-opacity));\n  float3 c = (refl*F + deep*opacity*(1-F))/max(a, 1e-3);\n  return float4(Display(Fog(c, v.world))*a, a);\n}\n\n// Windows: reflective glass over a dim room; at night some rooms are lit (per window).\nfloat4 WindowPS(MOut v, bool front:SV_IsFrontFace):SV_TARGET {\n  float2 uv = v.uv*UvXform.xy + UvXform.zw;\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 N = n;\n  if (Flags.x & 2) n = Perturb(n, v.world, uv, TangentNormal(NormalTex.Sample(S, uv), Misc.x*.4));\n  float3 V = normalize(EyeFog.xyz - v.world); float NoV = saturate(dot(n, V));\n  float F = .04 + .96*pow(1-NoV, 5);\n  // The room: the atlas seen a little deeper than the glass (view parallax), blurred.\n  float3 room = float3(.012,.013,.016);\n  if (Flags.x & 16) {\n    float3 tv = float3(dot(-V, normalize(ddx(v.world))), dot(-V, normalize(ddy(v.world))), dot(-V, N));\n    float2 offset = tv.xy/max(abs(tv.z), .25)*.03;\n    room = EmissiveTex.SampleLevel(S, frac(uv*.5) + offset, 1.5).rgb*.35;\n  }\n  float3 cell = floor((v.world + Origin.xyz)*float3(.33,.3,.33));\n  float lit = frac(sin(dot(cell, float3(12.9898,78.233,37.719)))*43758.5453);\n  float3 c;\n  if (LightInfo.y > .5) c = room*(lit > .45 ? Tint.rgb*Misc.z*3 : float3(.05,.06,.08)) + SkyLinear(reflect(-V,n))*F*.4;\n  else {\n    float3 refl = SkyLinear(reflect(-V, n));\n    float3 H = normalize(V + Sun.xyz); refl += D_GGX(saturate(dot(n,H)), .004)*.25*SunColor.rgb*saturate(dot(n,Sun.xyz));\n    c = lerp(Light(room, N, .3, 0, v.world) + room*.5, refl, saturate(F + .18));\n  }\n  if (Flags.x & 1) { float4 w = BaseTex.Sample(S, uv); c = lerp(c, Light(w.rgb, n, .6, 0, v.world), w.a*.6); }\n  return float4(Display(Selected(Fog(c, v.world), v.color)), 1);\n}\n\n// Parts without a game material in Material shading: their flat color, lit the same way.\nstruct FlatIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nfloat4 FlatPS(FlatIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(v.color.rgb);\n  float3 c = Light(albedo, n, .65, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\nstruct BakedIn { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 BakedPS(BakedIn v, bool front:SV_IsFrontFace):SV_TARGET {\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  // Cut-out surfaces (custom meshes with alpha cut-out; road bakes are opaque), as SurfacePS.\n  float4 texel = Baked.Sample(S, v.uv);\n  clip(texel.a - .5);\n  float3 albedo = Lin(texel.rgb);\n  if (v.color.w > 1.5) albedo = lerp(albedo, Lin(v.color.rgb), .55);\n  float3 c = Light(albedo, n, .6, 0, v.world);\n  return float4(Display(Fog(c, v.world)), 1);\n}\ncbuffer ParticleFrame : register(b5) { float4 CamRight; float4 CamUp; float4 CamForward; float4 ParticleInfo; };\n// Blackbody: A additive-or-blended, temperature, sheet columns, rows; B heat exponent, heat as\n// opacity, opacity exponent, most opacity; C straight-or-eroded opacity, scatter amount and\n// exponent, hue shift; D hue spread, saturation, softness, rows as animation; E unlit share,\n// mask inverted, mask intensity, facing fade; F light smoke; G dark smoke; H mask tiling, speed.\n// Generic: A additive-or-blended, multiplier, columns, rows; B frame blending, desaturation,\n// power, distortion; C opacity, softness, fresnel power, fresnel on; D mask on, one channel,\n// contrast opacity, quarter turn; E exposure compensation; F tint; G, H uv scale and speed;\n// I, J distortion uv scale and speed. K, L: the plane of emitter-oriented quads.\n// Meshes: A roughness, metalness; F tint; G glow color and strength.\ncbuffer ParticleMaterial : register(b6) { float4 PA, PB, PC, PD, PE, PF, PG, PH, PI_, PJ, PK, PL; uint PMode; uint PFlags; uint PDrawer; uint PPad; };\n#ifdef PARTICLE_MSAA\nTexture2DMS<float> ParticleDepth : register(t12);\n#else\nTexture2D<float> ParticleDepth : register(t12);\n#endif\nTexture2D PTex0 : register(t4);\nTexture2D PTex1 : register(t5);\nTexture2D PTex2 : register(t6);\n\n// p0: position (camera-relative), rotation; p1: half size, frame, stretch; axis: heading, pivot.\n// Ribbon stretches: p0 start and the end's opacity, p1 half widths and picture coordinates at both ends, axis start to end.\nstruct PIn { float4 p0:PRT0; float4 p1:PRT1; float4 color:PRT2; float4 axis:PRT3; uint vertex:SV_VertexID; };\nstruct POut { float4 position:SV_POSITION; float4 uvFrame:TEXCOORD0; float4 color:TEXCOORD1; float3 world:TEXCOORD2; float3 normal:TEXCOORD3; };\nstatic const float2 ParticleCorner[6] = { float2(-1,-1), float2(1,-1), float2(1,1), float2(-1,-1), float2(1,1), float2(-1,1) };\n\nPOut ParticleVS(PIn v) {\n  float2 c = ParticleCorner[v.vertex];\n  float3 center = v.p0.xyz; float2 size = v.p1.xy;\n  float3 world; float3 normal = -CamForward.xyz;\n  if (PDrawer == 1) {\n    // Stretched along its motion, turned to the camera around it (the game's motion blur vertex stage).\n    float3 heading = v.axis.xyz; float speed = length(heading);\n    heading = speed > 1e-5 ? heading/speed : CamUp.xyz;\n    float3 toEye = normalize(Eye.xyz - center);\n    float3 side = cross(heading, -toEye); float sl = length(side); side = sl > 1e-5 ? side/sl : CamRight.xyz;\n    world = center + heading*(c.y*size.y*max(v.p1.w, 0) + v.axis.w*size.y) + side*(c.x*size.x);\n    normal = toEye;\n  } else if (PDrawer == 6 || PDrawer == 7) {\n    // A stretch of ribbon: along it from start to end, across it as wide as each end, turned to the camera.\n    float t = c.y*.5 + .5;\n    float3 along = v.axis.xyz; float l = length(along);\n    float3 p = center + along*t;\n    float3 toEye = normalize(Eye.xyz - p);\n    float3 side = l > 1e-5 ? cross(along/l, toEye) : CamRight.xyz; float sl = length(side); side = sl > 1e-5 ? side/sl : CamRight.xyz;\n    world = p + side*(c.x*lerp(size.x, size.y, t));\n    POut o; o.position = mul(float4(world, 1), VP);\n    o.uvFrame = float4(lerp(v.p1.z, v.p1.w, t), c.x*.5 + .5, 0, 0); o.color = float4(v.color.rgb, lerp(v.color.a, v.p0.w, t));\n    o.world = world; o.normal = toEye;\n    return o;\n  } else {\n    float cs = cos(v.p0.w), sn = sin(v.p0.w);\n    float2 d = float2(c.x*size.x, c.y*size.y + v.axis.w*size.y);\n    // The game's billboard vertex stage: the corner turned clockwise by the particle's rotation.\n    float2 r = float2(d.x*cs + d.y*sn, d.y*cs - d.x*sn);\n    float3 axisU = CamRight.xyz, axisV = CamUp.xyz;\n    if (PDrawer == 4) { axisU = PK.xyz; axisV = PL.xyz; normal = normalize(cross(axisU, axisV)); }\n    world = center + axisU*r.x + axisV*r.y;\n  }\n  POut o; o.position = mul(float4(world, 1), VP);\n  o.uvFrame = float4(c*.5 + .5, v.p1.z, 0); o.color = v.color; o.world = world; o.normal = normal;\n  return o;\n}\n\n// Krystek's fit of the black-body locus (CIE 1960 u, v), to linear sRGB at unit luminance.\nfloat3 BlackbodyColor(float T) {\n  float u = (((T*1.28641e-07) + 0.000154118)*T + 0.860118) / ((((T*7.08145e-07) + 0.00084242)*T) + 1);\n  float w = (((T*4.20482e-08) + 4.22806e-05)*T + 0.317399) / ((1 - T*2.89742e-05) + T*T*1.61456e-07);\n  float d = u*2 + 4 - w*8;\n  float x = u*3/d, y = w*2/d;\n  float X = x/y, Z = (1 - x - y)/y;\n  return float3(X*3.24045 - 1.53714 - 0.498531*Z, 1.87601 - X*0.969266 + 0.041556*Z, X*0.0556434 - 0.204026 + 1.05723*Z);\n}\n\n// How far behind the particle the scene's surface is, in metres (large on the sky).\nfloat SceneBehind(POut v) {\n  int2 pixel = int2(v.position.xy);\n#ifdef PARTICLE_MSAA\n  float depth = ParticleDepth.Load(pixel, 0);\n#else\n  float depth = ParticleDepth.Load(int3(pixel, 0));\n#endif\n  if (depth <= 0) return 1e4;\n  float2 ndc = v.position.xy*float2(Eye.w, Origin.w)*float2(2, -2) + float2(-1, 1);\n  float4 h = mul(float4(ndc, depth, 1), InverseVP);\n  return length(h.xyz/h.w - Eye.xyz) - length(v.world - Eye.xyz);\n}\n\n// What the editor's light does to smoke: sun and sky by day, the night preview's faint sky.\nfloat3 ParticleLight() {\n  if (LightInfo.y > .5) return float3(.05, .06, .085);\n  return SunColor.rgb*.32 + Lin(Zenith.rgb)*.9 + Lin(Horizon.rgb)*.5;\n}\n\n// One frame of a sheet: column from the frame number, rows counted from the picture's top\n// (the game adds one sheet width to the frame so that the row lands there after wrapping).\nfloat2 SheetUv(float2 uv, float frame, float columns, float rows) {\n  return float2((floor(frame) + uv.x)/columns, (uv.y - floor(frame/columns))/rows);\n}\n\nfloat4 ParticlePS(POut v) : SV_TARGET {\n  float2 uv = v.uvFrame.xy; float frame = v.uvFrame.z; float4 pc = v.color;\n  float time = TimeExposure.x;\n  float alpha; float3 color; float additive = PA.x;\n  if (PMode == 0) {\n    float W = PA.z, H = PA.w; bool rows = PD.w > .5;\n    float f0 = rows ? W*floor(frame) + (W - 1)*pc.b : W + frame;\n    float f1 = rows ? f0 + 1 : frame + 1 + W;\n    float blend = frac(rows ? (W - 1)*pc.b : frame + 1 + W);\n    float4 t0 = PTex0.Sample(S, SheetUv(uv, f0, W, H)), t1 = PTex0.Sample(S, SheetUv(uv, f1, W, H));\n    float4 t = lerp(t0, t1, blend);\n    float heat = t.r, opacity = lerp(t.a, t.r, PB.y);\n    float facing = 1;\n    if (PE.w >= .0001) { float f = saturate(abs(dot(normalize(v.normal), normalize(v.world - Eye.xyz)))/PE.w); facing = f*f; }\n    float mask = 1;\n    if (PFlags & 1) { float m = PTex1.Sample(S, uv*PH.xy + PH.zw*time).r; mask = m + (1 - 2*m)*PE.y; }\n    float straight = opacity*pc.a*PB.w;\n    float eaten = saturate(PB.w*(pc.a - 1 + opacity));\n    float a = lerp(eaten, straight, floor(PC.x));\n    a = saturate(pow(abs(a), PB.z));\n    float soft = 1;\n    if (PD.z != 0) { float s = saturate(SceneBehind(v)*abs(PD.z)); soft = PD.z < 0 ? (1 - s)*s : s; }\n    alpha = saturate(PE.z*facing*mask*a*soft);\n    clip(alpha - .001);\n    float3 smoke = lerp(PG.rgb, PF.rgb, t.b)*additive;\n    float scale = pc.r*120*facing*PA.y;\n    float scatterT = saturate(pow(abs(opacity*t.g), PC.z))*pc.g*PC.y*scale;\n    float heatT = scale*pow(abs(heat), PB.x);\n    float3 glow = pow(heatT*.0004, 4)*BlackbodyColor(heatT) + pow(scatterT*.0004, 4)*BlackbodyColor(scatterT);\n    float hi = max(glow.r, max(glow.g, glow.b)), lo = min(glow.r, min(glow.g, glow.b)), range = hi - lo;\n    float hue = 0, saturation = 0;\n    if (range != 0) {\n      hue = glow.r < hi ? (glow.g < hi ? (glow.r - glow.g)/range + 4 : (glow.b - glow.r)/range + 2) : (glow.g - glow.b)/range;\n      hue = frac(hue/6); saturation = range/hi;\n    }\n    float h6 = frac(PD.x*hue + PC.w)*6; float sat = PD.y + saturation;\n    float3 k = float3(saturate(abs(h6 - 3) - 1), saturate(2 - abs(h6 - 2)), saturate(2 - abs(h6 - 4)));\n    float unpremultiply = (1/(alpha + .009) - 1)*PB.y + 1;\n    float3 fire = max(0, ((k - 1)*sat + 1)*hi*2*unpremultiply);\n    float3 lit = PE.x < 1 ? lerp(ParticleLight(), 1, PE.x)*smoke : smoke;\n    color = lit + fire*ParticleInfo.x;\n    alpha -= .001;\n  } else {\n    if (PD.w > 0) uv = uv.yx;\n    float2 distort = 0;\n    if (PB.w > 0 && (PFlags & 2)) distort = (PTex2.Sample(S, uv*PI_.xy + PJ.xy*time).xy*2 - 1)*PB.w;\n    float2 base = uv*PG.xy + distort + PH.xy*time;\n    float W = PA.z, H = PA.w;\n    float4 t = PTex0.Sample(S, SheetUv(base, W + frame, W, H));\n    if (PB.x > 0) t = lerp(t, PTex0.Sample(S, SheetUv(base, frame + 1 + W, W, H)), frac(frame));\n    float straight = saturate(t.a*pc.a*PC.x);\n    float3 texel = PD.y > 0 ? t.rrr : t.rgb;\n    float3 c = float3(t.r, texel.g, texel.b)*pc.rgb;\n    if (PD.x > 0 && (PFlags & 1)) straight *= PTex1.Sample(S, uv).r;\n    float4 shaped = float4(t.r, texel.g, texel.b, t.a);\n    if (PC.w != 0) {\n      float rim = saturate(1 - abs(dot(normalize(v.normal), normalize(Eye.xyz - v.world))));\n      shaped *= saturate(pow(max(1 - rim*rim, 0), PC.z));\n    }\n    float a = PD.z > 0 ? saturate(PC.x*(pc.a - 1 + shaped.a)) : straight;\n    float soft = PC.y != 0 ? saturate(SceneBehind(v)*PC.y) : 1;\n    alpha = soft*a;\n    clip(alpha - .001);\n    float luminance = dot(c, float3(.299, .587, .114));\n    float3 tinted = PF.rgb*lerp(c, luminance, PB.y);\n    color = pow(max(0, PA.y*pow(abs(tinted), PB.z)), 2.2)*saturate(soft*shaped.rgb);\n    color *= (log(PE.x*100 + 1) + 1)*ParticleInfo.x*4;\n  }\n  // Premultiplied: additive emitters leave the background as it is, blended ones cover it.\n  return float4(Display(Fog(color, v.world))*alpha, saturate(additive*alpha));\n}\n\n// Mesh particles: p1 holds the scale on the mesh's axes, axis its orientation (a quaternion).\nstruct PMIn { float3 position:POSITION; float3 normal:NORMAL; float4 p0:PRT0; float4 p1:PRT1; float4 color:PRT2; float4 axis:PRT3; };\nstruct PMOut { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:TEXCOORD1; float3 world:TEXCOORD2; };\nfloat3 PTurn(float4 q, float3 p) { return p + 2*cross(q.xyz, cross(q.xyz, p) + q.w*p); }\nPMOut ParticleMeshVS(PMIn v) {\n  float3 scale = float3(v.p1.x, v.p1.y, v.p1.z);\n  float3 world = v.p0.xyz + PTurn(v.axis, v.position*scale);\n  PMOut o; o.position = mul(float4(world, 1), VP); o.normal = PTurn(v.axis, v.normal/max(abs(scale), 1e-4)); o.color = v.color; o.world = world;\n  return o;\n}\nfloat4 ParticleMeshPS(PMOut v, bool front : SV_IsFrontFace) : SV_TARGET {\n  clip(v.color.a - .05);\n  float3 n = normalize(v.normal); if (!front) n = -n;\n  float3 albedo = Lin(PF.rgb)*saturate(v.color.rgb);\n  float3 c = Light(albedo, n, PA.x, PA.y, v.world) + PG.rgb*PG.w;\n  return float4(Display(Fog(c, v.world)), 1);\n}";
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile(shaderSource, "ParticleVS", "NCWE.Particles", "vs_5_0");
		_particleVs = Device.CreateVertexShader(readOnlyMemory.Span);
		_particlePs = Device.CreatePixelShader(Compiler.Compile(shaderSource, "ParticlePS", "NCWE.Particles", "ps_5_0").Span);
		InputElementDescription[] array = new InputElementDescription[4];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = new InputElementDescription("PRT", (uint)i, Format.R32G32B32A32_Float, (uint)(i * 16), 0u, InputClassification.PerInstanceData, 1u);
		}
		_particleLayout = Device.CreateInputLayout(array, readOnlyMemory.Span);
		ReadOnlyMemory<byte> readOnlyMemory2 = Compiler.Compile(shaderSource, "ParticleMeshVS", "NCWE.Particles", "vs_5_0");
		_particleMeshVs = Device.CreateVertexShader(readOnlyMemory2.Span);
		_particleMeshPs = Device.CreatePixelShader(Compiler.Compile(shaderSource, "ParticleMeshPS", "NCWE.Particles", "ps_5_0").Span);
		InputElementDescription[] array2 = new InputElementDescription[6]
		{
			new InputElementDescription("POSITION", 0u, Format.R32G32B32_Float, 0u, 0u),
			new InputElementDescription("NORMAL", 0u, Format.R32G32B32_Float, 12u, 0u),
			default,
			default,
			default,
			default
		};
		for (int j = 0; j < 4; j++)
		{
			array2[2 + j] = new InputElementDescription("PRT", (uint)j, Format.R32G32B32A32_Float, (uint)(j * 16), 1u, InputClassification.PerInstanceData, 1u);
		}
		_particleMeshLayout = Device.CreateInputLayout(array2, readOnlyMemory2.Span);
		_particleFrame = Device.CreateBuffer((uint)Marshal.SizeOf<ParticleFrame>(), BindFlags.ConstantBuffer);
		_particleMaterial = Device.CreateBuffer((uint)Marshal.SizeOf<ParticleMaterialGpu>(), BindFlags.ConstantBuffer);
		_particleDepth = Device.CreateDepthStencilState(new DepthStencilDescription
		{
			DepthEnable = true,
			DepthWriteMask = DepthWriteMask.Zero,
			DepthFunc = ComparisonFunction.GreaterEqual
		});
		_particleSampler = Device.CreateSamplerState(new SamplerDescription
		{
			Filter = Filter.MinMagMipLinear,
			AddressU = TextureAddressMode.Wrap,
			AddressV = TextureAddressMode.Wrap,
			AddressW = TextureAddressMode.Wrap,
			ComparisonFunc = ComparisonFunction.Never,
			MinLOD = 0f,
			MaxLOD = float.MaxValue
		});
	}

	private void DisposeParticles()
	{
		foreach (ParticleMesh value in _particleMeshes.Values)
		{
			value.Vertices?.Dispose();
			value.Indices?.Dispose();
		}
		_particleMeshes.Clear();
		_particleInstances?.Dispose();
		_particleVs?.Dispose();
		_particlePs?.Dispose();
		_particleLayout?.Dispose();
		_particleMeshVs?.Dispose();
		_particleMeshPs?.Dispose();
		_particleMeshLayout?.Dispose();
		_particleFrame?.Dispose();
		_particleMaterial?.Dispose();
		_particleDepth?.Dispose();
		_particleSampler?.Dispose();
	}

	private static ulong TextureHash(FxMaterial material, params string[] names)
	{
		foreach (string name in names)
		{
			string text = material.Texture(name);
			if (text != null && text.Length > 0)
			{
				return CustomMeshInfo.Fnv1a64(text);
			}
		}
		return 0uL;
	}

	private static PreparedParticles Prepare(FxEmitter emitter)
	{
		FxMaterial m = emitter.Material;
		PreparedParticles preparedParticles = new PreparedParticles();
		ref ParticleMaterialGpu constants = ref preparedParticles.Constants;
		constants.Drawer = (uint)emitter.Drawer;
		if (emitter.Drawer == FxDrawer.Mesh)
		{
			constants.Mode = 2u;
			Vector4 vector = V("BaseColorScale", new Vector4(0.42f, 0.4f, 0.38f, 1f));
			constants.F = new Vector4(vector.X, vector.Y, vector.Z, 1f);
			constants.A = new Vector4(S("RoughnessScale", 0.8f), S("MetalnessScale", 0f), 0f, 0f);
			Vector4 vector2 = V("EmissiveColor", Vector4.Zero);
			float num = S("EmissiveEV", 0f);
			if (m.Textures.ContainsKey("Emissive") || num > 0f)
			{
				constants.G = new Vector4(vector2.X, vector2.Y, vector2.Z, MathF.Pow(2f, Math.Clamp(num, -4f, 12f)) * 0.25f);
			}
		}
		else if (m.Shader == FxShader.Blackbody)
		{
			constants.Mode = 0u;
			float num2 = S("AdditiveAlphaBlend", 1f);
			constants.A = new Vector4(num2, S("Temperature", 30.099f), MathF.Max(S("subUVWidth", 1f, "SubUVWidth"), 0.01f), MathF.Max(MathF.Abs(S("subUVHeight", 1f, "SubUVHeight")), 0.01f));
			constants.B = new Vector4(S("MultiplierExponent", 1f), S("NoAlphaOnTexture", 0f), S("AlphaExponent", 1f), S("maxAlpha", 1f));
			constants.C = new Vector4(S("EatUpOrStraightAlpha", 1f), S("ScatterAmount", 0f), S("ScatterPower", 0.730769f), S("HueShift", 1f));
			constants.D = new Vector4(S("HueSpread", 1f), S("Saturation", 0f), S("SoftAlpha", 0f), S("EnableRowAnimation", 0f));
			constants.E = new Vector4(S("DoNotApplyLighting", 0f), S("InvertMask", 0f), S("MaskIntensity", 1f), S("DotWithLookAt", 0f));
			Vector4 fallback = new Vector4(117f / 255f, 117f / 255f, 117f / 255f, 1f);
			Vector4 fallback2 = new Vector4(75f / 255f, 75f / 255f, 75f / 255f, 1f);
			constants.F = V("LightSmoke", fallback, "LightSmoke0");
			constants.G = V("DarkSmoke", fallback2, "DarkSmoke0");
			constants.H = V("MaskTilingAndSpeed", new Vector4(1f, 1f, 0f, 0f));
			preparedParticles.Texture0 = TextureHash(m, "FireScatterAlpha", "TemperatureTexture");
			preparedParticles.Texture1 = TextureHash(m, "MaskTexture");
			if (preparedParticles.Texture1 != 0L)
			{
				constants.Flags |= 1u;
			}
			preparedParticles.Blended = num2 > 0.5f;
		}
		else
		{
			constants.Mode = 1u;
			float num3 = S("AdditiveAlphaBlend", 0f);
			constants.A = new Vector4(num3, S("ColorMultiplier", 1f), MathF.Max(S("SubUVWidth", 2f), 0.01f), MathF.Max(MathF.Abs(S("SubUVHeight", 2f)), 0.01f));
			constants.B = new Vector4(S("SoftUVInterpolate", 0f), S("Desaturate", 0f), S("ColorPower", 1f), S("DistortAmount", 0f));
			constants.C = new Vector4(S("AlphaGlobal", 1f), S("AlphaSoft", 0.5f), S("AlphaFresnelPower", 0f), S("UseAlphaFresnel", 0f));
			constants.D = new Vector4(S("UseAlphaMask", 0f), S("UseOneChannel", 0f), S("UseContrastAlpha", 0f), S("FlipUVby90deg", 0f));
			constants.E = new Vector4(S("EVCompensation", 0f), 0f, 0f, 0f);
			constants.F = V("Color", Vector4.One);
			constants.G = V("TexCoordScale", new Vector4(1f, 1f, 1f, 0f));
			constants.H = V("TexCoordSpeed", Vector4.Zero);
			constants.I = V("TexCoordDtortScale", new Vector4(1f, 1f, 1f, 0f));
			constants.J = V("TexCoordDistortSpeed", Vector4.Zero);
			preparedParticles.Texture0 = TextureHash(m, "Diffuse");
			if (preparedParticles.Texture0 == 0L)
			{
				preparedParticles.Texture0 = CustomMeshInfo.Fnv1a64("base\\fx\\_textures\\sparks\\fx_sparks_oblong_01_2x2_d.xbm");
			}
			preparedParticles.Texture1 = TextureHash(m, "AlphaMask");
			preparedParticles.Texture2 = TextureHash(m, "Distortion");
			if (preparedParticles.Texture1 != 0L)
			{
				constants.Flags |= 1u;
			}
			if (preparedParticles.Texture2 != 0L)
			{
				constants.Flags |= 2u;
			}
			preparedParticles.Blended = num3 > 0.5f;
		}
		return preparedParticles;
		float S(string name, float result, string? other = null)
		{
			if (!m.Scalars.TryGetValue(name, out var value))
			{
				if (other == null || !m.Scalars.TryGetValue(other, out value))
				{
					return result;
				}
				return value;
			}
			return value;
		}
		Vector4 V(string name, Vector4 result, string? other = null)
		{
			if (!m.Vectors.TryGetValue(name, out var value))
			{
				if (other == null || !m.Vectors.TryGetValue(other, out value))
				{
					return result;
				}
				return value;
			}
			return value;
		}
	}

	private ParticleMesh? MeshFor(ulong hash)
	{
		if (hash == 0L)
		{
			return null;
		}
		if (_particleMeshes.TryGetValue(hash, out ParticleMesh value))
		{
			if ((object)value.Vertices != null)
			{
				return value;
			}
			return null;
		}
		Func<ulong, Task<MeshAsset?>> source = ParticleMeshSource;
		if (source == null)
		{
			return null;
		}
		_particleMeshes[hash] = new ParticleMesh();
		Task.Run(async () =>
		{
			MeshAsset item;
			try
			{
				item = await source(hash).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception)
			{
				item = null;
			}
			_particleMeshArrivals.Enqueue((hash, item));
		});
		return null;
	}

	private void ReceiveParticleMeshes()
	{
		(ulong, MeshAsset) result;
		while (_particleMeshArrivals.TryDequeue(out result))
		{
			if (!_particleMeshes.TryGetValue(result.Item1, out ParticleMesh value))
			{
				continue;
			}
			value.Loading = false;
			MeshPart[] array = result.Item2?.Parts.Where((MeshPart p) => (p.LodMask & 1) != 0 && p.Vertices.Length != 0 && p.Indices.Length != 0).ToArray();
			if (array == null || array.Length == 0)
			{
				continue;
			}
			int num = array.Sum((MeshPart p) => p.Vertices.Length);
			int num2 = array.Sum((MeshPart p) => p.Indices.Length);
			if (num > 200000 || num2 > 600000)
			{
				continue;
			}
			MeshVertex[] array2 = new MeshVertex[num];
			uint[] array3 = new uint[num2];
			int num3 = 0;
			int num4 = 0;
			MeshPart[] array4 = array;
			foreach (MeshPart meshPart in array4)
			{
				meshPart.Vertices.CopyTo(array2, num3);
				uint[] indices = meshPart.Indices;
				foreach (uint num7 in indices)
				{
					array3[num4++] = num7 + (uint)num3;
				}
				num3 += meshPart.Vertices.Length;
			}
			value.Vertices = Device.CreateBuffer(array2, BindFlags.VertexBuffer);
			value.Indices = Device.CreateBuffer(array3, BindFlags.IndexBuffer);
			value.Count = (uint)num2;
		}
	}

	private void UpdateParticleFrame(CameraFrame frame)
	{
		Matrix4x4.Invert(frame.View, out var result);
		Vector3 value = new Vector3(result.M11, result.M12, result.M13);
		Vector3 value2 = new Vector3(result.M21, result.M22, result.M23);
		Vector3 value3 = -new Vector3(result.M31, result.M32, result.M33);
		ID3D11DeviceContext context = Context;
		ParticleFrame value4 = new ParticleFrame
		{
			Right = new Vector4(value, 0f),
			Up = new Vector4(value2, 0f),
			Forward = new Vector4(value3, 0f),
			Info = new Vector4(ParticleExposure, SampleCount, LightGradientExposure, 0f)
		};
		context.UpdateSubresource(in value4, _particleFrame);
	}

	private unsafe bool DrawParticles(CameraFrame frame, Vector3 eye)
	{
		ParticlesDrawn = 0;
		ParticleDraws = 0;
		ReceiveParticleMeshes();
		IReadOnlyList<ParticleBatch> particles = Particles;
		if (!ShowParticles || Wireframe || particles.Count == 0 || MaterialSource == null || (object)_depthRead == null || (object)_depthSource == null)
		{
			return false;
		}
		Vector3 eyeAbsolute = eye + frame.Origin;
		Vector3 origin = frame.Origin;
		List<(ParticleBatch, PreparedParticles, int, int, float)> particleRuns = _particleRuns;
		particleRuns.Clear();
		List<(ParticleBatch, ParticleMesh, int, int)> particleMeshRuns = _particleMeshRuns;
		particleMeshRuns.Clear();
		int num = 0;
		foreach (ParticleBatch item5 in particles)
		{
			if (item5.Count > 0 && item5.Emitter.Drawable)
			{
				num += item5.Count;
			}
		}
		if (num == 0)
		{
			return false;
		}
		if (_particleScratch.Length < num)
		{
			_particleScratch = new ParticleInstance[Math.Max(num, _particleScratch.Length * 2)];
		}
		int num2 = 0;
		bool pending;
		foreach (ParticleBatch item6 in particles)
		{
			if (item6.Count == 0 || !item6.Emitter.Drawable)
			{
				continue;
			}
			PreparedParticles preparedParticles = (item6.Prepared as PreparedParticles) ?? ((PreparedParticles)(item6.Prepared = Prepare(item6.Emitter)));
			int num3 = num2;
			Span<ParticleInstance> span = item6.Instances.AsSpan(0, item6.Count);
			if (item6.Emitter.Drawer == FxDrawer.Mesh)
			{
				ParticleMesh particleMesh = MeshFor(item6.Mesh);
				if (particleMesh != null)
				{
					for (int i = 0; i < span.Length; i++)
					{
						ParticleInstance particleInstance = span[i];
						particleInstance.Position -= origin;
						_particleScratch[num2++] = particleInstance;
					}
					particleMeshRuns.Add((item6, particleMesh, num3, num2 - num3));
				}
			}
			else
			{
				if ((object)TextureView(preparedParticles.Texture0, mask: false, out pending) == null)
				{
					continue;
				}
				if (preparedParticles.Blended && item6.Count > 1 && item6.Count <= 4096)
				{
					span.Sort((ParticleInstance a, ParticleInstance b) => Vector3.DistanceSquared(b.Position, eyeAbsolute).CompareTo(Vector3.DistanceSquared(a.Position, eyeAbsolute)));
				}
				for (int num4 = 0; num4 < span.Length; num4++)
				{
					ParticleInstance particleInstance2 = span[num4];
					particleInstance2.Position -= origin;
					_particleScratch[num2++] = particleInstance2;
				}
				particleRuns.Add((item6, preparedParticles, num3, num2 - num3, Vector3.Distance(item6.Center, eyeAbsolute)));
			}
		}
		if (num2 == 0)
		{
			return false;
		}
		particleRuns.Sort(((ParticleBatch Batch, PreparedParticles Prepared, int Start, int Count, float Distance) a, (ParticleBatch Batch, PreparedParticles Prepared, int Start, int Count, float Distance) b) => b.Distance.CompareTo(a.Distance));
		if (num2 > _particleCapacity)
		{
			_particleInstances?.Dispose();
			_particleCapacity = Math.Max(4096, num2 * 3 / 2);
			_particleInstances = Device.CreateBuffer((uint)(_particleCapacity * 64), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
		}
		MappedSubresource mappedSubresource = Context.Map(_particleInstances, 0u, MapMode.WriteDiscard);
		try
		{
			fixed (ParticleInstance* particleScratch = _particleScratch)
			{
				Buffer.MemoryCopy(particleScratch, (void*)mappedSubresource.DataPointer, (long)_particleCapacity * 64L, (long)num2 * 64L);
			}
		}
		finally
		{
			Context.Unmap(_particleInstances, 0u);
		}
		UpdateParticleFrame(frame);
		UpdateMaterialFrame();
		Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		Context.VSSetConstantBuffer(0u, _instanceFrame);
		Context.PSSetConstantBuffer(0u, _instanceFrame);
		Context.VSSetConstantBuffer(5u, _particleFrame);
		Context.PSSetConstantBuffer(5u, _particleFrame);
		Context.VSSetConstantBuffer(6u, _particleMaterial);
		Context.PSSetConstantBuffer(6u, _particleMaterial);
		Context.PSSetConstantBuffer(1u, _lighting);
		Context.PSSetShaderResource(3u, _previewLightView);
		if (particleMeshRuns.Count > 0)
		{
			Context.OMSetBlendState(null);
			Context.OMSetDepthStencilState(_depthState);
			Context.RSSetState(_rasterizer);
			Context.IASetInputLayout(_particleMeshLayout);
			Context.VSSetShader(_particleMeshVs);
			Context.PSSetShader(_particleMeshPs);
			Context.IASetVertexBuffer(1u, _particleInstances, 64u);
			foreach (var (particleBatch, particleMesh2, startInstanceLocation, num5) in particleMeshRuns)
			{
				Context.UpdateSubresource(in ((PreparedParticles)particleBatch.Prepared).Constants, _particleMaterial);
				Context.IASetVertexBuffer(0u, particleMesh2.Vertices, 24u);
				Context.IASetIndexBuffer(particleMesh2.Indices, Format.R32_UInt, 0u);
				Context.DrawIndexedInstanced(particleMesh2.Count, (uint)num5, 0u, 0, (uint)startInstanceLocation);
				DrawCalls++;
				ParticleDraws++;
				ParticlesDrawn += num5;
				DrawnTriangles += (long)particleMesh2.Count / 3L * num5;
			}
		}
		if (particleRuns.Count > 0)
		{
			Context.OMSetRenderTargets(_sceneView, _depthRead);
			Context.OMSetDepthStencilState(_particleDepth);
			Context.RSSetState(_rasterizer);
			Context.IASetInputLayout(_particleLayout);
			Context.IASetVertexBuffer(0u, _particleInstances, 64u);
			Context.VSSetShader(_particleVs);
			Context.PSSetShader(_particlePs);
			Context.PSSetSampler(0u, _particleSampler);
			Context.PSSetShaderResource(12u, _depthSource);
			Context.OMSetBlendState(_premultiplied);
			foreach (var item7 in particleRuns)
			{
				ParticleBatch item = item7.Item1;
				PreparedParticles item2 = item7.Item2;
				int item3 = item7.Item3;
				int item4 = item7.Item4;
				ParticleMaterialGpu value = item2.Constants;
				if (item.Emitter.Drawer == FxDrawer.EmitterOrientation)
				{
					value.K = new Vector4(item.PlaneU, 0f);
					value.L = new Vector4(item.PlaneV, 0f);
				}
				_particleViews[1] = TextureView(item2.Texture1, mask: false, out pending);
				_particleViews[2] = TextureView(item2.Texture2, mask: false, out pending);
				value.Flags = (((object)_particleViews[1] != null && (item2.Constants.Flags & 1) != 0) ? 1u : 0u) | (uint)(((object)_particleViews[2] != null && (item2.Constants.Flags & 2) != 0) ? 2 : 0);
				Context.UpdateSubresource(in value, _particleMaterial);
				_particleViews[0] = TextureView(item2.Texture0, mask: false, out pending);
				Context.PSSetShaderResources(4u, 3u, _particleViews);
				Context.DrawInstanced(6u, (uint)item4, 0u, (uint)item3);
				DrawCalls++;
				ParticleDraws++;
				ParticlesDrawn += item4;
				DrawnTriangles += 2L * (long)item4;
			}
			Context.PSSetShaderResource(12u, null);
			Context.PSSetSampler(0u, _materialSampler);
			Context.OMSetRenderTargets(_sceneView, _depthView);
		}
		Context.OMSetBlendState(null);
		Context.OMSetDepthStencilState(_depthState);
		Context.RSSetState(Wireframe ? _wireframe : _rasterizer);
		return true;
	}

	public object ParticleDiagnostic()
	{
		return new
		{
			shown = ShowParticles,
			batches = Particles.Count,
			particles = Particles.Sum((ParticleBatch b) => b.Count),
			drawn = ParticlesDrawn,
			draws = ParticleDraws,
			exposure = ParticleExposure,
			waiting = Enumerable.Count(Particles, (ParticleBatch b) => b.Prepared is PreparedParticles { Texture0: not 0uL } preparedParticles && _textures.TryGetValue((preparedParticles.Texture0, false), out TextureEntry value) && (object)value.View == null),
			meshes = Enumerable.Count(_particleMeshes, (KeyValuePair<ulong, ParticleMesh> m) => (object)m.Value.Vertices != null),
			meshes_waiting = Enumerable.Count(_particleMeshes, (KeyValuePair<ulong, ParticleMesh> m) => m.Value.Loading)
		};
	}

	public void SetPreviewLights(IReadOnlyList<PreviewLight> lights)
	{
		_previewCount = Math.Min(lights.Count, 256);
		for (int i = 0; i < _previewCount; i++)
		{
			_previewLights[i] = lights[i];
		}
	}

	private unsafe void UploadPreviewLights(CameraFrame frame)
	{
		if (!NightPreview || _previewCount == 0)
		{
			return;
		}
		MappedSubresource mappedSubresource = Context.Map(_previewLightBuffer, 0u, MapMode.WriteDiscard);
		try
		{
			PreviewLight* dataPointer = (PreviewLight*)mappedSubresource.DataPointer;
			for (int i = 0; i < _previewCount; i++)
			{
				PreviewLight previewLight = _previewLights[i];
				previewLight.Position -= frame.Origin;
				dataPointer[i] = previewLight;
			}
		}
		finally
		{
			Context.Unmap(_previewLightBuffer, 0u);
		}
	}

	private void CreatePuppetPipeline()
	{
		if ((object)_puppetVs == null)
		{
			ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Bone { row_major float4x4 skin; };\nStructuredBuffer<Bone> Bones : register(t0);\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; float4 joints0:BLENDINDICES0; float4 weights0:BLENDWEIGHT0; float4 joints1:BLENDINDICES1; float4 weights1:BLENDWEIGHT1; };\nstruct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nOutput VS(Input v) {\n    float4 p=0; float3 n=0;\n    [unroll] for (uint k=0;k<4;k++) {\n        p += mul(float4(v.position,1),Bones[(uint)v.joints0[k]].skin)*v.weights0[k];\n        p += mul(float4(v.position,1),Bones[(uint)v.joints1[k]].skin)*v.weights1[k];\n        n += mul(float4(v.normal,0),Bones[(uint)v.joints0[k]].skin).xyz*v.weights0[k];\n        n += mul(float4(v.normal,0),Bones[(uint)v.joints1[k]].skin).xyz*v.weights1[k];\n    }\n    Output o; float4 world=mul(float4(p.xyz,1),Model); o.position=mul(world,VP);\n    o.normal=mul(float4(n,0),Normal).xyz; o.color=Color; o.world=world.xyz; return o;\n}cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}float4 PS(Output v, bool front:SV_IsFrontFace):SV_TARGET { float4 c=Shade(v.color.rgb,v.normal,v.world,front); c.a=v.color.a; return c; }", "VS", "NCWE.Puppet", "vs_5_0");
			ReadOnlyMemory<byte> readOnlyMemory2 = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Bone { row_major float4x4 skin; };\nStructuredBuffer<Bone> Bones : register(t0);\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; float4 joints0:BLENDINDICES0; float4 weights0:BLENDWEIGHT0; float4 joints1:BLENDINDICES1; float4 weights1:BLENDWEIGHT1; };\nstruct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nOutput VS(Input v) {\n    float4 p=0; float3 n=0;\n    [unroll] for (uint k=0;k<4;k++) {\n        p += mul(float4(v.position,1),Bones[(uint)v.joints0[k]].skin)*v.weights0[k];\n        p += mul(float4(v.position,1),Bones[(uint)v.joints1[k]].skin)*v.weights1[k];\n        n += mul(float4(v.normal,0),Bones[(uint)v.joints0[k]].skin).xyz*v.weights0[k];\n        n += mul(float4(v.normal,0),Bones[(uint)v.joints1[k]].skin).xyz*v.weights1[k];\n    }\n    Output o; float4 world=mul(float4(p.xyz,1),Model); o.position=mul(world,VP);\n    o.normal=mul(float4(n,0),Normal).xyz; o.color=Color; o.world=world.xyz; return o;\n}cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}float4 PS(Output v, bool front:SV_IsFrontFace):SV_TARGET { float4 c=Shade(v.color.rgb,v.normal,v.world,front); c.a=v.color.a; return c; }", "PS", "NCWE.Puppet", "ps_5_0");
			_puppetVs = Device.CreateVertexShader(readOnlyMemory.Span);
			_puppetPs = Device.CreatePixelShader(readOnlyMemory2.Span);
			_puppetLayout = Device.CreateInputLayout(new InputElementDescription[6]
			{
				new InputElementDescription("POSITION", 0u, Format.R32G32B32_Float, 0u, 0u),
				new InputElementDescription("NORMAL", 0u, Format.R32G32B32_Float, 12u, 0u),
				new InputElementDescription("BLENDINDICES", 0u, Format.R32G32B32A32_Float, 0u, 1u),
				new InputElementDescription("BLENDWEIGHT", 0u, Format.R32G32B32A32_Float, 16u, 1u),
				new InputElementDescription("BLENDINDICES", 1u, Format.R32G32B32A32_Float, 32u, 1u),
				new InputElementDescription("BLENDWEIGHT", 1u, Format.R32G32B32A32_Float, 48u, 1u)
			}, readOnlyMemory.Span);
			_puppetBlend = Device.CreateBlendState(BlendDescription.NonPremultiplied);
			_puppetTransparentDepth = Device.CreateDepthStencilState(new DepthStencilDescription
			{
				DepthEnable = true,
				DepthWriteMask = DepthWriteMask.Zero,
				DepthFunc = ComparisonFunction.GreaterEqual
			});
		}
	}

	private PuppetGpuModel UploadPuppet(PuppetModel model)
	{
		PuppetGpuModel puppetGpuModel = new PuppetGpuModel();
		try
		{
			PuppetMeshPart[] parts = model.Parts;
			foreach (PuppetMeshPart puppetMeshPart in parts)
			{
				MeshPart geometry = puppetMeshPart.Geometry;
				if (puppetMeshPart.Weights.Length != geometry.Vertices.Length)
				{
					throw new InvalidDataException("Puppet skin/vertex count mismatch.");
				}
				ID3D11Buffer iD3D11Buffer = Device.CreateBuffer(geometry.Vertices, BindFlags.VertexBuffer);
				ID3D11Buffer iD3D11Buffer2 = null;
				ID3D11Buffer iD3D11Buffer3 = null;
				try
				{
					iD3D11Buffer2 = Device.CreateBuffer(puppetMeshPart.Weights, BindFlags.VertexBuffer);
					iD3D11Buffer3 = Device.CreateBuffer(geometry.Indices, BindFlags.IndexBuffer);
					puppetGpuModel.Parts.Add(new PuppetGpuPart(iD3D11Buffer, iD3D11Buffer2, iD3D11Buffer3, (uint)geometry.Indices.Length, puppetMeshPart.Color));
					puppetGpuModel.Bytes += geometry.Vertices.LongLength * 88 + geometry.Indices.LongLength * 4;
				}
				catch
				{
					iD3D11Buffer.Dispose();
					iD3D11Buffer2?.Dispose();
					iD3D11Buffer3?.Dispose();
					throw;
				}
			}
			return puppetGpuModel;
		}
		catch
		{
			puppetGpuModel.Dispose();
			throw;
		}
	}

	private unsafe void DrawPuppets(CameraFrame frame)
	{
		PuppetModel[] array = _puppetModels.Keys.Where((PuppetModel m) => !Puppets.Any((PuppetRenderInstance p) => (object)p.Model == m)).ToArray();
		foreach (PuppetModel key in array)
		{
			PuppetGpuModel puppetGpuModel = _puppetModels[key];
			PuppetGpuBytes -= puppetGpuModel.Bytes;
			puppetGpuModel.Dispose();
			_puppetModels.Remove(key);
		}
		if (Puppets.Count == 0)
		{
			return;
		}
		CreatePuppetPipeline();
		Context.RSSetState(Wireframe ? _wireframe : _rasterizer);
		Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
		Context.IASetInputLayout(_puppetLayout);
		Context.VSSetShader(_puppetVs);
		Context.PSSetShader(_puppetPs);
		Context.VSSetConstantBuffer(0u, _constants);
		Context.PSSetConstantBuffer(1u, _lighting);
		Context.PSSetShaderResource(3u, _previewLightView);
		foreach (PuppetRenderInstance puppet in Puppets)
		{
			if (puppet.Model.Skeleton != puppet.Pose.Skeleton)
			{
				throw new InvalidDataException("Puppet pose belongs to another model.");
			}
			if (!_puppetModels.TryGetValue(puppet.Model, out PuppetGpuModel value))
			{
				value = UploadPuppet(puppet.Model);
				_puppetModels.Add(puppet.Model, value);
				PuppetGpuBytes += value.Bytes;
			}
			int num2 = puppet.Pose.Skin.Length;
			if (_puppetBoneCapacity < num2)
			{
				Context.VSSetShaderResource(0u, null);
				_puppetBoneView?.Dispose();
				_puppetBones?.Dispose();
				_puppetBoneCapacity = num2;
				_puppetBones = Device.CreateBuffer(new BufferDescription((uint)(num2 * 64), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, 64u));
				_puppetBoneView = Device.CreateShaderResourceView(_puppetBones);
			}
			MappedSubresource mappedSubresource = Context.Map(_puppetBones, 0u, MapMode.WriteDiscard);
			try
			{
				fixed (Matrix4x4* skin = puppet.Pose.Skin)
				{
					Buffer.MemoryCopy(skin, (void*)mappedSubresource.DataPointer, (long)_puppetBoneCapacity * 64L, (long)num2 * 64L);
				}
			}
			finally
			{
				Context.Unmap(_puppetBones, 0u);
			}
			Context.VSSetShaderResource(0u, _puppetBoneView);
			float num3 = (float.IsFinite(puppet.Opacity) ? Math.Clamp(puppet.Opacity, 0f, 1f) : 1f);
			ID3D11DeviceContext context = Context;
			ID3D11DepthStencilState depthStencilState;
			if (puppet.Xray)
			{
				depthStencilState = _skyDepth;
			}
			else
			{
				depthStencilState = ((num3 < 1f) ? _puppetTransparentDepth : _depthState);
			}
			context.OMSetDepthStencilState(depthStencilState);
			Context.OMSetBlendState((num3 < 1f) ? _puppetBlend : null);
			Matrix4x4 matrix4x = frame.Relative(puppet.Transform);
			if (!Matrix4x4.Invert(matrix4x, out var result))
			{
				continue;
			}
			Constants value2 = new Constants
			{
				Model = matrix4x,
				ViewProjection = frame.ViewProjection,
				Normal = Matrix4x4.Transpose(result)
			};
			foreach (PuppetGpuPart part in value.Parts)
			{
				Vector4 color = part.Color;
				color.W = num3;
				value2.Color = color;
				Context.UpdateSubresource(in value2, _constants);
				Context.IASetVertexBuffer(0u, part.Vertices, 24u);
				Context.IASetVertexBuffer(1u, part.Weights, 64u);
				Context.IASetIndexBuffer(part.Indices, Format.R32_UInt, 0u);
				Context.DrawIndexed(part.Count, 0u, 0);
				DrawCalls++;
				DrawnTriangles += part.Count / 3;
			}
		}
		Context.VSSetShaderResource(0u, null);
		Context.OMSetBlendState(null);
	}

	private void DisposePuppets()
	{
		Puppets = Array.Empty<PuppetRenderInstance>();
		foreach (PuppetGpuModel value in _puppetModels.Values)
		{
			value.Dispose();
		}
		_puppetModels.Clear();
		PuppetGpuBytes = 0L;
		_puppetBoneView?.Dispose();
		_puppetBones?.Dispose();
		_puppetVs?.Dispose();
		_puppetPs?.Dispose();
		_puppetLayout?.Dispose();
		_puppetBlend?.Dispose();
		_puppetTransparentDepth?.Dispose();
	}

	private void CreateSurfacePipeline()
	{
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD1; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}Texture2D Surface : register(t1);\nSamplerState SurfaceSampler : register(s0);\nstruct SurfaceOutput { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 SurfacePS(SurfaceOutput v, bool front:SV_IsFrontFace):SV_TARGET {\n  // Cut-out surfaces (custom meshes with alpha cut-out; every other surface is opaque).\n  float4 texel=Surface.Sample(SurfaceSampler, v.uv);\n  clip(texel.a-.5);\n  float3 albedo=texel.rgb;\n  if(v.color.w>1.5) albedo=lerp(albedo, v.color.rgb, .55);\n  return Shade(albedo, v.normal, v.world, front);\n}SurfaceOutput VS(Input v) { SurfaceOutput o; float4 world=mul(float4(v.position,1),Model); o.position=mul(world,VP); o.normal=mul(float4(v.normal,0),Normal).xyz; o.color=float4(Color.rgb,1); o.world=world.xyz; o.uv=v.uv; return o; }", "VS", "NCWE.Surface", "vs_5_0");
		ReadOnlyMemory<byte> readOnlyMemory2 = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; float2 uv:TEXCOORD1; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}Texture2D Surface : register(t1);\nSamplerState SurfaceSampler : register(s0);\nstruct SurfaceOutput { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 SurfacePS(SurfaceOutput v, bool front:SV_IsFrontFace):SV_TARGET {\n  // Cut-out surfaces (custom meshes with alpha cut-out; every other surface is opaque).\n  float4 texel=Surface.Sample(SurfaceSampler, v.uv);\n  clip(texel.a-.5);\n  float3 albedo=texel.rgb;\n  if(v.color.w>1.5) albedo=lerp(albedo, v.color.rgb, .55);\n  return Shade(albedo, v.normal, v.world, front);\n}SurfaceOutput VS(Input v) {\n  Instance i = Instances[v.slot];\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  SurfaceOutput o; o.position=mul(float4(world,1),VP); o.world=world;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  o.color = float4(i.color.rgb, i.color.w); o.uv = v.uv;\n  return o;\n}", "VS", "NCWE.SurfaceInstanced", "vs_5_0");
		ReadOnlyMemory<byte> readOnlyMemory3 = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 Model; row_major float4x4 VP; row_major float4x4 Normal; float4 Color; };\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD1; };cbuffer Lighting : register(b1) { row_major float4x4 InverseVP; float4 EyeFog; float4 Sun; float4 Horizon; float4 Zenith; float4 Ground; float4 LightInfo; };\nstruct PreviewLight { float3 position; float radius; float3 color; float spot; float3 direction; float cosOuter; float cosInner; float3 pad; };\nStructuredBuffer<PreviewLight> PreviewLights : register(t3);float ClipGone(float reach) { return LightInfo.z > 0 ? smoothstep(LightInfo.z*.6, LightInfo.z*.93, reach) : 0; }\nvoid ClipFar(float3 worldPosition) {\n  if (LightInfo.z <= 0) return;\n  float3 away = worldPosition - EyeFog.xyz; float reach = length(away);\n  float gone = smoothstep(LightInfo.z*.88, LightInfo.z, reach);\n  if (gone <= 0) return;\n  int3 q = (int3)floor(away/max(reach,1e-3)*900);\n  uint h = (uint)q.x*73856093u ^ (uint)q.y*19349663u ^ (uint)q.z*83492791u;\n  h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;\n  clip((h & 0xFFFFu)/65536.0 - gone);\n}// Night preview: faint ambient plus the nearest placed and game lights (windowed inverse\n// square falloff within the radius, spot cones); positions are camera-relative.\nfloat3 NightLight(float3 albedo, float3 n, float3 worldPosition) {\n  float3 lit=albedo*(float3(.03,.035,.05)+saturate(n.y)*float3(.012,.014,.022));\n  uint count=(uint)LightInfo.x;\n  for(uint i=0;i<count;i++) {\n    PreviewLight l=PreviewLights[i];\n    float3 L=l.position-worldPosition; float d=length(L);\n    if(d>=l.radius) continue;\n    L/=max(d,1e-3);\n    float w=saturate(1-pow(d/l.radius,4)); w*=w;\n    float cone=1;\n    if(l.spot>.5) cone=saturate((dot(-L,l.direction)-l.cosOuter)/max(l.cosInner-l.cosOuter,1e-3));\n    lit+=albedo*l.color*(w/(d*d+1))*(saturate(dot(n,L))*.85+.15)*cone;\n  }\n  // Exposure tone mapping: bright lights keep their hue instead of clipping to white.\n  return 1-exp(-lit*1.4);\n}\n// What is behind the scene in a direction: the sky as SkyShader draws it, or the clear colour without it.\nfloat3 Backdrop(float3 dir) {\n  if(EyeFog.w<=0) return float3(.047,.063,.085);\n  float up=dir.y;\n  float3 sky=up>=0 ? lerp(Horizon.rgb,Zenith.rgb,pow(saturate(up),.55)) : lerp(Horizon.rgb,Ground.rgb*1.2,saturate(-up*3));\n  float sun=pow(saturate(dot(dir,Sun.xyz)),180)*.9+pow(saturate(dot(dir,Sun.xyz)),12)*.12;\n  return sky+sun*float3(1,.92,.78);\n}\nfloat4 Shade(float3 albedo, float3 normal, float3 worldPosition, bool front) {\n  ClipFar(worldPosition);\n  float3 n=normalize(normal); if(!front) n=-n;\n  float3 view=worldPosition-EyeFog.xyz; float distance=length(view);\n  // Nearing the draw distance, the surface takes the backdrop's colour.\n  float gone=ClipGone(distance); float3 beyond=gone>0 ? Backdrop(view/max(distance,.001)) : 0;\n  if(LightInfo.y>.5) { float3 lit=NightLight(albedo,n,worldPosition); float fog=1-exp(-distance*EyeFog.w*.6); return float4(lerp(lerp(lit,Horizon.rgb,saturate(fog)),beyond,gone),1); }\n  if(EyeFog.w<=0) { float d=abs(dot(n,normalize(float3(.4,.8,.6)))); float hemi=.08*(n.y*.5+.5); return float4(lerp(albedo*(.24+d*.66+hemi),beyond,gone),1); }\n  float diffuse=saturate(dot(n,Sun.xyz))*.78+.22*saturate(dot(n,normalize(float3(-.5,.35,-.6))));\n  float3 ambient=lerp(Ground.rgb,Zenith.rgb*1.25+.15,n.y*.5+.5);\n  float3 lit=albedo*(ambient*.55+diffuse*float3(1.0,.96,.9)*.72);\n  float rim=pow(1-saturate(abs(dot(n,-view/max(distance,.001)))),3)*.08;\n  lit+=rim;\n  float fog=1-exp(-distance*EyeFog.w);\n  float3 sky=lerp(Horizon.rgb,Zenith.rgb,saturate(view.y/max(distance,.001)*2));\n  return float4(lerp(lerp(lit,sky,saturate(fog)),beyond,gone),1);\n}Texture2D Surface : register(t1);\nSamplerState SurfaceSampler : register(s0);\nstruct SurfaceOutput { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };\nfloat4 SurfacePS(SurfaceOutput v, bool front:SV_IsFrontFace):SV_TARGET {\n  // Cut-out surfaces (custom meshes with alpha cut-out; every other surface is opaque).\n  float4 texel=Surface.Sample(SurfaceSampler, v.uv);\n  clip(texel.a-.5);\n  float3 albedo=texel.rgb;\n  if(v.color.w>1.5) albedo=lerp(albedo, v.color.rgb, .55);\n  return Shade(albedo, v.normal, v.world, front);\n}SurfaceOutput VS(Input v) { SurfaceOutput o; float4 world=mul(float4(v.position,1),Model); o.position=mul(world,VP); o.normal=mul(float4(v.normal,0),Normal).xyz; o.color=float4(Color.rgb,1); o.world=world.xyz; o.uv=v.uv; return o; }", "SurfacePS", "NCWE.Surface", "ps_5_0");
		_surfaceVs = Device.CreateVertexShader(readOnlyMemory.Span);
		_surfaceInstanceVs = Device.CreateVertexShader(readOnlyMemory2.Span);
		_surfacePs = Device.CreatePixelShader(readOnlyMemory3.Span);
		_surfaceLayout = Device.CreateInputLayout(new InputElementDescription[3]
		{
			new InputElementDescription("POSITION", 0u, Format.R32G32B32_Float, 0u, 0u),
			new InputElementDescription("NORMAL", 0u, Format.R32G32B32_Float, 12u, 0u),
			new InputElementDescription("TEXCOORD", 1u, Format.R32G32_Float, 0u, 2u)
		}, readOnlyMemory.Span);
		_surfaceInstanceLayout = Device.CreateInputLayout(new InputElementDescription[4]
		{
			new InputElementDescription("POSITION", 0u, Format.R32G32B32_Float, 0u, 0u),
			new InputElementDescription("NORMAL", 0u, Format.R32G32B32_Float, 12u, 0u),
			new InputElementDescription("ISLOT", 0u, Format.R32_UInt, 0u, 1u, InputClassification.PerInstanceData, 1u),
			new InputElementDescription("TEXCOORD", 1u, Format.R32G32_Float, 0u, 2u)
		}, readOnlyMemory2.Span);
		_surfaceSampler = Device.CreateSamplerState(new SamplerDescription
		{
			Filter = Filter.Anisotropic,
			AddressU = TextureAddressMode.Wrap,
			AddressV = TextureAddressMode.Wrap,
			AddressW = TextureAddressMode.Wrap,
			MaxAnisotropy = 8u,
			ComparisonFunc = ComparisonFunction.Never,
			MinLOD = 0f,
			MaxLOD = float.MaxValue
		});
	}

	private (ID3D11Buffer? Uv, ID3D11ShaderResourceView? Surface) SurfaceBuffers(MeshAsset mesh, int partIndex)
	{
		MeshPart meshPart = mesh.Parts[partIndex];
		Vector2[] uv = meshPart.Uv;
		if (uv != null && uv.Length == meshPart.Vertices.Length)
		{
			IReadOnlyList<SurfaceTexture> partTextures = mesh.PartTextures;
			if (partTextures != null && partIndex < partTextures.Count)
			{
				SurfaceTexture surfaceTexture = partTextures[partIndex];
				if ((object)surfaceTexture != null)
				{
					return (Uv: Device.CreateBuffer(uv, BindFlags.VertexBuffer), Surface: SurfaceView(surfaceTexture));
				}
			}
		}
		return (Uv: null, Surface: null);
	}

	private ID3D11ShaderResourceView SurfaceView(SurfaceTexture texture)
	{
		lock (_surfaceViews)
		{
			if (_surfaceViews.TryGetValue(texture.Key, out ID3D11ShaderResourceView value))
			{
				return value;
			}
			ID3D11ShaderResourceView iD3D11ShaderResourceView = CreateSurface(texture);
			_surfaceViews.Add(texture.Key, iD3D11ShaderResourceView);
			return iD3D11ShaderResourceView;
		}
	}

	private ID3D11ShaderResourceView CreateSurface(SurfaceTexture texture)
	{
		List<(int, int, byte[])> list = new List<(int, int, byte[])> { (texture.Width, texture.Height, texture.Rgba) };
		while (true)
		{
			if (list[list.Count - 1].Item1 <= 1)
			{
				if (list[list.Count - 1].Item2 <= 1)
				{
					break;
				}
			}
			(int, int, byte[]) tuple = list[list.Count - 1];
			int item = tuple.Item1;
			int item2 = tuple.Item2;
			byte[] item3 = tuple.Item3;
			int num = Math.Max(1, item / 2);
			int num2 = Math.Max(1, item2 / 2);
			byte[] array = new byte[num * num2 * 4];
			for (int i = 0; i < num2; i++)
			{
				for (int j = 0; j < num; j++)
				{
					for (int k = 0; k < 4; k++)
					{
						int num3 = Math.Min(j * 2, item - 1);
						int num4 = Math.Min(j * 2 + 1, item - 1);
						int num5 = Math.Min(i * 2, item2 - 1);
						int num6 = Math.Min(i * 2 + 1, item2 - 1);
						array[(i * num + j) * 4 + k] = (byte)((item3[(num5 * item + num3) * 4 + k] + item3[(num5 * item + num4) * 4 + k] + item3[(num6 * item + num3) * 4 + k] + item3[(num6 * item + num4) * 4 + k] + 2) / 4);
					}
				}
			}
			list.Add((num, num2, array));
		}
		GCHandle[] handles = list.Select(((int Width, int Height, byte[] Data) l) => GCHandle.Alloc(l.Data, GCHandleType.Pinned)).ToArray();
		try
		{
			SubresourceData[] array2 = list.Select(((int Width, int Height, byte[] Data) l, int num8) => new SubresourceData(handles[num8].AddrOfPinnedObject(), (uint)(l.Width * 4))).ToArray();
			ID3D11Device device = Device;
			Texture2DDescription description = new Texture2DDescription
			{
				Width = (uint)texture.Width,
				Height = (uint)texture.Height,
				MipLevels = (uint)list.Count,
				ArraySize = 1u,
				Format = Format.R8G8B8A8_UNorm,
				SampleDescription = new SampleDescription(1u, 0u),
				Usage = ResourceUsage.Immutable,
				BindFlags = BindFlags.ShaderResource
			};
			using ID3D11Texture2D resource = device.CreateTexture2D(in description, array2);
			return Device.CreateShaderResourceView(resource);
		}
		finally
		{
			GCHandle[] array3 = handles;
			foreach (GCHandle gCHandle in array3)
			{
				gCHandle.Free();
			}
		}
	}

	private void UseSurface(ref bool surfaced, GpuPart? part, bool instanced)
	{
		bool flag = (object)part != null && (object)part.Surface != null && (object)part.Uv != null;
		if (flag != surfaced)
		{
			if (flag)
			{
				Context.IASetInputLayout(instanced ? _surfaceInstanceLayout : _surfaceLayout);
				Context.VSSetShader(instanced ? _surfaceInstanceVs : _surfaceVs);
				Context.PSSetShader(_surfacePs);
				Context.PSSetSampler(0u, _surfaceSampler);
			}
			else
			{
				Context.IASetInputLayout(instanced ? _instanceLayout : _layout);
				Context.VSSetShader(instanced ? _instanceVs : _vs);
				Context.PSSetShader(_ps);
				Context.PSSetShaderResource(1u, null);
			}
			surfaced = flag;
		}
		if (flag)
		{
			Context.IASetVertexBuffer(2u, part.Uv, 8u);
			Context.PSSetShaderResource(1u, part.Surface);
		}
	}

	private void DisposeSurfaces()
	{
		lock (_surfaceViews)
		{
			foreach (ID3D11ShaderResourceView value in _surfaceViews.Values)
			{
				value.Dispose();
			}
			_surfaceViews.Clear();
		}
		_surfaceVs.Dispose();
		_surfaceInstanceVs.Dispose();
		_surfacePs.Dispose();
		_surfaceLayout.Dispose();
		_surfaceInstanceLayout.Dispose();
		_surfaceSampler.Dispose();
	}

	public bool UpdateWorldMeshInPlace(ulong hash, MeshAsset asset)
	{
		if (!_worldMeshes.TryGetValue(hash, out List<GpuPart> value) || value.Count != asset.Parts.Length)
		{
			return false;
		}
		if (!_worldVertexCounts.TryGetValue(hash, out int[] value2) || value2.Length != asset.Parts.Length)
		{
			return false;
		}
		for (int i = 0; i < value2.Length; i++)
		{
			if (value2[i] != asset.Parts[i].Vertices.Length || value[i].LodMask != asset.Parts[i].LodMask)
			{
				return false;
			}
		}
		GpuPart[] array = new GpuPart[value.Count];
		try
		{
			for (int j = 0; j < value.Count; j++)
			{
				ID3D11Buffer iD3D11Buffer = Device.CreateBuffer(asset.Parts[j].Vertices, BindFlags.VertexBuffer);
				ID3D11Buffer indices;
				try
				{
					indices = Device.CreateBuffer(asset.Parts[j].Indices, BindFlags.IndexBuffer);
				}
				catch
				{
					iD3D11Buffer.Dispose();
					throw;
				}
				array[j] = value[j] with
				{
					Vertices = iD3D11Buffer,
					Indices = indices,
					Count = (uint)asset.Parts[j].Indices.Length
				};
			}
		}
		catch
		{
			GpuPart[] array2 = array;
			foreach (GpuPart obj3 in array2)
			{
				obj3?.Vertices.Dispose();
				obj3?.Indices.Dispose();
			}
			throw;
		}
		for (int l = 0; l < value.Count; l++)
		{
			value[l].Vertices.Dispose();
			value[l].Indices.Dispose();
			value[l] = array[l];
		}
		foreach (IGrouping<uint, GpuPart> item in from p in value
			group p by p.LodMask)
		{
			_lodParts[(hash, item.Key)] = item.ToArray();
		}
		_worldIdentities[hash] = (asset.SourceHash, _worldIdentities.TryGetValue(hash, out (string, long) value3) ? value3.Item2 : asset.CpuBytes);
		_worldBounds[hash] = asset.Bounds;
		_worldVersion++;
		_cullValid = false;
		return true;
	}

	public void ReloadTexture(ulong hash, bool mask)
	{
		(ulong hash, bool mask) key = (hash: hash, mask: mask);
		IMaterialSource source = MaterialSource;
		if (source == null || !_textures.TryGetValue(key, out TextureEntry value) || (object)value.View == null)
		{
			return;
		}
		if (_reloading.ContainsKey(key))
		{
			_reloading[key] = true;
			return;
		}
		_reloading[key] = false;
		int limit = TextureLimit;
		CancellationToken token = _materialCancel.Token;
		Task.Run(async () =>
		{
			ID3D11ShaderResourceView view = null;
			long bytes = 0L;
			try
			{
				if (mask)
				{
					MaskData maskData = await source.ReadMaskAsync(hash, Math.Min(limit, 512), token).ConfigureAwait(continueOnCapturedContext: false);
					if ((object)maskData != null)
					{
						(view, bytes) = CreateMaskTexture(maskData);
					}
				}
				else
				{
					TextureData textureData = await source.ReadTextureAsync(hash, limit, token).ConfigureAwait(continueOnCapturedContext: false);
					if ((object)textureData != null)
					{
						(view, bytes) = CreateGameTexture(textureData);
					}
				}
			}
			catch (Exception)
			{
				view?.Dispose();
				view = null;
			}
			_reloadArrivals.Enqueue((key, view, bytes));
		});
	}

	public void PumpReloadedTextures()
	{
		((ulong, bool), ID3D11ShaderResourceView, long) result;
		while (_reloadArrivals.TryDequeue(out result))
		{
			bool num = _reloading.Remove(result.Item1, out var value) & value;
			ID3D11ShaderResourceView item = result.Item2;
			if ((object)item != null)
			{
				if (_textures.TryGetValue(result.Item1, out TextureEntry value2) && (object)value2.View != null)
				{
					value2.View.Dispose();
					_textureBytes += result.Item3 - value2.Bytes;
					value2.View = item;
					value2.Bytes = result.Item3;
					value2.LastUsed = _frameNumber;
					_evictionGeneration++;
				}
				else
				{
					item.Dispose();
				}
			}
			if (num)
			{
				ReloadTexture(result.Item1.Item1, result.Item1.Item2);
			}
		}
	}

	public InstanceBounds VisibleBounds(int index)
	{
		return _visible[index].Bounds;
	}

	public DrawnPlacement? VisibleAt(int index)
	{
		PreparedPlacement preparedPlacement = _visible[index];
		CameraFrame? renderedWorldCamera = RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			if (_worldIdentities.TryGetValue(preparedPlacement.Source.MeshHash, out (string, long) value))
			{
				return new DrawnPlacement(preparedPlacement.Source.Id, preparedPlacement.Source.MeshHash, value.Item1, valueOrDefault.Relative(preparedPlacement.Source.Transform), preparedPlacement.DrawLod, preparedPlacement.Bounds);
			}
		}
		return null;
	}

	public void SetWorld(IReadOnlyDictionary<ulong, MeshAsset> meshes)
	{
		if (_worldInstances == null)
		{
			SetMesh(null);
			_worldInstances = Array.Empty<PreparedPlacement>();
		}
		_worldVersion++;
		List<ulong> list = null;
		ulong key;
		foreach (KeyValuePair<ulong, (string, long)> worldIdentity in _worldIdentities)
		{
			worldIdentity.Deconstruct(out key, out var value);
			ulong num = key;
			(string, long) tuple = value;
			if (!meshes.TryGetValue(num, out MeshAsset value2) || value2.SourceHash != tuple.Item1)
			{
				(list ?? (list = new List<ulong>())).Add(num);
			}
		}
		if (list != null)
		{
			RemoveWorldMeshes(list);
		}
		foreach (KeyValuePair<ulong, MeshAsset> mesh2 in meshes)
		{
			mesh2.Deconstruct(out key, out var value3);
			ulong num2 = key;
			MeshAsset mesh = value3;
			if (!_worldIdentities.ContainsKey(num2))
			{
				AddWorldMesh(num2, mesh);
			}
		}
	}

	public void UpdateWorld(IReadOnlyDictionary<ulong, MeshAsset> meshes, IReadOnlyList<ulong> gone, IReadOnlyList<ulong> came)
	{
		if (_worldInstances == null)
		{
			SetWorld(meshes);
			return;
		}
		_worldVersion++;
		List<ulong> list = null;
		foreach (ulong item in gone)
		{
			if (_worldIdentities.TryGetValue(item, out (string, long) value) && (!meshes.TryGetValue(item, out MeshAsset value2) || value2.SourceHash != value.Item1))
			{
				(list ?? (list = new List<ulong>())).Add(item);
			}
		}
		foreach (ulong item2 in came)
		{
			if (_worldIdentities.TryGetValue(item2, out (string, long) value3) && (!meshes.TryGetValue(item2, out MeshAsset value4) || value4.SourceHash != value3.Item1))
			{
				(list ?? (list = new List<ulong>())).Add(item2);
			}
		}
		if (list != null)
		{
			RemoveWorldMeshes(list);
		}
		foreach (ulong item3 in came)
		{
			if (meshes.TryGetValue(item3, out MeshAsset value5) && !_worldIdentities.ContainsKey(item3))
			{
				AddWorldMesh(item3, value5);
			}
		}
	}

	private void RemoveWorldMeshes(List<ulong> removed)
	{
		HashSet<ulong> gone = removed.ToHashSet();
		MeshesGone += gone.Count;
		foreach (ulong item in gone)
		{
			if (_worldMeshes.Remove(item, out List<GpuPart> value))
			{
				foreach (GpuPart item2 in value)
				{
					item2.Dispose();
				}
				MeshGpuBytes -= _worldIdentities[item].Bytes;
			}
			if (_worldUploads.Remove(item, out Upload value2))
			{
				value2.Cancelled = true;
			}
			_worldIdentities.Remove(item);
			_worldBounds.Remove(item);
			_worldLods.Remove(item);
			_appearances.Remove(item);
			ForgetSurface(item);
		}
		(ulong, uint)[] array = _lodParts.Keys.Where(((ulong Hash, uint Lod) k) => gone.Contains(k.Hash)).ToArray();
		foreach ((ulong, uint) key in array)
		{
			_lodParts.Remove(key);
		}
		(ulong, uint, int, bool, bool, bool)[] array2 = _batches.Keys.Where(((ulong Hash, uint Lod, int Appearance, bool Detailed, bool Mirrored, bool Ground) k) => gone.Contains(k.Hash)).ToArray();
		foreach ((ulong, uint, int, bool, bool, bool) key2 in array2)
		{
			_batches.Remove(key2);
		}
		foreach (PreparedGroup worldGroup in _worldGroups)
		{
			if (!worldGroup.Released && ((worldGroup.Mesh != 0L) ? gone.Contains(worldGroup.Mesh) : worldGroup.Items.Any((PreparedPlacement i) => gone.Contains(i.Source.MeshHash))))
			{
				Release(worldGroup);
				PreparedSet set = worldGroup.Set;
				if (set != null)
				{
					ReleaseSet(set);
				}
			}
		}
	}

	private void AddWorldMesh(ulong hash, MeshAsset mesh)
	{
		_worldIdentities.Add(hash, (mesh.SourceHash, mesh.CpuBytes));
		_worldVertexCounts[hash] = mesh.Parts.Select((MeshPart p) => p.Vertices.Length).ToArray();
		_worldBounds.Add(hash, mesh.Bounds);
		_worldLods.Add(hash, mesh.LodMasks);
		IReadOnlyDictionary<string, Vector4[]> appearanceColors = mesh.AppearanceColors;
		if (appearanceColors != null && appearanceColors.Count > 0)
		{
			_appearances[hash] = (appearanceColors.Keys.ToArray(), appearanceColors.Values.ToArray());
		}
		Upload upload = new Upload(hash, mesh);
		_worldUploads.Add(hash, upload);
		EnsureUploader();
		_uploadRequests.Add(upload);
	}

	private void EnsureUploader()
	{
		if (_uploader == null)
		{
			_uploader = new Thread(UploadLoop)
			{
				IsBackground = true,
				Name = "NCWE mesh uploads",
				Priority = ThreadPriority.BelowNormal
			};
			_uploader.Start();
		}
	}

	private void UploadLoop()
	{
		try
		{
			foreach (Upload item in _uploadRequests.GetConsumingEnumerable())
			{
				try
				{
					MeshPart[] parts = item.Asset.Parts;
					foreach (MeshPart meshPart in parts)
					{
						if (!item.Cancelled)
						{
							ID3D11Buffer iD3D11Buffer = Device.CreateBuffer(meshPart.Vertices, BindFlags.VertexBuffer);
							try
							{
								ID3D11Buffer indices = Device.CreateBuffer(meshPart.Indices, BindFlags.IndexBuffer);
								var (uv, surface) = SurfaceBuffers(item.Asset, item.Parts.Count);
								item.Parts.Add(new GpuPart(iD3D11Buffer, indices, (uint)meshPart.Indices.Length, meshPart.LodMask, item.Parts.Count, uv, surface)
								{
									OneSided = meshPart.OneSided,
									ObjectType = item.Asset.ObjectType
								});
							}
							catch
							{
								iD3D11Buffer.Dispose();
								throw;
							}
							item.Bytes += meshPart.CpuBytes;
							continue;
						}
						break;
					}
				}
				catch (Exception error)
				{
					item.Error = error;
				}
				_uploadsDone.Enqueue(item);
			}
		}
		catch (ObjectDisposedException)
		{
		}
		catch (InvalidOperationException)
		{
		}
	}

	public void UploadWorldStep(long byteTarget = 8388608L, double milliseconds = 3.0)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		WorldUploadBytesLastFrame = 0L;
		Upload result;
		while (_uploadsDone.TryDequeue(out result))
		{
			if (result.Cancelled || result.Error != null || result.Parts.Count != result.Asset.Parts.Length || !_worldUploads.TryGetValue(result.Hash, out Upload value) || value != result)
			{
				foreach (GpuPart part in result.Parts)
				{
					part.Dispose();
				}
				if (result.Error != null && _worldUploads.TryGetValue(result.Hash, out Upload value2) && value2 == result)
				{
					_worldUploads.Remove(result.Hash);
				}
				continue;
			}
			_worldUploads.Remove(result.Hash);
			_worldMeshes.Add(result.Hash, result.Parts);
			_worldVersion++;
			foreach (IGrouping<uint, GpuPart> item in from p in result.Parts
				group p by p.LodMask)
			{
				_lodParts[(result.Hash, item.Key)] = item.ToArray();
			}
			MeshGpuBytes += result.Bytes;
			WorldUploadBytesLastFrame += result.Bytes;
			WorldUploadParts += result.Parts.Count;
			if (stopwatch.Elapsed.TotalMilliseconds >= milliseconds)
			{
				break;
			}
		}
		WorldUploadMillisecondsLastFrame = stopwatch.Elapsed.TotalMilliseconds;
	}

	public void SetWorldGroups(IReadOnlyList<RenderGroup> groups)
	{
		SetWorldSets(new _003C_003Ez__ReadOnlySingleElementList<RenderGroupSet>(new RenderGroupSet((groups as RenderGroup[]) ?? groups.ToArray())));
	}

	public void SetWorldSets(IReadOnlyList<RenderGroupSet> sets)
	{
		int num = ++_groupGeneration;
		List<PreparedSet> spareSets = _spareSets;
		spareSets.Clear();
		object obj = new object();
		List<(int, RenderGroupSet)> list = null;
		for (int i = 0; i < sets.Count; i++)
		{
			RenderGroupSet renderGroupSet = sets[i];
			if (renderGroupSet.Prepared is PreparedSet preparedSet && preparedSet.Owner == this && !preparedSet.Released)
			{
				if (preparedSet.Generation != num)
				{
					preparedSet.Generation = num;
					spareSets.Add(preparedSet);
				}
			}
			else if (renderGroupSet.Prepared != obj)
			{
				renderGroupSet.Prepared = obj;
				(list ?? (list = new List<(int, RenderGroupSet)>())).Add((spareSets.Count, renderGroupSet));
				spareSets.Add(null);
			}
		}
		if (list != null)
		{
			_freshGroups.Clear();
			PreparedGroup[][] array = new PreparedGroup[list.Count][];
			for (int j = 0; j < list.Count; j++)
			{
				RenderGroup[] groups = list[j].Item2.Groups;
				PreparedGroup[] array2 = (array[j] = new PreparedGroup[groups.Length]);
				for (int k = 0; k < groups.Length; k++)
				{
					RenderGroup renderGroup = groups[k];
					if (renderGroup.Prepared is PreparedGroup preparedGroup && preparedGroup.Owner == this && !preparedGroup.Released)
					{
						if (preparedGroup.Generation != num)
						{
							preparedGroup.Generation = num;
							array2[k] = preparedGroup;
						}
					}
					else if (renderGroup.Prepared != obj)
					{
						renderGroup.Prepared = obj;
						_freshGroups.Add(renderGroup);
					}
				}
			}
			List<RenderGroup> fresh = _freshGroups;
			PreparedGroup[] made = new PreparedGroup[fresh.Count];
			UiParallel.For(fresh.Count, (int num8) =>
			{
				made[num8] = Prepare(fresh[num8]);
			});
			PreparedGroup[] array3 = made;
			foreach (PreparedGroup preparedGroup2 in array3)
			{
				preparedGroup2.Generation = num;
				preparedGroup2.Source.Prepared = preparedGroup2;
			}
			for (int num3 = 0; num3 < list.Count; num3++)
			{
				(int, RenderGroupSet) tuple = list[num3];
				int item = tuple.Item1;
				RenderGroupSet item2 = tuple.Item2;
				RenderGroup[] groups2 = item2.Groups;
				PreparedGroup[] array4 = array[num3];
				PreparedSet preparedSet2 = new PreparedSet(this, item2)
				{
					Generation = num
				};
				List<PreparedGroup> list2 = new List<PreparedGroup>(groups2.Length);
				for (int num4 = 0; num4 < groups2.Length; num4++)
				{
					PreparedGroup preparedGroup3 = array4[num4] ?? ((groups2[num4].Prepared is PreparedGroup preparedGroup4 && preparedGroup4.Generation == num && preparedGroup4.Set == null) ? preparedGroup4 : null);
					if (preparedGroup3 != null)
					{
						preparedGroup3.Set = preparedSet2;
						list2.Add(preparedGroup3);
						preparedSet2.Instances += preparedGroup3.Items.Length;
					}
				}
				preparedSet2.Groups = list2.ToArray();
				item2.Prepared = preparedSet2;
				spareSets[item] = preparedSet2;
			}
			_freshGroups.Clear();
		}
		foreach (PreparedSet worldSet in _worldSets)
		{
			if (worldSet.Generation == num)
			{
				continue;
			}
			PreparedGroup[] array3 = worldSet.Groups;
			foreach (PreparedGroup preparedGroup5 in array3)
			{
				if (preparedGroup5.Set == worldSet && preparedGroup5.Generation != num)
				{
					Release(preparedGroup5);
				}
			}
			ReleaseSet(worldSet);
		}
		_spareSets = _worldSets;
		_spareSets.Clear();
		_worldSets = spareSets;
		List<PreparedGroup> spareGroups = _spareGroups;
		spareGroups.Clear();
		int num5 = 0;
		foreach (PreparedSet item4 in spareSets)
		{
			spareGroups.AddRange(item4.Groups);
			num5 += item4.Instances;
		}
		_spareGroups = _worldGroups;
		_spareGroups.Clear();
		_worldGroups = spareGroups;
		int num6 = 0;
		if (list != null)
		{
			foreach (var item5 in list)
			{
				int item3 = item5.Item1;
				PreparedGroup[] array3 = spareSets[item3].Groups;
				foreach (PreparedGroup preparedGroup6 in array3)
				{
					if (preparedGroup6.SlotStart < 0)
					{
						AssignSlots(preparedGroup6);
						num6 += preparedGroup6.Items.Length;
					}
				}
			}
		}
		FreshInstances += num6;
		int num7 = 0;
		foreach (var freeSlot in _freeSlots)
		{
			num7 += freeSlot.Count;
		}
		if (num7 > 65536 && num7 > _slotTop / 2)
		{
			Repack();
		}
		_cullChunks = BuildChunks(spareSets);
		_worldInstances = new InstanceCount(num5);
	}

	private void Release(PreparedGroup prepared)
	{
		FreeSlots(prepared);
		prepared.Released = true;
		if (prepared.Source.Prepared == prepared)
		{
			prepared.Source.Prepared = null;
		}
	}

	private static void ReleaseSet(PreparedSet set)
	{
		set.Released = true;
		if (set.Source.Prepared == set)
		{
			set.Source.Prepared = null;
		}
	}

	private PreparedGroup Prepare(RenderGroup group)
	{
		List<PreparedPlacement> list = new List<PreparedPlacement>(group.Items.Length);
		ulong num = ((group.Items.Length == 0) ? 0 : group.Items[0].MeshHash);
		bool flag = true;
		RenderPlacement[] items = group.Items;
		foreach (RenderPlacement renderPlacement in items)
		{
			if (_worldBounds.TryGetValue(renderPlacement.MeshHash, out var value))
			{
				Matrix4x4 transform = renderPlacement.Transform;
				transform.Translation = Vector3.Zero;
				if (Matrix4x4.Invert(transform, out var result))
				{
					list.Add(new PreparedPlacement(renderPlacement, InstanceBounds.From(value, renderPlacement.Transform), Matrix4x4.Transpose(result), AppearanceIndex(renderPlacement)));
					flag &= renderPlacement.MeshHash == num;
				}
			}
		}
		return new PreparedGroup(this, group, list.ToArray(), flag ? num : 0);
	}

	private static (int Start, int End)[] BuildChunks(List<PreparedSet> sets)
	{
		List<(int, int)> list = new List<(int, int)>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (PreparedSet set in sets)
		{
			if (set.Instances > 4096)
			{
				PreparedGroup[] groups = set.Groups;
				foreach (PreparedGroup preparedGroup in groups)
				{
					num3 += Math.Max(1, preparedGroup.Items.Length);
					num2++;
					if (num3 >= 2048)
					{
						list.Add((num, num2));
						num = num2;
						num3 = 0;
					}
				}
			}
			else
			{
				num3 += Math.Max(1, set.Instances);
				num2 += set.Groups.Length;
				if (num3 >= 2048)
				{
					list.Add((num, num2));
					num = num2;
					num3 = 0;
				}
			}
		}
		if (num < num2)
		{
			list.Add((num, num2));
		}
		return list.ToArray();
	}

	private void AssignSlots(PreparedGroup group)
	{
		int num = group.Items.Length;
		if (num == 0)
		{
			group.SlotStart = 0;
			return;
		}
		int num2 = -1;
		for (int i = 0; i < _freeSlots.Count; i++)
		{
			var (num3, num4) = _freeSlots[i];
			if (num4 >= num)
			{
				num2 = num3;
				if (num4 == num)
				{
					_freeSlots.RemoveAt(i);
				}
				else
				{
					_freeSlots[i] = (num3 + num, num4 - num);
				}
				break;
			}
		}
		if (num2 < 0)
		{
			num2 = _slotTop;
			_slotTop += num;
		}
		if (_slotTop > _slots.Length)
		{
			Array.Resize(ref _slots, Math.Max(_slotTop, Math.Max(4096, _slots.Length * 2)));
		}
		group.SlotStart = num2;
		for (int j = 0; j < num; j++)
		{
			group.Items[j].Slot = num2 + j;
			_slots[num2 + j] = InstanceRecord(group.Items[j]);
		}
		_dirtySlots.Add((num2, num));
	}

	private void FreeSlots(PreparedGroup group)
	{
		int num = group.Items.Length;
		if (group.SlotStart < 0 || num == 0)
		{
			group.SlotStart = -1;
			return;
		}
		int slotStart = group.SlotStart;
		group.SlotStart = -1;
		if (slotStart + num == _slotTop)
		{
			_slotTop = slotStart;
			TrimTop();
			return;
		}
		int num2 = 0;
		int num3 = _freeSlots.Count;
		while (num2 < num3)
		{
			int num4 = num2 + num3 >> 1;
			if (_freeSlots[num4].Start > slotStart)
			{
				num3 = num4;
			}
			else
			{
				num2 = num4 + 1;
			}
		}
		int num5 = num2;
		_freeSlots.Insert(num5, (slotStart, num));
		if (num5 + 1 < _freeSlots.Count && _freeSlots[num5].Start + _freeSlots[num5].Count == _freeSlots[num5 + 1].Start)
		{
			_freeSlots[num5] = (_freeSlots[num5].Start, _freeSlots[num5].Count + _freeSlots[num5 + 1].Count);
			_freeSlots.RemoveAt(num5 + 1);
		}
		if (num5 > 0 && _freeSlots[num5 - 1].Start + _freeSlots[num5 - 1].Count == _freeSlots[num5].Start)
		{
			_freeSlots[num5 - 1] = (_freeSlots[num5 - 1].Start, _freeSlots[num5 - 1].Count + _freeSlots[num5].Count);
			_freeSlots.RemoveAt(num5);
		}
	}

	private void TrimTop()
	{
		while (_freeSlots.Count > 0)
		{
			List<(int Start, int Count)> freeSlots = _freeSlots;
			int item = freeSlots[freeSlots.Count - 1].Start;
			List<(int Start, int Count)> freeSlots2 = _freeSlots;
			if (item + freeSlots2[freeSlots2.Count - 1].Count == _slotTop)
			{
				List<(int Start, int Count)> freeSlots3 = _freeSlots;
				_slotTop = freeSlots3[freeSlots3.Count - 1].Start;
				_freeSlots.RemoveAt(_freeSlots.Count - 1);
				continue;
			}
			break;
		}
	}

	private void Repack()
	{
		Repacks++;
		_freeSlots.Clear();
		_dirtySlots.Clear();
		_slotTop = 0;
		foreach (PreparedGroup worldGroup in _worldGroups)
		{
			worldGroup.SlotStart = -1;
		}
		foreach (PreparedGroup worldGroup2 in _worldGroups)
		{
			AssignSlots(worldGroup2);
		}
		_dirtySlots.Clear();
		_allSlotsDirty = true;
	}

	private InstanceGpu InstanceRecord(PreparedPlacement instance)
	{
		RenderPlacement source = instance.Source;
		Matrix4x4 transform = source.Transform;
		Matrix4x4 normal = instance.Normal;
		Vector4 vector;
		if (source.Selected)
		{
			vector = SelectionColor;
		}
		else
		{
			Vector4 vector2 = ((!source.Placeholder) ? (Shading switch
			{
				SceneShading.NodeType => TypeColor(source.TypeKey), 
				SceneShading.Tinted => Tint(source.MeshHash), 
				SceneShading.Material => new Vector4(0.46f, 0.45f, 0.43f, 1f), 
				_ => new Vector4(0.56f, 0.68f, 0.73f, 1f), 
			}) : new Vector4(0.7f, 0.3f, 0.45f, 2f));
			vector = vector2;
		}
		Vector4 color = vector;
		return new InstanceGpu
		{
			Row0 = new Vector4(transform.M11, transform.M12, transform.M13, source.Ground ? 1 : 0),
			Row1 = new Vector4(transform.M21, transform.M22, transform.M23, 0f),
			Row2 = new Vector4(transform.M31, transform.M32, transform.M33, 0f),
			Translation = new Vector4(transform.M41, transform.M42, transform.M43, 1f),
			N0 = new Vector4(normal.M11, normal.M12, normal.M13, 0f),
			N1 = new Vector4(normal.M21, normal.M22, normal.M23, 0f),
			N2 = new Vector4(normal.M31, normal.M32, normal.M33, 0f),
			Color = color
		};
	}

	private void RefreshInstanceColors()
	{
		if (_slotShading == Shading)
		{
			return;
		}
		_slotShading = Shading;
		foreach (PreparedGroup worldGroup in _worldGroups)
		{
			if (worldGroup.SlotStart >= 0)
			{
				PreparedPlacement[] items = worldGroup.Items;
				foreach (PreparedPlacement preparedPlacement in items)
				{
					_slots[preparedPlacement.Slot] = InstanceRecord(preparedPlacement);
				}
			}
		}
		_allSlotsDirty = true;
	}

	private void FlushInstanceSlots()
	{
		InstanceUploadBytes = 0L;
		if (_slotTop > _staticCapacity)
		{
			ID3D11Buffer instanceStatic = _instanceStatic;
			int num = Math.Min(_staticCapacity, _slotTop);
			_instanceStaticView?.Dispose();
			_staticCapacity = (_growOnCard ? Math.Max(Math.Max(_slots.Length, 16384), _staticCapacity + _staticCapacity / 2) : Math.Max(_slots.Length, 16384));
			_instanceStatic = Device.CreateBuffer(new BufferDescription((uint)(_staticCapacity * 128), BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 128u));
			_instanceStaticView = Device.CreateShaderResourceView(_instanceStatic, new ShaderResourceViewDescription
			{
				Format = Format.Unknown,
				ViewDimension = ShaderResourceViewDimension.Buffer,
				Buffer = new BufferShaderResourceView
				{
					FirstElement = 0u,
					NumElements = (uint)_staticCapacity
				}
			});
			if (_growOnCard && (object)instanceStatic != null && num > 0 && !_allSlotsDirty)
			{
				Context.CopySubresourceRegion(_instanceStatic, 0u, 0u, 0u, 0u, instanceStatic, 0u, new Box(0, 0, 0, num * 128, 1, 1));
			}
			else
			{
				_allSlotsDirty = true;
			}
			instanceStatic?.Dispose();
		}
		if (_allSlotsDirty)
		{
			if (_slotTop > 0)
			{
				UpdateSlots(0, _slotTop);
			}
			_allSlotsDirty = false;
			_dirtySlots.Clear();
			return;
		}
		foreach (var (num2, num3) in _dirtySlots)
		{
			if (num2 + num3 <= _slotTop)
			{
				UpdateSlots(num2, num3);
			}
		}
		_dirtySlots.Clear();
	}

	private void UpdateSlots(int start, int count)
	{
		Box value = new Box(start * 128, 0, 0, (start + count) * 128, 1, 1);
		Context.UpdateSubresource(_slots.AsSpan(start, count), _instanceStatic, 0u, 0u, 0u, value);
		InstanceUploads++;
		InstanceUploadBytes += (long)count * 128L;
	}

	public void SetWorldInstances(IReadOnlyList<RenderPlacement> instances)
	{
		SetWorldGroups((from i in instances
			group i by i.MeshHash into g
			select new RenderGroup(g.ToArray())).ToArray());
	}

	private void ClearWorld()
	{
		Context.ClearState();
		foreach (List<GpuPart> value in _worldMeshes.Values)
		{
			foreach (GpuPart item in value)
			{
				item.Dispose();
			}
		}
		foreach (Upload value2 in _worldUploads.Values)
		{
			value2.Cancelled = true;
		}
		Upload result;
		while (_uploadsDone.TryDequeue(out result))
		{
			foreach (GpuPart part in result.Parts)
			{
				part.Dispose();
			}
		}
		_worldUploads.Clear();
		_worldIdentities.Clear();
		DisposeColorBuffers();
		_worldBounds.Clear();
		_worldLods.Clear();
		_lodParts.Clear();
		_batches.Clear();
		_activeBatches.Clear();
		foreach (PreparedGroup worldGroup in _worldGroups)
		{
			worldGroup.Released = true;
			if (worldGroup.Source.Prepared == worldGroup)
			{
				worldGroup.Source.Prepared = null;
			}
		}
		foreach (PreparedSet worldSet in _worldSets)
		{
			ReleaseSet(worldSet);
		}
		_drawnPlacements.Clear();
		_lodHistogram.Clear();
		RenderedWorldCamera = null;
		_worldGroups = new List<PreparedGroup>();
		_spareGroups = new List<PreparedGroup>();
		_worldSets = new List<PreparedSet>();
		_spareSets = new List<PreparedSet>();
		_cullChunks = Array.Empty<(int, int)>();
		_chunkVisible = Array.Empty<List<VisibleEntry>>();
		_slots = Array.Empty<InstanceGpu>();
		_slotTop = 0;
		_freeSlots.Clear();
		_dirtySlots.Clear();
		_allSlotsDirty = false;
		_slotShading = (SceneShading)(-1);
		_instanceStaticView?.Dispose();
		_instanceStaticView = null;
		_instanceStatic?.Dispose();
		_instanceStatic = null;
		_staticCapacity = 0;
		_slotStream?.Dispose();
		_slotStream = null;
		_slotStreamCapacity = 0;
		int num = (InstanceUploads = 0);
		int num3 = (UnbatchedDrawCalls = num);
		int visiblePlacements = (CulledPlacements = num3);
		VisiblePlacements = visiblePlacements;
		_worldMeshes.Clear();
		_worldInstances = null;
		_worldVersion++;
		_cullValid = false;
	}

	private void DisposeUploads()
	{
		_uploadRequests.CompleteAdding();
		Upload result;
		while (_uploadsDone.TryDequeue(out result))
		{
			foreach (GpuPart part in result.Parts)
			{
				part.Dispose();
			}
		}
	}

	private void RenderWorld(CameraFrame frame)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		DrawCalls = 0;
		DrawnTriangles = 0L;
		int num = (InstanceUploads = 0);
		int num3 = (UnbatchedDrawCalls = num);
		int visiblePlacements = (CulledPlacements = num3);
		VisiblePlacements = visiblePlacements;
		RenderedWorldCamera = frame;
		_frameNumber++;
		RefreshInstanceColors();
		FlushInstanceSlots();
		Matrix4x4.Invert(frame.View, out var result);
		Vector3 translation = result.Translation;
		bool gameMaterials = GameMaterials;
		(int, bool, bool, bool, bool, float, SceneShading, float, bool) tuple = (SceneHeight, FrustumCulling, AutomaticWorldLod, ShowDistantProxies, gameMaterials, MaterialRange, Shading, DrawDistance, EditDistantProxies);
		if (_cullValid && frame == _cullFrame && _cullGeneration == _groupGeneration && _cullWorldVersion == _worldVersion)
		{
			(int, bool, bool, bool, bool, float, SceneShading, float, bool) tuple2 = tuple;
			(int, bool, bool, bool, bool, float, SceneShading, float, bool) cullOptions = _cullOptions;
			if (tuple2.Item1 == cullOptions.Item1 && tuple2.Item2 == cullOptions.Item2 && tuple2.Item3 == cullOptions.Item3 && tuple2.Item4 == cullOptions.Item4 && tuple2.Item5 == cullOptions.Item5 && tuple2.Item6 == cullOptions.Item6 && tuple2.Item7 == cullOptions.Item7 && tuple2.Item8 == cullOptions.Item8 && tuple2.Item9 == cullOptions.Item9)
			{
				CulledPlacements = _cullCulled;
				UnbatchedDrawCalls = _cullUnbatched;
				VisiblePlacements = _visible.Count;
				foreach (var (num6, distance) in _cullWanted)
				{
					if (!_surfaceEntries.ContainsKey(num6))
					{
						WantSurface(num6, distance);
					}
				}
				WorldParallelCullMilliseconds = 0.0;
				goto IL_0263;
			}
		}
		CullWorld(frame, translation, gameMaterials, stopwatch);
		goto IL_0263;
		IL_0263:
		_cullValid = true;
		_cullFrame = frame;
		_cullGeneration = _groupGeneration;
		_cullWorldVersion = _worldVersion;
		_cullOptions = tuple;
		WorldCullMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
		if (gameMaterials || Particles.Count > 0)
		{
			PumpMaterials();
		}
		if (Shading == SceneShading.Material)
		{
			UpdateMaterialFrame();
		}
		if (HardwareInstancing)
		{
			DrawBatches(frame, translation);
		}
		else
		{
			DrawWorldReference(frame);
		}
		WorldRenderCpuMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
		WorldSubmitMilliseconds = WorldRenderCpuMilliseconds - WorldCullMilliseconds;
	}

	private void CullWorld(CameraFrame frame, Vector3 eyeRelative, bool materials, Stopwatch watch)
	{
		_lodHistogram.Clear();
		_visible.Clear();
		bool flag = Shading == SceneShading.Material;
		CullContext context = new CullContext(new ViewFrustum(frame.ViewProjection), frame, eyeRelative + frame.Origin, SceneHeight, FrustumCulling, AutomaticWorldLod, ShowDistantProxies, materials ? (MaterialRange * MaterialRange) : 0f, flag ? 1 : 0, (DrawDistance > 0f) ? (DrawDistance * DrawDistance) : float.PositiveInfinity, EditDistantProxies);
		(int Start, int End)[] chunks = _cullChunks;
		List<PreparedGroup> groups = _worldGroups;
		int[] culled = new int[chunks.Length];
		if (_chunkVisible.Length != chunks.Length)
		{
			List<VisibleEntry>[] array = new List<VisibleEntry>[chunks.Length];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = ((i < _chunkVisible.Length) ? _chunkVisible[i] : new List<VisibleEntry>());
			}
			_chunkVisible = array;
		}
		List<VisibleEntry>[] lists = _chunkVisible;
		UiParallel.For(chunks.Length, (int num7) =>
		{
			culled[num7] = CullChunk(groups, chunks[num7].Start, chunks[num7].End, in context, lists[num7]);
		}, Math.Max(1, Environment.ProcessorCount / 2));
		int[] array2 = culled;
		foreach (int num2 in array2)
		{
			CulledPlacements += num2;
		}
		WorldParallelCullMilliseconds = watch.Elapsed.TotalMilliseconds;
		foreach (Batch activeBatch in _activeBatches)
		{
			activeBatch.Count = 0;
		}
		_activeBatches.Clear();
		Span<int> span = stackalloc int[32];
		List<VisibleEntry>[] array3 = lists;
		for (int num = 0; num < array3.Length; num++)
		{
			Span<VisibleEntry> span2 = CollectionsMarshal.AsSpan(array3[num]);
			for (int num3 = 0; num3 < span2.Length; num3++)
			{
				ref VisibleEntry reference = ref span2[num3];
				uint lod = reference.Lod;
				Batch value = reference.Batch;
				if (value == null)
				{
					PreparedPlacement instance = reference.Instance;
					(ulong, uint, int, bool, bool, bool) tuple = (instance.Source.MeshHash, lod, flag ? instance.Appearance : (-1), reference.Detailed, instance.Mirrored, instance.Source.Ground);
					if (!_batches.TryGetValue(tuple, out value))
					{
						Dictionary<(ulong Hash, uint Lod, int Appearance, bool Detailed, bool Mirrored, bool Ground), Batch> batches = _batches;
						(ulong, uint, int, bool, bool, bool) key = tuple;
						Batch batch = new Batch
						{
							Detailed = reference.Detailed,
							Mirrored = instance.Mirrored,
							Ground = instance.Source.Ground,
							Mesh = tuple.Item1,
							Appearance = instance.Source.Appearance
						};
						value = batch;
						batches.Add(key, batch);
						value.Colors = ((tuple.Item3 >= 0 && _appearances.TryGetValue(tuple.Item1, out (string[], Vector4[][]) value2)) ? value2.Item2[tuple.Item3] : null);
					}
					instance.Batch = value;
					instance.BatchLod = lod;
					instance.BatchMode = context.Mode | (reference.Detailed ? 2 : 0);
				}
				if (value.Count == 0)
				{
					if (value.PartsVersion != _worldVersion || !_drawFast)
					{
						value.Parts = _lodParts[(value.Mesh, lod)];
						value.PartsVersion = _worldVersion;
					}
					_activeBatches.Add(value);
					value.Distance = float.MaxValue;
				}
				value.Add(reference.Slot);
				if (reference.Detailed)
				{
					if (reference.Distance < value.Distance)
					{
						value.Distance = reference.Distance;
					}
					if (!_surfaceEntries.ContainsKey(value.Mesh))
					{
						WantSurface(value.Mesh, reference.Distance);
					}
				}
				_visible.Add(reference.Instance);
				UnbatchedDrawCalls += value.Parts.Length;
				span[BitOperations.Log2(Math.Max(1u, lod)) & 0x1F]++;
			}
		}
		VisiblePlacements = _visible.Count;
		for (int num4 = 0; num4 < span.Length; num4++)
		{
			if (span[num4] != 0)
			{
				_lodHistogram[(uint)(1 << num4)] = span[num4];
			}
		}
		_cullCulled = CulledPlacements;
		_cullUnbatched = UnbatchedDrawCalls;
		_cullWanted.Clear();
		foreach (var (item, item2) in _surfaceWanted)
		{
			_cullWanted.Add((item, item2));
		}
	}

	private static float DistanceSquared(Vector3 point, in InstanceBounds box)
	{
		return Vector3.Max(Vector3.Abs(point - box.Center) - box.Extents, Vector3.Zero).LengthSquared();
	}

	private int CullChunk(List<PreparedGroup> groups, int start, int end, in CullContext c, List<VisibleEntry> visible)
	{
		int num = 0;
		visible.Clear();
		for (int i = start; i < end; i++)
		{
			PreparedGroup preparedGroup = groups[i];
			preparedGroup.Visible = false;
			if (preparedGroup.Items.Length == 0 || preparedGroup.Released)
			{
				continue;
			}
			uint[] value = null;
			if (preparedGroup.Mesh != 0L)
			{
				if (!_worldMeshes.ContainsKey(preparedGroup.Mesh) || !_worldLods.TryGetValue(preparedGroup.Mesh, out value))
				{
					continue;
				}
				if (c.Culling && !c.Frustum.Intersects(preparedGroup.Bounds, c.Frame.Origin))
				{
					num += preparedGroup.Items.Length;
					continue;
				}
				if (DistanceSquared(c.Eye, preparedGroup.Bounds) > c.Far2)
				{
					num += preparedGroup.Items.Length;
					continue;
				}
			}
			bool visible2 = false;
			ulong num2 = preparedGroup.Mesh;
			PreparedPlacement[] items = preparedGroup.Items;
			foreach (PreparedPlacement preparedPlacement in items)
			{
				preparedPlacement.DrawLod = 0u;
				RenderPlacement source = preparedPlacement.Source;
				if (source.MeshHash != num2 || value == null)
				{
					if (!_worldMeshes.ContainsKey(source.MeshHash) || !_worldLods.TryGetValue(source.MeshHash, out value))
					{
						value = null;
						continue;
					}
					num2 = source.MeshHash;
				}
				if ((c.EditProxies && !source.Proxy) || (source.HideNear > 0f && !c.EditProxies && (!c.DistantProxies || Vector3.Max(Vector3.Abs(c.Eye - preparedPlacement.Bounds.Center) - preparedPlacement.Bounds.Extents, Vector3.Zero).LengthSquared() < source.HideNear * source.HideNear)))
				{
					continue;
				}
				if (source.HideFar > 0f && Vector3.Max(Vector3.Abs(c.Eye - preparedPlacement.Bounds.Center) - preparedPlacement.Bounds.Extents, Vector3.Zero).LengthSquared() > source.HideFar * source.HideFar)
				{
					num++;
					continue;
				}
				if (c.Culling && !c.Frustum.Intersects(preparedPlacement.Bounds, c.Frame.Origin))
				{
					num++;
					continue;
				}
				if (DistanceSquared(c.Eye, preparedPlacement.Bounds) > c.Far2)
				{
					num++;
					continue;
				}
				uint num3 = (c.AutomaticLod ? MeshLodPolicy.Choose(value, preparedPlacement.Bounds.ProjectedDiameter(c.Frame, c.Height), source.Selected, preparedPlacement.Lod) : value[0]);
				preparedPlacement.Lod = num3;
				preparedPlacement.DrawLod = num3;
				visible2 = true;
				if (c.DetailRange2 > 0f)
				{
					float num4 = Vector3.Max(Vector3.Abs(c.Eye - preparedPlacement.Bounds.Center) - preparedPlacement.Bounds.Extents, Vector3.Zero).LengthSquared();
					preparedPlacement.Detailed = num4 < c.DetailRange2 || LightGradient.IsMesh(source.MeshHash) || SkyBackdrop.IsMesh(source.MeshHash);
					preparedPlacement.Distance = MathF.Sqrt(num4);
				}
				else
				{
					preparedPlacement.Detailed = false;
				}
				int num5 = c.Mode | (preparedPlacement.Detailed ? 2 : 0);
				Batch batch = preparedPlacement.Batch;
				Batch batch2 = ((batch != null && preparedPlacement.BatchLod == num3 && preparedPlacement.BatchMode == num5) ? batch : null);
				visible.Add(new VisibleEntry(preparedPlacement, batch2, preparedPlacement.Slot, num3, preparedPlacement.Detailed, preparedPlacement.Distance));
			}
			preparedGroup.Visible = visible2;
		}
		return num;
	}

	private static Vector4 TypeColor(ulong key)
	{
		if (key >> 32 != 0L)
		{
			return new Vector4((float)((key >> 16) & 0xFF) / 255f, (float)((key >> 8) & 0xFF) / 255f, (float)(key & 0xFF) / 255f, 2f);
		}
		return new Vector4(0.6f, 0.6f, 0.6f, 2f);
	}

	private int AppearanceIndex(RenderPlacement instance)
	{
		if (!_appearances.TryGetValue(instance.MeshHash, out (string[], Vector4[][]) value))
		{
			return -1;
		}
		int num = Array.IndexOf(value.Item1, instance.Appearance ?? "default");
		if (num < 0)
		{
			int num2 = Array.IndexOf(value.Item1, "default");
			if (num2 < 0)
			{
				return 0;
			}
			return num2;
		}
		return num;
	}

	private static Vector4 Tint(ulong hash)
	{
		uint num = (uint)((int)(hash ^ (hash >> 29) ^ (hash >> 47)) * -1640531535);
		float num2 = (float)(num & 0x3FF) / 1023f * 6f;
		float num3 = 0.04f + (float)((num >> 10) & 0xFF) / 255f * 0.07f;
		float num4 = 0.66f + (float)((num >> 18) & 0xFF) / 255f * 0.14f;
		float num5 = num2 - MathF.Floor(num2);
		float num6 = num4 * (1f - num3);
		float num7 = num4 * (1f - num3 * num5);
		float num8 = num4 * (1f - num3 * (1f - num5));
		return new Vector4(((int)num2) switch
		{
			0 => new Vector3(num4, num8, num6), 
			1 => new Vector3(num7, num4, num6), 
			2 => new Vector3(num6, num4, num8), 
			3 => new Vector3(num6, num7, num4), 
			4 => new Vector3(num8, num6, num4), 
			_ => new Vector3(num4, num6, num7), 
		}, 1f);
	}

	private void DrawWorldReference(CameraFrame frame)
	{
		foreach (Batch activeBatch in _activeBatches)
		{
			for (int i = 0; i < activeBatch.Count; i++)
			{
				ref InstanceGpu reference = ref _slots[activeBatch.Slots[i]];
				Matrix4x4 model = new Matrix4x4(reference.Row0.X, reference.Row0.Y, reference.Row0.Z, 0f, reference.Row1.X, reference.Row1.Y, reference.Row1.Z, 0f, reference.Row2.X, reference.Row2.Y, reference.Row2.Z, 0f, reference.Translation.X - frame.Origin.X, reference.Translation.Y - frame.Origin.Y, reference.Translation.Z - frame.Origin.Z, 1f);
				Matrix4x4 normal = new Matrix4x4(reference.N0.X, reference.N0.Y, reference.N0.Z, 0f, reference.N1.X, reference.N1.Y, reference.N1.Z, 0f, reference.N2.X, reference.N2.Y, reference.N2.Z, 0f, 0f, 0f, 0f, 1f);
				Constants value = new Constants
				{
					Model = model,
					Normal = normal,
					Color = reference.Color,
					ViewProjection = frame.ViewProjection
				};
				Context.UpdateSubresource(in value, _constants);
				GpuPart[] parts = activeBatch.Parts;
				foreach (GpuPart gpuPart in parts)
				{
					Context.IASetVertexBuffer(0u, gpuPart.Vertices, 24u);
					Context.IASetIndexBuffer(gpuPart.Indices, Format.R32_UInt, 0u);
					Context.DrawIndexed(gpuPart.Count, 0u, 0);
					DrawCalls++;
					DrawnTriangles += gpuPart.Count / 3;
				}
			}
		}
	}

	private unsafe void DrawBatches(CameraFrame frame, Vector3 eye)
	{
		if (VisiblePlacements == 0 || (object)_instanceStaticView == null)
		{
			return;
		}
		int visiblePlacements = VisiblePlacements;
		if (visiblePlacements > _slotStreamCapacity)
		{
			_slotStream?.Dispose();
			_slotStreamCapacity = Math.Max(4096, visiblePlacements * 3 / 2);
			_slotStream = Device.CreateBuffer((uint)(_slotStreamCapacity * 4), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
		}
		MappedSubresource mappedSubresource = Context.Map(_slotStream, 0u, MapMode.WriteDiscard);
		try
		{
			int* dataPointer = (int*)mappedSubresource.DataPointer;
			int num = 0;
			foreach (Batch activeBatch in _activeBatches)
			{
				activeBatch.Start = num;
				fixed (int* slots = activeBatch.Slots)
				{
					Buffer.MemoryCopy(slots, dataPointer + num, (long)(visiblePlacements - num) * 4L, (long)activeBatch.Count * 4L);
				}
				num += activeBatch.Count;
			}
		}
		finally
		{
			Context.Unmap(_slotStream, 0u);
		}
		InstanceUploads++;
		Context.IASetInputLayout(_instanceLayout);
		Context.VSSetShader(_instanceVs);
		Context.VSSetConstantBuffer(0u, _instanceFrame);
		Context.UpdateSubresource<InstanceFrame>(new InstanceFrame
		{
			ViewProjection = frame.ViewProjection,
			Eye = new Vector4(eye, 1f / (float)Math.Max(1, SceneWidth)),
			Origin = new Vector4(frame.Origin, 1f / (float)Math.Max(1, SceneHeight))
		}, _instanceFrame);
		Context.VSSetShaderResource(0u, _instanceStaticView);
		Context.IASetVertexBuffer(1u, _slotStream, 4u);
		if ((object)_partColor == null)
		{
			_partColor = Device.CreateBuffer(16u, BindFlags.ConstantBuffer);
		}
		Context.VSSetConstantBuffer(2u, _partColor);
		Vector4 lastColor = new Vector4(-1f);
		bool flag = (_bindOnce = _drawFast);
		_boundMaterial = null;
		MaterialBindsSkipped = 0;
		ID3D11Buffer bound = _partColor;
		Context.PSSetConstantBuffer(0u, _instanceFrame);
		bool flag2 = ShowSurfaces && Shading == SceneShading.Material;
		bool gameMaterials = GameMaterials;
		ID3D11PixelShader iD3D11PixelShader = ((Shading == SceneShading.Material) ? _flatLitPs : _ps);
		Context.PSSetShader(iD3D11PixelShader);
		Context.PSSetSampler(0u, _materialSampler);
		Pipe pipe = Pipe.Flat;
		ID3D11PixelShader current2 = iD3D11PixelShader;
		_transparentDraws.Clear();
		MaterialDraws = 0;
		ID3D11RasterizerState iD3D11RasterizerState = (Wireframe ? _wireframe : _rasterizer);
		bool flag3 = GameFaces && !Wireframe;
		uint num2 = 0u;
		if (!DrawOpaqueParallel(iD3D11PixelShader, flag2, gameMaterials, flag3))
		{
			foreach (Batch activeBatch2 in _activeBatches)
			{
				uint num3 = ObjectStencil((byte)((activeBatch2.Parts.Length != 0) ? activeBatch2.Parts[0].ObjectType : 0), activeBatch2.Ground);
				if (num3 != num2)
				{
					num2 = num3;
					Context.OMSetDepthStencilState(_depthState, num2);
				}
				SurfaceEntry surfaceEntry = ((gameMaterials && activeBatch2.Detailed) ? ReadySurface(activeBatch2.Mesh) : null);
				GpuMaterial[] array = ((surfaceEntry != null) ? MaterialsFor(surfaceEntry, activeBatch2.Appearance) : null);
				GpuPart[] parts;
				if (Shading == SceneShading.Material && LightGradient.IsMesh(activeBatch2.Mesh))
				{
					parts = activeBatch2.Parts;
					foreach (GpuPart gpuPart in parts)
					{
						if (array == null || gpuPart.Index >= array.Length)
						{
							continue;
						}
						GpuMaterial gpuMaterial = array[gpuPart.Index];
						if (gpuMaterial == null)
						{
							continue;
						}
						SurfaceMaterial source = gpuMaterial.Source;
						if ((object)source != null && (object)source.Gradient != null && gpuPart.Index < surfaceEntry.Uvs.Length)
						{
							ID3D11Buffer iD3D11Buffer = surfaceEntry.Uvs[gpuPart.Index];
							if ((object)iD3D11Buffer != null)
							{
								_gradientDraws.Add((activeBatch2, gpuPart, iD3D11Buffer, gpuMaterial));
							}
						}
					}
					continue;
				}
				parts = activeBatch2.Parts;
				foreach (GpuPart gpuPart2 in parts)
				{
					if (flag3)
					{
						ID3D11RasterizerState iD3D11RasterizerState2;
						if (gpuPart2.OneSided)
						{
							iD3D11RasterizerState2 = (activeBatch2.Mirrored ? _cullMirrored : _cullBack);
						}
						else
						{
							iD3D11RasterizerState2 = _rasterizer;
						}
						if (iD3D11RasterizerState2 != iD3D11RasterizerState)
						{
							Context.RSSetState(iD3D11RasterizerState2);
							iD3D11RasterizerState = iD3D11RasterizerState2;
						}
					}
					Vector4[] colors = activeBatch2.Colors;
					Vector4 value = ((colors != null && gpuPart2.Index < colors.Length) ? colors[gpuPart2.Index] : default(Vector4));
					GpuMaterial gpuMaterial2 = ((array != null && gpuPart2.Index < array.Length) ? array[gpuPart2.Index] : null);
					ID3D11Buffer iD3D11Buffer2 = ((gpuMaterial2 != null && gpuPart2.Index < surfaceEntry.Uvs.Length) ? surfaceEntry.Uvs[gpuPart2.Index] : null);
					if (gpuMaterial2 != null && (object)iD3D11Buffer2 != null)
					{
						if (gpuMaterial2.Source.Kind == SurfaceKind.Hidden)
						{
							continue;
						}
						if (gpuMaterial2.Source.Transparent)
						{
							_transparentDraws.Add((activeBatch2, gpuPart2, iD3D11Buffer2, gpuMaterial2, value));
							continue;
						}
						if (flag)
						{
							SetPartColor(activeBatch2, gpuPart2.Index, value, ref bound);
						}
						else if (value != lastColor)
						{
							Context.UpdateSubresource(in value, _partColor);
							lastColor = value;
						}
						Use(ref pipe, ref current2, Pipe.Material, PixelShaderFor(gpuMaterial2.Source.Kind));
						BindMaterial(gpuMaterial2);
						Context.IASetVertexBuffer(2u, iD3D11Buffer2, 8u);
						MaterialDraws++;
					}
					else
					{
						if (flag)
						{
							SetPartColor(activeBatch2, gpuPart2.Index, value, ref bound);
						}
						else if (value != lastColor)
						{
							Context.UpdateSubresource(in value, _partColor);
							lastColor = value;
						}
						if (flag2 && (object)gpuPart2 != null && (object)gpuPart2.Surface != null && (object)gpuPart2.Uv != null)
						{
							Use(ref pipe, ref current2, Pipe.Baked, _surfaceLitPs);
							Context.IASetVertexBuffer(2u, gpuPart2.Uv, 8u);
							Context.PSSetShaderResource(1u, gpuPart2.Surface);
						}
						else
						{
							Use(ref pipe, ref current2, Pipe.Flat, iD3D11PixelShader);
						}
					}
					Context.IASetVertexBuffer(0u, gpuPart2.Vertices, 24u);
					Context.IASetIndexBuffer(gpuPart2.Indices, Format.R32_UInt, 0u);
					Context.DrawIndexedInstanced(gpuPart2.Count, (uint)activeBatch2.Count, 0u, 0, (uint)activeBatch2.Start);
					DrawCalls++;
					DrawnTriangles += (long)gpuPart2.Count / 3L * activeBatch2.Count;
				}
			}
		}
		if (flag3 && iD3D11RasterizerState != _rasterizer)
		{
			Context.RSSetState(_rasterizer);
		}
		if (num2 != 0)
		{
			Context.OMSetDepthStencilState(_depthState);
		}
		if (flag)
		{
			Context.VSSetConstantBuffer(2u, _partColor);
			lastColor = new Vector4(-1f);
		}
		_boundMaterial = null;
		if (gameMaterials && DrawDecals(frame, eye))
		{
			pipe = (Pipe)(-1);
			current2 = null;
			_boundMaterial = null;
		}
		DrawTransparent(ref pipe, ref current2, ref lastColor);
		_bindOnce = false;
		_boundMaterial = null;
		if (DrawLightGradients(frame))
		{
			pipe = (Pipe)(-1);
			current2 = null;
		}
		if (DrawParticles(frame, eye))
		{
			pipe = (Pipe)(-1);
			current2 = null;
			Context.VSSetConstantBuffer(0u, _instanceFrame);
			Context.PSSetConstantBuffer(0u, _instanceFrame);
		}
		Context.IASetInputLayout(_instanceLayout);
		Context.VSSetShader(_instanceVs);
		Context.PSSetShader(_ps);
		Context.PSSetShaderResource(1u, null);
		Context.VSSetShaderResource(0u, null);
	}

	private void SetPartColor(Batch batch, int part, Vector4 color, ref ID3D11Buffer? bound)
	{
		ID3D11Buffer iD3D11Buffer = null;
		Vector4[] colors = batch.Colors;
		if (colors != null && part < colors.Length)
		{
			ID3D11Buffer[] array = batch.ColorBuffers;
			if (array == null || array.Length != colors.Length)
			{
				array = (batch.ColorBuffers = new ID3D11Buffer[colors.Length]);
			}
			ID3D11Buffer[] array2 = array;
			iD3D11Buffer = array2[part] ?? (array2[part] = PartColorBuffer(color));
		}
		else
		{
			iD3D11Buffer = _defaultColor ?? (_defaultColor = PartColorBuffer(default));
		}
		if ((object)iD3D11Buffer == null)
		{
			Context.UpdateSubresource(in color, _partColor);
			if ((object)bound != _partColor)
			{
				Context.VSSetConstantBuffer(2u, _partColor);
				bound = _partColor;
			}
		}
		else if ((object)bound != iD3D11Buffer)
		{
			Context.VSSetConstantBuffer(2u, iD3D11Buffer);
			bound = iD3D11Buffer;
		}
	}

	private ID3D11Buffer? PartColorBuffer(Vector4 color)
	{
		if (_colorBuffers.TryGetValue(color, out ID3D11Buffer value))
		{
			return value;
		}
		if (_colorBuffers.Count >= 262144)
		{
			return null;
		}
		value = Device.CreateBuffer(new Vector4[1] { color }, BindFlags.ConstantBuffer);
		return _colorBuffers[color] = value;
	}

	private void DisposeColorBuffers()
	{
		foreach (ID3D11Buffer value in _colorBuffers.Values)
		{
			value.Dispose();
		}
		_colorBuffers.Clear();
		_defaultColor = null;
		foreach (Batch value2 in _batches.Values)
		{
			value2.ColorBuffers = null;
		}
	}

	private void Use(ref Pipe pipe, ref ID3D11PixelShader current, Pipe want, ID3D11PixelShader ps)
	{
		if (pipe != want)
		{
			if (want == Pipe.Flat)
			{
				Context.IASetInputLayout(_instanceLayout);
				Context.VSSetShader(_instanceVs);
			}
			else
			{
				Context.IASetInputLayout(_surfaceInstanceLayout);
				Context.VSSetShader((want == Pipe.Baked) ? _surfaceInstanceVs : _materialVs);
			}
			pipe = want;
		}
		if (current != ps)
		{
			Context.PSSetShader(ps);
			current = ps;
		}
	}

	private void DrawTransparent(ref Pipe pipe, ref ID3D11PixelShader current, ref Vector4 lastColor)
	{
		if (_transparentDraws.Count == 0)
		{
			return;
		}
		_transparentDraws.Sort(((Batch Batch, GpuPart Part, ID3D11Buffer Uv, GpuMaterial Material, Vector4 Color) a, (Batch Batch, GpuPart Part, ID3D11Buffer Uv, GpuMaterial Material, Vector4 Color) b) => b.Batch.Distance.CompareTo(a.Batch.Distance));
		Context.OMSetBlendState(_premultiplied);
		Context.OMSetDepthStencilState(_transparentDepth);
		ID3D11RasterizerState iD3D11RasterizerState = (Wireframe ? _wireframe : _rasterizer);
		bool flag = GameFaces && !Wireframe;
		foreach (var transparentDraw in _transparentDraws)
		{
			Batch item = transparentDraw.Batch;
			GpuPart item2 = transparentDraw.Part;
			ID3D11Buffer item3 = transparentDraw.Uv;
			GpuMaterial item4 = transparentDraw.Material;
			Vector4 value = transparentDraw.Color;
			bool flag2 = item4.Source.Kind == SurfaceKind.Decal;
			bool flag3 = flag && item2.OneSided;
			ID3D11RasterizerState iD3D11RasterizerState2;
			if (Wireframe)
			{
				iD3D11RasterizerState2 = _wireframe;
			}
			else if (flag2)
			{
				if (flag3)
				{
					iD3D11RasterizerState2 = (item.Mirrored ? _decalCullMirrored : _decalCullBack);
				}
				else
				{
					iD3D11RasterizerState2 = _decalRasterizer;
				}
			}
			else if (flag3)
			{
				iD3D11RasterizerState2 = (item.Mirrored ? _cullMirrored : _cullBack);
			}
			else
			{
				iD3D11RasterizerState2 = _rasterizer;
			}
			if (iD3D11RasterizerState2 != iD3D11RasterizerState)
			{
				Context.RSSetState(iD3D11RasterizerState2);
				iD3D11RasterizerState = iD3D11RasterizerState2;
			}
			if (value != lastColor)
			{
				Context.UpdateSubresource(in value, _partColor);
				lastColor = value;
			}
			Use(ref pipe, ref current, Pipe.Material, PixelShaderFor(item4.Source.Kind));
			BindMaterial(item4);
			Context.IASetVertexBuffer(2u, item3, 8u);
			Context.IASetVertexBuffer(0u, item2.Vertices, 24u);
			Context.IASetIndexBuffer(item2.Indices, Format.R32_UInt, 0u);
			Context.DrawIndexedInstanced(item2.Count, (uint)item.Count, 0u, 0, (uint)item.Start);
			DrawCalls++;
			MaterialDraws++;
			DrawnTriangles += (long)item2.Count / 3L * item.Count;
		}
		Context.OMSetBlendState(null);
		Context.OMSetDepthStencilState(_depthState);
		Context.RSSetState(Wireframe ? _wireframe : _rasterizer);
	}

	private void CreateWorldPipeline()
	{
		if (Marshal.SizeOf<InstanceGpu>() != 128)
		{
			throw new InvalidOperationException("Invalid instance layout.");
		}
		ReadOnlyMemory<byte> readOnlyMemory = Compiler.Compile("cbuffer Frame : register(b0) { row_major float4x4 VP; float4 Eye; float4 Origin; };\ncbuffer Part : register(b2) { float4 PartColor; };\nstruct Instance { float4 r0, r1, r2, t, n0, n1, n2, color; };\nStructuredBuffer<Instance> Instances : register(t0);\nstruct Input { float3 position:POSITION; float3 normal:NORMAL; uint slot:ISLOT; };\nstruct Output { float4 position:SV_POSITION; float3 normal:NORMAL; float4 color:COLOR; float3 world:TEXCOORD0; };\nOutput VS(Input v) {\n  Instance i = Instances[v.slot];\n  // Camera-relative: subtract the origin from the absolute translation first (no\n  // precision loss at city coordinates), then add the rotated/scaled vertex.\n  float3 world = v.position.x*i.r0.xyz + v.position.y*i.r1.xyz + v.position.z*i.r2.xyz + (i.t.xyz - Origin.xyz);\n  // Ground: push away along the view ray (same pixel, larger depth) so roads, decals\n  // and props lying on the coarse display terrain win the depth test, as in the game.\n  if (i.r0.w > .5) { float3 d=world-Eye.xyz; float dist=max(length(d),1e-3); world+=d/dist*(.35+dist*.004); }\n  Output o; o.position=mul(float4(world,1),VP); o.world=world;\n  o.normal = v.normal.x*i.n0.xyz + v.normal.y*i.n1.xyz + v.normal.z*i.n2.xyz;\n  // w=2: absolute (selection, placeholders); otherwise a known part color (linear) replaces the tint.\n  o.color = i.color.w > 1.5 ? float4(i.color.rgb,1) : PartColor.w > 0 ? float4(pow(saturate(PartColor.rgb), 1/2.2), 1) : float4(i.color.rgb,1);\n  return o;\n}", "VS", "NCWE.InstancedClay", "vs_5_0");
		_instanceVs = Device.CreateVertexShader(readOnlyMemory.Span);
		_instanceLayout = Device.CreateInputLayout(new InputElementDescription[3]
		{
			new InputElementDescription("POSITION", 0u, Format.R32G32B32_Float, 0u, 0u),
			new InputElementDescription("NORMAL", 0u, Format.R32G32B32_Float, 12u, 0u),
			new InputElementDescription("ISLOT", 0u, Format.R32_UInt, 0u, 1u, InputClassification.PerInstanceData, 1u)
		}, readOnlyMemory.Span);
		_instanceFrame = Device.CreateBuffer((uint)Marshal.SizeOf<InstanceFrame>(), BindFlags.ConstantBuffer);
	}
}
