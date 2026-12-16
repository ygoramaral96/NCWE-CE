using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Render;
using SharpGen.Runtime;
using Vortice.DXGI;
using Windows.Foundation;

namespace NCWE.Studio.Viewport;

internal sealed class AssetPreview : IDisposable
{
	private readonly SwapChainPanel _panel;

	private readonly D3DRenderer _renderer;

	private readonly SceneCamera _camera = new SceneCamera
	{
		Pitch = 0.35f
	};

	private MeshAsset? _mesh;

	private CancellationTokenSource? _loading;

	private bool _dragging;

	private Point _last;

	private double _lastTime;

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private float _nextPitch = 0.35f;

	private bool _announce;

	public bool Active { get; set; }

	public bool Surfaces { get; set; }

	public string Info { get; private set; } = "";

	public bool Failed { get; private set; }

	public MeshAsset? Mesh => _mesh;

	public float Spin { get; set; } = 0.35f;

	public event Action? InfoChanged;

	public event Action? Presented;

	public AssetPreview(SwapChainPanel panel)
	{
		_panel = panel;
		_renderer = D3DRenderer.ForComposition(Math.Max(1, (int)panel.ActualWidth), Math.Max(1, (int)panel.ActualHeight));
		Attach();
		_panel.PointerPressed += (object _, PointerRoutedEventArgs e) =>
		{
			_dragging = _panel.CapturePointer(e.Pointer);
			_last = e.GetCurrentPoint(_panel).Position;
		};
		_panel.PointerMoved += (object _, PointerRoutedEventArgs e) =>
		{
			if (_dragging)
			{
				Point position = e.GetCurrentPoint(_panel).Position;
				_camera.Orbit((0f - (float)(position.X - _last.X)) * 0.01f, (float)(position.Y - _last.Y) * 0.01f);
				_last = position;
			}
		};
		_panel.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			_dragging = false;
			_panel.ReleasePointerCapture(e.Pointer);
		};
		_panel.PointerWheelChanged += (object _, PointerRoutedEventArgs e) =>
		{
			_camera.Zoom((float)e.GetCurrentPoint(_panel).Properties.MouseWheelDelta / 120f);
		};
		CompositionTarget.Rendering += OnRendering;
	}

	private void Attach()
	{
		SwapChainPanels.Set(_panel, _renderer.SwapChain.NativePointer);
	}

	public async void Show(GameArchiveIndex index, ArchiveResource resource)
	{
		_loading?.Cancel();
		CancellationTokenSource cancel = (_loading = new CancellationTokenSource());
		Info = Loc.F("Loading {0}…", Path.GetFileName(resource.Path));
		InfoChanged?.Invoke();
		try
		{
			MeshAsset meshAsset = ((!Surfaces || RoadBending.AxisOf(resource.Path) != RoadBending.Axis.Y) ? (await index.ReadMeshConcurrentAsync(resource.Hash, cancel.Token, 100663296L, 134217728L)) : (await index.ReadSurfacedMeshAsync(resource.Hash, 1024, cancel.Token)));
			MeshAsset meshAsset2 = meshAsset;
			if (cancel.IsCancellationRequested)
			{
				return;
			}
			_mesh = meshAsset2;
			_renderer.SetMesh(meshAsset2);
			_camera.Frame(meshAsset2.Bounds);
			_camera.Distance = _camera.Radius * 2.1f;
			AssetPreview assetPreview = this;
			object[] array = new object[7]
			{
				meshAsset2.TriangleCount,
				meshAsset2.Parts.Length,
				string.Join(",", meshAsset2.LodMasks),
				meshAsset2.Bounds.Size.X,
				meshAsset2.Bounds.Size.Z,
				meshAsset2.Bounds.Size.Y,
				null
			};
			IReadOnlyList<SurfaceTexture> partTextures = meshAsset2.PartTextures;
			array[6] = ((partTextures != null) ? Loc.F(" · {0} textured parts", Enumerable.Count(partTextures, (SurfaceTexture s) => (object)s != null)) : "");
			assetPreview.Info = Loc.F("{0:N0} triangles · {1} submeshes · LODs {2} · {3:F1} × {4:F1} × {5:F1} m{6}", array);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex2)
		{
			_mesh = null;
			_renderer.SetMesh(null);
			Info = Loc.F("No preview: {0}", ex2.Message);
		}
		InfoChanged?.Invoke();
	}

	public async void ShowItem(GameArchiveIndex index, ArchiveResource resource, bool entity, string appearance, int surfaceSize = 1024, bool quick = true, float? yaw = null, float? pitch = null)
	{
		if (yaw.HasValue)
		{
			float valueOrDefault = yaw.GetValueOrDefault();
			_camera.Yaw = valueOrDefault;
		}
		if (pitch.HasValue)
		{
			float valueOrDefault2 = pitch.GetValueOrDefault();
			_camera.Pitch = valueOrDefault2;
		}
		_nextPitch = pitch ?? 0.35f;
		_loading?.Cancel();
		CancellationTokenSource cancel = (_loading = new CancellationTokenSource());
		Info = Loc.F("Loading {0}…", Path.GetFileNameWithoutExtension(resource.Path));
		InfoChanged?.Invoke();
		bool shown = false;
		try
		{
			MeshAsset meshAsset;
			if (quick)
			{
				meshAsset = ((!entity) ? (await index.ReadMeshConcurrentAsync(resource.Hash, cancel.Token, 100663296L, 134217728L)) : (await index.ReadEntityMeshAsync(resource.Hash, appearance, surfaced: false, 0, cancel.Token)));
				MeshAsset mesh = meshAsset;
				if (cancel.IsCancellationRequested)
				{
					return;
				}
				Present(mesh, keepCamera: false, textured: false);
				shown = true;
			}
			meshAsset = ((!entity) ? (await index.ReadSurfacedMeshAsync(resource.Hash, surfaceSize, cancel.Token)) : (await index.ReadEntityMeshAsync(resource.Hash, appearance, surfaced: true, surfaceSize, cancel.Token)));
			MeshAsset meshAsset2 = meshAsset;
			if (!cancel.IsCancellationRequested && (!shown || meshAsset2.PartTextures != null))
			{
				Present(meshAsset2, shown, meshAsset2.PartTextures != null);
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2) when (!shown && !cancel.IsCancellationRequested)
		{
			_mesh = null;
			_renderer.SetMesh(null);
			Info = Loc.F("No preview: {0}", ex2.Message);
			InfoChanged?.Invoke();
		}
		catch (Exception)
		{
		}
	}

	public void Clear()
	{
		_loading?.Cancel();
		_mesh = null;
		_renderer.SetMesh(null);
		Info = "";
		InfoChanged?.Invoke();
	}

	private void Present(MeshAsset mesh, bool keepCamera, bool textured)
	{
		_mesh = mesh;
		_renderer.SetMesh(mesh);
		if (!keepCamera)
		{
			_camera.Pitch = _nextPitch;
			_camera.Fit(mesh.Bounds, (float)Math.Max(0.2, _panel.ActualWidth / Math.Max(1.0, _panel.ActualHeight)), anyYaw: true, 1.06f);
		}
		Info = Loc.F("{0:N0} triangles · {1} parts · {2:F2} × {3:F2} × {4:F2} m{5}", mesh.TriangleCount, mesh.Parts.Length, mesh.Bounds.Size.X, mesh.Bounds.Size.Z, mesh.Bounds.Size.Y, textured ? Loc.T(" · textured") : "");
		InfoChanged?.Invoke();
		_announce = true;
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
			if (!_dragging && (object)_mesh != null)
			{
				_camera.Orbit(num * Spin, 0f);
			}
			_renderer.ResizeScene(num2, num3);
			uint lod = _mesh?.LodMasks.FirstOrDefault() ?? 1;
			_renderer.RenderScene(_camera, lod, Array.Empty<bool>());
			_renderer.PresentSceneAsBackground();
			_renderer.Present();
			if (_announce && (object)_mesh != null)
			{
				_announce = false;
				Presented?.Invoke();
			}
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
		App.TraceLine("Asset preview stopped: " + (_renderer.RemovedReason() ?? (ex.GetType().Name + ": " + ex.Message)));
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

	public void Dispose()
	{
		CompositionTarget.Rendering -= OnRendering;
		_loading?.Cancel();
		SwapChainPanels.Detach(_panel);
		_renderer.Dispose();
	}
}
