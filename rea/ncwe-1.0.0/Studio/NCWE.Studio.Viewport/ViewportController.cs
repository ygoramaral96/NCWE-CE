using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using ImGuiNET;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;
using NCWE.Core.Terrain;
using NCWE.Render;
using NCWE.Studio.Session;
using Vortice.DXGI;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.Foundation;
using Windows.System;

namespace NCWE.Studio.Viewport;

[WinRTRuntimeClassName("Windows.Foundation.IClosable")]
[WinRTExposedType(typeof(NCWE_Studio_AutomationWinRTTypeDetails))]
internal sealed class ViewportController : IDisposable
{
	private const float EyeHeight = 1.75f;

	private const float Gravity = 18f;

	private const float WalkSpeed = 4.2f;

	private const float JumpSpeed = 5.5f;

	private readonly SwapChainPanel _panel;

	private readonly nint _window;

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private ImGuiRenderer? _overlay;

	private double _last;

	private double _previousFrame;

	private float _scaleX = 1f;

	private float _scaleY = 1f;

	private int _pixelWidth;

	private int _pixelHeight;

	private bool _looking;

	private bool _leftDown;

	private bool _leftDragging;

	private bool _middleDown;

	private bool _gizmoDragging;

	private bool _gizmoCaptured;

	private bool _roadDragging;

	private bool _elevatorDragging;

	private bool _marquee;

	private bool _marqueeDragging;

	private NativeInput.Point _lookAnchor;

	private Vector2 _pointer;

	private Vector2 _pressPosition;

	private Vector2 _lastPointer;

	private float _verticalSpeed;

	private int _fieldOfViewWheel;

	private double _nextHover;

	private double _settleUntil;

	private bool _settleWalk;

	private readonly Queue<double> _frameTimes = new Queue<double>();

	private Matrix4x4 _pivotStart;

	private Matrix4x4? _pivotNow;

	private bool _vertexDrag;

	private Vector3? _vertexSource;

	private (Vector3 Point, bool Vertex)? _vertexTarget;

	private const int VkV = 86;

	private readonly Queue<(double Time, double Ms)> _maxFrames = new Queue<(double, double)>();

	private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue;

	private Microsoft.UI.Dispatching.DispatcherQueueTimer? _pace;

	private bool _frames;

	private bool _frameAsked;

	private static readonly Microsoft.UI.Dispatching.DispatcherQueuePriority FramePriority = ((!(Environment.GetEnvironmentVariable("NCWE_FRAME_PRIORITY") == "normal")) ? Microsoft.UI.Dispatching.DispatcherQueuePriority.Low : Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal);

	private bool _gameInFront;

	private double _gameChecked = double.NegativeInfinity;

	private int _repacksSeen;

	private long _freshSeen;

	private long _goneSeen;

	private readonly bool _restCollect = PerfSwitches.On("rest-collection");

	private int _restOldest = -1;

	private long _restAllocated;

	private double _nextRestCollection;

	private Vector3 _restEye;

	private float _restYaw;

	private float _restPitch;

	private double _restSince;

	private long _allocatedBefore;

	private long _uiAllocatedBefore;

	private Func<string>? _frameNote;

	private bool _meshGizmoDragging;

	private bool _meshCutting;

	private bool _meshMarquee;

	private Matrix4x4 _meshPivotStart;

	private bool _navZoneDragging;

	private bool _trafficDrag;

	private bool _trafficDragMoved;

	private bool _terrainStroking;

	private bool _trafficDragging;

	private bool _roadPress;

	private bool _roadPressMoved;

	private double _nextRoadPick;

	private (bool Shift, bool Control)? _simulatedKeys;

	private bool _lookPolled;

	private int _lookButton;

	private readonly object _frameGate = new object();

	private PointerEventHandler _moved;

	private int _keeperHolds;

	private Thread? _keeper;

	private volatile bool _keeperRun;

	private volatile bool _keepEligible;

	private long _frameEndedTicks = Stopwatch.GetTimestamp();

	private bool _keysMoving;

	private long _keptFrames;

	private long _keptSpells;

	private NativeInput.Point _modalCursor;

	private long _modalSelection;

	private bool _modalMesh;

	private bool _modalSnapping;

	private bool _modalSimulated;

	private Vector2 _modalPending;

	private string _modalReadout = "";

	private static readonly string[] AxisNames = new string[3] { "X", "Y", "Z" };

	private static readonly float[] AxisSides = new float[2] { -1f, 1f };

	private static readonly float[] AxisReaches = new float[5] { 4000f, 800f, 160f, 32f, 6f };

	private static readonly Vector4[] AxisColors = new Vector4[3]
	{
		new Vector4(1f, 0.36f, 0.36f, 1f),
		new Vector4(0.5f, 0.92f, 0.42f, 1f),
		new Vector4(0.42f, 0.64f, 1f, 1f)
	};

	public D3DRenderer Renderer { get; }

	public StudioSession Session { get; }

	public AiPresence Ai { get; } = new AiPresence();

	public CollabPresence Collab { get; } = new CollabPresence();

	public EditorTool Tool { get; set; }

	public NavigationMode Navigation { get; set; }

	public float FlySpeed { get; set; }

	public bool Snap { get; set; }

	public bool SnapObjects { get; set; } = true;

	public bool VertexSnapHeld
	{
		get
		{
			if (NativeInput.IsVirtualKeyDown(86))
			{
				return KeysActive;
			}
			return false;
		}
	}

	public bool LocalSpace { get; set; } = true;

	public float TranslateSnap { get; set; } = 0.5f;

	public float RotateSnap { get; set; } = 15f;

	public bool KeyboardEnabled { get; set; } = true;

	public Func<Vector3, bool>? PlaceRequested { get; set; }

	public double FramesPerSecond { get; private set; }

	public double FrameMilliseconds { get; private set; }

	public double MaxFrameMilliseconds
	{
		get
		{
			if (_maxFrames.Count != 0)
			{
				return _maxFrames.Max(((double Time, double Ms) f) => f.Ms);
			}
			return 0.0;
		}
	}

	public double NavigateMilliseconds { get; private set; }

	public double TickMilliseconds { get; private set; }

	public double UploadMilliseconds { get; private set; }

	public double SceneMilliseconds { get; private set; }

	public double OverlayMilliseconds { get; private set; }

	public double PresentMilliseconds { get; private set; }

	public bool PointerOverViewport { get; private set; }

	public Vector2 PointerPixels => _pointer;

	public Vector2 ViewportPixels => new Vector2(Math.Max(1, _pixelWidth), Math.Max(1, _pixelHeight));

	public bool IsLooking
	{
		get
		{
			if (!_looking)
			{
				return _leftDragging;
			}
			return true;
		}
	}

	public RouteProfiler? Route { get; set; }

	public bool Suspended { get; set; }

	public bool MeshGizmoActive { get; private set; }

	public string? DeviceLost { get; private set; }

	public bool GizmoActive { get; private set; }

	public bool RoadGizmoActive { get; private set; }

	public bool TrafficGizmoActive { get; private set; }

	public bool ElevatorGizmoActive { get; private set; }

	public bool NavZoneGizmoActive { get; private set; }

	public int OverlayVertices { get; private set; }

	public bool GizmoHot
	{
		get
		{
			EditorTool tool = Tool;
			bool flag = (uint)(tool - 1) <= 2u;
			if (flag || (Tool == EditorTool.Road && RoadGizmoActive) || (Tool == EditorTool.Traffic && TrafficGizmoActive) || (Tool == EditorTool.Element && GizmoActive) || ElevatorGizmoActive)
			{
				if (Gizmo.IsOver() == 0)
				{
					return Gizmo.IsUsing() != 0;
				}
				return true;
			}
			return false;
		}
	}

	private bool KeysActive
	{
		get
		{
			if (KeyboardEnabled && !Ai.Locked && NativeInput.IsForeground(_window))
			{
				if (!PointerOverViewport)
				{
					return IsLooking;
				}
				return true;
			}
			return false;
		}
	}

	public long KeptFrames => Interlocked.Read(in _keptFrames);

	public long KeptSpells => Interlocked.Read(in _keptSpells);

	public bool KeeperOn => _keeper != null;

	private bool PickDecals
	{
		get
		{
			if (Tool != EditorTool.Element)
			{
				return NativeInput.IsVirtualKeyDown(18);
			}
			return true;
		}
	}

	public ModalTransform? Modal { get; private set; }

	private bool ModalSelectionOk
	{
		get
		{
			if (!_modalMesh)
			{
				if (!Session.MeshEditing)
				{
					ScenePlacement selected = Session.Selected;
					if ((object)selected != null && selected.CanEdit && !selected.Deleted)
					{
						return !Session.IsLocked(selected.Id);
					}
				}
				return false;
			}
			if (Session.MeshEditing && Session.MeshTool == MeshEditTool.Select)
			{
				return Session.MeshSelectionCenter.HasValue;
			}
			return false;
		}
	}

	public bool CanStartModal
	{
		get
		{
			if (Ai.Locked || IsLooking || _gizmoDragging || _leftDown || _vertexDrag)
			{
				return false;
			}
			if (Session.MeshEditing)
			{
				if (Session.MeshTool == MeshEditTool.Select)
				{
					return Session.MeshSelectionCenter.HasValue;
				}
				return false;
			}
			EditorTool tool = Tool;
			bool flag = (uint)tool <= 4u;
			if (!flag && (Tool != EditorTool.Element || (object)Session.ArmedElement != null))
			{
				return false;
			}
			ScenePlacement selected = Session.Selected;
			if ((object)selected != null && selected.CanEdit && !selected.Deleted)
			{
				return !Session.IsLocked(selected.Id);
			}
			return false;
		}
	}

	public event Action? Rendered;

	public event Action? FieldOfViewChanged;

	public event Action? DeviceLostDetected;

	public event Action<bool>? LookChanged;

	internal void SimulatePointer(Vector2? pixel, bool shift = false, bool control = false)
	{
		if (pixel.HasValue)
		{
			Vector2 valueOrDefault = pixel.GetValueOrDefault();
			_pointer = valueOrDefault;
			PointerOverViewport = true;
		}
		else
		{
			PointerOverViewport = false;
		}
		_simulatedKeys = (shift, control);
		_nextHover = 0.0;
	}

