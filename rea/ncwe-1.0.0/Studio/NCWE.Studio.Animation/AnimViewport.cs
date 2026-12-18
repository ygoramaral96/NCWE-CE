using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;
using NCWE.Core.Animation;
using NCWE.Core.Puppets;
using NCWE.Formats;
using NCWE.Formats.Puppets;
using NCWE.Render;
using NCWE.Studio.Viewport;
using SharpGen.Runtime;
using Vortice.DXGI;
using Windows.Foundation;

namespace NCWE.Studio.Animation;

internal sealed class AnimViewport : IDisposable
{
	private readonly SwapChainPanel _panel;

	private readonly D3DRenderer _renderer;

	private readonly GameArchiveIndex _index;

	private readonly SceneCamera _camera = new SceneCamera
	{
		Pitch = 0.18f,
		Yaw = 0.6f,
		Distance = 3.6f
	};

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private static readonly Dictionary<AnimBody, Task<PuppetModel>> Models = new Dictionary<AnimBody, Task<PuppetModel>>();

	private PuppetModel? _model;

	private PuppetPose? _pose;

	private RigPoseBinder? _binder;

	private RigAnimation? _rest;

	private AnimBody _body;

	private bool _dragging;

	private bool _panning;

	private bool _moved;

	private Point _last;

	private Point _pressed;

	private double _lastTime;

	private double _fpsSince;

	private int _fpsFrames;

	private readonly int _gen0 = GC.CollectionCount(0);

	private readonly int _gen2 = GC.CollectionCount(2);

	private double _worst;

	private double _worstSince;

	private static readonly Vector4 GridMinor = new Vector4(1f, 1f, 1f, 0.05f);

	private static readonly Vector4 GridMajor = new Vector4(1f, 1f, 1f, 0.13f);

	private static readonly Vector4 Bone = new Vector4(0.35f, 0.85f, 1f, 0.9f);

	private static readonly Vector4 Selected = new Vector4(1f, 0.62f, 0.2f, 1f);

	private static readonly Vector4 SourceBone = new Vector4(0.95f, 0.45f, 0.85f, 0.85f);

	public bool Active { get; set; }

	public bool ShowGrid { get; set; } = true;

	public bool ShowSkeleton { get; set; } = true;

	public bool ShowCharacter { get; set; } = true;

	public bool ShowSource { get; set; }

	public bool Follow { get; set; } = true;

	public bool RootMotion { get; set; } = true;

	public Vector3 Background { get; set; } = new Vector3(0.047f, 0.055f, 0.07f);

	public double Fps { get; private set; }

	public double WorstFrameMs { get; private set; }

	public (int Gen0, int Gen2) Collections => (Gen0: GC.CollectionCount(0) - _gen0, Gen2: GC.CollectionCount(2) - _gen2);

	public bool Failed { get; private set; }

	public string Failure { get; private set; } = "";

	public string ModelStatus { get; private set; } = "";

	public string? SelectedJoint { get; set; }

	public RigAnimation? Animation { get; set; }

	public float Time { get; set; }

	public IReadOnlyList<(RigAnimation Animation, float Time, float Weight)>? Mix { get; set; }

	public (Vector3[] First, Vector3[] Now, int[] Parents)? SourceSkeleton { get; set; }

	public AnimBody Body
	{
		get
		{
			return _body;
		}
		set
		{
			if (_body != value)
			{
				_body = value;
				_model = null;
				_pose = null;
				_binder = null;
				_rest = null;
				LoadModel();
			}
		}
	}

	public (float Yaw, float Pitch, float Distance) View => (Yaw: _camera.Yaw, Pitch: _camera.Pitch, Distance: _camera.Distance);

	public event Action? Frame;

	public event Action<string?>? JointClicked;

