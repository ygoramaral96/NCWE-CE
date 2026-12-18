using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using NCWE.Core.Animation;
using Windows.Foundation;
using Windows.UI;

namespace NCWE.Studio.Animation;

public sealed class AnimTimeline : Grid
{
	private readonly Canvas _canvas = new Canvas
	{
		Background = new SolidColorBrush(Colors.Transparent)
	};

	private readonly Line _head = new Line
	{
		StrokeThickness = 2.0,
		IsHitTestVisible = false
	};

	private float _duration = 1f;

	private float _fps = 30f;

	private float _time;

	private IReadOnlyList<AnimKey> _keys = Array.Empty<AnimKey>();

	private string? _selected;

	private List<string> _rows = new List<string>();

	private bool _seeking;

	private (AnimKey Key, double StartX)? _dragging;

	private bool _moved;

	private string _drawn = "";

	private const double Left = 120.0;

	private const double RowHeight = 22.0;

	private const double Ruler = 26.0;

	private double Width0 => Math.Max(10.0, ActualWidth - 120.0 - 16.0);

	public event Action<float>? Seek;

	public event Action<AnimKey, float>? MoveKey;

	public event Action<string, float>? AddKey;

	public event Action<AnimKey>? SelectKey;

	public event Action? DragEnded;

	public AnimTimeline()
	{
		Children.Add(_canvas);
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			Redraw(force: true);
		};
		_canvas.PointerPressed += OnPressed;
		_canvas.PointerMoved += OnMoved;
		_canvas.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			(AnimKey, double)? dragging = _dragging;
			bool num = dragging.HasValue && _moved;
			_seeking = false;
			_dragging = null;
			_moved = false;
			_canvas.ReleasePointerCapture(e.Pointer);
			if (num)
			{
				DragEnded?.Invoke();
			}
		};
		_canvas.DoubleTapped += OnDoubleTapped;
	}

	public void Show(float duration, float fps, IReadOnlyList<AnimKey> keys, string? selected)
	{
		_duration = Math.Max(0.001f, duration);
		_fps = fps;
		_keys = keys;
		_selected = selected;
		_rows = (from b in keys.Select((AnimKey k) => k.Bone).Distinct()
			orderby (!(b == selected)) ? 1 : 0
			select b).ThenBy((string b) => b, StringComparer.Ordinal).ToList();
		if (selected != null && !_rows.Contains(selected))
		{
			_rows.Insert(0, selected);
		}
		Redraw(force: false);
	}

	public void SetTime(float time)
	{
		_time = time;
		PlaceHead();
	}

	private double X(float t)
	{
		return 120.0 + (double)(t / _duration) * Width0;
	}

	private float T(double x)
	{
		return Math.Clamp((float)((x - 120.0) / Width0 * (double)_duration), 0f, _duration);
	}

	private void PlaceHead()
	{
		if ((object)_head.Parent != null)
		{
			double num = X(_time);
			if (!(Math.Abs(_head.X1 - num) < 0.25) || !(Math.Abs(_head.Y2 - ActualHeight) < 0.5))
			{
				Line head = _head;
				double x = (_head.X2 = num);
				head.X1 = x;
				_head.Y1 = 0.0;
				_head.Y2 = ActualHeight;
			}
		}
	}

	private void Redraw(bool force)
	{
		InlineArray6<object> buffer = default;
		buffer[0] = _duration;
		buffer[1] = _fps;
		buffer[2] = _selected;
		buffer[3] = ActualWidth;
		buffer[4] = ActualHeight;
		buffer[5] = string.Join(";", _keys.Select((AnimKey k) => $"{k.Bone}@{k.Time}"));
		string text = string.Join("|", (ReadOnlySpan<object?>)buffer);
		if (!force && text == _drawn)
		{
			return;
		}
		_drawn = text;
		_canvas.Children.Clear();
		if (ActualWidth < 40.0)
		{
			return;
		}
		Brush brush = (Brush)Application.Current.Resources["TextSecondaryBrush"];
		Brush stroke = (Brush)Application.Current.Resources["HairlineBrush"];
		double num;
		if (_duration > 20f)
		{
			num = 5.0;
		}
		else if (_duration > 6f)
		{
			num = 1.0;
		}
		else
		{
			num = ((_duration > 2f) ? 0.5 : 0.1);
		}
		for (double num2 = 0.0; num2 <= (double)_duration + 1E-06; num2 += num)
		{
			double num3 = X((float)num2);
			_canvas.Children.Add(new Line
			{
				X1 = num3,
				X2 = num3,
				Y1 = 18.0,
				Y2 = ActualHeight,
				Stroke = stroke,
				StrokeThickness = 1.0
			});
			TextBlock textBlock = new TextBlock
			{
				Text = $"{num2:0.##} s · {Math.Round(num2 * (double)_fps)}",
				FontSize = 10.5,
				Foreground = brush
			};
			Canvas.SetLeft(textBlock, num3 + 3.0);
			Canvas.SetTop(textBlock, 2.0);
			_canvas.Children.Add(textBlock);
		}
		int r;
		for (r = 0; r < _rows.Count; r++)
		{
			double num4 = 32.0 + (double)r * 22.0;
			bool flag = _rows[r] == _selected;
			TextBlock textBlock2 = new TextBlock
			{
				Text = _rows[r],
				FontSize = 11.5,
				Foreground = (flag ? ((Brush)Application.Current.Resources["AccentBrush"]) : brush),
				Width = 110.0,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			Canvas.SetLeft(textBlock2, 8.0);
			Canvas.SetTop(textBlock2, num4 + 2.0);
			_canvas.Children.Add(textBlock2);
			_canvas.Children.Add(new Line
			{
				X1 = 120.0,
				X2 = 120.0 + Width0,
				Y1 = num4 + 11.0,
				Y2 = num4 + 11.0,
				Stroke = stroke,
				StrokeThickness = (flag ? 1.5 : 1.0)
			});
			foreach (AnimKey item in _keys.Where((AnimKey k) => k.Bone == _rows[r]))
			{
				Rectangle rectangle = new Rectangle
				{
					Width = 9.0,
					Height = 9.0,
					Fill = new SolidColorBrush(flag ? Color.FromArgb(byte.MaxValue, byte.MaxValue, 158, 51) : Color.FromArgb(200, 140, 200, byte.MaxValue)),
					RenderTransformOrigin = new Point(0.5, 0.5),
					RenderTransform = new RotateTransform
					{
						Angle = 45.0
					},
					Tag = item
				};
				ToolTipService.SetToolTip(rectangle, Loc.F("{0} at {1:0.###} s", item.Bone, item.Time));
				Canvas.SetLeft(rectangle, X(item.Time) - 4.5);
				Canvas.SetTop(rectangle, num4 + 11.0 - 4.5);
				_canvas.Children.Add(rectangle);
			}
		}
		if (_rows.Count == 0)
		{
			TextBlock textBlock3 = new TextBlock
			{
				Text = Loc.T("Click a joint on the character, then add key poses in the details (or double-click a row here)."),
				FontSize = 11.5,
				Foreground = brush
			};
			Canvas.SetLeft(textBlock3, 120.0);
			Canvas.SetTop(textBlock3, 36.0);
			_canvas.Children.Add(textBlock3);
		}
		_head.Stroke = (Brush)Application.Current.Resources["AccentBrush"];
		_canvas.Children.Add(_head);
		_head.X1 = -1.0;
		PlaceHead();
	}

	private AnimKey? KeyAt(Point p)
	{
		int r = (int)((p.Y - 26.0 - 6.0) / 22.0);
		if (r < 0 || r >= _rows.Count)
		{
			return null;
		}
		return (from k in _keys
			where k.Bone == _rows[r]
			orderby Math.Abs(X(k.Time) - p.X)
			select k).FirstOrDefault((AnimKey k) => Math.Abs(X(k.Time) - p.X) < 7.0);
	}

	private void OnPressed(object sender, PointerRoutedEventArgs e)
	{
		Point position = e.GetCurrentPoint(_canvas).Position;
		_canvas.CapturePointer(e.Pointer);
		AnimKey animKey = KeyAt(position);
		if ((object)animKey != null)
		{
			_dragging = (animKey, position.X);
			SelectKey?.Invoke(animKey);
		}
		else if (position.X >= 116.0)
		{
			_seeking = true;
			Seek?.Invoke(T(position.X));
		}
	}

	private void OnMoved(object sender, PointerRoutedEventArgs e)
	{
		Point position = e.GetCurrentPoint(_canvas).Position;
		if (_seeking)
		{
			Seek?.Invoke(T(position.X));
			return;
		}
		(AnimKey, double)? dragging = _dragging;
		if (!dragging.HasValue)
		{
			return;
		}
		(AnimKey, double) valueOrDefault = dragging.GetValueOrDefault();
		if (Math.Abs(position.X - valueOrDefault.Item2) > 2.0)
		{
			float num = MathF.Round(T(position.X) * _fps) / _fps;
			if (MathF.Abs(num - valueOrDefault.Item1.Time) > 0.0001f)
			{
				MoveKey?.Invoke(valueOrDefault.Item1, num);
				_dragging = (valueOrDefault.Item1 with
				{
					Time = num
				}, position.X);
				_moved = true;
			}
		}
	}

	private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
	{
		Point position = e.GetPosition(_canvas);
		int num = (int)((position.Y - 26.0 - 6.0) / 22.0);
		if (num >= 0 && num < _rows.Count && position.X >= 120.0)
		{
			AddKey?.Invoke(_rows[num], MathF.Round(T(position.X) * _fps) / _fps);
		}
	}
}
