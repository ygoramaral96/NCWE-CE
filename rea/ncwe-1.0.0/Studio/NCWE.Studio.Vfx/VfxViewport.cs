using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Formats;
using NCWE.Formats.Fx;
using NCWE.Render;
using NCWE.Studio.Viewport;
using SharpGen.Runtime;
using Vortice.DXGI;
using Windows.Foundation;

namespace NCWE.Studio.Vfx;

internal sealed class VfxViewport : IDisposable
{
	public enum MotionKind
	{
		Still,
		Circle,
		Line
	}

	private sealed class LibraryTextures(IMaterialSource game, VfxLibrary library) : IMaterialSource
	{
		public Task<MeshSurface?> ReadSurfaceAsync(ulong mesh, CancellationToken cancellation)
		{
			return game.ReadSurfaceAsync(mesh, cancellation);
		}

		public Task<MaskData?> ReadMaskAsync(ulong mask, int maximumSize, CancellationToken cancellation)
		{
			return game.ReadMaskAsync(mask, maximumSize, cancellation);
		}

		public Task<DecalMaterial?> ReadDecalAsync(ulong material, CancellationToken cancellation)
		{
			return game.ReadDecalAsync(material, cancellation);
		}

		public Task<TextureData?> ReadTextureAsync(ulong texture, int maximumSize, CancellationToken cancellation)
		{
			string file = library.TextureFileByHash(texture);
			if (file == null)
			{
				return game.ReadTextureAsync(texture, maximumSize, cancellation);
			}
			return Task.Run(() =>
			{
				try
				{
					return VfxTextureFiles.Load(file, maximumSize);
				}
				catch (Exception ex) when (!(ex is OutOfMemoryException))
				{
					return (TextureData?)null;
				}
			}, cancellation);
		}
	}

	private readonly SwapChainPanel _panel;

	private readonly D3DRenderer _renderer;

	private readonly GameArchiveIndex _index;

	private readonly SceneCamera _camera = new SceneCamera
	{
		Pitch = 0.32f,
		Yaw = 0.75f,
		Distance = 6f
	};

	private readonly Dictionary<(FxEmitterInstance Emitter, int Mesh), ParticleBatch> _cache = new Dictionary<(FxEmitterInstance, int), ParticleBatch>();

	private readonly List<ParticleBatch> _batches = new List<ParticleBatch>();

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private FxPlayback? _playback;

	private FxSystem? _system;

	private FxEffect? _effect;

	private VfxAsset? _asset;

	private bool _dragging;

	private bool _panning;

	private Point _last;

	private double _lastTime;

	private double _fpsSince;

	private int _fpsFrames;

	private float _motionTime;

	private static readonly Vector4 GridMinor = new Vector4(1f, 1f, 1f, 0.05f);

	private static readonly Vector4 GridMajor = new Vector4(1f, 1f, 1f, 0.13f);

	private static readonly Vector4 Shape = new Vector4(0.35f, 0.85f, 1f, 0.55f);

	private static readonly Vector4 ShapeDim = new Vector4(0.35f, 0.85f, 1f, 0.2f);

	public bool Active { get; set; }

	public bool Playing { get; set; } = true;

	public float Speed { get; set; } = 1f;

	public bool LoopPlayback { get; set; } = true;

	public bool ShowGrid { get; set; } = true;

	public bool ShowShapes { get; set; } = true;

	public bool ShowBounds { get; set; }

	public MotionKind Motion { get; set; }

	public float MotionSpeed { get; set; } = 2f;

	public Vector3 Background { get; set; } = new Vector3(0.047f, 0.055f, 0.07f);

	public int HighlightEmitter { get; set; } = -1;

	public float Time => _playback?.Time ?? 0f;

	public int Particles { get; private set; }

	public double Fps { get; private set; }

	public (int Shown, int Total) Emitters { get; private set; }

	public bool Failed { get; private set; }

	public string Failure { get; private set; } = "";

