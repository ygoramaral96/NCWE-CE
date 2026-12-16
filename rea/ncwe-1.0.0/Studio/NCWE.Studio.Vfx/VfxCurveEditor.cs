using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Input;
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
using Windows.UI;

namespace NCWE.Studio.Vfx;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_SizerGridWinRTTypeDetails))]
public sealed class VfxCurveEditor : Grid
{
	private readonly Canvas _canvas = new Canvas
	{
		Background = new SolidColorBrush(Colors.Transparent)
	};

	private VfxValue? _value;

	private int _channels = 1;

	private bool _color;

	private float _min;

	private float _max;

	private int _dragKey = -1;

	private int _dragChannel = -1;

	private int _hoverKey = -1;

	private new const double Margin = 34.0;

	private static readonly Color[] Channel = new Color[3]
	{
		ColorHelper.FromArgb(byte.MaxValue, 232, 96, 92),
		ColorHelper.FromArgb(byte.MaxValue, 110, 196, 92),
		ColorHelper.FromArgb(byte.MaxValue, 90, 150, 236)
	};

	private static readonly SolidColorBrush GridBrush = new SolidColorBrush(ColorHelper.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue));

	private static readonly SolidColorBrush LabelBrush = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 120, 124, 132));

	internal Action<VfxValue, string>? Changed { get; set; }

	public string Title { get; private set; } = "";

	private double W => Math.Max(10.0, ActualWidth - 68.0);

	private double H => Math.Max(10.0, ActualHeight - 40.0);

	public VfxCurveEditor()
	{
		Children.Add(_canvas);
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			Redraw();
		};
		_canvas.PointerPressed += OnPressed;
		_canvas.PointerMoved += OnMoved;
		_canvas.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			_dragKey = -1;
			_canvas.ReleasePointerCapture(e.Pointer);
		};
		_canvas.DoubleTapped += OnDoubleTapped;
		_canvas.RightTapped += OnRightTapped;
		IsTabStop = true;
		KeyDown += (object _, KeyRoutedEventArgs e) =>
		{
			if (e.Key == VirtualKey.Delete && _hoverKey >= 0)
			{
				RemoveKey(_hoverKey);
				e.Handled = true;
			}
		};
	}

	internal void Show(VfxValue? value, int channels, bool color, string title, bool keepRange = false)
	{
		_value = value?.Clone();
		_channels = Math.Clamp(channels, 1, 3);
		_color = color;
		Title = title;
		if (!keepRange || _max <= _min)
		{
			FitRange();
		}
		Redraw();
	}

	public void FitRange()
	{
		_min = 0f;
		_max = 1f;
		if (_value == null)
		{
			return;
		}
		float num = float.MaxValue;
		float num2 = float.MinValue;
		foreach (VfxKey key in _value.Keys)
		{
			for (int i = 0; i < _channels; i++)
			{
				num = MathF.Min(num, key.Value[i]);
				num2 = MathF.Max(num2, key.Value[i]);
			}
		}
		if (num > num2)
		{
			num = 0f;
			num2 = 1f;
		}
		num = MathF.Min(num, 0f);
		num2 = MathF.Max(num2, _color ? 1f : num2);
		if (num2 - num < 0.001f)
		{
			num2 = num + 1f;
		}
		float num3 = (num2 - num) * 0.12f;
		_min = num - num3;
		_max = num2 + num3;
		Redraw();
	}

	private double X(float t)
	{
		return 34.0 + (double)t * W;
	}

	private double Y(float v)
	{
		return 16.0 + (double)(1f - (v - _min) / (_max - _min)) * H;
	}

	private float T(double x)
	{
		return (float)Math.Clamp((x - 34.0) / W, 0.0, 1.0);
	}

	private float V(double y)
	{
		return _min + (float)(1.0 - (y - 16.0) / H) * (_max - _min);
	}

	private void Redraw()
	{
		_canvas.Children.Clear();
		if (ActualWidth < 40.0 || ActualHeight < 40.0)
		{
			return;
		}
		if (_value == null)
		{
			Place(new TextBlock
			{
				Text = Loc.T("Set a value of the details panel to Curve, then use the curve button beside it to edit it here."),
				Foreground = LabelBrush,
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Width = W
			}, 34.0, 20.0);
			return;
		}
		for (int i = 0; i <= 4; i++)
		{
			double num = X((float)i / 4f);
			Place(new Line
			{
				X1 = num,
				X2 = num,
				Y1 = 16.0,
				Y2 = 16.0 + H,
				Stroke = GridBrush,
				StrokeThickness = 1.0
			}, 0.0, 0.0);
			Place(new TextBlock
			{
				Text = $"{i * 25}%",
				FontSize = 10.0,
				Foreground = LabelBrush
			}, num - 10.0, 18.0 + H);
			float v = _min + (_max - _min) * (float)i / 4f;
			double num2 = Y(v);
			Place(new Line
			{
				X1 = 34.0,
				X2 = 34.0 + W,
				Y1 = num2,
				Y2 = num2,
				Stroke = GridBrush,
				StrokeThickness = 1.0
			}, 0.0, 0.0);
			Place(new TextBlock
			{
				Text = v.ToString((Math.Abs(_max - _min) < 3f) ? "0.##" : "0.#", CultureInfo.InvariantCulture),
				FontSize = 10.0,
				Foreground = LabelBrush
			}, 2.0, num2 - 7.0);
		}
		if (_min < 0f && _max > 0f)
		{
			Place(new Line
			{
				X1 = 34.0,
				X2 = 34.0 + W,
				Y1 = Y(0f),
				Y2 = Y(0f),
				Stroke = new SolidColorBrush(ColorHelper.FromArgb(90, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				StrokeThickness = 1.0
			}, 0.0, 0.0);
		}
		List<VfxKey> keys = _value.Keys;
		if (_color && keys.Count > 0)
		{
			LinearGradientBrush linearGradientBrush = new LinearGradientBrush
			{
				StartPoint = new Point(0f, 0f),
				EndPoint = new Point(1f, 0f)
			};
			foreach (VfxKey item in keys)
			{
				linearGradientBrush.GradientStops.Add(new GradientStop
				{
					Offset = item.Time,
					Color = ColorHelper.FromArgb(byte.MaxValue, B(item.Value[0]), B(item.Value[1]), B(item.Value[2]))
				});
			}
			Place(new Rectangle
			{
				Width = W,
				Height = 10.0,
				Fill = linearGradientBrush,
				RadiusX = 2.0,
				RadiusY = 2.0
			}, 34.0, 2.0);
		}
		int num3 = (_value.Uniform ? 1 : _channels);
		for (int j = 0; j < num3; j++)
		{
			Polyline polyline = new Polyline
			{
				Stroke = new SolidColorBrush((num3 == 1) ? ColorHelper.FromArgb(byte.MaxValue, 230, 230, 235) : Channel[j]),
				StrokeThickness = 1.8
			};
			if (keys.Count > 0)
			{
				polyline.Points.Add(new Point(34.0, Y(keys[0].Value[j])));
			}
			foreach (VfxKey item2 in keys)
			{
				polyline.Points.Add(new Point(X(item2.Time), Y(item2.Value[j])));
			}
			if (keys.Count > 0)
			{
				polyline.Points.Add(new Point(34.0 + W, Y(keys[keys.Count - 1].Value[j])));
			}
			Place(polyline, 0.0, 0.0);
			for (int k = 0; k < keys.Count; k++)
			{
				bool flag = k == _hoverKey;
				Ellipse ellipse = new Ellipse
				{
					Width = (flag ? 11 : 8),
					Height = (flag ? 11 : 8),
					Fill = new SolidColorBrush((num3 == 1) ? Colors.White : Channel[j]),
					Stroke = new SolidColorBrush(Colors.Black),
					StrokeThickness = 1.0
				};
				ToolTipService.SetToolTip(ellipse, $"{keys[k].Time * 100f:0}% → {keys[k].Value[j]:0.###}");
				Place(ellipse, X(keys[k].Time) - ellipse.Width / 2.0, Y(keys[k].Value[j]) - ellipse.Height / 2.0);
			}
		}
	}

	private static byte B(float v)
	{
		return (byte)Math.Clamp(MathF.Pow(Math.Clamp(v, 0f, 1f), 0.45454544f) * 255f, 0f, 255f);
	}

	private void Place(UIElement e, double x, double y)
	{
		Canvas.SetLeft(e, x);
		Canvas.SetTop(e, y);
		_canvas.Children.Add(e);
	}

	private (int Key, int Channel) Hit(Point p)
	{
		if (_value == null)
		{
			return (Key: -1, Channel: -1);
		}
		int num = (_value.Uniform ? 1 : _channels);
		double num2 = 9.0;
		(int, int) result = (-1, -1);
		for (int i = 0; i < _value.Keys.Count; i++)
		{
			for (int j = 0; j < num; j++)
			{
				double num3 = Math.Sqrt(Math.Pow(X(_value.Keys[i].Time) - p.X, 2.0) + Math.Pow(Y(_value.Keys[i].Value[j]) - p.Y, 2.0));
				if (num3 < num2)
				{
					num2 = num3;
					result = (i, j);
				}
			}
		}
		return result;
	}

	private void OnPressed(object sender, PointerRoutedEventArgs e)
	{
		Focus(FocusState.Pointer);
		PointerPoint currentPoint = e.GetCurrentPoint(_canvas);
		if (currentPoint.Properties.IsLeftButtonPressed)
		{
			(_dragKey, _dragChannel) = Hit(currentPoint.Position);
			if (_dragKey >= 0)
			{
				_canvas.CapturePointer(e.Pointer);
			}
		}
	}

	private void OnMoved(object sender, PointerRoutedEventArgs e)
	{
		if (_value == null)
		{
			return;
		}
		Point position = e.GetCurrentPoint(_canvas).Position;
		if (_dragKey < 0)
		{
			int item = Hit(position).Key;
			if (item != _hoverKey)
			{
				_hoverKey = item;
				Redraw();
			}
			return;
		}
		VfxKey vfxKey = _value.Keys[_dragKey];
		if (_dragKey != 0 && _dragKey != _value.Keys.Count - 1)
		{
			float num = _value.Keys[_dragKey - 1].Time + 0.005f;
			float y = _value.Keys[_dragKey + 1].Time - 0.005f;
			vfxKey.Time = Math.Clamp(T(position.X), num, MathF.Max(num, y));
		}
		float num2 = V(position.Y);
		if (_color)
		{
			num2 = Math.Clamp(num2, 0f, 1f);
		}
		bool flag = (e.KeyModifiers & VirtualKeyModifiers.Shift) != 0;
		if (_value.Uniform)
		{
			for (int i = 0; i < 4; i++)
			{
				vfxKey.Value[i] = num2;
			}
		}
		else if (flag)
		{
			float num3 = num2 - vfxKey.Value[_dragChannel];
			for (int j = 0; j < _channels; j++)
			{
				vfxKey.Value[j] = (_color ? Math.Clamp(vfxKey.Value[j] + num3, 0f, 1f) : (vfxKey.Value[j] + num3));
			}
		}
		else
		{
			vfxKey.Value[_dragChannel] = num2;
		}
		Redraw();
		Changed?.Invoke(_value.Clone(), "curve-drag");
	}

	private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
	{
		if (_value == null)
		{
			return;
		}
		Point position = e.GetPosition(_canvas);
		if (Hit(position).Key >= 0)
		{
			return;
		}
		float num = T(position.X);
		if (_value.Keys.Count < 64)
		{
			Vector4 vector = _value.ToFx(4).Evaluate(num, new Vector4(0.5f));
			VfxKey item = new VfxKey(num, vector.X, vector.Y, vector.Z, vector.W);
			_value.Keys.Add(item);
			_value.Keys.Sort((VfxKey a, VfxKey b) => a.Time.CompareTo(b.Time));
			Redraw();
			Changed?.Invoke(_value.Clone(), "curve-add");
		}
	}

	private void OnRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		int item = Hit(e.GetPosition(_canvas)).Key;
		if (item >= 0)
		{
			RemoveKey(item);
		}
	}

	private void RemoveKey(int key)
	{
		if (_value != null && _value.Keys.Count > 2 && key >= 0 && key < _value.Keys.Count)
		{
			_value.Keys.RemoveAt(key);
			_hoverKey = -1;
			Redraw();
			Changed?.Invoke(_value.Clone(), "curve-remove");
		}
	}
}
