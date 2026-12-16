using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Formats;
using NCWE.Render;
using SharpGen.Runtime;
using Vortice.DXGI;
using Windows.Foundation;

namespace NCWE.Studio.Viewport;

internal sealed class EffectPreview : IDisposable
{
	private readonly SwapChainPanel _panel;

	private readonly D3DRenderer _renderer;

	private readonly GameArchiveIndex _index;

	private readonly SceneCamera _camera = new SceneCamera
	{
		Pitch = 0.12f,
		Yaw = 0.6f
	};

	private readonly Dictionary<(FxEmitterInstance Emitter, int Mesh), ParticleBatch> _cache = new Dictionary<(FxEmitterInstance, int), ParticleBatch>();

	private readonly List<ParticleBatch> _batches = new List<ParticleBatch>();

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private FxPlayback? _playback;

	private CancellationTokenSource? _loading;

	private bool _dragging;

	private Point _last;

	private double _lastTime;

	public bool Active { get; set; }

	public bool Paused { get; set; }

	public float Spin { get; set; } = 0.15f;

	public float Closeness { get; set; } = 1f;

	public string Path { get; private set; } = "";

	public string Info { get; private set; } = "";

	public int Particles { get; private set; }

	public bool Failed { get; private set; }

	public (int Shown, int Total) Emitters { get; private set; }

	public Action<string>? Sound { get; set; }

	public FxEffect? Effect { get; private set; }

	public FxSystem? SystemShown { get; private set; }

	public event Action? InfoChanged;

	public event Action? Presented;