	public float Exposure
	{
		get
		{
			return _renderer.ParticleExposure;
		}
		set
		{
			_renderer.ParticleExposure = Math.Clamp(value, 0.001f, 100f);
		}
	}

	public Action<string, Vector3>? Sound { get; set; }

	public (float Yaw, float Pitch, float Distance) View => (Yaw: _camera.Yaw * 180f / (float)Math.PI, Pitch: _camera.Pitch * 180f / (float)Math.PI, Distance: _camera.Distance);

	public event Action? Frame;

	public VfxViewport(SwapChainPanel panel, GameArchiveIndex index, VfxLibrary library)
	{
		VfxViewport vfxViewport = this;
		_panel = panel;
		_index = index;
		_renderer = D3DRenderer.ForComposition(Math.Max(1, (int)panel.ActualWidth), Math.Max(1, (int)panel.ActualHeight));
		_renderer.MaterialSource = new LibraryTextures(new ArchiveMaterialSource(index), library);
		_renderer.ParticleMeshSource = async (ulong hash) => ((object)index.Find(hash) != null) ? (await index.ReadMeshConcurrentAsync(hash, default, 67108864L, 268435456L)) : null;
		SwapChainPanels.Set(_panel, _renderer.SwapChain.NativePointer);
		_panel.PointerPressed += (object _, PointerRoutedEventArgs e) =>
		{
			PointerPoint currentPoint = e.GetCurrentPoint(vfxViewport._panel);
			vfxViewport._panning = currentPoint.Properties.IsRightButtonPressed || currentPoint.Properties.IsMiddleButtonPressed;
			vfxViewport._dragging = vfxViewport._panel.CapturePointer(e.Pointer);
			vfxViewport._last = currentPoint.Position;
			vfxViewport._panel.Focus(FocusState.Pointer);
		};
		_panel.PointerMoved += (object _, PointerRoutedEventArgs e) =>
		{
			if (vfxViewport._dragging)
			{
				Point position = e.GetCurrentPoint(vfxViewport._panel).Position;
				float num = (float)(position.X - vfxViewport._last.X);
				float num2 = (float)(position.Y - vfxViewport._last.Y);
				vfxViewport._last = position;
				if (vfxViewport._panning)
				{
					vfxViewport._camera.Pan((0f - num) * vfxViewport._camera.Distance * 0.0016f, num2 * vfxViewport._camera.Distance * 0.0016f);
				}
				else
				{
					vfxViewport._camera.Orbit((0f - num) * 0.008f, num2 * 0.008f);
				}
			}
		};
		_panel.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			vfxViewport._dragging = false;
			vfxViewport._panel.ReleasePointerCapture(e.Pointer);
		};
		_panel.PointerCaptureLost += (object _, PointerRoutedEventArgs _) =>
		{
			vfxViewport._dragging = false;
		};
		_panel.PointerWheelChanged += (object _, PointerRoutedEventArgs e) =>
		{
			vfxViewport._camera.Zoom((float)e.GetCurrentPoint(vfxViewport._panel).Properties.MouseWheelDelta / 120f);
		};
		CompositionTarget.Rendering += OnRendering;
	}

	public void Show(VfxAsset asset, bool restart = false)
	{
		float t = (restart ? 0f : Time);
		_asset = asset;
		_system = VfxCompiler.ToSystem(asset, editor: true);
		_effect = VfxCompiler.ToEffect(asset);
		Emitters = (Shown: _system.Emitters.Count((FxEmitter e) => e.Drawable), Total: _system.Emitters.Length);
		Seek(t);
	}

	public void Restart()
	{
		Seek(0f);
	}

	public void Seek(float t)
	{
		if (_system != null && _effect != null)
		{
			FxSystem system = _system;
			_playback = new FxPlayback(_effect, (string p) => (!(p == system.Path)) ? _index.ReadParticleSystem(p) : system, 7u)
			{
				Replay = false
			};
			_cache.Clear();
			_motionTime = 0f;
			t = Math.Clamp(t, 0f, 600f);
			Vector3 camera = Coordinates.ViewToGame(_camera.Eye);
			for (float num = 0f; num + 1f / 60f <= t; num += 1f / 60f)
			{
				_motionTime += 1f / 60f;
				_playback.Step(1f / 60f, EmitterFrame(), camera);
			}
		}
	}

	public void FrameEffect()
	{
		if (_system == null || _effect == null)
		{
			return;
		}
		FxSystem system = _system;
		FxPlayback fxPlayback = new FxPlayback(_effect, (string p) => (!(p == system.Path)) ? _index.ReadParticleSystem(p) : system, 7u)
		{
			Replay = false
		};
		List<(Vector3, float, float)> list = new List<(Vector3, float, float)>();
		Vector3 camera = new Vector3(0f, -8f, 2f);
		for (int num = 0; num < 90; num++)
		{
			fxPlayback.Step(1f / 30f, Matrix4x4.Identity, camera);
			if (num % 3 != 0)
			{
				continue;
			}
			foreach (FxSystemInstance system2 in fxPlayback.Systems)
			{
				FxEmitterInstance[] emitters = system2.Emitters;
				foreach (FxEmitterInstance fxEmitterInstance in emitters)
				{
					if (!fxEmitterInstance.Emitter.Drawable)
					{
						continue;
					}
					for (int num3 = 0; num3 < fxEmitterInstance.Count; num3++)
					{
						ref FxParticle reference = ref fxEmitterInstance.Particles[num3];
						Vector3 item = Coordinates.GameToView(fxEmitterInstance.WorldPosition(in reference, Matrix4x4.Identity));
						float num4 = MathF.Min(MathF.Max(MathF.Abs(reference.Size.X), MathF.Abs(reference.Size.Y)), 40f);
						if (float.IsFinite(item.X + item.Y + item.Z) && !(item.Length() > 500f) && !(num4 <= 0f))
						{
							list.Add((item, num4 * num4 * Math.Clamp(reference.Alpha, 0.05f, 1f), num4));
						}
					}
				}
			}
		}
		Vector3 vector = new Vector3(0f, 0.5f, 0f);
		float num5 = 1f;
		if (list.Count > 0)
		{
			float num6 = list.Sum(((Vector3 At, float Weight, float Size) x) => x.Weight);
			float num7 = 0f;
			vector = Vector3.Zero;
			foreach (var (vector2, num8, num9) in list)
			{
				vector += vector2 * (num8 / num6);
				num7 += num9 * (num8 / num6);
			}
			float num10 = 0f;
			foreach (var item4 in list)
			{
				Vector3 item2 = item4.Item1;
				float item3 = item4.Item2;
				num10 += Vector3.DistanceSquared(item2, vector) * (item3 / num6);
			}
			num5 = MathF.Max(MathF.Sqrt(num10) * 1.6f + num7, 0.3f);
		}
		_camera.Frame(new Bounds3(vector - new Vector3(num5), vector + new Vector3(num5)));
		_camera.Distance = Math.Clamp(num5 * 3.4f, 0.8f, 300f);
	}

	public void SetView(float yawDegrees, float pitchDegrees, float? distance = null)
	{
		_camera.Yaw = yawDegrees * (float)Math.PI / 180f;
		_camera.Pitch = Math.Clamp(pitchDegrees * (float)Math.PI / 180f, -1.5f, 1.5f);
		if (distance.HasValue)
		{
			float valueOrDefault = distance.GetValueOrDefault();
			_camera.Distance = Math.Clamp(valueOrDefault, 0.2f, 500f);
		}
	}

	private Matrix4x4 EmitterFrame()
	{
		float num = _motionTime * MotionSpeed;
		switch (Motion)
		{
		case MotionKind.Circle:
		{
			float num4 = 2.5f;
			float num5 = num / num4;
			Vector3 position = new Vector3(MathF.Cos(num5) * num4, MathF.Sin(num5) * num4, 1f);
			return Matrix4x4.CreateRotationZ(num5 + (float)Math.PI) * Matrix4x4.CreateTranslation(position);
		}
		case MotionKind.Line:
		{
			float num2 = 8f;
			float num3 = num % (2f * num2);
			num3 = ((num3 < num2) ? (num3 - num2 / 2f) : (num2 * 1.5f - num3));
			return Matrix4x4.CreateTranslation(num3, 0f, 1f);
		}
		default:
			return Matrix4x4.Identity;
		}
	}

	private void OnRendering(object? sender, object e)
	{
		try
		{
			Render();
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			Fail(ex);
		}
	}

	private void Render()
	{
		if (Failed)
		{
			return;
		}
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		float num = (float)Math.Min(0.1, totalSeconds - _lastTime);
		_lastTime = totalSeconds;
		if (!Active || _panel.ActualWidth < 2.0 || _panel.ActualHeight < 2.0)
		{
			return;
		}
		float compositionScaleX = _panel.CompositionScaleX;
		float compositionScaleY = _panel.CompositionScaleY;
		int num2 = (int)Math.Ceiling(_panel.ActualWidth * (double)compositionScaleX);
		int num3 = (int)Math.Ceiling(_panel.ActualHeight * (double)compositionScaleY);
		try
		{
			if (num2 != _renderer.Width || num3 != _renderer.Height)
			{
				_renderer.Resize(num2, num3);
				using IDXGISwapChain2 iDXGISwapChain = _renderer.SwapChain.QueryInterfaceOrNull<IDXGISwapChain2>();
				if ((object)iDXGISwapChain != null)
				{
					iDXGISwapChain.MatrixTransform = new Matrix3x2(1f / compositionScaleX, 0f, 0f, 1f / compositionScaleY, 0f, 0f);
				}
			}
			_batches.Clear();
			int particles = 0;
			Matrix4x4 toWorld = EmitterFrame();
			FxPlayback playback = _playback;
			if (playback != null)
			{
				if (Playing)
				{
					float num4 = num * Speed;
					_motionTime += num4;
					toWorld = EmitterFrame();
					Matrix4x4 toWorld2 = toWorld;
					Vector3 camera = Coordinates.ViewToGame(_camera.Eye);
					Action<string, Vector3> sound = Sound;
					playback.Step(num4, toWorld2, camera, (sound != null) ? ((Action<string>)((string name) =>
					{
						sound(name, toWorld.Translation);
					})) : null);
					if (LoopPlayback)
					{
						VfxAsset asset = _asset;
						if (asset != null && !asset.Loop && playback.Time >= asset.Length && playback.ParticleCount == 0)
						{
							Seek(0f);
						}
					}
				}
				FxBatches.Collect(playback, _cache, in toWorld, _batches, ref particles, 60000);
			}
			Particles = particles;
			_renderer.Particles = _batches;
			DrawGuides(toWorld);
			_renderer.ResizeScene(num2, num3);
			_renderer.RenderEffectScene(_camera, Background);
			_renderer.PresentSceneAsBackground();
			_renderer.Present();
			_fpsFrames++;
			if (totalSeconds - _fpsSince >= 0.5)
			{
				Fps = (double)_fpsFrames / (totalSeconds - _fpsSince);
				_fpsFrames = 0;
				_fpsSince = totalSeconds;
			}
			Frame?.Invoke();
		}
		catch (SharpGenException) when (_renderer.RemovedReason() == null)
		{
		}
	}

	private void DrawGuides(Matrix4x4 toWorld)
	{
		List<DebugLine> sceneLines = _renderer.SceneLines;
		sceneLines.Clear();
		List<DebugLine> overlayLines = _renderer.OverlayLines;
		overlayLines.Clear();
		if (ShowGrid)
		{
			for (int i = -10; i <= 10; i++)
			{
				Vector4 vector;
				if (i != 0)
				{
					vector = ((i % 5 == 0) ? (GridMajor * new Vector4(1f, 1f, 1f, 0.7f)) : GridMinor);
				}
				else
				{
					vector = GridMajor;
				}
				sceneLines.Add(new DebugLine(new Vector3(i, 0f, -10f), new Vector3(i, 0f, 10f), (i == 0) ? new Vector4(0.3f, 0.5f, 0.95f, 0.45f) : vector));
				sceneLines.Add(new DebugLine(new Vector3(-10f, 0f, i), new Vector3(10f, 0f, i), (i == 0) ? new Vector4(0.9f, 0.32f, 0.3f, 0.45f) : vector));
			}
			Vector3 vector2 = new Vector3(1.6f, 0f, 0f);
			sceneLines.Add(new DebugLine(vector2, vector2 + new Vector3(0f, 1.8f, 0f), new Vector4(1f, 1f, 1f, 0.18f)));
			Circle(sceneLines, vector2 + new Vector3(0f, 1.62f, 0f), Vector3.UnitX, Vector3.UnitY, 0.11f, new Vector4(1f, 1f, 1f, 0.18f), 16);
		}
		if (_asset == null)
		{
			return;
		}
		if (ShowShapes)
		{
			Vector3 vector3 = Coordinates.GameToView(toWorld.Translation);
			overlayLines.Add(new DebugLine(vector3, vector3 + Coordinates.GameToView(Vector3.TransformNormal(Vector3.UnitX * 0.25f, toWorld)), new Vector4(0.9f, 0.3f, 0.3f, 0.9f)));
			overlayLines.Add(new DebugLine(vector3, vector3 + Coordinates.GameToView(Vector3.TransformNormal(Vector3.UnitY * 0.25f, toWorld)), new Vector4(0.4f, 0.8f, 0.35f, 0.9f)));
			overlayLines.Add(new DebugLine(vector3, vector3 + Coordinates.GameToView(Vector3.TransformNormal(Vector3.UnitZ * 0.25f, toWorld)), new Vector4(0.3f, 0.55f, 1f, 0.9f)));
			for (int j = 0; j < _asset.Emitters.Count; j++)
			{
				VfxEmitter vfxEmitter = _asset.Emitters[j];
				if (!vfxEmitter.Enabled)
				{
					continue;
				}
				bool flag = HighlightEmitter < 0 || HighlightEmitter == j;
				foreach (VfxModule item in vfxEmitter.Modules.Where((VfxModule m) => m.Enabled))
				{
					DrawShape(flag ? overlayLines : sceneLines, item, toWorld, flag ? Shape : ShapeDim);
				}
			}
			foreach (VfxLight item2 in _asset.Lights.Where((VfxLight l) => l.Enabled))
			{
				Vector3 vector4 = Coordinates.GameToView(Vector3.Transform(new Vector3(item2.Offset[0], item2.Offset[1], item2.Offset[2]), toWorld));
				Vector4 vector5 = new Vector4(item2.Color[0], item2.Color[1], item2.Color[2], 0.5f);
				float r = item2.Radius.Magnitude(1);
				Vector3 unitX = Vector3.UnitX;
				Vector3 unitZ = Vector3.UnitZ;
				Vector4 color = vector5;
				color.W = 0.18f;
				Circle(sceneLines, vector4, unitX, unitZ, r, color, 48);
				for (int num = 0; num < 3; num++)
				{
					Vector3 vector6 = num switch
					{
						1 => Vector3.UnitY, 
						0 => Vector3.UnitX, 
						_ => Vector3.UnitZ, 
					};
					overlayLines.Add(new DebugLine(vector4 - vector6 * 0.08f, vector4 + vector6 * 0.08f, vector5));
				}
			}
		}
		if (ShowBounds)
		{
			Bounds3 bounds = VfxCompiler.Bounds(_asset);
			Box(sceneLines, Coordinates.GameToView(toWorld.Translation), new Vector3(bounds.Max.X, bounds.Max.Z, bounds.Max.Y), new Vector4(1f, 0.8f, 0.3f, 0.25f));
		}
	}

	private static void DrawShape(List<DebugLine> lines, VfxModule m, Matrix4x4 toWorld, Vector4 color)
	{
		bool flag = m.Flag("world_space");
		Matrix4x4 frame = (flag ? Matrix4x4.CreateTranslation(toWorld.Translation) : toWorld);
		Vector3 vector = P(Vector3.Zero);
		switch (m.Kind)
		{
		case FxModuleKind.SpawnSphere:
		{
			float num = m.Value("outer_radius").Magnitude(1);
			float num2 = m.Value("inner_radius").Magnitude(1);
			float[] array = ((!(num2 > 0.001f)) ? new float[1] { num } : new float[2] { num, num2 });
			foreach (float r in array)
			{
				Circle(lines, vector, D(Vector3.UnitX), D(Vector3.UnitY), r, color, 40);
				Circle(lines, vector, D(Vector3.UnitX), D(Vector3.UnitZ), r, color, 40);
				Circle(lines, vector, D(Vector3.UnitY), D(Vector3.UnitZ), r, color, 40);
			}
			break;
		}
		case FxModuleKind.SpawnCircle:
		{
			Matrix4x4 matrix4x = VfxCatalog.CircleFrame(new Vector3(m.Number("normal"), m.Number("normal", 1), m.Number("normal", 2)));
			Vector3 u = D(new Vector3(matrix4x.M11, matrix4x.M12, matrix4x.M13));
			Vector3 v = D(new Vector3(matrix4x.M21, matrix4x.M22, matrix4x.M23));
			Circle(lines, vector, u, v, m.Value("outer_radius").Magnitude(1), color, 48);
			float num5 = m.Value("inner_radius").Magnitude(1);
			if (num5 > 0.001f)
			{
				Circle(lines, vector, u, v, num5, color, 48);
			}
			break;
		}
		case FxModuleKind.SpawnBox:
		{
			VfxValue vfxValue2 = m.Value("extents");
			Vector3 value2 = new Vector3(MathF.Abs(vfxValue2.A[0]), MathF.Abs(vfxValue2.A[1]), MathF.Abs(vfxValue2.A[2]));
			if (vfxValue2.Mode != FxValue.Mode.Constant)
			{
				value2 = Vector3.Max(value2, new Vector3(MathF.Abs(vfxValue2.B[0]), MathF.Abs(vfxValue2.B[1]), MathF.Abs(vfxValue2.B[2])));
			}
			Vector3[] array2 = new Vector3[8];
			for (int j = 0; j < 8; j++)
			{
				array2[j] = P(new Vector3(((j & 1) == 0) ? (0f - value2.X) : value2.X, ((j & 2) == 0) ? (0f - value2.Y) : value2.Y, ((j & 4) == 0) ? (0f - value2.Z) : value2.Z));
			}
			(int, int)[] array3 = new (int, int)[12]
			{
				(0, 1),
				(2, 3),
				(4, 5),
				(6, 7),
				(0, 2),
				(1, 3),
				(4, 6),
				(5, 7),
				(0, 4),
				(1, 5),
				(2, 6),
				(3, 7)
			};
			for (int i = 0; i < array3.Length; i++)
			{
				var (num3, num4) = array3[i];
				lines.Add(new DebugLine(array2[num3], array2[num4], color));
			}
			break;
		}
		case FxModuleKind.Position:
		{
			VfxValue vfxValue3 = m.Value("offset");
			Vector3 b = P(new Vector3(vfxValue3.A[0], vfxValue3.A[1], vfxValue3.A[2]));
			Vector4 color3 = color;
			color3.W = color.W * 0.6f;
			lines.Add(new DebugLine(vector, b, color3));
			break;
		}
		case FxModuleKind.Velocity:
		{
			VfxValue vfxValue = m.Value("velocity");
			Vector3 value = (new Vector3(vfxValue.A[0], vfxValue.A[1], vfxValue.A[2]) + ((vfxValue.Mode == FxValue.Mode.Random) ? new Vector3(vfxValue.B[0], vfxValue.B[1], vfxValue.B[2]) : new Vector3(vfxValue.A[0], vfxValue.A[1], vfxValue.A[2]))) * 0.5f * m.Number("scale");
			if (!(value.LengthSquared() < 1E-06f))
			{
				Vector3 vector2 = D(Vector3.Normalize(value)) * MathF.Min(0.6f, 0.15f + value.Length() * 0.1f);
				Vector4 color2 = new Vector4(1f, 0.75f, 0.3f, color.W);
				lines.Add(new DebugLine(vector, vector + vector2, color2));
				Vector3 vector3 = Vector3.Normalize(Vector3.Cross(vector2, (MathF.Abs(vector2.Y) < 0.9f) ? Vector3.UnitY : Vector3.UnitX)) * vector2.Length() * 0.15f;
				lines.Add(new DebugLine(vector + vector2, vector + vector2 * 0.8f + vector3, color2));
				lines.Add(new DebugLine(vector + vector2, vector + vector2 * 0.8f - vector3, color2));
			}
			break;
		}
		}
		Vector3 D(Vector3 game)
		{
			return Coordinates.GameToView(Vector3.TransformNormal(game, frame));
		}
		Vector3 P(Vector3 game)
		{
			return Coordinates.GameToView(Vector3.Transform(game, frame));
		}
	}

	private static void Circle(List<DebugLine> lines, Vector3 centre, Vector3 u, Vector3 v, float r, Vector4 color, int segments)
	{
		if (!(r <= 0.0001f))
		{
			Vector3 a = centre + u * r;
			for (int i = 1; i <= segments; i++)
			{
				float x = (float)i * ((float)Math.PI * 2f) / (float)segments;
				Vector3 vector = centre + (u * MathF.Cos(x) + v * MathF.Sin(x)) * r;
				lines.Add(new DebugLine(a, vector, color));
				a = vector;
			}
		}
	}

	private static void Box(List<DebugLine> lines, Vector3 c, Vector3 half, Vector4 color)
	{
		Vector3[] array = new Vector3[8];
		for (int i = 0; i < 8; i++)
		{
			array[i] = c + new Vector3(((i & 1) == 0) ? (0f - half.X) : half.X, ((i & 2) == 0) ? (0f - half.Y) : half.Y, ((i & 4) == 0) ? (0f - half.Z) : half.Z);
		}
		(int, int)[] array2 = new (int, int)[12]
		{
			(0, 1),
			(2, 3),
			(4, 5),
			(6, 7),
			(0, 2),
			(1, 3),
			(4, 6),
			(5, 7),
			(0, 4),
			(1, 5),
			(2, 6),
			(3, 7)
		};
		for (int j = 0; j < array2.Length; j++)
		{
			var (num, num2) = array2[j];
			lines.Add(new DebugLine(array[num], array[num2], color));
		}
	}

	private void Fail(Exception ex)
	{
		if (!Failed)
		{
			Failed = true;
			Active = false;
			CompositionTarget.Rendering -= OnRendering;
			SwapChainPanels.Detach(_panel);
			Failure = _renderer.RemovedReason() ?? (ex.GetType().Name + ": " + ex.Message);
			App.TraceLine("VFX viewport stopped: " + Failure);
			App.WriteCrash(ex);
		}
	}

	public (byte[] Pixels, int Width, int Height)? Capture()
	{
		try
		{
			return _renderer.Capture(sceneOnly: true);
		}
		catch (Exception)
		{
			return null;
		}
	}

	public object Diagnostic()
	{
		return new
		{
			particles = Particles,
			time = Time,
			fps = Math.Round(Fps, 1),
			failed = Failed,
			failure = Failure,
			renderer = _renderer.ParticleDiagnostic()
		};
	}

	public void Dispose()
	{
		CompositionTarget.Rendering -= OnRendering;
		SwapChainPanels.Detach(_panel);
		_renderer.Dispose();
	}
}
