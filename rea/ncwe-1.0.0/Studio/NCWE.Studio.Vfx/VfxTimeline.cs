using System;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using NCWE.Core.Fx;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.Foundation;
using Windows.System;

namespace NCWE.Studio.Vfx;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_SizerGridWinRTTypeDetails))]
public sealed class VfxTimeline : Grid
{
	private enum Drag
	{
		None,
		Scrub,
		Move,
		End,
		Light,
		LightEnd,
		Sound
	}

	private const double Ruler = 22.0;

	private const double RowHeight = 24.0;

	private const double Labels = 150.0;

	private readonly Canvas _canvas = new Canvas
	{
		Background = new SolidColorBrush(Colors.Transparent)
	};

	private readonly ScrollViewer _scroll = new ScrollViewer
	{
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		HorizontalScrollMode = ScrollMode.Disabled
	};

	private readonly Line _head = new Line
	{
		Stroke = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, byte.MaxValue, 196, 64)),
		StrokeThickness = 1.5,
		IsHitTestVisible = false
	};

	private VfxAsset? _asset;

	private VfxSelection _selection;

	private float _time;

	private Drag _drag;

	private int _dragIndex;

	private double _dragFrom;

	private float _dragStart;

	private float _dragLength;

	private static readonly SolidColorBrush TextBrush = B(byte.MaxValue, 200, 203, 210);

	private static readonly SolidColorBrush DimText = B(byte.MaxValue, 120, 124, 132);

	private static readonly SolidColorBrush RowBrush = B(byte.MaxValue, 30, 32, 36);

	private static readonly SolidColorBrush RowAlt = B(byte.MaxValue, 26, 28, 32);

	private static readonly SolidColorBrush SelectedRow = B(byte.MaxValue, 40, 54, 76);

	private static readonly SolidColorBrush Bar = B(byte.MaxValue, 61, 125, 202);

	private static readonly SolidColorBrush BarOff = B(byte.MaxValue, 70, 74, 82);

	private static readonly SolidColorBrush LightBar = B(byte.MaxValue, 214, 160, 60);

	private static readonly SolidColorBrush Tick = B(byte.MaxValue, byte.MaxValue, 220, 140);

	private static readonly SolidColorBrush LoopFill = B(36, 61, 125, 202);

	internal Action<float>? Seek { get; set; }

	internal Action<VfxSelection>? SelectPart { get; set; }

	internal Action<Action<VfxAsset>, string>? EditAsset { get; set; }

	private float Span
	{
		get
		{
			if (_asset != null)
			{
				return MathF.Max(0.5f, _asset.Length * 1.08f);
			}
			return 1f;
		}
	}

	private double Width2 => Math.Max(10.0, ActualWidth - 150.0 - 16.0);

	public VfxTimeline()
	{
		_scroll.Content = _canvas;
		Children.Add(_scroll);
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			Redraw();
		};
		_canvas.PointerPressed += OnPressed;
		_canvas.PointerMoved += OnMoved;
		_canvas.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			_drag = Drag.None;
			_canvas.ReleasePointerCapture(e.Pointer);
		};
		_canvas.PointerCaptureLost += (object _, PointerRoutedEventArgs _) =>
		{
			_drag = Drag.None;
		};
	}

	internal void Show(VfxAsset asset, VfxSelection selection)
	{
		_asset = asset;
		_selection = selection;
		Redraw();
	}

	public void SetTime(float time)
	{
		_time = time;
		if (_asset != null)
		{
			double num = X(LoopedTime(time));
			Line head = _head;
			double x = (_head.X2 = num);
			head.X1 = x;
			_head.Y1 = 0.0;
			_head.Y2 = Math.Max(_canvas.Height, ActualHeight);
		}
	}

	private float LoopedTime(float t)
	{
		if (_asset == null)
		{
			return t;
		}
		if (!_asset.Loop || t <= _asset.Length)
		{
			return Math.Min(t, Span);
		}
		float loopStart = _asset.LoopStart;
		float num = ((_asset.LoopEnd > loopStart) ? _asset.LoopEnd : _asset.Length);
		if (!(t < num))
		{
			return loopStart + (t - loopStart) % MathF.Max(num - loopStart, 0.01f);
		}
		return t;
	}

	private double X(float t)
	{
		return 150.0 + (double)(t / Span) * Width2;
	}

	private float T(double x)
	{
		return (float)Math.Clamp((x - 150.0) / Width2 * (double)Span, 0.0, Span);
	}

	private static SolidColorBrush B(byte a, byte r, byte g, byte b)
	{
		return new SolidColorBrush(ColorHelper.FromArgb(a, r, g, b));
	}

	private void Redraw()
	{
		_canvas.Children.Clear();
		if (_asset == null || ActualWidth < 40.0)
		{
			return;
		}
		int num = _asset.Emitters.Count + _asset.Lights.Count + ((_asset.Sounds.Count > 0) ? 1 : 0);
		double val = 22.0 + (double)Math.Max(1, num) * 24.0 + 8.0;
		_canvas.Width = Math.Max(0.0, ActualWidth - 4.0);
		_canvas.Height = Math.Max(val, ActualHeight - 2.0);
		if (_asset.Loop)
		{
			float t = ((_asset.LoopEnd > _asset.LoopStart) ? _asset.LoopEnd : _asset.Length);
			Place(new Rectangle
			{
				Width = Math.Max(1.0, X(t) - X(_asset.LoopStart)),
				Height = _canvas.Height,
				Fill = LoopFill,
				IsHitTestVisible = false
			}, X(_asset.LoopStart), 0.0);
		}
		Place(new Line
		{
			X1 = X(_asset.Length),
			X2 = X(_asset.Length),
			Y1 = 0.0,
			Y2 = _canvas.Height,
			Stroke = DimText,
			StrokeThickness = 1.0,
			StrokeDashArray = new DoubleCollection { 3.0, 3.0 },
			IsHitTestVisible = false
		}, 0.0, 0.0);
		Place(new Rectangle
		{
			Width = _canvas.Width,
			Height = 22.0,
			Fill = B(byte.MaxValue, 22, 23, 26)
		}, 0.0, 0.0);
		float num2;
		if (Span <= 2f)
		{
			num2 = 0.25f;
		}
		else
		{
			num2 = ((Span <= 6f) ? 0.5f : ((float)((Span <= 15f) ? 1 : ((Span <= 40f) ? 5 : 10))));
		}
		for (float num3 = 0f; num3 <= Span + 0.0001f; num3 += num2)
		{
			double num4 = X(num3);
			bool flag = MathF.Abs(num3 / (num2 * 2f) - MathF.Round(num3 / (num2 * 2f))) < 0.001f;
			Place(new Line
			{
				X1 = num4,
				X2 = num4,
				Y1 = (flag ? 8 : 14),
				Y2 = 22.0,
				Stroke = DimText,
				StrokeThickness = 1.0,
				IsHitTestVisible = false
			}, 0.0, 0.0);
			if (flag)
			{
				Place(Text($"{num3:0.##} s", 10.0, DimText), num4 + 3.0, 2.0);
			}
		}
		int num5 = 0;
		int num6 = 0;
		while (num6 < _asset.Emitters.Count)
		{
			VfxEmitter vfxEmitter = _asset.Emitters[num6];
			bool flag2 = _selection.Emitter == num6;
			if (flag2)
			{
				VfxPart part = _selection.Part;
				bool flag3 = (uint)(part - 1) <= 3u;
				flag2 = flag3;
			}
			bool flag4 = flag2;
			double num7 = 22.0 + (double)num5 * 24.0;
			Place(new Rectangle
			{
				Width = _canvas.Width,
				Height = 24.0,
				Fill = (flag4 ? SelectedRow : ((num5 % 2 == 0) ? RowBrush : RowAlt)),
				IsHitTestVisible = false
			}, 0.0, num7);
			Place(Text((vfxEmitter.Solo ? "◉ " : "") + vfxEmitter.Name, 12.0, vfxEmitter.Enabled ? TextBrush : DimText, 136.0), 10.0, num7 + 4.0);
			(float Start, float End) activity = vfxEmitter.Activity;
			float item = activity.Start;
			float item2 = activity.End;
			double num8 = X(item);
			double num9 = X(float.IsInfinity(item2) ? Span : MathF.Min(item2, Span));
			Rectangle element = new Rectangle
			{
				Width = Math.Max(4.0, num9 - num8),
				Height = 15.0,
				RadiusX = 3.0,
				RadiusY = 3.0,
				Fill = (vfxEmitter.Enabled ? Bar : BarOff),
				Opacity = (float.IsInfinity(item2) ? 0.75 : 1.0)
			};
			ToolTipService.SetToolTip(element, Loc.F("{0}: from {1:0.##} s, {2}", vfxEmitter.Name, item, (vfxEmitter.Loops <= 0) ? Loc.T("forever") : Loc.F("{0} × {1:0.##} s", vfxEmitter.Loops, vfxEmitter.Duration)));
			Place(element, num8, num7 + 4.5);
			if (!float.IsInfinity(item2))
			{
				Place(new Rectangle
				{
					Width = 5.0,
					Height = 15.0,
					Fill = B(byte.MaxValue, 150, 190, 240),
					RadiusX = 2.0,
					RadiusY = 2.0,
					IsHitTestVisible = false
				}, num9 - 5.0, num7 + 4.5);
			}
			int val2 = ((vfxEmitter.Loops <= 0) ? ((int)MathF.Ceiling(MathF.Max(0f, Span - item) / MathF.Max(vfxEmitter.Duration, 0.01f))) : vfxEmitter.Loops);
			for (int i = 0; i < Math.Min(val2, 64); i++)
			{
				foreach (VfxBurst burst in vfxEmitter.Bursts)
				{
					float num10 = item + (float)i * vfxEmitter.Duration + burst.Time;
					if (!(num10 > Span))
					{
						Place(new Rectangle
						{
							Width = 2.0,
							Height = 19.0,
							Fill = Tick,
							IsHitTestVisible = false
						}, X(num10) - 1.0, num7 + 2.5);
					}
				}
			}
			num6++;
			num5++;
		}
		int num11 = 0;
		while (num11 < _asset.Lights.Count)
		{
			VfxLight vfxLight = _asset.Lights[num11];
			double num12 = 22.0 + (double)num5 * 24.0;
			bool flag5 = _selection.Part == VfxPart.Light && _selection.Index == num11;
			Place(new Rectangle
			{
				Width = _canvas.Width,
				Height = 24.0,
				Fill = (flag5 ? SelectedRow : ((num5 % 2 == 0) ? RowBrush : RowAlt)),
				IsHitTestVisible = false
			}, 0.0, num12);
			Place(Text("◆ " + vfxLight.Name, 12.0, vfxLight.Enabled ? TextBrush : DimText, 136.0), 10.0, num12 + 4.0);
			float t2 = ((vfxLight.Duration > 0f) ? (vfxLight.Begin + vfxLight.Duration) : _asset.Length);
			Place(new Rectangle
			{
				Width = Math.Max(4.0, X(t2) - X(vfxLight.Begin)),
				Height = 15.0,
				RadiusX = 3.0,
				RadiusY = 3.0,
				Fill = (vfxLight.Enabled ? LightBar : BarOff)
			}, X(vfxLight.Begin), num12 + 4.5);
			num11++;
			num5++;
		}
		if (_asset.Sounds.Count > 0)
		{
			double num13 = 22.0 + (double)num5 * 24.0;
			Place(new Rectangle
			{
				Width = _canvas.Width,
				Height = 24.0,
				Fill = ((num5 % 2 == 0) ? RowBrush : RowAlt),
				IsHitTestVisible = false
			}, 0.0, num13);
			Place(Text(Loc.T("Sounds"), 12.0, TextBrush, 136.0), 10.0, num13 + 4.0);
			for (int j = 0; j < _asset.Sounds.Count; j++)
			{
				VfxSound vfxSound = _asset.Sounds[j];
				Polygon element2 = new Polygon
				{
					Points = 
					{
						new Point(0f, 0f),
						new Point(10f, 0f),
						new Point(5f, 9f)
					},
					Fill = ((_selection.Part == VfxPart.Sound && _selection.Index == j) ? Tick : B(byte.MaxValue, 120, 200, 140))
				};
				ToolTipService.SetToolTip(element2, Loc.F("{0} at {1:0.##} s", vfxSound.Event, vfxSound.Begin));
				Place(element2, X(vfxSound.Begin) - 5.0, num13 + 7.0);
			}
		}
		if (num == 0)
		{
			Place(Text(Loc.T("Add an emitter to see it on the time line."), 12.0, DimText), 150.0, 26.0);
		}
		_canvas.Children.Add(_head);
		SetTime(_time);
	}

	private static TextBlock Text(string text, double size, Brush brush, double width = double.NaN)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = size,
			Foreground = brush,
			Width = width,
			TextTrimming = TextTrimming.CharacterEllipsis,
			IsHitTestVisible = false
		};
	}

	private void Place(UIElement element, double x, double y)
	{
		Canvas.SetLeft(element, x);
		Canvas.SetTop(element, y);
		_canvas.Children.Add(element);
	}

	private (string Kind, int Index) Row(double y)
	{
		if (_asset == null || y < 22.0)
		{
			return (Kind: "ruler", Index: -1);
		}
		int num = (int)((y - 22.0) / 24.0);
		if (num < _asset.Emitters.Count)
		{
			return (Kind: "emitter", Index: num);
		}
		num -= _asset.Emitters.Count;
		if (num < _asset.Lights.Count)
		{
			return (Kind: "light", Index: num);
		}
		if (num != 0 || _asset.Sounds.Count <= 0)
		{
			return (Kind: "", Index: -1);
		}
		return (Kind: "sound", Index: -1);
	}

	private void OnPressed(object sender, PointerRoutedEventArgs e)
	{
		if (_asset == null)
		{
			return;
		}
		Point position = e.GetCurrentPoint(_canvas).Position;
		(string Kind, int Index) tuple = Row(position.Y);
		string item = tuple.Kind;
		int item2 = tuple.Index;
		_drag = Drag.None;
		_dragFrom = position.X;
		switch (item)
		{
		case "ruler":
			_drag = Drag.Scrub;
			Seek?.Invoke(T(position.X));
			break;
		case "emitter":
		{
			VfxEmitter vfxEmitter = _asset.Emitters[item2];
			SelectPart?.Invoke(new VfxSelection(VfxPart.Emitter, item2));
			(float Start, float End) activity = vfxEmitter.Activity;
			float item3 = activity.Start;
			float item4 = activity.End;
			double num4 = X(item3);
			double num5 = (float.IsInfinity(item4) ? double.PositiveInfinity : X(MathF.Min(item4, Span)));
			_dragIndex = item2;
			_dragStart = vfxEmitter.Delay;
			_dragLength = vfxEmitter.Duration;
			if (!double.IsInfinity(num5) && Math.Abs(position.X - num5) < 7.0)
			{
				_drag = Drag.End;
			}
			else if (position.X >= num4 - 2.0 && (position.X <= num5 + 2.0 || double.IsInfinity(num5)))
			{
				_drag = Drag.Move;
			}
			break;
		}
		case "light":
		{
			VfxLight vfxLight = _asset.Lights[item2];
			SelectPart?.Invoke(new VfxSelection(VfxPart.Light, -1, item2));
			_dragIndex = item2;
			_dragStart = vfxLight.Begin;
			_dragLength = ((vfxLight.Duration > 0f) ? vfxLight.Duration : (_asset.Length - vfxLight.Begin));
			_drag = ((Math.Abs(position.X - X(vfxLight.Begin + _dragLength)) < 7.0) ? Drag.LightEnd : Drag.Light);
			break;
		}
		case "sound":
		{
			int num = -1;
			double num2 = 10.0;
			for (int i = 0; i < _asset.Sounds.Count; i++)
			{
				double num3 = Math.Abs(X(_asset.Sounds[i].Begin) - position.X);
				if (num3 < num2)
				{
					num2 = num3;
					num = i;
				}
			}
			if (num >= 0)
			{
				SelectPart?.Invoke(new VfxSelection(VfxPart.Sound, -1, num));
				_drag = Drag.Sound;
				_dragIndex = num;
				_dragStart = _asset.Sounds[num].Begin;
			}
			break;
		}
		}
		if (_drag != Drag.None)
		{
			_canvas.CapturePointer(e.Pointer);
		}
	}

	private void OnMoved(object sender, PointerRoutedEventArgs e)
	{
		if (_drag == Drag.None || _asset == null)
		{
			return;
		}
		Point position = e.GetCurrentPoint(_canvas).Position;
		float delta = (float)((position.X - _dragFrom) / Width2 * (double)Span);
		bool free = (e.KeyModifiers & VirtualKeyModifiers.Shift) != 0;
		int i = _dragIndex;
		float start = _dragStart;
		float length = _dragLength;
		switch (_drag)
		{
		case Drag.Scrub:
			Seek?.Invoke(T(position.X));
			break;
		case Drag.Move:
			EditAsset?.Invoke((VfxAsset a) =>
			{
				a.Emitters[i].Delay = MathF.Max(0f, Snap(start + delta));
			}, "timeline-move-" + i);
			break;
		case Drag.End:
			EditAsset?.Invoke((VfxAsset a) =>
			{
				VfxEmitter vfxEmitter = a.Emitters[i];
				vfxEmitter.Duration = MathF.Max(0.05f, Snap(length + delta / (float)Math.Max(1, vfxEmitter.Loops)));
			}, "timeline-end-" + i);
			break;
		case Drag.Light:
			EditAsset?.Invoke((VfxAsset a) =>
			{
				a.Lights[i].Begin = MathF.Max(0f, Snap(start + delta));
			}, "timeline-light-" + i);
			break;
		case Drag.LightEnd:
			EditAsset?.Invoke((VfxAsset a) =>
			{
				a.Lights[i].Duration = MathF.Max(0.05f, Snap(length + delta));
			}, "timeline-lightend-" + i);
			break;
		case Drag.Sound:
			EditAsset?.Invoke((VfxAsset a) =>
			{
				a.Sounds[i].Begin = MathF.Max(0f, Snap(start + delta));
			}, "timeline-sound-" + i);
			break;
		}
		float Snap(float t)
		{
			if (!free)
			{
				return MathF.Round(t * 20f) / 20f;
			}
			return t;
		}
	}
}
