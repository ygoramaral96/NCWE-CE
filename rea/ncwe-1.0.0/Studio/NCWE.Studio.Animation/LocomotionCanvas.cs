using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using NCWE.Core.Animation.Locomotion;
using Windows.Foundation;
using Windows.UI;

namespace NCWE.Studio.Animation;

public sealed class LocomotionCanvas : Grid
{
	private readonly Canvas _canvas = new Canvas
	{
		Background = new SolidColorBrush(Colors.Transparent)
	};

	private LocomotionGraph? _graph;

	private string? _selected;

	private string? _playing;

	private (string State, Point Grab, double X, double Y)? _drag;

	private const double W = 150.0;

	private const double H = 46.0;

	public event Action<string>? SelectState;

	public event Action<string>? SelectTransition;

	public event Action<string, double, double>? MoveState;

	public LocomotionCanvas()
	{
		ScrollViewer item = new ScrollViewer
		{
			HorizontalScrollMode = ScrollMode.Enabled,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalScrollMode = ScrollMode.Enabled,
			Content = _canvas
		};
		Children.Add(item);
		_canvas.PointerMoved += OnMoved;
		_canvas.PointerReleased += (object _, PointerRoutedEventArgs e) =>
		{
			(string, Point, double, double)? drag = _drag;
			if (drag.HasValue)
			{
				(string State, Point Grab, double X, double Y) d = drag.GetValueOrDefault();
				if ((object)_graph?.States.FirstOrDefault((LocomotionState s) => s.Id == d.State) != null)
				{
					MoveState?.Invoke(d.State, d.X, d.Y);
				}
			}
			_drag = null;
			_canvas.ReleasePointerCapture(e.Pointer);
		};
	}

	public void Show(LocomotionGraph graph, string? selected, string? playing)
	{
		_graph = graph;
		_selected = selected;
		_playing = playing;
		Redraw();
	}

	public void SetPlaying(string? state)
	{
		if (!(_playing == state))
		{
			_playing = state;
			Redraw();
		}
	}