	public EffectPreview(SwapChainPanel panel, GameArchiveIndex index)
	{
		EffectPreview effectPreview = this;
		_panel = panel;
		_index = index;
		_renderer = D3DRenderer.ForComposition(Math.Max(1, (int)panel.ActualWidth), Math.Max(1, (int)panel.ActualHeight));
		_renderer.MaterialSource = new ArchiveMaterialSource(index);
		_renderer.ParticleMeshSource = async (ulong hash) => ((object)index.Find(hash) != null) ? (await index.ReadMeshConcurrentAsync(hash, default, 67108864L, 268435456L)) : null;
		SwapChainPanels.Set(_panel, _renderer.SwapChain.NativePointer);
		_panel.PointerPressed += (object _, PointerRoutedEventArgs e) =>
		{
			effectPreview._dragging = effectPreview._panel.CapturePointer(e.Pointer);
			effectPreview._last = e.GetCurrentPoint(effectPreview._panel).Position;
		};
		_panel.PointerMoved += (object _, PointerRoutedEventArgs e) =>
		{
			if (effectPreview._dragging)
			{
				Point position = e.GetCurrentPoint(effectPreview._panel).Position;
				effectPreview._camera.Orbit((0f - (float)(position.X - effectPreview._last.X)) * 0.01f, (float)(position.Y - effectPreview._last.Y) * 0.01f);
				effectPreview._last = position;
			}
		};
		_panel.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			effectPreview._dragging = false;
			effectPreview._panel.ReleasePointerCapture(e.Pointer);
		};
		_panel.PointerWheelChanged += (object _, PointerRoutedEventArgs e) =>
		{
			effectPreview._camera.Zoom((float)e.GetCurrentPoint(effectPreview._panel).Properties.MouseWheelDelta / 120f);
		};
		CompositionTarget.Rendering += OnRendering;
	}

	public async void Show(string path)
	{
		_loading?.Cancel();
		CancellationTokenSource cancel = (_loading = new CancellationTokenSource());
		Path = path;
		_playback = null;
		Effect = null;
		SystemShown = null;
		Emitters = default;
		_cache.Clear();
		_batches.Clear();
		_renderer.Particles = Array.Empty<ParticleBatch>();
		Info = Loc.F("Loading {0}…", System.IO.Path.GetFileName(path));
		InfoChanged?.Invoke();
		try
		{
			GameArchiveIndex index = _index;
			var (fxEffect, fxSystem, tuple2) = await Task.Run(() =>
			{
				FxEffect fxEffect2 = null;
				FxSystem fxSystem2 = null;
				if (path.EndsWith(".effect", StringComparison.OrdinalIgnoreCase))
				{
					fxEffect2 = index.ReadEffect(path);
					if (fxEffect2 != null)
					{
						FxEffectParticles[] particles = fxEffect2.Particles;
						foreach (FxEffectParticles fxEffectParticles in particles)
						{
							index.ReadParticleSystem(fxEffectParticles.System);
						}
					}
				}
				else
				{
					fxSystem2 = index.ReadParticleSystem(path);
				}
				FxPlayback fxPlayback = ((fxEffect2 != null) ? new FxPlayback(fxEffect2, (string p) => index.ReadParticleSystem(p), 7u)
				{
					Replay = false
				} : ((fxSystem2 != null) ? new FxPlayback(fxSystem2, 7u)
				{
					Replay = false
				} : null));
				return ((FxEffect e, FxSystem s, (Vector3 Min, Vector3 Max)))(e: fxEffect2, s: fxSystem2, (fxPlayback == null) ? default((Vector3, Vector3)) : Reach(fxPlayback));
			}, cancel.Token);
			if (cancel.IsCancellationRequested)
			{
				return;
			}
			Effect = fxEffect;
			SystemShown = fxSystem;
			List<FxSystem> source;
			if (fxEffect != null)
			{
				source = fxEffect.Particles.Select((FxEffectParticles p) => index.ReadParticleSystem(p.System)).OfType<FxSystem>().ToList();
			}
			else
			{
				source = ((fxSystem != null) ? new List<FxSystem>(1) { fxSystem } : new List<FxSystem>());
			}
			Emitters = (Shown: source.Sum((FxSystem s) => s.Emitters.Count((FxEmitter e) => e.Drawable)), Total: source.Sum((FxSystem s) => s.Emitters.Length));
			if (fxEffect == null && fxSystem == null)
			{
				Info = Loc.T("No preview: it could not be read.");
				InfoChanged?.Invoke();
				return;
			}
			_playback = ((fxEffect != null) ? new FxPlayback(fxEffect, (string p) => index.ReadParticleSystem(p), 3u) : new FxPlayback(fxSystem, 3u));
			var (min, max) = tuple2;
			if (max.X < min.X)
			{
				min = new Vector3(-1f, 0f, -1f);
				max = new Vector3(1f, 2f, 1f);
			}
			_camera.Frame(new Bounds3(min, max));
			_camera.Distance = Math.Clamp((max.X - min.X) * 1.9f / Math.Max(0.25f, Closeness), 0.6f, 400f);
			Info = Describe(fxEffect, fxSystem, index);
			InfoChanged?.Invoke();
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2) when (!(ex2 is OutOfMemoryException))
		{
			Info = Loc.F("No preview: {0}", ex2.Message);
			InfoChanged?.Invoke();
		}
	}

	private static (Vector3 Min, Vector3 Max) Reach(FxPlayback playback)
	{
		List<(Vector3, float, float)> list = new List<(Vector3, float, float)>();
		Vector3 camera = new Vector3(0f, -30f, 2f);
		for (int i = 0; i < 150; i++)
		{
			playback.Step(1f / 30f, Matrix4x4.Identity, camera);
			if (i % 3 != 0)
			{
				continue;
			}
			foreach (FxSystemInstance system in playback.Systems)
			{
				FxEmitterInstance[] emitters = system.Emitters;
				foreach (FxEmitterInstance fxEmitterInstance in emitters)
				{
					if (!fxEmitterInstance.Emitter.Drawable)
					{
						continue;
					}
					for (int k = 0; k < fxEmitterInstance.Count; k++)
					{
						ref FxParticle reference = ref fxEmitterInstance.Particles[k];
						Vector3 item = Coordinates.GameToView(fxEmitterInstance.WorldPosition(in reference, Matrix4x4.Identity));
						float num = MathF.Min(MathF.Max(MathF.Abs(reference.Size.X), MathF.Abs(reference.Size.Y)), 40f);
						if (float.IsFinite(item.X + item.Y + item.Z) && !(item.Length() > 500f) && !(num <= 0f))
						{
							list.Add((item, num * num * Math.Clamp(reference.Alpha, 0.05f, 1f), num));
						}
					}
				}
			}
		}
		if (list.Count == 0)
		{
			return (Min: new Vector3(float.MaxValue), Max: new Vector3(float.MinValue));
		}
		float num2 = list.Sum(((Vector3 At, float Weight, float Size) x) => x.Weight);
		Vector3 zero = Vector3.Zero;
		float num3 = 0f;
		foreach (var (vector, num4, num5) in list)
		{
			zero += vector * (num4 / num2);
			num3 += num5 * (num4 / num2);
		}
		float num6 = 0f;
		foreach (var item4 in list)
		{
			Vector3 item2 = item4.Item1;
			float item3 = item4.Item2;
			num6 += Vector3.DistanceSquared(item2, zero) * (item3 / num2);
		}
		float value = MathF.Max(MathF.Sqrt(num6) * 1.6f + num3, 0.25f);
		return (Min: zero - new Vector3(value), Max: zero + new Vector3(value));
	}

	private static string Describe(FxEffect? effect, FxSystem? system, GameArchiveIndex index)
	{
		if (system != null)
		{
			return Loc.F("Particle system · {0}{1}", FxBatches.Coverage(system), system.OneShot ? Loc.T(" · plays once (shown again and again)") : Loc.T(" · loops"));
		}
		List<FxSystem> source = effect.Particles.Select((FxEffectParticles p) => index.ReadParticleSystem(p.System)).OfType<FxSystem>().ToList();
		int num = source.Sum((FxSystem s) => s.Emitters.Length);
		int num2 = source.Sum((FxSystem s) => s.Emitters.Count((FxEmitter e) => e.Drawable));
		return Loc.F("Effect · {0:0.#} s{1} · {2} particle systems, {3} of {4} emitters shown{5}{6}{7}", effect.Length, effect.Loop.HasValue ? Loc.T(", loops") : "", effect.Particles.Length, num2, num, (effect.Sounds.Length != 0) ? Loc.F(" · sounds: {0}", string.Join(", ", effect.Sounds.Select((FxEffectSound s) => s.Event).Distinct().Take(4))) : "", (effect.Lights.Length != 0) ? Loc.F(" · {0} lights", effect.Lights.Length) : "", (effect.Skipped.Length != 0) ? Loc.F(" · not shown: {0}", string.Join(", ", effect.Skipped)) : "");
	}

	public void Restart()
	{
		_playback?.Restart();
		_cache.Clear();
	}

	public void Clear()
	{
		_loading?.Cancel();
		_playback = null;
		Effect = null;
		SystemShown = null;
		Emitters = default;
		Path = "";
		_cache.Clear();
		_batches.Clear();
		_renderer.Particles = Array.Empty<ParticleBatch>();
		Info = "";
		InfoChanged?.Invoke();
	}

	private void OnRendering(object? sender, object e)
	{
		try
		{
			Frame();
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			Fail(ex);
		}
	}

	private void Frame()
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
			if (!_dragging && !Paused)
			{
				_camera.Orbit(num * Spin, 0f);
			}
			_batches.Clear();
			int particles = 0;
			FxPlayback playback = _playback;
			if (playback != null)
			{
				if (!Paused)
				{
					playback.Step(num, Matrix4x4.Identity, Coordinates.ViewToGame(_camera.Eye), Sound);
				}
				FxBatches.Collect(playback, _cache, Matrix4x4.Identity, _batches, ref particles, 40000);
			}
			Particles = particles;
			_renderer.Particles = _batches;
			_renderer.ResizeScene(num2, num3);
			_renderer.RenderScene(_camera, 1u, Array.Empty<bool>());
			_renderer.PresentSceneAsBackground();
			_renderer.Present();
			Presented?.Invoke();
		}
		catch (SharpGenException) when (_renderer.RemovedReason() == null)
		{
		}
	}

	private void Fail(Exception ex)
	{
		if (Failed)
		{
			return;
		}
		Failed = true;
		Active = false;
		CompositionTarget.Rendering -= OnRendering;
		SwapChainPanels.Detach(_panel);
		App.TraceLine("Effect preview stopped: " + (_renderer.RemovedReason() ?? (ex.GetType().Name + ": " + ex.Message)));
		App.WriteCrash(ex);
		Info = Loc.T("No preview: the 3D preview stopped (see exceptions.log).");
		try
		{
			InfoChanged?.Invoke();
		}
		catch (Exception ex2) when (!(ex2 is OutOfMemoryException))
		{
			App.WriteCrash(ex2);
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
			path = Path,
			particles = Particles,
			info = Info,
			failed = Failed,
			renderer = _renderer.ParticleDiagnostic()
		};
	}

	public void Dispose()
	{
		CompositionTarget.Rendering -= OnRendering;
		_loading?.Cancel();
		SwapChainPanels.Detach(_panel);
		_renderer.Dispose();
	}
}