	public ViewportController(SwapChainPanel panel, nint window, StudioSettings settings)
	{
		_panel = panel;
		_window = window;
		UpdateSize();
		Renderer = D3DRenderer.ForComposition(Math.Max(1, _pixelWidth), Math.Max(1, _pixelHeight));
		App.TraceLine($"Graphics: {Renderer.AdapterName}, {Renderer.DedicatedVideoMemory >> 20} MB dedicated");
		Renderer.Atmosphere = settings.Atmosphere;
		Renderer.GameFaces = settings.GameFaces;
		Renderer.ShowDecals = settings.ShowDecals;
		Renderer.Shading = settings.Shading;
		Renderer.MaterialRange = Math.Clamp(settings.MaterialRange, 0f, 1000f);
		Renderer.DrawDistance = ((settings.DrawDistance >= 20f) ? Math.Min(settings.DrawDistance, 5000f) : 0f);
		D3DRenderer renderer = Renderer;
		int textureLimit = settings.TextureLimit;
		renderer.TextureLimit = ((textureLimit >= 128 && textureLimit <= 2048) ? ((int)BitOperations.RoundUpToPowerOf2((uint)(settings.TextureLimit + 1)) / 2) : 1024);
		AttachSwapChain();
		_overlay = new ImGuiRenderer(Renderer.Device, Renderer.Context);
		if (Gizmo.Version != ImGui.GetVersion())
		{
			throw new InvalidOperationException("ImGuizmo ABI mismatch: " + Gizmo.Version + " / " + ImGui.GetVersion());
		}
		ImGui.GetIO().ConfigFlags |= ImGuiConfigFlags.NoMouseCursorChange;
		Session = new StudioSession(Renderer, settings);
		Navigation = settings.Navigation;
		FlySpeed = settings.FlySpeed;
		Snap = settings.Snap;
		LocalSpace = settings.LocalSpace;
		SnapObjects = settings.SnapObjects;
		TranslateSnap = settings.TranslateSnap;
		RotateSnap = settings.RotateSnap;
		_panel.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			UpdateSize();
		};
		_panel.CompositionScaleChanged += (SwapChainPanel _, object _) =>
		{
			UpdateSize();
		};
		_moved = (object sender, PointerRoutedEventArgs e) =>
		{
			HoldKeeper();
			try
			{
				OnPointerMoved(sender, e);
			}
			finally
			{
				ReleaseKeeper();
			}
		};
		_panel.PointerPressed += (object sender, PointerRoutedEventArgs e) =>
		{
			HoldKeeper();
			try
			{
				OnPointerPressed(sender, e);
			}
			finally
			{
				ReleaseKeeper();
			}
		};
		_panel.PointerMoved += _moved;
		_panel.PointerReleased += (object sender, PointerRoutedEventArgs e) =>
		{
			HoldKeeper();
			try
			{
				OnPointerReleased(sender, e);
			}
			finally
			{
				ReleaseKeeper();
			}
		};
		_panel.PointerCaptureLost += (object _, PointerRoutedEventArgs _) =>
		{
			HoldKeeper();
			try
			{
				EndInteractions();
			}
			finally
			{
				ReleaseKeeper();
			}
		};
		_panel.PointerWheelChanged += (object sender, PointerRoutedEventArgs e) =>
		{
			HoldKeeper();
			try
			{
				OnPointerWheel(sender, e);
			}
			finally
			{
				ReleaseKeeper();
			}
		};
		_panel.PointerEntered += (object _, PointerRoutedEventArgs _) =>
		{
			PointerOverViewport = true;
		};
		_panel.PointerExited += (object _, PointerRoutedEventArgs _) =>
		{
			PointerOverViewport = false;
		};
		_queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
		if (PerfSwitches.On("frame-loop"))
		{
			StartFrames();
		}
		else
		{
			CompositionTarget.Rendering += OnRendering;
		}
		QuietInput.Install();
		StartKeeper();
	}

	private void StartFrames()
	{
		_frames = true;
		_pace = _queue.CreateTimer();
		_pace.IsRepeating = false;
		_pace.Tick += (Microsoft.UI.Dispatching.DispatcherQueueTimer _, object _) =>
		{
			AskFrame();
		};
		AskFrame();
	}

	private void AskFrame()
	{
		if (_frames && !_frameAsked)
		{
			_frameAsked = _queue.TryEnqueue(FramePriority, Frame);
		}
	}

	private void Frame()
	{
		_frameAsked = false;
		if (_frames)
		{
			long timestamp = Stopwatch.GetTimestamp();
			OnRendering(null, null);
			double totalMilliseconds = Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
			int num = Rest(totalMilliseconds);
			if (num <= 0 || (object)_pace == null)
			{
				AskFrame();
				return;
			}
			_pace.Interval = TimeSpan.FromMilliseconds(num);
			_pace.Start();
		}
	}

	private int Rest(double took)
	{
		if (Suspended)
		{
			return 100;
		}
		if (_overlay == null || DeviceLost != null || _pixelWidth < 1 || _pixelHeight < 1)
		{
			return 50;
		}
		if (!App.Background && PerfSwitches.On("background-rest"))
		{
			if (NativeInput.IsMinimized(_window))
			{
				return 100;
			}
			if (GameInFront())
			{
				return 66;
			}
		}
		if (!(took >= 2.5))
		{
			return 4;
		}
		return 0;
	}

	private bool GameInFront()
	{
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		if (totalSeconds - _gameChecked < 1.0)
		{
			return _gameInFront;
		}
		_gameChecked = totalSeconds;
		_gameInFront = false;
		if (NativeInput.IsForeground(_window))
		{
			return false;
		}
		int num = NativeInput.ForegroundProcess();
		if (num == 0 || num == Environment.ProcessId)
		{
			return false;
		}
		try
		{
			using Process process = Process.GetProcessById(num);
			_gameInFront = process.ProcessName.Equals("Cyberpunk2077", StringComparison.OrdinalIgnoreCase);
		}
		catch (Exception ex) when ((ex is ArgumentException || ex is InvalidOperationException || ex is Win32Exception) ? true : false)
		{
		}
		return _gameInFront;
	}

	private void AttachSwapChain()
	{
		SwapChainPanels.Set(_panel, Renderer.SwapChain.NativePointer);
		ApplyScaleTransform();
	}

	private void UpdateSize()
	{
		_scaleX = Math.Max(0.5f, _panel.CompositionScaleX);
		_scaleY = Math.Max(0.5f, _panel.CompositionScaleY);
		_pixelWidth = (int)Math.Ceiling(_panel.ActualWidth * (double)_scaleX);
		_pixelHeight = (int)Math.Ceiling(_panel.ActualHeight * (double)_scaleY);
		if (Renderer != null)
		{
			ApplyScaleTransform();
		}
	}

	private void ApplyScaleTransform()
	{
		using IDXGISwapChain2 iDXGISwapChain = Renderer.SwapChain.QueryInterfaceOrNull<IDXGISwapChain2>();
		if ((object)iDXGISwapChain != null)
		{
			iDXGISwapChain.MatrixTransform = new Matrix3x2(1f / _scaleX, 0f, 0f, 1f / _scaleY, 0f, 0f);
		}
	}

	private void OnRendering(object? sender, object e)
	{
		if (Suspended || _overlay == null || DeviceLost != null || _pixelWidth < 1 || _pixelHeight < 1)
		{
			return;
		}
		StallDump.FrameStarted();
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		float dt = (float)Math.Clamp(totalSeconds - _last, 0.0, 0.1);
		_last = totalSeconds;
		long timestamp = Stopwatch.GetTimestamp();
		TimeSpan totalPauseDuration = GC.GetTotalPauseDuration();
		if (_previousFrame > 0.0)
		{
			FrameProfile.CloseFrame(totalSeconds, (totalSeconds - _previousFrame) * 1000.0, Coordinates.ViewToGame(Session.Camera.Eye), _frameNote ?? (_frameNote = FrameNote));
		}
		Monitor.Enter(_frameGate);
		try
		{
			long stage = Stopwatch.GetTimestamp();
			Renderer.Resize(_pixelWidth, _pixelHeight);
			RouteProfiler route = Route;
			if (route != null && !route.Done)
			{
				route.Step(Session.Camera, dt);
			}
			else
			{
				Navigate(dt, totalSeconds);
			}
			if (totalSeconds >= _nextHover)
			{
				long timestamp2 = Stopwatch.GetTimestamp();
				Vector2? vector = ((PointerOverViewport && !IsLooking && !_gizmoDragging && !GizmoHot && !_marqueeDragging && !Ai.Locked && Modal == null) ? new Vector2?(_pointer) : ((Vector2?)null));
				if (Session.MeshEditing)
				{
					_nextHover = totalSeconds + 0.04;
					Session.UpdateMeshEditHover((_meshCutting || _meshGizmoDragging) ? ((Vector2?)null) : vector, ViewportPixels);
				}
				else if (Tool == EditorTool.Traffic)
				{
					_nextHover = totalSeconds + 0.05;
					Session.UpdateTrafficHover(vector, ViewportPixels);
				}
				else if (Tool == EditorTool.Terrain)
				{
					_nextHover = totalSeconds;
					Session.UpdateTerrainHover(vector ?? (_terrainStroking ? new Vector2?(_pointer) : ((Vector2?)null)), ViewportPixels);
				}
				else if (Tool == EditorTool.Note)
				{
					_nextHover = totalSeconds + 0.03;
					Session.UpdateNoteHover((PointerOverViewport && !IsLooking) ? new Vector2?(_pointer) : ((Vector2?)null), ViewportPixels);
				}
				else if (Tool == EditorTool.Road)
				{
					_nextHover = totalSeconds + 0.03;
					if (!_roadPress)
					{
						Session.UpdateRoadHover(vector, ViewportPixels, KeysDown(16), KeysDown(17));
					}
					if (!Session.RoadDrawing && totalSeconds >= _nextRoadPick)
					{
						_nextRoadPick = totalSeconds + 0.1;
						Session.UpdateRoadPickHover(vector, ViewportPixels);
					}
				}
				else
				{
					_nextHover = totalSeconds + 0.1;
					Session.UpdateHover(vector, ViewportPixels);
				}
				if (Tool == EditorTool.Elevator)
				{
					Session.UpdateElevatorGhost(vector, ViewportPixels);
				}
				FrameProfile.Record("hover", Stopwatch.GetElapsedTime(timestamp2).TotalMilliseconds);
			}
			if (_terrainStroking)
			{
				Session.TerrainStrokeTick(dt);
			}
			NavigateMilliseconds = Stage();
			FrameProfile.Record("navigate", NavigateMilliseconds);
			Session.Tick(totalSeconds);
			TickMilliseconds = Stage();
			FrameProfile.Record("tick", TickMilliseconds);
			Renderer.UploadWorldStep(12582912L, 4.0);
			UploadMilliseconds = Stage();
			FrameProfile.Record("upload", UploadMilliseconds);
			Renderer.ResizeScene(_pixelWidth, _pixelHeight);
			Session.UpdatePreviewLights();
			Session.UpdateEffects(dt, totalSeconds);
			FrameProfile.Record("effects", Stage());
			Renderer.BeginGpuFrame();
			Renderer.RenderScene(Session.Camera, 1u, Array.Empty<bool>());
			Renderer.PresentSceneAsBackground();
			SceneMilliseconds = Stage();
			FrameProfile.Record("scene", SceneMilliseconds);
			Renderer.MarkGpuSceneDone();
			FrameProfile.Record("slots.mb", (double)Renderer.InstanceUploadBytes / 1048576.0);
			if (Renderer.Repacks != _repacksSeen)
			{
				FrameProfile.Record("slots.repack", Renderer.Repacks - _repacksSeen);
				_repacksSeen = Renderer.Repacks;
			}
			if (Renderer.MeshesGone != _goneSeen)
			{
				FrameProfile.Record("world.n.gone", Renderer.MeshesGone - _goneSeen);
				_goneSeen = Renderer.MeshesGone;
			}
			if (Renderer.FreshInstances != _freshSeen)
			{
				FrameProfile.Record("slots.fresh.k", (double)(Renderer.FreshInstances - _freshSeen) / 1000.0);
				_freshSeen = Renderer.FreshInstances;
			}
			FrameProfile.Record("cull", Renderer.WorldCullMilliseconds);
			FrameProfile.Record("cullpar", Renderer.WorldParallelCullMilliseconds);
			FrameProfile.Record("submit", Renderer.WorldSubmitMilliseconds);
			DrawGizmo(dt);
			OverlayMilliseconds = Stage();
			FrameProfile.Record("overlay", OverlayMilliseconds);
			Renderer.EndGpuFrame();
			if (Renderer.GpuTimingFresh)
			{
				FrameProfile.Record("gpu.scene", Renderer.GpuSceneMilliseconds);
				FrameProfile.Record("gpu.frame", Renderer.GpuFrameMilliseconds);
			}
			Renderer.Present();
			PresentMilliseconds = Stage();
			FrameProfile.Record("present", PresentMilliseconds);
			double Stage()
			{
				long timestamp4 = Stopwatch.GetTimestamp();
				double totalMilliseconds = Stopwatch.GetElapsedTime(stage, timestamp4).TotalMilliseconds;
				stage = timestamp4;
				return totalMilliseconds;
			}
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			string text = Renderer.RemovedReason();
			if (text != null)
			{
				LoseDevice(text, ex);
				return;
			}
			Session.Error = Loc.F("Viewport: {0}", ex.Message);
			App.WriteCrash(ex);
		}
		finally
		{
			PresentLog.Mark();
			_keepEligible = _keeper != null && KeepEligible();
			Volatile.Write(ref _frameEndedTicks, Stopwatch.GetTimestamp());
			Monitor.Exit(_frameGate);
		}
		FrameMilliseconds = Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
		FrameProfile.Record("frame", FrameMilliseconds);
		FrameProfile.Record("gcPause", (GC.GetTotalPauseDuration() - totalPauseDuration).TotalMilliseconds);
		GcPauses.Poll();
		long totalAllocatedBytes = GC.GetTotalAllocatedBytes();
		long allocatedBytesForCurrentThread = GC.GetAllocatedBytesForCurrentThread();
		if (_allocatedBefore > 0)
		{
			FrameProfile.Record("alloc.all", (double)(totalAllocatedBytes - _allocatedBefore) / 1048576.0);
			FrameProfile.Record("alloc.ui", (double)(allocatedBytesForCurrentThread - _uiAllocatedBefore) / 1048576.0);
		}
		_allocatedBefore = totalAllocatedBytes;
		_uiAllocatedBefore = allocatedBytesForCurrentThread;
		FrameProfile.Record("interval", (totalSeconds - _previousFrame) * 1000.0);
		_previousFrame = totalSeconds;
		long timestamp3 = Stopwatch.GetTimestamp();
		try
		{
			Rendered?.Invoke();
		}
		catch (Exception ex2) when (!(ex2 is OutOfMemoryException))
		{
			Session.Error = Loc.F("Interface: {0}", ex2.Message);
			App.WriteCrash(ex2);
		}
		FrameProfile.Record("shell", Stopwatch.GetElapsedTime(timestamp3).TotalMilliseconds);
		RouteProfiler route2 = Route;
		if (route2 != null && !route2.Done)
		{
			route2.Record(FrameMilliseconds, Renderer, Session);
		}
		RecordFrameStats(totalSeconds);
		ServeCollections(totalSeconds);
		StallDump.FrameEnded();
	}

	private void ServeCollections(double now)
	{
		SceneCamera camera = Session.Camera;
		if (!(camera.Eye != _restEye) && camera.Yaw == _restYaw && camera.Pitch == _restPitch && !IsLooking && !_gizmoDragging)
		{
			RouteProfiler route = Route;
			if (route == null || route.Done)
			{
				goto IL_0088;
			}
		}
		_restEye = camera.Eye;
		_restYaw = camera.Yaw;
		_restPitch = camera.Pitch;
		_restSince = now;
		goto IL_0088;
		IL_0088:
		StreamingMetrics streamMetrics = Session.StreamMetrics;
		bool num = now - _restSince >= 2.0 && ((object)streamMetrics == null || ((object)streamMetrics != null && streamMetrics.PendingSectors == 0 && streamMetrics.PendingMeshes == 0 && streamMetrics.ActiveWorkers == 0));
		XamlCollections.Serve(num);
		if (num && _restCollect && now >= _nextRestCollection)
		{
			int num2 = GC.CollectionCount(2);
			long totalAllocatedBytes = GC.GetTotalAllocatedBytes();
			if (num2 != _restOldest)
			{
				_restOldest = num2;
				_restAllocated = totalAllocatedBytes;
			}
			else if (totalAllocatedBytes - _restAllocated > 1572864000)
			{
				_restAllocated = totalAllocatedBytes;
				_nextRestCollection = now + 10.0;
				GC.Collect(2, GCCollectionMode.Forced, blocking: false);
			}
		}
	}

	private string FrameNote()
	{
		StreamingMetrics streamMetrics = Session.StreamMetrics;
		if ((object)streamMetrics == null)
		{
			return "";
		}
		return $"sectors {streamMetrics.ResidentSectors}+{streamMetrics.PendingSectors} meshes {streamMetrics.PendingMeshes} workers {streamMetrics.ActiveWorkers} uploads {Renderer.PendingWorldUploads}";
	}

	private void RecordFrameStats(double now)
	{
		_maxFrames.Enqueue((now, FrameMilliseconds));
		while (_maxFrames.Count > 0 && now - _maxFrames.Peek().Time > 2.0)
		{
			_maxFrames.Dequeue();
		}
		_frameTimes.Enqueue(now);
		while (_frameTimes.Count > 0 && now - _frameTimes.Peek() > 1.0)
		{
			_frameTimes.Dequeue();
		}
		FramesPerSecond = _frameTimes.Count;
	}

	private void DrawGizmo(float dt)
	{
		_overlay.NewFrame(_pixelWidth, _pixelHeight, dt);
		Gizmo.Begin(_overlay.ImGuiContext);
		ImGui.SetNextWindowPos(Vector2.Zero);
		ImGui.SetNextWindowSize(new Vector2(_pixelWidth, _pixelHeight));
		ImGui.Begin("##viewport-overlay", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus);
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		Session.UpdateIcons(Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative), ViewportPixels);
		foreach (StudioSession.MarkerIcon icon in Session.Icons)
		{
			MarkerIcons.Draw(windowDrawList, icon);
		}
		CameraFrame frame = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
		Collab.Draw(windowDrawList, frame, ViewportPixels, dt);
		Ai.SetNoteMarks(Session.NoteMarks());
		Ai.DrawWorld(windowDrawList, frame, ViewportPixels);
		if (_marqueeDragging)
		{
			Vector2 p_min = Vector2.Min(_pressPosition, _pointer);
			Vector2 p_max = Vector2.Max(_pressPosition, _pointer);
			windowDrawList.AddRectFilled(p_min, p_max, ImGui.ColorConvertFloat4ToU32(new Vector4(0.35f, 0.6f, 1f, 0.12f)));
			windowDrawList.AddRect(p_min, p_max, ImGui.ColorConvertFloat4ToU32(new Vector4(0.45f, 0.7f, 1f, 0.9f)), 0f, ImDrawFlags.None, 1.2f);
		}
		UpdateModal(windowDrawList);
		ScenePlacement selected = Session.Selected;
		EditorTool tool = Tool;
		bool flag = (uint)(tool - 1) <= 2u;
		bool flag2 = (flag || (Tool == EditorTool.Element && (object)Session.ArmedElement == null)) && (object)selected != null && selected.CanEdit && !selected.Deleted && !Session.IsLocked(selected.Id) && !IsLooking && !Session.MeshEditing && Modal == null;
		DrawMeshEditGizmo(windowDrawList);
		int roadGizmoActive;
		if (Tool == EditorTool.Road && !IsLooking && !Session.RoadDrawing && !Session.RoadDragging)
		{
			RoadDefinition selectedRoad = Session.SelectedRoad;
			if ((object)selectedRoad != null && Session.SelectedRoadPoint >= 0)
			{
				roadGizmoActive = ((Session.SelectedRoadPoint < selectedRoad.Points.Length) ? 1 : 0);
				goto IL_02cb;
			}
		}
		roadGizmoActive = 0;
		goto IL_02cb;
		IL_09f9:
		Matrix4x4 matrix4x2;
		Matrix4x4 matrix4x = matrix4x2;
		CameraFrame frame2;
		Matrix4x4 model = frame2.Relative(matrix4x);
		int operation = Tool switch
		{
			EditorTool.Rotate => 1, 
			EditorTool.Scale => 2, 
			_ => 0, 
		};
		float? num = (Snap ? new float?(Tool switch
		{
			EditorTool.Rotate => RotateSnap, 
			EditorTool.Scale => 0.1f, 
			_ => TranslateSnap, 
		}) : ((float?)null));
		float? snap = num;
		Gizmo.Manipulate(frame2.View, frame2.Projection, ref model, 0f, 0f, _pixelWidth, _pixelHeight, operation, !LocalSpace && Tool != EditorTool.Scale, snap, 0.14f);
		bool flag3 = Gizmo.IsUsing() != 0;
		if (flag3)
		{
			bool flag4 = Tool == EditorTool.Move && SnapObjects;
			if (!_gizmoDragging)
			{
				_pivotStart = matrix4x;
				if (flag4)
				{
					Session.BeginObjectSnap();
				}
			}
			Matrix4x4 matrix4x3 = frame2.Absolute(model);
			if (flag4 && !NativeInput.IsVirtualKeyDown(18))
			{
				Vector3 move = matrix4x3.Translation - _pivotStart.Translation;
				float threshold = Math.Clamp(Vector3.Distance(Session.Camera.Eye, _pivotStart.Translation) * 0.012f, 0.03f, 1f);
				matrix4x3.Translation = _pivotStart.Translation + Session.SnapMove(move, threshold);
			}
			_pivotNow = matrix4x3;
			Session.PreviewPivot(_pivotStart, matrix4x3);
		}
		if (_gizmoDragging && !flag3)
		{
			EndGizmoDrag();
		}
		_gizmoDragging = flag3;
		goto IL_0bf2;
		IL_02cb:
		RoadGizmoActive = (byte)roadGizmoActive != 0;
		if (RoadGizmoActive)
		{
			CameraFrame frame3 = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
			Vector3 p = Session.SelectedRoad.Points[Session.SelectedRoadPoint];
			Matrix4x4 model2 = frame3.Relative(Matrix4x4.CreateTranslation(Coordinates.GameToView(p)));
			Gizmo.Manipulate(frame3.View, frame3.Projection, ref model2, 0f, 0f, _pixelWidth, _pixelHeight, 0, world: true, Snap ? new float?(TranslateSnap) : ((float?)null), 0.14f);
			bool flag5 = Gizmo.IsUsing() != 0;
			if (flag5)
			{
				Session.PreviewRoadPoint(Coordinates.ViewToGame(frame3.Absolute(model2).Translation));
			}
			if (_roadDragging && !flag5)
			{
				Session.CommitRoadPreview();
			}
			_roadDragging = flag5;
		}
		else if (_roadDragging)
		{
			Session.CommitRoadPreview();
			_roadDragging = false;
		}
		int trafficGizmoActive;
		if (Tool == EditorTool.Traffic && !IsLooking && !Session.TrafficDrawing && !Session.TrafficLinking.HasValue && !Session.TrafficDragging)
		{
			TrafficLaneState selectedLaneState = Session.SelectedLaneState;
			if ((object)selectedLaneState != null && Session.SelectedLanePoint >= 0)
			{
				trafficGizmoActive = ((Session.SelectedLanePoint < selectedLaneState.Outline.Length) ? 1 : 0);
				goto IL_048a;
			}
		}
		trafficGizmoActive = 0;
		goto IL_048a;
		IL_0bf2:
		DrawVertexSnap(windowDrawList);
		DrawTerrainBrush(windowDrawList);
		DrawRoadOverlay(windowDrawList);
		DrawHoverLabel(windowDrawList);
		Ai.DrawScreen(windowDrawList, ViewportPixels, _pointer, PointerOverViewport);
		ImGui.End();
		ImGui.Render();
		GizmoActive = flag2;
		OverlayVertices = ImGui.GetDrawData().TotalVtxCount;
		_overlay.Render(ImGui.GetDrawData(), null);
		return;
		IL_048a:
		TrafficGizmoActive = (byte)trafficGizmoActive != 0;
		if (TrafficGizmoActive)
		{
			CameraFrame frame4 = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
			Vector3 p2 = Session.SelectedLaneState.Outline[Session.SelectedLanePoint];
			Matrix4x4 model3 = frame4.Relative(Matrix4x4.CreateTranslation(Coordinates.GameToView(p2)));
			Gizmo.Manipulate(frame4.View, frame4.Projection, ref model3, 0f, 0f, _pixelWidth, _pixelHeight, 0, world: true, Snap ? new float?(TranslateSnap) : ((float?)null), 0.14f);
			bool flag6 = Gizmo.IsUsing() != 0;
			if (flag6)
			{
				Session.PreviewLanePoint(Coordinates.ViewToGame(frame4.Absolute(model3).Translation));
			}
			if (_trafficDragging && !flag6)
			{
				Session.CommitLanePreview();
			}
			_trafficDragging = flag6;
		}
		else if (_trafficDragging)
		{
			Session.CommitLanePreview();
			_trafficDragging = false;
		}
		bool floor = Session.SelectedElevatorFloor >= 0 && Tool != EditorTool.Rotate;
		tool = Tool;
		flag = (((uint)(tool - 1) <= 1u || tool == EditorTool.Elevator) ? true : false);
		ElevatorGizmoActive = flag && !IsLooking && (object)Session.ArmedElevator == null && Session.ElevatorGizmo(floor).HasValue;
		if (ElevatorGizmoActive)
		{
			CameraFrame frame5 = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
			Matrix4x4 model4 = frame5.Relative(Session.ElevatorGizmo(floor).Value);
			int operation2 = ((Tool == EditorTool.Rotate) ? 1 : 0);
			float? snap2 = ((!Snap) ? ((float?)null) : new float?((Tool == EditorTool.Rotate) ? RotateSnap : TranslateSnap));
			Gizmo.Manipulate(frame5.View, frame5.Projection, ref model4, 0f, 0f, _pixelWidth, _pixelHeight, operation2, Tool != EditorTool.Rotate || !LocalSpace, snap2, 0.14f);
			bool flag7 = Gizmo.IsUsing() != 0;
			if (flag7)
			{
				Session.PreviewElevatorGizmo(frame5.Absolute(model4), floor);
			}
			if (_elevatorDragging && !flag7)
			{
				Session.CommitElevatorPreview();
			}
			_elevatorDragging = flag7;
		}
		else if (_elevatorDragging)
		{
			Session.CommitElevatorPreview();
			_elevatorDragging = false;
		}
		flag = Session.Layer == StudioSession.EditLayer.Navigation;
		if (flag)
		{
			tool = Tool;
			bool flag8 = (uint)(tool - 1) <= 2u;
			flag = flag8;
		}
		NavZoneGizmoActive = flag && !IsLooking && Modal == null && Session.NavZoneGizmo().HasValue;
		if (NavZoneGizmoActive)
		{
			CameraFrame frame6 = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
			Matrix4x4 model5 = frame6.Relative(Session.NavZoneGizmo().Value);
			int operation3 = Tool switch
			{
				EditorTool.Rotate => 1, 
				EditorTool.Scale => 2, 
				_ => 0, 
			};
			num = (Snap ? new float?(Tool switch
			{
				EditorTool.Rotate => RotateSnap, 
				EditorTool.Scale => 0.1f, 
				_ => TranslateSnap, 
			}) : ((float?)null));
			float? snap3 = num;
			Gizmo.Manipulate(frame6.View, frame6.Projection, ref model5, 0f, 0f, _pixelWidth, _pixelHeight, operation3, Tool == EditorTool.Move, snap3, 0.14f);
			bool flag9 = Gizmo.IsUsing() != 0;
			if (flag9)
			{
				Session.PreviewNavZoneGizmo(frame6.Absolute(model5));
			}
			if (_navZoneDragging && !flag9)
			{
				Session.CommitNavZonePreview();
			}
			_navZoneDragging = flag9;
		}
		else if (_navZoneDragging)
		{
			Session.CommitNavZonePreview();
			_navZoneDragging = false;
		}
		DrawElevatorLabels(windowDrawList);
		if (flag2 && !_vertexDrag)
		{
			frame2 = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
			if (_gizmoDragging)
			{
				Matrix4x4? pivotNow = _pivotNow;
				if (pivotNow.HasValue)
				{
					Matrix4x4 valueOrDefault = pivotNow.GetValueOrDefault();
					matrix4x2 = valueOrDefault;
					goto IL_09f9;
				}
			}
			matrix4x2 = Session.GizmoPivot(LocalSpace) ?? selected.Transform.ViewMatrix;
			goto IL_09f9;
		}
		if (_gizmoDragging)
		{
			EndGizmoDrag();
			_gizmoDragging = false;
		}
		goto IL_0bf2;
	}

	private void EndGizmoDrag()
	{
		Session.CommitPreview();
		Session.EndObjectSnap();
		_pivotNow = null;
	}

	private void DrawMeshEditGizmo(ImDrawListPtr draw)
	{
		MeshGizmoActive = Session.MeshEditing && Session.MeshTool == MeshEditTool.Select && !IsLooking && !_meshMarquee && Session.MeshSelectionCenter.HasValue && Modal == null;
		CameraFrame frame;
		Matrix4x4 matrix4x;
		if (MeshGizmoActive)
		{
			frame = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
			if (_meshGizmoDragging)
			{
				Matrix4x4? pivotNow = _pivotNow;
				if (pivotNow.HasValue)
				{
					Matrix4x4 valueOrDefault = pivotNow.GetValueOrDefault();
					matrix4x = valueOrDefault;
					goto IL_00c7;
				}
			}
			matrix4x = Matrix4x4.CreateTranslation(Session.MeshSelectionCenter.Value);
			goto IL_00c7;
		}
		if (_meshGizmoDragging)
		{
			Session.MeshEditCommitTransform();
			_meshGizmoDragging = false;
			_pivotNow = null;
		}
		goto IL_0244;
		IL_00c7:
		Matrix4x4 matrix4x2 = matrix4x;
		Matrix4x4 model = frame.Relative(matrix4x2);
		int operation = Tool switch
		{
			EditorTool.Rotate => 1, 
			EditorTool.Scale => 2, 
			_ => 0, 
		};
		float? num = (Snap ? new float?(Tool switch
		{
			EditorTool.Rotate => RotateSnap, 
			EditorTool.Scale => 0.1f, 
			_ => Math.Min(TranslateSnap, 0.05f), 
		}) : ((float?)null));
		float? snap = num;
		Gizmo.Manipulate(frame.View, frame.Projection, ref model, 0f, 0f, _pixelWidth, _pixelHeight, operation, Tool != EditorTool.Scale, snap, 0.14f);
		bool flag = Gizmo.IsUsing() != 0;
		if (flag)
		{
			if (!_meshGizmoDragging)
			{
				_meshPivotStart = matrix4x2;
			}
			Matrix4x4 matrix4x3 = frame.Absolute(model);
			_pivotNow = matrix4x3;
			Matrix4x4.Invert(_meshPivotStart, out var result);
			Session.MeshEditPreviewTransform(result * matrix4x3);
		}
		if (_meshGizmoDragging && !flag)
		{
			Session.MeshEditCommitTransform();
			_pivotNow = null;
		}
		_meshGizmoDragging = flag;
		goto IL_0244;
		IL_0244:
		(float, float)? meshCutSize = Session.MeshCutSize;
		if (meshCutSize.HasValue)
		{
			(float, float) valueOrDefault2 = meshCutSize.GetValueOrDefault();
			string text = $"{valueOrDefault2.Item1:0.00} × {valueOrDefault2.Item2:0.00} m";
			Vector2 vector = _pointer + new Vector2(16f, -26f);
			draw.AddRectFilled(vector - new Vector2(6f, 3f), vector + ImGui.CalcTextSize(text) + new Vector2(6f, 3f), ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.7f)), 4f);
			draw.AddText(vector, ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.55f, 0.55f, 1f)), text);
		}
	}

	private void DrawVertexSnap(ImDrawListPtr draw)
	{
		if (!_vertexDrag)
		{
			if (!VertexSnapHeld || !PointerOverViewport)
			{
				return;
			}
			ScenePlacement selected = Session.Selected;
			if ((object)selected == null || !selected.CanEdit || IsLooking)
			{
				return;
			}
		}
		Vector3? vector = (_vertexDrag ? _vertexSource : Session.SnapPoint(_pointer, ViewportPixels, selected: true, 40f)?.Point);
		uint col = ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.6f, 0.2f, 1f));
		uint col2 = ImGui.ColorConvertFloat4ToU32(new Vector4(0.45f, 1f, 0.5f, 1f));
		uint col3 = ImGui.ColorConvertFloat4ToU32(new Vector4(0.45f, 0.7f, 1f, 1f));
		Vector2? vector3;
		if (vector.HasValue)
		{
			Vector3 valueOrDefault = vector.GetValueOrDefault();
			Vector2? vector2 = Session.ScreenOf(valueOrDefault, ViewportPixels);
			if (vector2.HasValue)
			{
				Vector2 valueOrDefault2 = vector2.GetValueOrDefault();
				vector3 = valueOrDefault2;
				goto IL_013c;
			}
		}
		vector3 = null;
		goto IL_013c;
		IL_013c:
		Vector2? vector4 = vector3;
		if (vector4.HasValue)
		{
			Vector2 valueOrDefault3 = vector4.GetValueOrDefault();
			draw.AddRect(valueOrDefault3 - new Vector2(5f), valueOrDefault3 + new Vector2(5f), col, 0f, ImDrawFlags.None, 2f);
		}
		if (_vertexDrag)
		{
			(Vector3, bool)? vertexTarget = _vertexTarget;
			if (vertexTarget.HasValue)
			{
				(Vector3, bool) valueOrDefault4 = vertexTarget.GetValueOrDefault();
				Vector2? vector2 = Session.ScreenOf(valueOrDefault4.Item1, ViewportPixels);
				if (vector2.HasValue)
				{
					Vector2 valueOrDefault5 = vector2.GetValueOrDefault();
					if (valueOrDefault4.Item2)
					{
						draw.AddRect(valueOrDefault5 - new Vector2(6f), valueOrDefault5 + new Vector2(6f), col2, 0f, ImDrawFlags.None, 2.5f);
					}
					else
					{
						draw.AddCircle(valueOrDefault5, 6f, col3, 16, 2f);
					}
				}
			}
		}
		if (!_vertexDrag && !vector4.HasValue)
		{
			draw.AddText(_pointer + new Vector2(14f, 10f), col, Loc.T("V: point at a corner of the selection, then drag"));
		}
	}

	private void DrawHoverLabel(ImDrawListPtr draw)
	{
		string hoverLabel = Session.HoverLabel;
		if (hoverLabel != null && PointerOverViewport && !IsLooking && !_gizmoDragging && !_marqueeDragging)
		{
			Vector2 vector = ImGui.CalcTextSize(hoverLabel);
			Vector2 vector2 = new Vector2(7f, 5f);
			Vector2 vector3 = _pointer + new Vector2(16f, 14f);
			vector3.X = MathF.Min(vector3.X, (float)_pixelWidth - vector.X - vector2.X * 2f - 4f);
			vector3.Y = MathF.Min(vector3.Y, (float)_pixelHeight - vector.Y - vector2.Y * 2f - 4f);
			if (vector3.Y < _pointer.Y + 14f && vector3.X < _pointer.X + 16f)
			{
				vector3.Y = _pointer.Y - vector.Y - vector2.Y * 2f - 8f;
			}
			draw.AddRectFilled(vector3, vector3 + vector + vector2 * 2f, ImGui.ColorConvertFloat4ToU32(new Vector4(0.06f, 0.07f, 0.09f, 0.88f)), 4f);
			draw.AddRect(vector3, vector3 + vector + vector2 * 2f, ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 1f, 1f, 0.18f)), 4f);
			draw.AddText(vector3 + vector2, ImGui.ColorConvertFloat4ToU32(new Vector4(0.92f, 0.94f, 0.97f, 1f)), hoverLabel);
		}
	}

	internal void LoseDevice(string reason, Exception? cause)
	{
		if (DeviceLost != null)
		{
			return;
		}
		DeviceLost = reason;
		EndInteractions();
		SwapChainPanels.Detach(_panel);
		App.TraceLine("Graphics device lost: " + reason);
		App.WriteCrash(new InvalidOperationException("Graphics device lost (" + reason + ").", cause));
		try
		{
			Session.TryAutosave();
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			App.WriteCrash(ex);
		}
		Session.Error = Loc.F("The graphics driver stopped responding ({0}). Your work was autosaved: restart NCWE.", reason);
		try
		{
			DeviceLostDetected?.Invoke();
		}
		catch (Exception ex2) when (!(ex2 is OutOfMemoryException))
		{
			App.WriteCrash(ex2);
		}
	}

	private void DrawElevatorLabels(ImDrawListPtr draw)
	{
		Session.ElevatorLabelRects.Clear();
		IReadOnlyList<StudioSession.ElevatorLabel> readOnlyList = Session.ElevatorLabels(ViewportPixels);
		if (readOnlyList.Count == 0)
		{
			return;
		}
		Vector2 vector = new Vector2(6f, 3f);
		uint col = ImGui.ColorConvertFloat4ToU32(new Vector4(0.93f, 0.97f, 0.96f, 1f));
		uint col2 = ImGui.ColorConvertFloat4ToU32(new Vector4(0.62f, 0.78f, 0.74f, 1f));
		uint num = ImGui.ColorConvertFloat4ToU32(new Vector4(0.05f, 0.09f, 0.09f, 0.82f));
		uint num2 = ImGui.ColorConvertFloat4ToU32(new Vector4(0.42f, 0.3f, 0.04f, 0.92f));
		uint num3 = ImGui.ColorConvertFloat4ToU32(new Vector4(0.42f, 0.86f, 0.76f, 0.7f));
		uint num4 = ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.78f, 0.18f, 1f));
		float num5 = float.NegativeInfinity;
		foreach (StudioSession.ElevatorLabel item in readOnlyList.OrderBy((StudioSession.ElevatorLabel l) => l.Screen.Y))
		{
			string text = "  " + item.Detail;
			Vector2 vector2 = ImGui.CalcTextSize(item.Text) + new Vector2(ImGui.CalcTextSize(text).X, 0f);
			Vector2 vector3 = (item.Title ? (item.Screen - new Vector2(vector2.X / 2f + vector.X, vector2.Y + vector.Y * 2f)) : (item.Screen - new Vector2(0f, vector2.Y / 2f + vector.Y)));
			if ((item.Title || item.Selected || !(vector3.Y < num5 + 4f)) && !(vector3.X > (float)_pixelWidth) && !(vector3.Y > (float)_pixelHeight) && !(vector3.X + vector2.X < 0f) && !(vector3.Y + vector2.Y < 0f))
			{
				Vector2 vector4 = vector3 + vector2 + vector * 2f;
				draw.AddRectFilled(vector3, vector4, item.Selected ? num2 : num, 4f);
				draw.AddRect(vector3, vector4, item.Selected ? num4 : num3, 4f);
				draw.AddText(vector3 + vector, col, item.Text);
				draw.AddText(vector3 + vector + new Vector2(ImGui.CalcTextSize(item.Text).X, 0f), col2, text);
				if (!item.Title)
				{
					num5 = vector4.Y;
				}
				Session.ElevatorLabelRects.Add((item.ElevatorId, item.Floor, vector3, vector4));
			}
		}
	}

	internal bool SimulateTerrainButton(bool down, bool alternate = false)
	{
		if (!down)
		{
			if (_terrainStroking)
			{
				Session.EndTerrainStroke();
				_terrainStroking = false;
			}
			return true;
		}
		if (_terrainStroking)
		{
			return true;
		}
		if (Tool != EditorTool.Terrain)
		{
			return false;
		}
		Session.UpdateTerrainHover(_pointer, ViewportPixels);
		return _terrainStroking = Session.BeginTerrainStroke(alternate);
	}

	private void DrawTerrainBrush(ImDrawListPtr draw)
	{
		if (Tool != EditorTool.Terrain || (!PointerOverViewport && !_terrainStroking) || IsLooking)
		{
			return;
		}
		TerrainBrush terrainBrush = Session.TerrainBrush;
		Vector4 vector;
		switch (terrainBrush.Kind)
		{
		case TerrainBrushKind.Raise:
		case TerrainBrushKind.Mountain:
			vector = new Vector4(0.45f, 1f, 0.55f, 1f);
			break;
		case TerrainBrushKind.Lower:
			vector = new Vector4(1f, 0.55f, 0.4f, 1f);
			break;
		case TerrainBrushKind.Hole:
			vector = new Vector4(1f, 0.3f, 0.3f, 1f);
			break;
		case TerrainBrushKind.Paint:
			vector = new Vector4(0.95f, 0.8f, 0.35f, 1f);
			break;
		case TerrainBrushKind.Restore:
			vector = new Vector4(0.8f, 0.8f, 0.85f, 1f);
			break;
		default:
			vector = new Vector4(0.45f, 0.75f, 1f, 1f);
			break;
		}
		Vector4 vector2 = (vector = vector);
		vector.W = (_terrainStroking ? 1f : 0.9f);
		uint num = ImGui.ColorConvertFloat4ToU32(vector);
		vector = vector2;
		vector.W = 0.45f;
		uint num2 = ImGui.ColorConvertFloat4ToU32(vector);
		uint col = ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.55f));
		IReadOnlyList<Vector2[]> readOnlyList = Session.TerrainBrushOutline(ViewportPixels);
		for (int i = 0; i < readOnlyList.Count; i++)
		{
			Vector2[] array = readOnlyList[i];
			draw.AddPolyline(ref array[0], array.Length, col, ImDrawFlags.None, (i == 0) ? 4f : 2.5f);
			draw.AddPolyline(ref array[0], array.Length, (i == 0) ? num : num2, ImDrawFlags.None, (i == 0) ? 2f : 1.2f);
		}
		Vector3? terrainCursor = Session.TerrainCursor;
		if (terrainCursor.HasValue)
		{
			Vector3 valueOrDefault = terrainCursor.GetValueOrDefault();
			Vector2? vector3 = Session.ScreenOf(Coordinates.GameToView(valueOrDefault), ViewportPixels);
			if (vector3.HasValue)
			{
				Vector2 valueOrDefault2 = vector3.GetValueOrDefault();
				draw.AddCircleFilled(valueOrDefault2, 3f, num);
				object obj = terrainBrush.Radius;
				TerrainBrushKind kind = terrainBrush.Kind;
				bool flag = (((uint)kind <= 1u || (uint)(kind - 4) <= 1u) ? true : false);
				string text_begin = Loc.F("{0:F1} m · {1}", obj, flag ? Loc.F("{0:0.#} m/s", terrainBrush.Strength) : $"{terrainBrush.Strength * 100f:F0} %");
				draw.AddText(valueOrDefault2 + new Vector2(12f, 8f), col, text_begin);
				draw.AddText(valueOrDefault2 + new Vector2(11f, 7f), num, text_begin);
				return;
			}
		}
		if (!_terrainStroking && PointerOverViewport)
		{
			draw.AddText(_pointer + new Vector2(14f, 10f), ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.8f, 0.4f, 1f)), Loc.T("Point at the ground (terrain loads around the camera)"));
		}
	}

	private bool KeysDown(int key)
	{
		(bool, bool)? simulatedKeys = _simulatedKeys;
		if (simulatedKeys.HasValue)
		{
			(bool, bool) valueOrDefault = simulatedKeys.GetValueOrDefault();
			return key switch
			{
				17 => valueOrDefault.Item2, 
				16 => valueOrDefault.Item1, 
				_ => false, 
			};
		}
		return NativeInput.IsVirtualKeyDown(key);
	}

	private static uint U32(float r, float g, float b, float a = 1f)
	{
		return ImGui.ColorConvertFloat4ToU32(new Vector4(r, g, b, a));
	}

	private void DrawRoadOverlay(ImDrawListPtr draw)
	{
		if (Tool != EditorTool.Road || IsLooking)
		{
			return;
		}
		StudioSession session = Session;
		Vector2 viewportPixels = ViewportPixels;
		uint col = U32(0f, 0f, 0f, 0.6f);
		uint num = U32(1f, 1f, 1f);
		uint num2 = U32(1f, 0.78f, 0.18f);
		uint num3 = U32(0.3f, 0.88f, 1f);
		uint num4 = U32(0.45f, 1f, 0.55f);
		foreach (var item in session.RoadHandles(viewportPixels))
		{
			float num5 = (item.Selected ? 7.5f : ((float)(item.Hovered ? 7 : (item.End ? 6 : 5))));
			uint col2;
			if (item.Selected)
			{
				col2 = num2;
			}
			else
			{
				col2 = (item.Hovered ? num3 : num);
			}
			if (item.End)
			{
				draw.AddRectFilled(item.Screen - new Vector2(num5 + 1.5f), item.Screen + new Vector2(num5 + 1.5f), col, 2f);
				draw.AddRectFilled(item.Screen - new Vector2(num5), item.Screen + new Vector2(num5), col2, 2f);
			}
			else
			{
				draw.AddCircleFilled(item.Screen, num5 + 1.5f, col, 20);
				draw.AddCircleFilled(item.Screen, num5, col2, 20);
			}
			if (item.Hovered && !session.RoadDrawing && !session.RoadDragging)
			{
				RoadLabel(draw, item.Screen + new Vector2(14f, -10f), Loc.T("Drag over the ground (Ctrl: keep its height) · Del removes it"), num3);
			}
		}
		if (!session.RoadDrawing && !session.RoadDragging)
		{
			(int, Vector3)? roadInsertHover = session.RoadInsertHover;
			if (roadInsertHover.HasValue)
			{
				Vector2? vector = session.RoadScreen(roadInsertHover.GetValueOrDefault().Item2, viewportPixels);
				if (vector.HasValue)
				{
					Vector2 valueOrDefault = vector.GetValueOrDefault();
					draw.AddCircleFilled(valueOrDefault, 9f, col, 20);
					draw.AddCircle(valueOrDefault, 8f, num4, 20, 2f);
					draw.AddLine(valueOrDefault - new Vector2(4f, 0f), valueOrDefault + new Vector2(4f, 0f), num4, 2f);
					draw.AddLine(valueOrDefault - new Vector2(0f, 4f), valueOrDefault + new Vector2(0f, 4f), num4, 2f);
					RoadLabel(draw, valueOrDefault + new Vector2(14f, -10f), Loc.T("Click: a point here · drag: bend the road from here"), num4);
				}
			}
		}
		if (!session.RoadDrawing && !session.RoadDragging)
		{
			return;
		}
		Vector3? firstDrawnPoint = session.FirstDrawnPoint;
		if (firstDrawnPoint.HasValue)
		{
			Vector3 valueOrDefault2 = firstDrawnPoint.GetValueOrDefault();
			Vector2? vector = session.RoadScreen(valueOrDefault2, viewportPixels);
			if (vector.HasValue)
			{
				Vector2 valueOrDefault3 = vector.GetValueOrDefault();
				draw.AddRectFilled(valueOrDefault3 - new Vector2(8f), valueOrDefault3 + new Vector2(8f), col, 2f);
				draw.AddRectFilled(valueOrDefault3 - new Vector2(6.5f), valueOrDefault3 + new Vector2(6.5f), num2, 2f);
			}
		}
		StudioSession.RoadCursor roadHover = session.RoadHover;
		if ((object)roadHover != null)
		{
			Vector2? vector;
			foreach (StudioSession.RoadSnapTarget item2 in session.SnapTargetsNear(roadHover.Point, 150f))
			{
				vector = session.RoadScreen(item2.Point, viewportPixels);
				if (vector.HasValue)
				{
					Vector2 valueOrDefault4 = vector.GetValueOrDefault();
					bool flag = (object)roadHover.Snap == item2;
					draw.AddCircle(valueOrDefault4, flag ? 12 : 7, flag ? num4 : U32(0.45f, 1f, 0.55f, 0.55f), 24, flag ? 3f : 1.5f);
				}
			}
			vector = session.RoadScreen(roadHover.Point, viewportPixels);
			if (vector.HasValue)
			{
				Vector2 valueOrDefault5 = vector.GetValueOrDefault();
				float? radius = roadHover.Radius;
				int num6;
				if (radius.HasValue)
				{
					float valueOrDefault6 = radius.GetValueOrDefault();
					num6 = ((valueOrDefault6 < roadHover.HalfWidth) ? 1 : 0);
				}
				else
				{
					num6 = 0;
				}
				bool flag2 = (byte)num6 != 0;
				Vector4 vector2;
				if (!flag2)
				{
					radius = roadHover.Grade;
					if (radius.HasValue)
					{
						float valueOrDefault7 = radius.GetValueOrDefault();
						vector2 = StudioSession.GradeColor(valueOrDefault7);
					}
					else
					{
						vector2 = new Vector4(0.3f, 0.88f, 1f, 1f);
					}
				}
				else
				{
					vector2 = StudioSession.GradeColor(1f);
				}
				uint num7 = ImGui.ColorConvertFloat4ToU32(vector2);
				draw.AddCircleFilled(valueOrDefault5, 7f, col, 20);
				draw.AddCircle(valueOrDefault5, 6f, num7, 20, 2.5f);
				StringBuilder stringBuilder = new StringBuilder();
				if (roadHover.Length > 0f)
				{
					stringBuilder.Append(Loc.F("{0:0.0} m", roadHover.Length));
					radius = roadHover.Grade;
					if (radius.HasValue)
					{
						float valueOrDefault8 = radius.GetValueOrDefault();
						stringBuilder.Append(Loc.F(" · {0:+0.0;-0.0;0} %", valueOrDefault8 * 100f));
					}
					radius = roadHover.Radius;
					if (radius.HasValue)
					{
						float valueOrDefault9 = radius.GetValueOrDefault();
						if (valueOrDefault9 < 500f)
						{
							stringBuilder.Append(Loc.F(" · turn {0:0} m", valueOrDefault9));
						}
					}
				}
				else if (session.RoadDrawing)
				{
					stringBuilder.Append(Loc.T("Click to start the road here"));
				}
				StudioSession.RoadSnapTarget snap = roadHover.Snap;
				if ((object)snap != null)
				{
					StringBuilder stringBuilder2 = stringBuilder.Append('\n');
					string roadId = snap.RoadId;
					stringBuilder2.Append((roadId != null && roadId == session.SelectedRoadId) ? Loc.T("Closes the loop") : Loc.F("Meets {0}", snap.Label));
				}
				if (roadHover.Angled)
				{
					stringBuilder.Append('\n').Append(Loc.T("15° steps"));
				}
				if (roadHover.Level)
				{
					stringBuilder.Append('\n').Append(Loc.T("Same height"));
				}
				if (flag2)
				{
					stringBuilder.Append('\n').Append(Loc.F("Turn too tight for this road ({0:0.#} m < {1:0.#} m): its inner side folds", roadHover.Radius.Value, roadHover.HalfWidth));
				}
				else
				{
					radius = roadHover.Grade;
					if (radius.HasValue)
					{
						float valueOrDefault10 = radius.GetValueOrDefault();
						if (MathF.Abs(valueOrDefault10) >= 0.12f)
						{
							stringBuilder.Append('\n').Append(Loc.T("Steep: over 12 %"));
						}
					}
				}
				if (stringBuilder.Length > 0)
				{
					RoadLabel(draw, valueOrDefault5 + new Vector2(16f, 10f), stringBuilder.ToString(), num7);
				}
			}
		}
		if (session.RoadDrawing)
		{
			string text = Loc.T("Click: add a point · Double-click or Enter: finish · Backspace: remove the last point · Shift: 15° steps · Ctrl: same height · road ends attract the cursor");
			Vector2 vector3 = ImGui.CalcTextSize(text);
			Vector2 vector4 = new Vector2(((float)_pixelWidth - vector3.X) / 2f, (float)_pixelHeight - vector3.Y - 34f);
			draw.AddRectFilled(vector4 - new Vector2(10f, 6f), vector4 + vector3 + new Vector2(10f, 6f), U32(0.05f, 0.06f, 0.08f, 0.82f), 6f);
			draw.AddText(vector4, U32(0.9f, 0.93f, 0.97f), text);
		}
	}

	private void RoadLabel(ImDrawListPtr draw, Vector2 at, string text, uint color)
	{
		Vector2 vector = ImGui.CalcTextSize(text);
		Vector2 vector2 = new Vector2(7f, 5f);
		at.X = MathF.Min(at.X, (float)_pixelWidth - vector.X - vector2.X * 2f - 4f);
		at.Y = MathF.Min(at.Y, (float)_pixelHeight - vector.Y - vector2.Y * 2f - 4f);
		draw.AddRectFilled(at, at + vector + vector2 * 2f, U32(0.05f, 0.06f, 0.08f, 0.86f), 4f);
		draw.AddRect(at, at + vector + vector2 * 2f, color, 4f, ImDrawFlags.None, 1f);
		draw.AddText(at + vector2, U32(0.93f, 0.95f, 0.98f), text);
	}

	private void Navigate(float dt, double now)
	{
		SceneCamera camera = Session.Camera;
		Vector3 eye;
		if (_settleUntil > now)
		{
			PlacementGrid grid = Session.Grid;
			eye = camera.Eye;
			eye.Y = camera.Eye.Y + 400f;
			float? num = grid.Ground(eye, 0f, 1200f);
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				eye = camera.Eye;
				eye.Y = valueOrDefault + (_settleWalk ? 1.75f : 35f);
				camera.SetEye(eye);
				_settleUntil = 0.0;
			}
		}
		LookFromCursor();
		bool keys = KeysActive && !NativeInput.IsVirtualKeyDown(17) && Modal == null;
		QuietInput.Moving = keys;
		bool flag = keys && NativeInput.IsVirtualKeyDown(16);
		bool flag2 = keys && NativeInput.IsVirtualKeyDown(18);
		float num2 = Key(32u) - Key(30u);
		float num3 = Key(17u) - Key(31u);
		if (Navigation == NavigationMode.Fly)
		{
			float num4 = Math.Max(Key(18u), Key(57u)) - Math.Max(Key(16u), Key(46u));
			float speed = FlySpeed * (float)((!flag) ? 1 : 4) * (flag2 ? 0.2f : 1f);
			_keysMoving = num2 != 0f || num3 != 0f || num4 != 0f;
			if (_keysMoving)
			{
				camera.Move(new Vector3(num2, num4, num3), dt, speed);
			}
			return;
		}
		_keysMoving = false;
		eye = camera.Forward;
		eye.Y = 0f;
		Vector3 value = eye;
		value = ((value.LengthSquared() < 1E-06f) ? (-Vector3.UnitZ) : Vector3.Normalize(value));
		Vector3 vector = Vector3.Normalize(Vector3.Cross(value, Vector3.UnitY));
		Vector3 vector2 = value * num3 + vector * num2;
		if (vector2.LengthSquared() > 1f)
		{
			vector2 = Vector3.Normalize(vector2);
		}
		Vector3 vector3 = camera.Eye + vector2 * (4.2f * (flag ? 2.4f : 1f) * dt);
		PlacementGrid grid2 = Session.Grid;
		eye = vector3;
		eye.Y = vector3.Y - 1.75f + 0.6f;
		float? num5 = grid2.Ground(eye, 0f, 200f);
		if (num5.HasValue)
		{
			float valueOrDefault2 = num5.GetValueOrDefault();
			if (vector3.Y - 1.75f <= valueOrDefault2 + 0.05f && _verticalSpeed <= 0f)
			{
				vector3.Y = valueOrDefault2 + 1.75f;
				_verticalSpeed = 0f;
				if (Key(57u) > 0f)
				{
					_verticalSpeed = 5.5f;
				}
			}
			else
			{
				_verticalSpeed -= 18f * dt;
				vector3.Y = Math.Max(valueOrDefault2 + 1.75f, vector3.Y + _verticalSpeed * dt);
				if (vector3.Y <= valueOrDefault2 + 1.75f)
				{
					_verticalSpeed = 0f;
				}
			}
		}
		else
		{
			_verticalSpeed = 0f;
		}
		camera.SetEye(vector3);
		float Key(uint scan)
		{
			return (keys && NativeInput.IsScanDown(scan)) ? 1 : 0;
		}
	}

	public void SettleOnGround(bool walk)
	{
		_settleUntil = _clock.Elapsed.TotalSeconds + 12.0;
		_settleWalk = walk;
	}

	private void LookFromCursor()
	{
		if (!_looking || !_lookPolled)
		{
			return;
		}
		if ((_lookButton != 0 && !NativeInput.IsVirtualKeyDown(_lookButton)) || !NativeInput.IsForeground(_window))
		{
			StopLook();
		}
		else if (!Ai.Locked && Modal == null)
		{
			NativeInput.Point point = NativeInput.Cursor();
			float num = point.X - _lookAnchor.X;
			float num2 = point.Y - _lookAnchor.Y;
			if (num != 0f || num2 != 0f)
			{
				Session.Camera.Orbit((0f - num) * 0.0035f, num2 * 0.0035f);
				NativeInput.MoveCursor(_lookAnchor);
			}
		}
	}

	private void StartLook()
	{
		_looking = true;
		_lookAnchor = NativeInput.Cursor();
		NativeInput.SetCursorVisible(visible: false);
		_lookPolled = PerfSwitches.On("look-poll");
		_lookButton = (NativeInput.IsVirtualKeyDown(2) ? 2 : (NativeInput.IsVirtualKeyDown(1) ? 1 : 0));
		if (_lookPolled)
		{
			_panel.PointerMoved -= _moved;
			LookChanged?.Invoke(obj: true);
		}
	}

	public void HoldKeeper()
	{
		if (_keeper == null)
		{
			return;
		}
		lock (_frameGate)
		{
			Interlocked.Increment(ref _keeperHolds);
		}
	}

	public void ReleaseKeeper()
	{
		if (_keeper != null)
		{
			Interlocked.Decrement(ref _keeperHolds);
		}
	}

	private void StartKeeper()
	{
		if (_keeper == null && PerfSwitches.On("view-keeper") && PerfSwitches.On("frame-loop") && PerfSwitches.On("look-poll"))
		{
			_keeperRun = true;
			_keeper = new Thread(Keep)
			{
				IsBackground = true,
				Name = "NCWE view keeper"
			};
			_keeper.Start();
		}
	}

	private bool KeepEligible()
	{
		if (DeviceLost == null && Modal == null && !Ai.Locked)
		{
			RouteProfiler route = Route;
			if ((route == null || route.Done) && _looking)
			{
				return _lookPolled;
			}
		}
		return false;
	}

	private void Keep()
	{
		int num = GC.CollectionCount(2);
		long num2 = GC.GetGCMemoryInfo(GCKind.Background).Index;
		long num3 = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
		bool flag = false;
		bool flag2 = false;
		long num4 = 0L;
		while (_keeperRun)
		{
			Thread.Sleep(3);
			int num5 = GC.CollectionCount(2);
			if (!flag)
			{
				if (num5 == num)
				{
					flag2 = false;
					continue;
				}
				num = num5;
				long index = GC.GetGCMemoryInfo(GCKind.Background).Index;
				long index2 = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
				if (index != num2 || index2 != num3)
				{
					num2 = index;
					num3 = index2;
					continue;
				}
				flag = true;
				num4 = Environment.TickCount64;
			}
			else
			{
				long index3 = GC.GetGCMemoryInfo(GCKind.Background).Index;
				if (index3 != num2 || Environment.TickCount64 - num4 > 5000)
				{
					num2 = index3;
					num3 = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
					flag = false;
					flag2 = false;
					continue;
				}
			}
			if (!_keepEligible || Stopwatch.GetElapsedTime(Volatile.Read(in _frameEndedTicks)).TotalMilliseconds < 30.0 || !Monitor.TryEnter(_frameGate))
			{
				continue;
			}
			try
			{
				if (Volatile.Read(in _keeperHolds) == 0 && !(Stopwatch.GetElapsedTime(Volatile.Read(in _frameEndedTicks)).TotalMilliseconds < 30.0))
				{
					KeepView();
					Interlocked.Increment(ref _keptFrames);
					if (!flag2)
					{
						flag2 = true;
						Interlocked.Increment(ref _keptSpells);
					}
				}
			}
			catch (Exception ex) when (!(ex is OutOfMemoryException))
			{
				_keeperRun = false;
				App.TraceLine("The view keeper stopped: " + ex);
			}
			finally
			{
				Monitor.Exit(_frameGate);
			}
		}
	}

	private void KeepView()
	{
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		float seconds = (float)Math.Clamp(totalSeconds - _last, 0.0, 0.05);
		_last = totalSeconds;
		SceneCamera camera = Session.Camera;
		bool flag = NativeInput.IsForeground(_window);
		if (((_looking && _lookPolled) & flag) && (_lookButton == 0 || NativeInput.IsVirtualKeyDown(_lookButton)))
		{
			NativeInput.Point point = NativeInput.Cursor();
			float num = point.X - _lookAnchor.X;
			float num2 = point.Y - _lookAnchor.Y;
			if (num != 0f || num2 != 0f)
			{
				camera.Orbit((0f - num) * 0.0035f, num2 * 0.0035f);
				NativeInput.MoveCursor(_lookAnchor);
			}
		}
		if (((Navigation == NavigationMode.Fly) & flag) && KeyboardEnabled && (PointerOverViewport || _looking) && !NativeInput.IsVirtualKeyDown(17))
		{
			float num3 = Key(32u) - Key(30u);
			float num4 = Key(17u) - Key(31u);
			float num5 = Math.Max(Key(18u), Key(57u)) - Math.Max(Key(16u), Key(46u));
			float speed = FlySpeed * (float)((!NativeInput.IsVirtualKeyDown(16)) ? 1 : 4) * (NativeInput.IsVirtualKeyDown(18) ? 0.2f : 1f);
			if (num3 != 0f || num4 != 0f || num5 != 0f)
			{
				camera.Move(new Vector3(num3, num5, num4), seconds, speed);
			}
		}
		Renderer.RenderScene(camera, 1u, Array.Empty<bool>());
		Renderer.PresentSceneAsBackground();
		Renderer.Present();
		PresentLog.Mark();
		static float Key(uint scan)
		{
			return NativeInput.IsScanDown(scan) ? 1 : 0;
		}
	}

	public Vector2 ToPixels(Point p)
	{
		return new Vector2((float)p.X * _scaleX, (float)p.Y * _scaleY);
	}

	private Vector2 Pixels(PointerRoutedEventArgs e)
	{
		Point position = e.GetCurrentPoint(_panel).Position;
		return new Vector2((float)position.X * _scaleX, (float)position.Y * _scaleY);
	}

	private void FeedImGui(Vector2 position, int button = -1, bool down = false)
	{
		if (_overlay != null)
		{
			ImGui.SetCurrentContext(_overlay.ImGuiContext);
			ImGuiIOPtr iO = ImGui.GetIO();
			iO.AddMousePosEvent(position.X, position.Y);
			if (button >= 0)
			{
				iO.AddMouseButtonEvent(button, down);
			}
		}
	}

	private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
	{
		PointerPoint currentPoint = e.GetCurrentPoint(_panel);
		Vector2 vector = Pixels(e);
		_pointer = (_lastPointer = vector);
		_simulatedKeys = null;
		if (Ai.Locked)
		{
			if (currentPoint.Properties.IsLeftButtonPressed && Ai.TakeBackHit(vector))
			{
				TakeBackControl();
			}
			e.Handled = true;
			return;
		}
		if (Modal != null)
		{
			if (currentPoint.Properties.IsLeftButtonPressed)
			{
				ConfirmModal();
			}
			else if (currentPoint.Properties.IsRightButtonPressed)
			{
				CancelModal();
			}
			e.Handled = true;
			return;
		}
		_panel.CapturePointer(e.Pointer);
		if (currentPoint.Properties.IsRightButtonPressed && !_looking)
		{
			StartLook();
		}
		else
		{
			bool flag = currentPoint.Properties.IsLeftButtonPressed && VertexSnapHeld;
			if (flag)
			{
				EditorTool tool = Tool;
				bool flag2 = (((uint)(tool - 4) <= 1u || (uint)(tool - 7) <= 2u) ? true : false);
				flag = !flag2;
			}
			if (flag)
			{
				ScenePlacement selected = Session.Selected;
				if ((object)selected != null && selected.CanEdit && !selected.Deleted && !Session.IsLocked(selected.Id))
				{
					_leftDown = true;
					_leftDragging = false;
					_pressPosition = vector;
					_gizmoCaptured = true;
					_vertexDrag = true;
					_vertexTarget = null;
					_vertexSource = Session.SnapPoint(vector, ViewportPixels, selected: true, 40f)?.Point ?? (Session.Preview ?? selected.Transform).ViewMatrix.Translation;
					goto IL_03d0;
				}
			}
			if (currentPoint.Properties.IsLeftButtonPressed)
			{
				_leftDown = true;
				_leftDragging = false;
				_pressPosition = vector;
				_gizmoCaptured = GizmoHot;
				if (Session.MeshEditing && !_gizmoCaptured)
				{
					if (Session.MeshTool == MeshEditTool.Cut)
					{
						_meshCutting = Session.BeginMeshCut(vector, ViewportPixels);
						_gizmoCaptured = true;
					}
					else
					{
						_meshMarquee = true;
						_gizmoCaptured = true;
						_marqueeDragging = false;
					}
					FeedImGui(vector, 0, down: true);
					e.Handled = true;
					return;
				}
				_trafficDrag = Tool == EditorTool.Traffic && !_gizmoCaptured && !NativeInput.IsVirtualKeyDown(18) && Session.BeginTrafficDrag(vector, ViewportPixels);
				_trafficDragMoved = false;
				if (_trafficDrag)
				{
					_gizmoCaptured = true;
				}
				_terrainStroking = Tool == EditorTool.Terrain && !_gizmoCaptured && Session.BeginTerrainStroke(NativeInput.IsVirtualKeyDown(18));
				if (_terrainStroking)
				{
					_gizmoCaptured = true;
				}
				_roadPress = Tool == EditorTool.Road && !_gizmoCaptured && Session.BeginRoadDrag(vector, ViewportPixels);
				_roadPressMoved = false;
				if (_roadPress)
				{
					_gizmoCaptured = true;
				}
				flag = !_gizmoCaptured;
				if (flag)
				{
					EditorTool tool = Tool;
					bool flag2 = (((uint)(tool - 4) <= 1u || (uint)(tool - 7) <= 3u) ? true : false);
					flag = !flag2;
				}
				_marquee = flag && NativeInput.IsVirtualKeyDown(16);
				_marqueeDragging = false;
				FeedImGui(vector, 0, down: true);
			}
			else if (currentPoint.Properties.IsMiddleButtonPressed)
			{
				_middleDown = true;
			}
		}
		goto IL_03d0;
		IL_03d0:
		e.Handled = true;
	}

	private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
	{
		Vector2 vector = (_pointer = Pixels(e));
		_simulatedKeys = null;
		if (Ai.Locked || Modal != null)
		{
			_lastPointer = vector;
			e.Handled = true;
			return;
		}
		SceneCamera camera = Session.Camera;
		if (_looking)
		{
			NativeInput.Point point = NativeInput.Cursor();
			float num = point.X - _lookAnchor.X;
			float num2 = point.Y - _lookAnchor.Y;
			if (num != 0f || num2 != 0f)
			{
				camera.Orbit((0f - num) * 0.0035f, num2 * 0.0035f);
				NativeInput.MoveCursor(_lookAnchor);
			}
		}
		else
		{
			if (_vertexDrag)
			{
				Vector3? vertexSource = _vertexSource;
				if (vertexSource.HasValue)
				{
					Vector3 valueOrDefault = vertexSource.GetValueOrDefault();
					_vertexTarget = Session.SnapPoint(vector, ViewportPixels, selected: false);
					(Vector3, bool)? vertexTarget = _vertexTarget;
					if (vertexTarget.HasValue)
					{
						(Vector3, bool) valueOrDefault2 = vertexTarget.GetValueOrDefault();
						Session.PreviewMove(valueOrDefault2.Item1 - valueOrDefault);
					}
					goto IL_0396;
				}
			}
			if (_leftDown && _meshCutting)
			{
				Session.UpdateMeshCut(vector, ViewportPixels);
			}
			else if (_leftDown && _meshMarquee)
			{
				if (!_marqueeDragging && Vector2.Distance(vector, _pressPosition) > 4f)
				{
					_marqueeDragging = true;
				}
			}
			else if (_leftDown && _trafficDrag)
			{
				if (!_trafficDragMoved && Vector2.Distance(vector, _pressPosition) > 4f)
				{
					_trafficDragMoved = true;
				}
				if (_trafficDragMoved)
				{
					Session.UpdateTrafficDrag(vector, ViewportPixels, NativeInput.IsVirtualKeyDown(16), NativeInput.IsVirtualKeyDown(17));
				}
			}
			else if (_leftDown && _roadPress)
			{
				if (!_roadPressMoved && Vector2.Distance(vector, _pressPosition) > 3f)
				{
					_roadPressMoved = true;
				}
				if (_roadPressMoved)
				{
					Session.UpdateRoadDrag(vector, ViewportPixels, NativeInput.IsVirtualKeyDown(17));
				}
			}
			else if (_leftDown && _marquee)
			{
				if (!_marqueeDragging && Vector2.Distance(vector, _pressPosition) > 4f)
				{
					_marqueeDragging = true;
				}
			}
			else if (_leftDown && !_gizmoCaptured)
			{
				if (!_leftDragging && Vector2.Distance(vector, _pressPosition) > 5f)
				{
					_leftDragging = true;
				}
				if (_leftDragging)
				{
					Vector2 vector2 = vector - _lastPointer;
					camera.Orbit((0f - vector2.X) * 0.0035f, vector2.Y * 0.0035f);
				}
			}
			else if (_middleDown)
			{
				Vector2 vector3 = vector - _lastPointer;
				Vector3 forward = camera.Forward;
				Vector3 vector4 = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
				Vector3 vector5 = Vector3.Cross(vector4, forward);
				float num3 = Math.Max(0.02f, FlySpeed * 0.006f);
				camera.SetEye(camera.Eye + (-vector4 * vector3.X + vector5 * vector3.Y) * num3);
			}
		}
		goto IL_0396;
		IL_0396:
		_lastPointer = vector;
		FeedImGui(vector);
		e.Handled = true;
	}

	private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
	{
		PointerPoint currentPoint = e.GetCurrentPoint(_panel);
		Vector2 vector = Pixels(e);
		if (Ai.Locked)
		{
			e.Handled = true;
			return;
		}
		if (_looking && !currentPoint.Properties.IsRightButtonPressed)
		{
			StopLook();
		}
		if (_leftDown && !currentPoint.Properties.IsLeftButtonPressed && _vertexDrag)
		{
			(Vector3, bool)? vertexTarget = _vertexTarget;
			if (vertexTarget.HasValue)
			{
				Session.CommitPreview();
			}
			else
			{
				Session.CancelPreview();
			}
			StudioSession session = Session;
			vertexTarget = _vertexTarget;
			string status;
			if (!vertexTarget.HasValue || !vertexTarget.GetValueOrDefault().Item2)
			{
				vertexTarget = _vertexTarget;
				status = (vertexTarget.HasValue ? Loc.T("Placed on the surface.") : Session.Status);
			}
			else
			{
				status = Loc.T("Snapped onto the vertex.");
			}
			session.Status = status;
			_vertexDrag = false;
			_vertexSource = null;
			_vertexTarget = null;
			_leftDown = (_leftDragging = (_gizmoCaptured = false));
		}
		if (_terrainStroking && !currentPoint.Properties.IsLeftButtonPressed)
		{
			Session.EndTerrainStroke();
			_terrainStroking = false;
		}
		if (_leftDown && !currentPoint.Properties.IsLeftButtonPressed && (_meshCutting || _meshMarquee))
		{
			FeedImGui(vector, 0);
			bool additive = NativeInput.IsVirtualKeyDown(16);
			bool subtract = NativeInput.IsVirtualKeyDown(17);
			if (_meshCutting)
			{
				Session.EndMeshCut();
			}
			else if (_marqueeDragging)
			{
				Session.MeshEditRectangle(_pressPosition, vector, ViewportPixels, additive, subtract);
			}
			else
			{
				Session.MeshEditClick(vector, ViewportPixels, additive, subtract);
			}
			_meshCutting = (_meshMarquee = false);
			_leftDown = (_leftDragging = (_gizmoCaptured = (_marquee = (_marqueeDragging = false))));
		}
		if (_leftDown && !currentPoint.Properties.IsLeftButtonPressed && _roadPress)
		{
			FeedImGui(vector, 0);
			Session.EndRoadDrag(_roadPressMoved);
			_roadPress = (_roadPressMoved = false);
			_leftDown = (_leftDragging = (_gizmoCaptured = (_marquee = (_marqueeDragging = false))));
		}
		if (_leftDown && !currentPoint.Properties.IsLeftButtonPressed && _trafficDrag)
		{
			FeedImGui(vector, 0);
			if (_trafficDragMoved)
			{
				Session.EndTrafficDrag();
			}
			else
			{
				Session.CancelTrafficDrag();
				Session.TrafficClick(vector, ViewportPixels, NativeInput.IsVirtualKeyDown(17), NativeInput.IsVirtualKeyDown(18));
			}
			_trafficDrag = (_trafficDragMoved = false);
			_leftDown = (_leftDragging = (_gizmoCaptured = (_marquee = (_marqueeDragging = false))));
		}
		if (_leftDown && !currentPoint.Properties.IsLeftButtonPressed)
		{
			FeedImGui(vector, 0);
			if (_marquee)
			{
				bool additive2 = NativeInput.IsVirtualKeyDown(17);
				if (_marqueeDragging)
				{
					Session.SelectInRectangle(_pressPosition, vector, ViewportPixels, additive2);
				}
				else
				{
					Session.Pick(vector, ViewportPixels, additive: true, PickDecals);
				}
			}
			else if (Tool == EditorTool.Note && _leftDragging && !_gizmoCaptured)
			{
				Session.NoteDrag(_pressPosition, vector, ViewportPixels);
			}
			else if (!_leftDragging && !_gizmoCaptured)
			{
				if (Tool == EditorTool.Place)
				{
					PlaceRequested?.Invoke(Session.PlacementPoint(vector, ViewportPixels));
				}
				else if (Tool == EditorTool.Road)
				{
					Session.RoadClick(vector, ViewportPixels, NativeInput.IsVirtualKeyDown(16), NativeInput.IsVirtualKeyDown(17));
				}
				else if (Tool == EditorTool.Elevator)
				{
					Session.ElevatorClick(vector, ViewportPixels);
				}
				else if (Tool == EditorTool.Traffic)
				{
					Session.TrafficClick(vector, ViewportPixels, NativeInput.IsVirtualKeyDown(17), NativeInput.IsVirtualKeyDown(18));
				}
				else if (Tool == EditorTool.Element && (object)Session.ArmedElement != null)
				{
					Session.PlaceElement(vector, ViewportPixels);
				}
				else if (Tool != EditorTool.Terrain)
				{
					if (Tool == EditorTool.Note)
					{
						Session.NoteClick(vector, ViewportPixels, NativeInput.IsVirtualKeyDown(17));
					}
					else
					{
						Session.Pick(vector, ViewportPixels, NativeInput.IsVirtualKeyDown(17), PickDecals);
					}
				}
			}
			_leftDown = (_leftDragging = (_gizmoCaptured = (_marquee = (_marqueeDragging = false))));
		}
		if (!currentPoint.Properties.IsMiddleButtonPressed)
		{
			_middleDown = false;
		}
		if (!_looking && !_leftDown && !_middleDown)
		{
			_panel.ReleasePointerCapture(e.Pointer);
		}
		e.Handled = true;
	}

	private void OnPointerWheel(object sender, PointerRoutedEventArgs e)
	{
		if (Ai.Locked || Modal != null)
		{
			e.Handled = true;
			return;
		}
		int mouseWheelDelta = e.GetCurrentPoint(_panel).Properties.MouseWheelDelta;
		if (Tool == EditorTool.Terrain && NativeInput.IsVirtualKeyDown(16))
		{
			if (NativeInput.IsVirtualKeyDown(17))
			{
				Session.ScaleTerrainStrength(MathF.Exp((float)mouseWheelDelta / 120f * 0.15f));
			}
			else
			{
				Session.ResizeTerrainBrush(MathF.Exp((float)mouseWheelDelta / 120f * 0.12f));
			}
			e.Handled = true;
		}
		else
		{
			Wheel(mouseWheelDelta, e.KeyModifiers.HasFlag(VirtualKeyModifiers.Control) || NativeInput.IsVirtualKeyDown(17));
			e.Handled = true;
		}
	}

	public void Wheel(int delta, bool control)
	{
		if (control)
		{
			_fieldOfViewWheel += delta;
			int num = _fieldOfViewWheel / 120;
			if (num != 0)
			{
				_fieldOfViewWheel -= num * 120;
				Session.Camera.FieldOfView = MathF.Round(Session.Camera.FieldOfView / 5f) * 5f - (float)(num * 5);
				FieldOfViewChanged?.Invoke();
			}
		}
		else
		{
			FlySpeed = Math.Clamp(FlySpeed * MathF.Exp((float)delta / 120f * 0.15f), 0.5f, 800f);
		}
	}

	public void LockForAgent(string client, string? reason)
	{
		EndInteractions();
		Ai.Lock(client, reason);
	}

	public void TakeBackControl()
	{
		if (Ai.Locked)
		{
			Ai.Release("user");
			Session.Status = Loc.T("You have the view back.");
		}
	}

	private void StopLook()
	{
		if (_looking)
		{
			_looking = false;
			NativeInput.SetCursorVisible(visible: true);
			if (_lookPolled)
			{
				_lookPolled = false;
				_panel.PointerMoved -= _moved;
				_panel.PointerMoved += _moved;
				LookChanged?.Invoke(obj: false);
			}
		}
	}

	public void EndInteractions()
	{
		CancelModal();
		StopLook();
		_leftDown = (_leftDragging = (_middleDown = (_gizmoCaptured = (_marquee = (_marqueeDragging = false)))));
		if (_terrainStroking)
		{
			Session.EndTerrainStroke();
			_terrainStroking = false;
		}
		if (_roadPress)
		{
			Session.CancelRoadDrag();
			_roadPress = (_roadPressMoved = false);
		}
		if (_vertexDrag)
		{
			Session.CancelPreview();
			_vertexDrag = false;
			_vertexSource = null;
			_vertexTarget = null;
		}
		if (_meshCutting)
		{
			Session.CancelMeshCut();
			_meshCutting = false;
		}
		_meshMarquee = false;
		if (_meshGizmoDragging)
		{
			Session.MeshEditCancelPreview();
			_meshGizmoDragging = false;
			_pivotNow = null;
		}
		if (_overlay != null)
		{
			FeedImGui(_pointer, 0);
		}
	}

	public void Dispose()
	{
		_frames = false;
		_pace?.Stop();
		_keeperRun = false;
		_keeper?.Join(500);
		CompositionTarget.Rendering -= OnRendering;
		StopLook();
		QuietInput.Uninstall();
		SwapChainPanels.Detach(_panel);
		_overlay?.Dispose();
		_overlay = null;
		Session.Dispose();
		Renderer.Dispose();
	}

	public bool BeginModal(ModalKind kind, bool simulated = false)
	{
		ModalTransform modal = Modal;
		if (modal != null)
		{
			modal.SetKind(kind);
			return true;
		}
		if (!CanStartModal)
		{
			return false;
		}
		_modalMesh = Session.MeshEditing;
		Matrix4x4 pivot = (_modalMesh ? Matrix4x4.CreateTranslation(Session.MeshSelectionCenter.Value) : (Session.GizmoPivot(local: true) ?? Session.Selected.Transform.ViewMatrix));
		Modal = new ModalTransform(kind, pivot, PointerOverViewport ? _pointer : (ViewportPixels / 2f));
		_modalCursor = NativeInput.Cursor();
		_modalSelection = Session.SelectionVersion;
		_modalSimulated = simulated;
		_modalPending = default;
		_modalSnapping = false;
		_modalReadout = "";
		App.Breadcrumb("modal " + kind);
		return true;
	}

	internal void SimulateModalPointer(Vector2 delta)
	{
		_modalPending += delta;
	}

	public bool ModalKey(VirtualKey key, bool shift)
	{
		ModalTransform modal = Modal;
		if (modal == null)
		{
			return false;
		}
		switch (key)
		{
		case VirtualKey.Enter:
			ConfirmModal();
			break;
		case VirtualKey.Escape:
			CancelModal();
			break;
		case VirtualKey.X:
			modal.PressAxis(0, shift);
			break;
		case VirtualKey.Y:
			modal.PressAxis(1, shift);
			break;
		case VirtualKey.Z:
			modal.PressAxis(2, shift);
			break;
		case VirtualKey.G:
			modal.SetKind(ModalKind.Move);
			break;
		case VirtualKey.R:
			modal.SetKind(ModalKind.Rotate);
			break;
		case VirtualKey.S:
			modal.SetKind(ModalKind.Scale);
			break;
		case VirtualKey.Back:
			modal.Backspace();
			break;
		default:
		{
			char? c = TypedCharacter(key, shift);
			if (c.HasValue)
			{
				char valueOrDefault = c.GetValueOrDefault();
				modal.Type(valueOrDefault);
			}
			break;
		}
		}
		return true;
	}

	private static char? TypedCharacter(VirtualKey key, bool shift)
	{
		if (key >= VirtualKey.NumberPad0 && key <= VirtualKey.NumberPad9)
		{
			return (char)(48 + (key - 96));
		}
		switch (key)
		{
		case VirtualKey.Decimal:
			return '.';
		case VirtualKey.Subtract:
			return '-';
		default:
		{
			char c = NativeInput.VirtualKeyChar((int)key);
			bool flag = !shift;
			if (flag)
			{
				bool flag2;
				switch (c)
				{
				case ',':
				case '-':
				case '.':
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
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = flag2;
			}
			if (flag)
			{
				return c;
			}
			if (key >= VirtualKey.Number0 && key <= VirtualKey.Number9)
			{
				return (char)(48 + (key - 48));
			}
			return null;
		}
		}
	}

	public void ConfirmModal()
	{
		if (Modal != null)
		{
			Modal = null;
			if (_modalMesh)
			{
				Session.MeshEditCommitTransform();
			}
			else
			{
				Session.CommitPreview();
			}
			if (_modalSnapping)
			{
				Session.EndObjectSnap();
			}
			_modalSnapping = false;
			if (_modalReadout.Length > 0 && Session.Error.Length == 0)
			{
				Session.Status = _modalReadout;
			}
		}
	}

	public void CancelModal()
	{
		if (Modal != null)
		{
			Modal = null;
			if (_modalMesh)
			{
				Session.MeshEditCancelPreview();
			}
			else
			{
				Session.CancelPreview();
			}
			if (_modalSnapping)
			{
				Session.EndObjectSnap();
			}
			_modalSnapping = false;
			Session.Status = Loc.T("Transform cancelled: nothing changed.");
		}
	}

	private void UpdateModal(ImDrawListPtr draw)
	{
		ModalTransform modal = Modal;
		if (modal == null)
		{
			return;
		}
		if (Ai.Locked || Session.SelectionVersion != _modalSelection || !ModalSelectionOk)
		{
			CancelModal();
			return;
		}
		CameraFrame frame = Session.Camera.GetFrame((float)_pixelWidth / (float)_pixelHeight, Renderer.CameraRelative);
		Vector2 modalPending = _modalPending;
		_modalPending = default;
		if (!_modalSimulated)
		{
			NativeInput.Point modalCursor = NativeInput.Cursor();
			if (NativeInput.IsForeground(_window))
			{
				modalPending += new Vector2(modalCursor.X - _modalCursor.X, modalCursor.Y - _modalCursor.Y);
			}
			_modalCursor = modalCursor;
		}
		bool precise = !_modalSimulated && NativeInput.IsVirtualKeyDown(16);
		bool flag = !_modalSimulated && NativeInput.IsVirtualKeyDown(17);
		bool flag2 = !_modalSimulated && NativeInput.IsVirtualKeyDown(18);
		float? num = ((Snap != flag) ? new float?(modal.Kind switch
		{
			ModalKind.Rotate => RotateSnap, 
			ModalKind.Scale => 0.1f, 
			_ => _modalMesh ? Math.Min(TranslateSnap, 0.05f) : TranslateSnap, 
		}) : ((float?)null));
		float? step = num;
		Matrix4x4 matrix4x = modal.Update(frame, ViewportPixels, modalPending, precise, step);
		if (modal.Kind == ModalKind.Move && !_modalMesh && SnapObjects && !flag2 && !modal.Local && !modal.TypedValue.HasValue)
		{
			if (!_modalSnapping)
			{
				Session.BeginObjectSnap();
				_modalSnapping = true;
			}
			Vector3 move = matrix4x.Translation - modal.Start.Translation;
			float threshold = Math.Clamp(Vector3.Distance(Session.Camera.Eye, modal.Start.Translation) * 0.012f, 0.03f, 1f);
			matrix4x.Translation = modal.Start.Translation + Session.SnapMove(move, threshold);
		}
		if (_modalMesh)
		{
			if (Matrix4x4.Invert(modal.Start, out var result))
			{
				Session.MeshEditPreviewTransform(result * matrix4x);
			}
		}
		else
		{
			Session.PreviewPivot(modal.Start, matrix4x);
		}
		_modalReadout = ModalReadout(modal, Coordinates.ViewToGame(matrix4x.Translation - modal.Start.Translation));
		DrawModal(draw, modal, frame, matrix4x);
	}

	private static string ModalReadout(ModalTransform modal, Vector3 moved)
	{
		string text = modal.Kind switch
		{
			ModalKind.Rotate => Loc.T("Turning"), 
			ModalKind.Scale => Loc.T("Scaling"), 
			_ => Loc.T("Moving"), 
		};
		string text2 = modal.Axis switch
		{
			0 => "YZ", 
			1 => "XZ", 
			2 => "XY", 
			_ => "", 
		};
		string text3;
		if (modal.Axis >= 0)
		{
			if (modal.Kind != ModalKind.Rotate)
			{
				if (modal.Plane)
				{
					text3 = (modal.Local ? Loc.F("in its own {0} plane", text2) : Loc.F("in the {0} plane", text2));
				}
				else
				{
					text3 = (modal.Local ? Loc.F("along its own {0} axis", AxisNames[modal.Axis]) : Loc.F("along {0}", AxisNames[modal.Axis]));
				}
			}
			else
			{
				text3 = (modal.Local ? Loc.F("about its own {0} axis", AxisNames[modal.Axis]) : Loc.F("about {0}", AxisNames[modal.Axis]));
			}
		}
		else
		{
			text3 = ((modal.Kind == ModalKind.Rotate) ? Loc.T("about the line of sight") : "");
		}
		string text4;
		switch (modal.Kind)
		{
		case ModalKind.Rotate:
			text4 = string.Format(Loc.Culture, "{0:0.0}°", modal.Degrees);
			break;
		case ModalKind.Scale:
			text4 = string.Format(Loc.Culture, "× {0:0.000}", modal.Factor);
			break;
		default:
		{
			if (modal.Axis < 0 || modal.Plane || modal.Local)
			{
				text4 = ((modal.Axis < 0 || modal.Plane) ? string.Format(Loc.Culture, "X {0:0.00}   Y {1:0.00}   Z {2:0.00} m", moved.X, moved.Y, moved.Z) : string.Format(Loc.Culture, "{0:0.00} m", Vector3.Dot(Coordinates.GameToView(moved), modal.Direction(modal.Axis))));
				break;
			}
			IFormatProvider culture = Loc.Culture;
			text4 = string.Format(culture, "{0:0.00} m", modal.Axis switch
			{
				0 => moved.X, 
				1 => moved.Y, 
				_ => moved.Z, 
			});
			break;
		}
		}
		string text5 = text4;
		return text + ((text3.Length > 0) ? (" · " + text3) : "") + " · " + text5;
	}

	private void DrawModal(ImDrawListPtr draw, ModalTransform modal, CameraFrame frame, Matrix4x4 now)
	{
		Vector2 viewportPixels = ViewportPixels;
		Matrix4x4 viewProjection = frame.ViewProjection;
		Vector3 vector = now.Translation - frame.Origin;
		uint col = U32(0f, 0f, 0f, 0.55f);
		Vector2? vector3;
		if (modal.Axis >= 0)
		{
			for (int i = 0; i < 3; i++)
			{
				if (i == modal.Axis == (modal.Plane && modal.Kind != ModalKind.Rotate))
				{
					continue;
				}
				Vector3 vector2 = modal.Direction(i);
				uint col2 = ImGui.ColorConvertFloat4ToU32(AxisColors[i]);
				float[] axisSides = AxisSides;
				foreach (float num in axisSides)
				{
					float[] axisReaches = AxisReaches;
					foreach (float num2 in axisReaches)
					{
						vector3 = ModalTransform.Project(vector, viewProjection, viewportPixels);
						if (vector3.HasValue)
						{
							Vector2 valueOrDefault = vector3.GetValueOrDefault();
							vector3 = ModalTransform.Project(vector + vector2 * (num2 * num), viewProjection, viewportPixels);
							if (vector3.HasValue)
							{
								Vector2 valueOrDefault2 = vector3.GetValueOrDefault();
								draw.AddLine(valueOrDefault, valueOrDefault2, col, 3.5f);
								draw.AddLine(valueOrDefault, valueOrDefault2, col2, 1.6f);
								break;
							}
						}
					}
				}
			}
		}
		uint col3 = ImGui.ColorConvertFloat4ToU32((modal.Axis >= 0 && (!modal.Plane || modal.Kind == ModalKind.Rotate)) ? AxisColors[modal.Axis] : new Vector4(1f, 0.78f, 0.18f, 1f));
		vector3 = ModalTransform.Project(vector, viewProjection, viewportPixels);
		if (vector3.HasValue)
		{
			Vector2 valueOrDefault3 = vector3.GetValueOrDefault();
			if (modal.Kind != ModalKind.Move && !modal.TypedValue.HasValue)
			{
				draw.AddLine(valueOrDefault3, modal.Pointer, col, 3f);
				draw.AddLine(valueOrDefault3, modal.Pointer, U32(1f, 1f, 1f, 0.75f), 1f);
			}
			draw.AddCircleFilled(valueOrDefault3, 5.5f, col, 16);
			draw.AddCircleFilled(valueOrDefault3, 4f, col3, 16);
		}
		string text = ((modal.Typed.Length > 0) ? ("   [ " + modal.Typed + " ]") : "");
		string text2 = _modalReadout + text;
		string text3 = Loc.T("X Y Z: one axis (again: the object's own) · Shift + X Y Z: the plane without it · digits: exact amount · click or Enter: keep · right click or Esc: cancel");
		Vector2 vector4 = ImGui.CalcTextSize(text2);
		Vector2 vector5 = ImGui.CalcTextSize(text3);
		float num3 = MathF.Max(vector4.X, vector5.X);
		Vector2 vector6 = new Vector2(((float)_pixelWidth - num3) / 2f, (float)_pixelHeight - vector4.Y - vector5.Y - 112f);
		draw.AddRectFilled(vector6 - new Vector2(12f, 8f), vector6 + new Vector2(num3 + 12f, vector4.Y + vector5.Y + 14f), U32(0.05f, 0.06f, 0.08f, 0.86f), 6f);
		draw.AddRect(vector6 - new Vector2(12f, 8f), vector6 + new Vector2(num3 + 12f, vector4.Y + vector5.Y + 14f), col3, 6f, ImDrawFlags.None, 1f);
		draw.AddText(vector6 + new Vector2((num3 - vector4.X) / 2f, 0f), col3, text2);
		draw.AddText(vector6 + new Vector2((num3 - vector5.X) / 2f, vector4.Y + 6f), U32(0.82f, 0.85f, 0.9f), text3);
	}
}