	public AnimViewport(SwapChainPanel panel, GameArchiveIndex index)
	{
		_panel = panel;
		_index = index;
		_renderer = D3DRenderer.ForComposition(Math.Max(1, (int)panel.ActualWidth), Math.Max(1, (int)panel.ActualHeight));
		SwapChainPanels.Set(_panel, _renderer.SwapChain.NativePointer);
		_camera.Target = new Vector3(0f, 1f, 0f);
		_panel.PointerPressed += (object _, PointerRoutedEventArgs e) =>
		{
			PointerPoint currentPoint = e.GetCurrentPoint(_panel);
			_panning = currentPoint.Properties.IsRightButtonPressed || currentPoint.Properties.IsMiddleButtonPressed;
			_dragging = _panel.CapturePointer(e.Pointer);
			_last = (_pressed = currentPoint.Position);
			_moved = false;
			_panel.Focus(FocusState.Pointer);
		};
		_panel.PointerMoved += (object _, PointerRoutedEventArgs e) =>
		{
			if (_dragging)
			{
				Point position = e.GetCurrentPoint(_panel).Position;
				float num = (float)(position.X - _last.X);
				float num2 = (float)(position.Y - _last.Y);
				_last = position;
				if (Math.Abs(position.X - _pressed.X) + Math.Abs(position.Y - _pressed.Y) > 4.0)
				{
					_moved = true;
				}
				if (_panning)
				{
					_camera.Pan((0f - num) * _camera.Distance * 0.0016f, num2 * _camera.Distance * 0.0016f);
				}
				else
				{
					_camera.Orbit((0f - num) * 0.008f, num2 * 0.008f);
				}
			}
		};
		_panel.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			_dragging = false;
			_panel.ReleasePointerCapture(e.Pointer);
			if (!_moved && !_panning)
			{
				JointClicked?.Invoke(PickJoint(e.GetCurrentPoint(_panel).Position));
			}
		};
		_panel.PointerCaptureLost += (object _, PointerRoutedEventArgs _) =>
		{
			_dragging = false;
		};
		_panel.PointerWheelChanged += (object _, PointerRoutedEventArgs e) =>
		{
			_camera.Zoom((float)e.GetCurrentPoint(_panel).Properties.MouseWheelDelta / 120f);
		};
		LoadModel();
		CompositionTarget.Rendering += OnRendering;
	}

	private void LoadModel()
	{
		AnimBody body = _body;
		Task<PuppetModel> value;
		lock (Models)
		{
			if (!Models.TryGetValue(body, out value))
			{
				value = (Models[body] = Task.Run(() => new PuppetReader(_index).ReadModel(PuppetProfiles.Cyberpunk((body == AnimBody.Female) ? PuppetBody.Female : PuppetBody.Male))));
			}
		}
		ModelStatus = Loc.T("Loading the character…");
		value.ContinueWith((Task<PuppetModel> t) =>
		{
			_panel.DispatcherQueue.TryEnqueue(() =>
			{
				if (_body == body)
				{
					if (!t.IsCompletedSuccessfully)
					{
						ModelStatus = Loc.F("The character could not be read: {0}", t.Exception?.GetBaseException().Message ?? "");
						lock (Models)
						{
							Models.Remove(body);
							return;
						}
					}
					_model = t.Result;
					_pose = new PuppetPose(_model.Skeleton);
					_binder = new RigPoseBinder(_model.Skeleton, CyberpunkRig.Load(body));
					ModelStatus = "";
				}
			});
		}, TaskScheduler.Default);
	}

	public void Frame3D()
	{
		_camera.Target = new Vector3(HipsWorld().X, 1f, HipsWorld().Z);
		_camera.Distance = 3.6f;
	}

	public void SetView(float yaw, float pitch, float distance)
	{
		_camera.Yaw = yaw;
		_camera.Pitch = pitch;
		_camera.Distance = Math.Clamp(distance, 0.5f, 40f);
	}

	private Vector3 HipsWorld()
	{
		if (_pose == null || _binder == null)
		{
			return Vector3.Zero;
		}
		return _binder.JointPosition(_pose, _binder.Rig.Hips) ?? Vector3.Zero;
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
		if (Active && _lastTime > 0.0)
		{
			_worst = Math.Max(_worst, (totalSeconds - _lastTime) * 1000.0);
		}
		if (totalSeconds - _worstSince >= 2.0)
		{
			WorstFrameMs = _worst;
			_worst = 0.0;
			_worstSince = totalSeconds;
		}
		_lastTime = totalSeconds;
		if (!Active || _panel.ActualWidth < 2.0 || _panel.ActualHeight < 2.0)
		{
			return;
		}
		float compositionScaleX = _panel.CompositionScaleX;
		float compositionScaleY = _panel.CompositionScaleY;
		int num = (int)Math.Ceiling(_panel.ActualWidth * (double)compositionScaleX);
		int num2 = (int)Math.Ceiling(_panel.ActualHeight * (double)compositionScaleY);
		try
		{
			if (num != _renderer.Width || num2 != _renderer.Height)
			{
				_renderer.Resize(num, num2);
				using IDXGISwapChain2 iDXGISwapChain = _renderer.SwapChain.QueryInterfaceOrNull<IDXGISwapChain2>();
				if ((object)iDXGISwapChain != null)
				{
					iDXGISwapChain.MatrixTransform = new Matrix3x2(1f / compositionScaleX, 0f, 0f, 1f / compositionScaleY, 0f, 0f);
				}
			}
			List<DebugLine> sceneLines = _renderer.SceneLines;
			sceneLines.Clear();
			List<DebugLine> overlayLines = _renderer.OverlayLines;
			overlayLines.Clear();
			if ((object)_model != null && _pose != null && _binder != null)
			{
				IReadOnlyList<(RigAnimation, float, float)> mix = Mix;
				if (mix != null)
				{
					_binder.Apply(_pose, mix, RootMotion);
				}
				else
				{
					RigAnimation animation = Animation;
					if (animation != null && animation.Rig == _binder.Rig)
					{
						_binder.Apply(_pose, animation, Time, RootMotion);
					}
					else
					{
						_binder.Apply(_pose, _rest ?? (_rest = RigAnimation.Rest(_binder.Rig, 30f, 1)), 0f);
					}
				}
				D3DRenderer renderer = _renderer;
				IReadOnlyList<PuppetRenderInstance> puppets;
				if (!ShowCharacter)
				{
					IReadOnlyList<PuppetRenderInstance> readOnlyList = Array.Empty<PuppetRenderInstance>();
					puppets = readOnlyList;
				}
				else
				{
					IReadOnlyList<PuppetRenderInstance> readOnlyList = new _003C_003Ez__ReadOnlySingleElementList<PuppetRenderInstance>(new PuppetRenderInstance(_model, _pose, Matrix4x4.Identity)
					{
						Opacity = (ShowSkeleton ? 0.82f : 1f)
					});
					puppets = readOnlyList;
				}
				renderer.Puppets = puppets;
				if (Follow)
				{
					Vector3 vector = HipsWorld();
					Vector3 value = new Vector3(vector.X, Math.Clamp(vector.Y, 0.6f, 1.4f), vector.Z);
					_camera.Target = Vector3.Lerp(_camera.Target, value, 0.15f);
				}
				if (ShowSkeleton)
				{
					DrawSkeleton(overlayLines);
				}
			}
			else
			{
				_renderer.Puppets = Array.Empty<PuppetRenderInstance>();
			}
			DrawGuides(sceneLines);
			if (ShowSource)
			{
				(Vector3[], Vector3[], int[])? sourceSkeleton = SourceSkeleton;
				if (sourceSkeleton.HasValue)
				{
					(Vector3[], Vector3[], int[]) valueOrDefault = sourceSkeleton.GetValueOrDefault();
					DrawSource(overlayLines, valueOrDefault);
				}
			}
			_renderer.ResizeScene(num, num2);
			_renderer.RenderAnimationScene(_camera, Background);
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

	private void DrawGuides(List<DebugLine> lines)
	{
		if (!ShowGrid)
		{
			return;
		}
		for (int i = -10; i <= 10; i++)
		{
			Vector4 color;
			if (i != 0)
			{
				color = ((i % 5 == 0) ? (GridMajor * new Vector4(1f, 1f, 1f, 0.7f)) : GridMinor);
			}
			else
			{
				color = GridMajor;
			}
			lines.Add(new DebugLine(new Vector3(i, 0f, -10f), new Vector3(i, 0f, 10f), color));
			lines.Add(new DebugLine(new Vector3(-10f, 0f, i), new Vector3(10f, 0f, i), color));
		}
		Vector3 vector = new Vector3(-1.2f, 0f, 0f);
		lines.Add(new DebugLine(vector, vector + new Vector3(0f, 1.8f, 0f), new Vector4(1f, 1f, 1f, 0.18f)));
	}

	private void DrawSkeleton(List<DebugLine> overlay)
	{
		if (_pose == null || _binder == null)
		{
			return;
		}
		CyberpunkRig rig = _binder.Rig;
		int[] joints = rig.Joints;
		foreach (int num in joints)
		{
			int parent = rig.Bones[num].Parent;
			bool flag = parent < 0 || !rig.IsJoint(parent);
			if (!flag)
			{
				string name = rig.Bones[parent].Name;
				bool flag2 = ((name == "Root" || name == "Trajectory") ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				continue;
			}
			Vector3? vector = _binder.JointPosition(_pose, num);
			if (vector.HasValue)
			{
				Vector3 valueOrDefault = vector.GetValueOrDefault();
				vector = _binder.JointPosition(_pose, parent);
				if (vector.HasValue)
				{
					Vector3 valueOrDefault2 = vector.GetValueOrDefault();
					bool flag3 = rig.Bones[num].Name == SelectedJoint;
					overlay.Add(new DebugLine(valueOrDefault2, valueOrDefault, flag3 ? Selected : Bone));
				}
			}
		}
		string selectedJoint = SelectedJoint;
		if (selectedJoint != null && rig.Names.TryGetValue(selectedJoint, out var value))
		{
			Vector3? vector = _binder.JointPosition(_pose, value);
			if (vector.HasValue)
			{
				Vector3 valueOrDefault3 = vector.GetValueOrDefault();
				Cross(overlay, valueOrDefault3, 0.045f, Selected);
			}
		}
	}

	private static void DrawSource(List<DebugLine> overlay, (Vector3[] First, Vector3[] Now, int[] Parents) source)
	{
		for (int i = 0; i < source.Now.Length; i++)
		{
			if (source.Parents[i] >= 0)
			{
				overlay.Add(new DebugLine(source.Now[source.Parents[i]], source.Now[i], SourceBone));
			}
		}
	}

	private static void Cross(List<DebugLine> lines, Vector3 p, float s, Vector4 color)
	{
		lines.Add(new DebugLine(p - Vector3.UnitX * s, p + Vector3.UnitX * s, color));
		lines.Add(new DebugLine(p - Vector3.UnitY * s, p + Vector3.UnitY * s, color));
		lines.Add(new DebugLine(p - Vector3.UnitZ * s, p + Vector3.UnitZ * s, color));
	}

	private string? PickJoint(Point point)
	{
		if (_pose == null || _binder == null || _panel.ActualWidth < 2.0)
		{
			return null;
		}
		CameraFrame frame = _camera.GetFrame((float)(_panel.ActualWidth / _panel.ActualHeight), cameraRelative: false);
		string result = null;
		double num = 14.0;
		int[] joints = _binder.Rig.Joints;
		foreach (int num2 in joints)
		{
			Vector3? vector = _binder.JointPosition(_pose, num2);
			if (!vector.HasValue)
			{
				continue;
			}
			Vector3 valueOrDefault = vector.GetValueOrDefault();
			Vector4 vector2 = Vector4.Transform(new Vector4(valueOrDefault, 1f), frame.ViewProjection);
			if (vector2.W <= 0.0001f)
			{
				continue;
			}
			double num3 = ((double)(vector2.X / vector2.W) * 0.5 + 0.5) * _panel.ActualWidth;
			double num4 = (1.0 - ((double)(vector2.Y / vector2.W) * 0.5 + 0.5)) * _panel.ActualHeight;
			double num5 = Math.Sqrt((num3 - point.X) * (num3 - point.X) + (num4 - point.Y) * (num4 - point.Y));
			string name = _binder.Rig.Bones[num2].Name;
			bool flag = num5 < num;
			if (flag)
			{
				bool flag2;
				switch (name)
				{
				case "Root":
				case "Trajectory":
				case "reference_joint":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				flag = !flag2;
			}
			if (flag)
			{
				num = num5;
				result = name;
			}
		}
		return result;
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
			App.TraceLine("Animation viewport stopped: " + Failure);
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

	public void Dispose()
	{
		CompositionTarget.Rendering -= OnRendering;
		SwapChainPanels.Detach(_panel);
		_renderer.Dispose();
	}
}