	private void Redraw()
	{
		_canvas.Children.Clear();
		if ((object)_graph == null)
		{
			return;
		}
		double num = 600.0;
		double num2 = 200.0;
		Brush foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"];
		Brush foreground2 = (Brush)Application.Current.Resources["TextSecondaryBrush"];
		Brush brush = (Brush)Application.Current.Resources["AccentBrush"];
		Dictionary<string, (double, double)> dictionary = _graph.States.ToDictionary((LocomotionState s) => s.Id, Place);
		LocomotionTransition[] transitions = _graph.Transitions;
		foreach (LocomotionTransition t in transitions)
		{
			if (dictionary.TryGetValue(t.To, out var value))
			{
				(double, double) tuple = ((t.From == "*") ? (Math.Max(12.0, value.Item1 - 70.0), Math.Max(12.0, value.Item2 - 40.0)) : dictionary.GetValueOrDefault(t.From, (value.Item1 - 120.0, value.Item2)));
				double num4 = tuple.Item1 + ((t.From == "*") ? 0.0 : 75.0);
				double num5 = tuple.Item2 + ((t.From == "*") ? 0.0 : 23.0);
				double num6 = value.Item1 + 75.0;
				double num7 = value.Item2 + 23.0;
				double num8 = 0.0 - (num7 - num5);
				double num9 = num6 - num4;
				double num10 = Math.Max(1.0, Math.Sqrt(num8 * num8 + num9 * num9));
				double num11 = ((string.CompareOrdinal(t.From, t.To) < 0) ? 7 : (-7));
				num4 += num8 / num10 * num11;
				num5 += num9 / num10 * num11;
				num6 += num8 / num10 * num11;
				num7 += num9 / num10 * num11;
				bool flag = _selected == "t:" + t.Id;
				Brush brush2 = (flag ? brush : new SolidColorBrush(Color.FromArgb(170, 150, 170, 200)));
				Line line = new Line
				{
					X1 = num4,
					Y1 = num5,
					X2 = num6,
					Y2 = num7,
					Stroke = brush2,
					StrokeThickness = (flag ? 3 : 2),
					Tag = "t:" + t.Id
				};
				line.PointerPressed += (object _, PointerRoutedEventArgs e) =>
				{
					SelectTransition?.Invoke(t.Id);
					e.Handled = true;
				};
				ToolTipService.SetToolTip(line, $"{t.Id}: {t.From} → {t.To}" + ((t.Conditions.Length != 0) ? ("  (" + string.Join(", ", t.Conditions.Select((LocomotionCondition c) => $"{c.Parameter} {c.Operator} {c.Value:0.##}")) + ")") : ""));
				_canvas.Children.Add(line);
				double num12 = (num4 + num6) / 2.0;
				double num13 = (num5 + num7) / 2.0;
				double num14 = (num6 - num4) / num10;
				double num15 = (num7 - num5) / num10;
				Polygon polygon = new Polygon
				{
					Fill = brush2,
					Points = 
					{
						new Point(num12 + num14 * 8.0, num13 + num15 * 8.0),
						new Point(num12 - num14 * 6.0 - num15 * 6.0, num13 - num15 * 6.0 + num14 * 6.0),
						new Point(num12 - num14 * 6.0 + num15 * 6.0, num13 - num15 * 6.0 - num14 * 6.0)
					}
				};
				polygon.PointerPressed += (object _, PointerRoutedEventArgs e) =>
				{
					SelectTransition?.Invoke(t.Id);
					e.Handled = true;
				};
				_canvas.Children.Add(polygon);
				if (t.From == "*")
				{
					TextBlock textBlock = new TextBlock
					{
						Text = "✱",
						Foreground = brush2,
						FontSize = 14.0
					};
					Canvas.SetLeft(textBlock, num4 - 6.0);
					Canvas.SetTop(textBlock, num5 - 10.0);
					_canvas.Children.Add(textBlock);
				}
			}
		}
		LocomotionState[] states = _graph.States;
		foreach (LocomotionState locomotionState in states)
		{
			(double, double) tuple2 = dictionary[locomotionState.Id];
			double x = tuple2.Item1;
			double y = tuple2.Item2;
			num = Math.Max(num, x + 150.0 + 40.0);
			num2 = Math.Max(num2, y + 46.0 + 40.0);
			bool flag2 = _selected == "s:" + locomotionState.Id;
			bool flag3 = _playing == locomotionState.Id;
			bool flag4 = _graph.Entry == locomotionState.Id;
			Border border = new Border
			{
				Width = 150.0,
				Height = 46.0,
				CornerRadius = new CornerRadius(6.0),
				Padding = new Thickness(8.0, 4.0, 8.0, 4.0),
				Background = new SolidColorBrush(flag3 ? Color.FromArgb(byte.MaxValue, 34, 70, 92) : Color.FromArgb(byte.MaxValue, 30, 34, 42)),
				BorderBrush = (flag2 ? brush : new SolidColorBrush(flag4 ? Color.FromArgb(byte.MaxValue, 110, 200, 140) : Color.FromArgb(byte.MaxValue, 70, 78, 92))),
				BorderThickness = new Thickness((!(flag2 | flag4)) ? 1 : 2)
			};
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new TextBlock
			{
				Text = locomotionState.Name,
				Foreground = foreground,
				FontSize = 12.5,
				FontWeight = FontWeights.SemiBold,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			string text = locomotionState.Motion.Type switch
			{
				"clip" => Loc.F("clip {0}", locomotionState.Motion.Clip), 
				"blend1d" => Loc.F("blend on {0} ({1})", locomotionState.Motion.Parameter, locomotionState.Motion.Points.Length), 
				"blend2d" => Loc.F("blend on {0}, {1} ({2})", locomotionState.Motion.Parameter, locomotionState.Motion.ParameterY, locomotionState.Motion.Points.Length), 
				_ => Loc.T("the game's own movement"), 
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = text,
				Foreground = foreground2,
				FontSize = 11.0,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			border.Child = stackPanel;
			Canvas.SetLeft(border, x);
			Canvas.SetTop(border, y);
			string id = locomotionState.Id;
			border.PointerPressed += (object _, PointerRoutedEventArgs e) =>
			{
				SelectState?.Invoke(id);
				_drag = (id, e.GetCurrentPoint(_canvas).Position, x, y);
				_canvas.CapturePointer(e.Pointer);
				e.Handled = true;
			};
			_canvas.Children.Add(border);
		}
		_canvas.Width = num;
		_canvas.Height = num2;
		(double X, double Y) Place(LocomotionState s)
		{
			(string, Point, double, double)? drag = _drag;
			if (drag.HasValue)
			{
				(string, Point, double, double) valueOrDefault = drag.GetValueOrDefault();
				if (valueOrDefault.Item1 == s.Id)
				{
					return (X: valueOrDefault.Item3, Y: valueOrDefault.Item4);
				}
			}
			return (X: s.X, Y: s.Y);
		}
	}

	private void OnMoved(object sender, PointerRoutedEventArgs e)
	{
		(string, Point, double, double)? drag = _drag;
		if (!drag.HasValue)
		{
			return;
		}
		(string State, Point Grab, double X, double Y) d = drag.GetValueOrDefault();
		if ((object)_graph != null)
		{
			Point position = e.GetCurrentPoint(_canvas).Position;
			LocomotionState locomotionState = _graph.States.First((LocomotionState s) => s.Id == d.State);
			double item = Math.Max(0.0, Math.Round((locomotionState.X + position.X - d.Grab.X) / 10.0) * 10.0);
			double item2 = Math.Max(0.0, Math.Round((locomotionState.Y + position.Y - d.Grab.Y) / 10.0) * 10.0);
			_drag = (d.State, d.Grab, item, item2);
			Redraw();
		}
	}
}
