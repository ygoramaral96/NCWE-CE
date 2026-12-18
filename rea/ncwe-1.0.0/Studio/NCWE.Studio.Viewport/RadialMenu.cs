using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace NCWE.Studio.Viewport;

internal sealed class RadialMenu
{
	private const double Hole = 52.0;

	private const double InnerFrom = 60.0;

	private const double InnerTo = 150.0;

	private const double OuterFrom = 156.0;

	private const double OuterTo = 246.0;

	private const double Gap = 3.0;

	private static readonly double Deg = Math.PI / 180.0;

	private readonly Canvas _layer = new Canvas
	{
		Visibility = Visibility.Collapsed,
		Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0))
	};

	private readonly Canvas _menu = new Canvas();

	private readonly Canvas _outer = new Canvas();

	private readonly Border _pill = new Border
	{
		CornerRadius = new CornerRadius(10.0),
		Padding = new Thickness(8.0, 4.0, 8.0, 5.0),
		Background = Brush("#F01B1C1F"),
		BorderBrush = Brush("#55FFFFFF"),
		BorderThickness = new Thickness(1.0),
		MaxWidth = 114.0
	};

	private readonly TextBlock _title = new TextBlock
	{
		FontSize = 12.5,
		FontWeight = FontWeights.SemiBold,
		TextAlignment = TextAlignment.Center,
		TextWrapping = TextWrapping.Wrap,
		MaxLines = 2,
		Foreground = Brush("#FFE8E9EC")
	};

	private readonly TextBlock _hint = new TextBlock
	{
		FontSize = 10.0,
		TextAlignment = TextAlignment.Center,
		TextWrapping = TextWrapping.Wrap,
		MaxLines = 4,
		TextTrimming = TextTrimming.CharacterEllipsis,
		Foreground = Brush("#FF9A9DA4")
	};

	private IReadOnlyList<RadialItem> _items = Array.Empty<RadialItem>();

	private readonly List<Path> _innerShapes = new List<Path>();

	private readonly List<Path> _outerShapes = new List<Path>();

	private int _hoverInner = -1;

	private int _hoverOuter = -1;

	private int _unfolded = -1;

	private double _outerStart;

	private double _outerStep;

	private DateTime _openedAt;

	private string _idleHint = "";

	private static readonly Brush Fill = Brush("#F0262830");

	private static readonly Brush Stroke = Brush("#30FFFFFF");

	private static readonly Brush HoverFill = Brush("#FF3D7DCA");

	private static readonly Brush CheckedFill = Brush("#FF2E3A4D");

	private static readonly Brush Text = Brush("#FFDADCE0");

	private static readonly Brush Dim = Brush("#FF6E727A");

	private static readonly Brush Accent = Brush("#FF7FB2F0");

	public UIElement Layer => _layer;

	public bool IsOpen => _layer.Visibility == Visibility.Visible;

	public bool Held { get; private set; }

	internal string? PointedLabel => Pointed()?.Label;

	private double InnerStep => Math.PI * 2.0 / (double)Math.Max(1, _items.Count);

	public RadialMenu()
	{
		_layer.Children.Add(_menu);
		_menu.Children.Add(_outer);
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 1.0
		};
		stackPanel.Children.Add(_title);
		stackPanel.Children.Add(_hint);
		_pill.Child = stackPanel;
		_pill.IsHitTestVisible = false;
		_pill.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			PlacePill();
		};
		_layer.PointerMoved += (object _, PointerRoutedEventArgs e) =>
		{
			Track(e.GetCurrentPoint(_menu).Position);
		};
		_layer.PointerPressed += (object _, PointerRoutedEventArgs e) =>
		{
			e.Handled = true;
			PointerPoint currentPoint = e.GetCurrentPoint(_menu);
			if (currentPoint.Properties.IsRightButtonPressed)
			{
				Close();
			}
			else
			{
				Track(currentPoint.Position);
				RadialItem radialItem = Pointed();
				if ((object)radialItem != null && !radialItem.HasChildren)
				{
					Run(radialItem);
				}
				else if ((object)Pointed() == null)
				{
					Close();
				}
			}
		};
		_layer.PointerWheelChanged += (object _, PointerRoutedEventArgs e) =>
		{
			e.Handled = true;
		};
	}

	public void Open(Point at, IReadOnlyList<RadialItem> items, string idleHint)
	{
		_items = items;
		_idleHint = idleHint;
		_hoverInner = (_hoverOuter = (_unfolded = -1));
		_openedAt = DateTime.UtcNow;
		Held = true;
		FrameworkElement obj = _layer.Parent as FrameworkElement;
		double size = obj?.ActualWidth ?? _layer.ActualWidth;
		double size2 = obj?.ActualHeight ?? _layer.ActualHeight;
		Canvas.SetLeft(_menu, Clamp(at.X, size));
		Canvas.SetTop(_menu, Clamp(at.Y, size2));
		BuildInner();
		_layer.Visibility = Visibility.Visible;
		Animate(_menu, 0.86, 120);
		UpdateCentre();
		static double Clamp(double v, double num)
		{
			if (!(num > 508.0))
			{
				return num / 2.0;
			}
			return Math.Clamp(v, 254.0, num - 246.0 - 8.0);
		}
	}

	public void Close()
	{
		_layer.Visibility = Visibility.Collapsed;
		Held = false;
		_outer.Children.Clear();
		_outerShapes.Clear();
	}

	public void Release()
	{
		if (IsOpen && Held)
		{
			Held = false;
			RadialItem radialItem = Pointed();
			if ((object)radialItem != null && !radialItem.HasChildren)
			{
				Run(radialItem);
			}
			else if ((object)radialItem == null && (DateTime.UtcNow - _openedAt).TotalMilliseconds > 350.0)
			{
				Close();
			}
			else
			{
				_hint.Text = Loc.T("Click an item · Esc closes");
			}
		}
	}

	private void Run(RadialItem item)
	{
		if (item.IsEnabled)
		{
			Action run = item.Run;
			if (run != null)
			{
				Close();
				run();
			}
		}
	}

	internal string? PointAt(string category, string? item)
	{
		int item2 = _items.Select((RadialItem x, int k) => (x: x, k: k)).FirstOrDefault(((RadialItem x, int k) x) => x.x.Label == category, (null, -1)).k;
		if (item2 < 0)
		{
			return null;
		}
		Track(At(105.0, (double)item2 * InnerStep));
		if (item == null)
		{
			return Pointed()?.Label;
		}
		int item3 = _items[item2].Children.Select((RadialItem x, int k) => (x: x, k: k)).FirstOrDefault(((RadialItem x, int k) x) => x.x.Label == item, (null, -1)).k;
		if (item3 < 0)
		{
			return null;
		}
		Track(At(201.0, _outerStart + ((double)item3 + 0.5) * _outerStep));
		return Pointed()?.Label;
	}

	internal bool Click()
	{
		RadialItem radialItem = Pointed();
		if ((object)radialItem == null || radialItem.HasChildren || !radialItem.IsEnabled)
		{
			return false;
		}
		Run(radialItem);
		return true;
	}

	private RadialItem? Pointed()
	{
		if (_hoverOuter < 0 || _unfolded < 0)
		{
			if (_hoverInner < 0)
			{
				return null;
			}
			return _items[_hoverInner];
		}
		return _items[_unfolded].Children[_hoverOuter];
	}

	private static Point At(double radius, double angle)
	{
		return new Point(radius * Math.Sin(angle), (0.0 - radius) * Math.Cos(angle));
	}

	private static Geometry Sector(double r0, double r1, double a0, double a1)
	{
		double num = a0 + 3.0 / r0;
		double num2 = a1 - 3.0 / r0;
		double num3 = a0 + 3.0 / r1;
		double num4 = a1 - 3.0 / r1;
		PathFigure pathFigure = new PathFigure
		{
			StartPoint = At(r1, num3),
			IsClosed = true,
			IsFilled = true
		};
		pathFigure.Segments.Add(new ArcSegment
		{
			Point = At(r1, num4),
			Size = new Size(r1, r1),
			SweepDirection = SweepDirection.Clockwise,
			IsLargeArc = (num4 - num3 > Math.PI)
		});
		pathFigure.Segments.Add(new LineSegment
		{
			Point = At(r0, num2)
		});
		pathFigure.Segments.Add(new ArcSegment
		{
			Point = At(r0, num),
			Size = new Size(r0, r0),
			SweepDirection = SweepDirection.Counterclockwise,
			IsLargeArc = (num2 - num > Math.PI)
		});
		return new PathGeometry
		{
			Figures = { pathFigure }
		};
	}

	private void BuildInner()
	{
		for (int num = _menu.Children.Count - 1; num >= 0; num--)
		{
			if ((object)_menu.Children[num] != _outer)
			{
				_menu.Children.RemoveAt(num);
			}
		}
		_innerShapes.Clear();
		_outer.Children.Clear();
		_outerShapes.Clear();
		for (int i = 0; i < _items.Count; i++)
		{
			double num2 = (double)i * InnerStep;
			_innerShapes.Add(AddSegment(_menu, _items[i], 60.0, 150.0, num2 - InnerStep / 2.0, num2 + InnerStep / 2.0));
		}
		_menu.Children.Add(_pill);
		PlacePill();
	}

	private void PlacePill()
	{
		Canvas.SetLeft(_pill, (0.0 - _pill.ActualWidth) / 2.0);
		Canvas.SetTop(_pill, (0.0 - _pill.ActualHeight) / 2.0);
	}

	private Path AddSegment(Canvas into, RadialItem item, double r0, double r1, double a0, double a1)
	{
		bool flag = item.Checked?.Invoke() ?? false;
		bool isEnabled = item.IsEnabled;
		Path path = new Path
		{
			Data = Sector(r0, r1, a0, a1),
			Fill = (flag ? CheckedFill : Fill),
			Stroke = (flag ? Accent : Stroke),
			StrokeThickness = 1.0
		};
		into.Children.Add(path);
		double num = (a0 + a1) / 2.0;
		double num2 = (r0 + r1) / 2.0;
		double num3 = Math.Min(96.0, (a1 - a0) * num2 - 10.0);
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 3.0,
			Width = num3,
			IsHitTestVisible = false
		};
		stackPanel.Children.Add(new FontIcon
		{
			Glyph = item.Glyph,
			FontSize = 18.0,
			FontFamily = (FontFamily)Application.Current.Resources["IconFont"],
			Foreground = ((!isEnabled) ? Dim : (flag ? Accent : Text)),
			HorizontalAlignment = HorizontalAlignment.Center
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = item.Label,
			FontSize = 10.0,
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			MaxLines = 2,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Foreground = (isEnabled ? Text : Dim),
			LineHeight = 12.0
		});
		Point point = At(num2, num);
		Canvas.SetLeft(stackPanel, point.X - num3 / 2.0);
		Canvas.SetTop(stackPanel, point.Y - 20.0);
		into.Children.Add(stackPanel);
		if (item.HasChildren)
		{
			Point item2 = At(r1 - 5.0, num);
			Point item3 = At(r1 - 12.0, num - 5.0 / (r1 - 12.0));
			Point item4 = At(r1 - 12.0, num + 5.0 / (r1 - 12.0));
			into.Children.Add(new Polygon
			{
				Points = new PointCollection { item2, item3, item4 },
				Fill = Brush("#CCFFFFFF"),
				IsHitTestVisible = false
			});
		}
		return path;
	}

	private void Unfold(int index)
	{
		if (index == _unfolded)
		{
			return;
		}
		_unfolded = index;
		_hoverOuter = -1;
		_outer.Children.Clear();
		_outerShapes.Clear();
		if (index >= 0 && _items[index].HasChildren)
		{
			IReadOnlyList<RadialItem> children = _items[index].Children;
			_outerStep = Math.Clamp(200.0 / (double)children.Count, 18.0, 30.0) * Deg;
			_outerStart = (double)index * InnerStep - (double)children.Count * _outerStep / 2.0;
			for (int i = 0; i < children.Count; i++)
			{
				_outerShapes.Add(AddSegment(_outer, children[i], 156.0, 246.0, _outerStart + (double)i * _outerStep, _outerStart + (double)(i + 1) * _outerStep));
			}
			Animate(_outer, 0.92, 90);
		}
	}

	private void Track(Point p)
	{
		double num = Math.Sqrt(p.X * p.X + p.Y * p.Y);
		double num2 = Math.Atan2(p.X, 0.0 - p.Y);
		if (num2 < 0.0)
		{
			num2 += Math.PI * 2.0;
		}
		int num3 = -1;
		int num4 = -1;
		if (num >= 41.6 && _items.Count > 0)
		{
			num3 = (int)Math.Floor((num2 + InnerStep / 2.0) / InnerStep) % _items.Count;
			if (_unfolded >= 0 && num >= 144.0)
			{
				double num5 = num2 - _outerStart;
				int num6 = (int)Math.Floor((num5 - Math.Floor(num5 / (Math.PI * 2.0)) * 2.0 * Math.PI) / _outerStep);
				if (num6 >= 0 && num6 < _items[_unfolded].Children.Count)
				{
					num4 = num6;
					num3 = _unfolded;
				}
			}
		}
		if (num3 == _hoverInner && num4 == _hoverOuter)
		{
			return;
		}
		if (num4 < 0)
		{
			Unfold((num3 >= 0 && _items[num3].HasChildren) ? num3 : (-1));
		}
		_hoverInner = num3;
		_hoverOuter = num4;
		for (int i = 0; i < _innerShapes.Count; i++)
		{
			Path path = _innerShapes[i];
			Brush fill;
			if (i == num3 && (num4 < 0 || !_items[i].HasChildren))
			{
				fill = HoverFill;
			}
			else
			{
				fill = ((i == num3) ? Brush("#FF2F4F78") : Base(_items[i]));
			}
			path.Fill = fill;
		}
		if (_unfolded >= 0)
		{
			for (int j = 0; j < _outerShapes.Count; j++)
			{
				_outerShapes[j].Fill = ((j == num4) ? HoverFill : Base(_items[_unfolded].Children[j]));
			}
		}
		UpdateCentre();
	}

	private static Brush Base(RadialItem item)
	{
		Func<bool>? func = item.Checked;
		if (func == null || !func())
		{
			return Fill;
		}
		return CheckedFill;
	}

	private void UpdateCentre()
	{
		RadialItem radialItem = Pointed();
		_title.Text = radialItem?.Label ?? Loc.T("Shortcuts");
		TextBlock hint = _hint;
		string text;
		if ((object)radialItem == null)
		{
			text = _idleHint;
		}
		else if (radialItem.IsEnabled)
		{
			if (radialItem.HasChildren)
			{
				text = Loc.T("Point at one of its items");
			}
			else
			{
				text = ((radialItem.Shortcut.Length > 0) ? radialItem.Shortcut : "");
			}
		}
		else
		{
			text = Loc.T("Not available here");
		}
		hint.Text = text;
		_hint.Visibility = ((_hint.Text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private static void Animate(UIElement element, double from, int milliseconds)
	{
		ScaleTransform target = (ScaleTransform)(element.RenderTransform = new ScaleTransform
		{
			ScaleX = from,
			ScaleY = from
		});
		Storyboard board = new Storyboard();
		Add(target, "ScaleX", from, 1.0);
		Add(target, "ScaleY", from, 1.0);
		board.Begin();
		void Add(DependencyObject target2, string property, double start, double end)
		{
			DoubleAnimation doubleAnimation = new DoubleAnimation
			{
				From = start,
				To = end,
				Duration = TimeSpan.FromMilliseconds(milliseconds),
				EasingFunction = new CubicEase
				{
					EasingMode = EasingMode.EaseOut
				}
			};
			Storyboard.SetTarget(doubleAnimation, target2);
			Storyboard.SetTargetProperty(doubleAnimation, property);
			board.Children.Add(doubleAnimation);
		}
	}

	private static SolidColorBrush Brush(string hex)
	{
		uint num = Convert.ToUInt32(hex.TrimStart('#'), 16);
		return new SolidColorBrush(Color.FromArgb((byte)(num >> 24), (byte)(num >> 16), (byte)(num >> 8), (byte)num));
	}
}
