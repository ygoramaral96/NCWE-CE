using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using NCWE.Core.Fx;
using Windows.Foundation;
using Windows.Globalization.NumberFormatting;
using Windows.System;
using Windows.UI;
using Windows.UI.Text;

namespace NCWE.Studio.Vfx;

internal static class VfxFields
{
	public const double LabelWidth = 118.0;

	private static readonly Color[] AxisColors = new Color[4]
	{
		ColorHelper.FromArgb(byte.MaxValue, 217, 83, 79),
		ColorHelper.FromArgb(byte.MaxValue, 109, 186, 78),
		ColorHelper.FromArgb(byte.MaxValue, 79, 143, 224),
		ColorHelper.FromArgb(byte.MaxValue, 160, 160, 160)
	};

	public static FontWeight SemiBold => FontWeights.SemiBold;

	public static Style Res(string key)
	{
		return (Style)Application.Current.Resources[key];
	}

	public static Brush Brush(string key)
	{
		return (Brush)Application.Current.Resources[key];
	}

	public static INumberFormatter2 Formatter(int digits = 3)
	{
		return new DecimalFormatter
		{
			FractionDigits = 0,
			IntegerDigits = 1,
			IsGrouped = false,
			IsDecimalPointAlwaysDisplayed = false,
			NumberRounder = new IncrementNumberRounder
			{
				Increment = Math.Pow(10.0, -digits),
				RoundingAlgorithm = RoundingAlgorithm.RoundHalfAwayFromZero
			}
		};
	}

	public static Grid Row(string label, UIElement field, string hint = "")
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 8.0,
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(118.0)
				},
				new ColumnDefinition()
			}
		};
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			Style = Res("PropLabelStyle"),
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		if (hint.Length > 0)
		{
			ToolTipService.SetToolTip(textBlock, hint);
		}
		grid.Children.Add(textBlock);
		Grid.SetColumn((FrameworkElement)field, 1);
		grid.Children.Add(field);
		return grid;
	}

	public static TextBlock Section(string title)
	{
		return new TextBlock
		{
			Text = title.ToUpperInvariant(),
			Style = Res("SectionHeaderStyle"),
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
	}

	public static TextBlock Hint(string text)
	{
		return new TextBlock
		{
			Text = text,
			Style = Res("HintStyle"),
			TextWrapping = TextWrapping.Wrap
		};
	}

	public static NumberBox Number(double value, Action<double> changed, double min = -100000.0, double max = 100000.0, double step = 0.1, int digits = 3, double width = double.NaN)
	{
		NumberBox numberBox = new NumberBox();
		numberBox.Value = Math.Round(value, digits);
		numberBox.Minimum = min;
		numberBox.Maximum = max;
		numberBox.SmallChange = step;
		numberBox.LargeChange = step * 10.0;
		numberBox.Width = width;
		numberBox.MinWidth = 54.0;
		numberBox.SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden;
		numberBox.NumberFormatter = Formatter(digits);
		numberBox.ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten;
		numberBox.ValueChanged += (NumberBox _, NumberBoxValueChangedEventArgs e) =>
		{
			if (!double.IsNaN(e.NewValue) && Math.Abs(e.NewValue - e.OldValue) > 1E-09)
			{
				changed(e.NewValue);
			}
		};
		return numberBox;
	}

	public static Grid Numbers(float[] values, int count, Action<int, double> changed, double min = -100000.0, double max = 100000.0, double step = 0.1, bool axisTags = true)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 4.0
		};
		for (int i = 0; i < count; i++)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			int channel = i;
			NumberBox numberBox = Number((i < values.Length) ? values[i] : 0f, (double v) =>
			{
				changed(channel, v);
			}, min, max, step);
			if (axisTags && count > 1)
			{
				numberBox.BorderBrush = new SolidColorBrush(AxisColors[i]);
			}
			if (axisTags && count > 1)
			{
				numberBox.BorderThickness = new Thickness(0.0, 0.0, 0.0, 2.0);
			}
			Grid.SetColumn(numberBox, i);
			grid.Children.Add(numberBox);
		}
		return grid;
	}

	public static ToggleSwitch Toggle(bool on, Action<bool> changed)
	{
		ToggleSwitch toggle = new ToggleSwitch
		{
			IsOn = on,
			OnContent = "",
			OffContent = "",
			MinWidth = 0.0
		};
		toggle.Toggled += (object _, RoutedEventArgs _) =>
		{
			changed(toggle.IsOn);
		};
		return toggle;
	}

	public static CheckBox Check(string label, bool on, Action<bool> changed, string hint = "")
	{
		CheckBox box = new CheckBox
		{
			Content = label,
			IsChecked = on,
			MinWidth = 0.0
		};
		if (hint.Length > 0)
		{
			ToolTipService.SetToolTip(box, hint);
		}
		box.Click += (object _, RoutedEventArgs _) =>
		{
			changed(box.IsChecked == true);
		};
		return box;
	}

	public static TextBox Text(string value, Action<string> committed, string placeholder = "")
	{
		TextBox box = new TextBox
		{
			Text = value,
			PlaceholderText = placeholder
		};
		box.LostFocus += (object _, RoutedEventArgs _) =>
		{
			if (box.Text != value)
			{
				value = box.Text;
				committed(box.Text);
			}
		};
		box.KeyDown += (object _, KeyRoutedEventArgs e) =>
		{
			if (e.Key == VirtualKey.Enter && box.Text != value)
			{
				value = box.Text;
				committed(box.Text);
				e.Handled = true;
			}
		};
		return box;
	}

	public static ComboBox Choice(IReadOnlyList<string> labels, int selected, Action<int> changed)
	{
		ComboBox box = new ComboBox
		{
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		foreach (string label in labels)
		{
			box.Items.Add(label);
		}
		box.SelectedIndex = Math.Clamp(selected, -1, labels.Count - 1);
		box.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (box.SelectedIndex >= 0)
			{
				changed(box.SelectedIndex);
			}
		};
		return box;
	}

	public static Color ToColor(float r, float g, float b, float a = 1f)
	{
		return ColorHelper.FromArgb((byte)Math.Clamp(a * 255f, 0f, 255f), (byte)Math.Clamp(r * 255f, 0f, 255f), (byte)Math.Clamp(g * 255f, 0f, 255f), (byte)Math.Clamp(b * 255f, 0f, 255f));
	}

	public static Button ColorButton(float[] rgba, Action<float[]> changed, bool alpha = false)
	{
		Border swatch = new Border
		{
			Height = 22.0,
			MinWidth = 70.0,
			CornerRadius = new CornerRadius(3.0),
			Background = new SolidColorBrush(ToColor(rgba[0], rgba[1], rgba[2])),
			BorderBrush = Brush("StrongHairlineBrush"),
			BorderThickness = new Thickness(1.0)
		};
		ColorPicker colorPicker = new ColorPicker
		{
			Color = ToColor(rgba[0], rgba[1], rgba[2], (rgba.Length > 3) ? rgba[3] : 1f),
			IsAlphaEnabled = alpha,
			IsMoreButtonVisible = true,
			ColorSpectrumShape = ColorSpectrumShape.Ring
		};
		colorPicker.ColorChanged += (ColorPicker _, ColorChangedEventArgs e) =>
		{
			Color newColor = e.NewColor;
			swatch.Background = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, newColor.R, newColor.G, newColor.B));
			changed(new float[4]
			{
				(float)(int)newColor.R / 255f,
				(float)(int)newColor.G / 255f,
				(float)(int)newColor.B / 255f,
				alpha ? ((float)(int)newColor.A / 255f) : ((rgba.Length > 3) ? rgba[3] : 1f)
			});
		};
		return new Button
		{
			Content = swatch,
			Padding = new Thickness(2.0),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			Flyout = new Flyout
			{
				Content = colorPicker
			}
		};
	}

	public static Button IconButton(string glyph, string tip, Action click, double size = 12.0)
	{
		Button button = new Button
		{
			Content = new FontIcon
			{
				Glyph = glyph,
				FontSize = size
			},
			Style = Res("IconButtonStyle"),
			Padding = new Thickness(5.0, 3.0, 5.0, 3.0),
			MinWidth = 0.0,
			MinHeight = 0.0
		};
		ToolTipService.SetToolTip(button, tip);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			click();
		};
		return button;
	}

	public static StackPanel Value(string label, VfxValue value, int channels, bool color, string unit, string hint, Action<VfxValue, string> changed, Action editCurve)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 4.0
		};
		Grid grid = new Grid
		{
			ColumnSpacing = 6.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(118.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBlock textBlock = new TextBlock
		{
			Text = ((unit.Length > 0) ? (label + " (" + Loc.T(unit) + ")") : label),
			Style = Res("PropLabelStyle"),
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		if (hint.Length > 0)
		{
			ToolTipService.SetToolTip(textBlock, hint);
		}
		grid.Children.Add(textBlock);
		string[] array = new string[4]
		{
			Loc.T("Constant"),
			Loc.T("Random"),
			Loc.T("Ramp (start → end)"),
			Loc.T("Curve")
		};
		ComboBox mode = new ComboBox
		{
			HorizontalAlignment = HorizontalAlignment.Stretch,
			FontSize = 12.0,
			MinHeight = 28.0,
			Padding = new Thickness(8.0, 2.0, 4.0, 2.0)
		};
		string[] array2 = array;
		foreach (string item in array2)
		{
			mode.Items.Add(item);
		}
		mode.SelectedIndex = (int)value.Mode;
		ToolTipService.SetToolTip(mode, Loc.T("Constant: one value. Random: drawn between two values for each particle. Ramp: from a start to an end over the life. Curve: keys over the life."));
		Grid.SetColumn(mode, 1);
		grid.Children.Add(mode);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 2.0
		};
		if (channels > 1 && !color)
		{
			ToggleButton uniform = new ToggleButton
			{
				IsChecked = value.Uniform,
				Content = new FontIcon
				{
					Glyph = "\ue71b",
					FontSize = 12.0
				},
				Padding = new Thickness(5.0, 3.0, 5.0, 3.0),
				MinWidth = 0.0,
				MinHeight = 0.0
			};
			ToolTipService.SetToolTip(uniform, Loc.T("One number for every axis (a uniform size)"));
			uniform.Click += (object _, RoutedEventArgs _) =>
			{
				VfxValue vfxValue = value.Clone();
				vfxValue.Uniform = uniform.IsChecked == true;
				if (vfxValue.Uniform)
				{
					vfxValue.A = new float[4]
					{
						vfxValue.A[0],
						vfxValue.A[0],
						vfxValue.A[0],
						vfxValue.A[0]
					};
					vfxValue.B = new float[4]
					{
						vfxValue.B[0],
						vfxValue.B[0],
						vfxValue.B[0],
						vfxValue.B[0]
					};
					foreach (VfxKey key in vfxValue.Keys)
					{
						key.Value = new float[4]
						{
							key.Value[0],
							key.Value[0],
							key.Value[0],
							key.Value[0]
						};
					}
				}
				changed(vfxValue, "");
			};
			stackPanel2.Children.Add(uniform);
		}
		if (value.Mode == FxValue.Mode.Curve)
		{
			stackPanel2.Children.Add(IconButton("\ue9d2", Loc.T("Edit the curve below"), editCurve));
		}
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		stackPanel.Children.Add(grid);
		mode.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (mode.SelectedIndex >= 0 && mode.SelectedIndex != (int)value.Mode)
			{
				VfxValue vfxValue = value.Clone();
				FxValue.Mode selectedIndex = (FxValue.Mode)mode.SelectedIndex;
				if (selectedIndex == FxValue.Mode.Random && value.Mode == FxValue.Mode.Constant)
				{
					vfxValue.A = vfxValue.A.Select((float x) => x * 0.8f).ToArray();
					vfxValue.B = value.A.Select((float x) => x * 1.2f).ToArray();
				}
				if (selectedIndex == FxValue.Mode.StartEnd && value.Mode == FxValue.Mode.Constant)
				{
					vfxValue.B = (float[])value.A.Clone();
				}
				if (selectedIndex == FxValue.Mode.Curve)
				{
					List<VfxKey> list;
					if (value.Mode != FxValue.Mode.Constant)
					{
						int num = 2;
						list = new List<VfxKey>(num);
						CollectionsMarshal.SetCount(list, num);
						Span<VfxKey> span = CollectionsMarshal.AsSpan(list);
						span[0] = new VfxKey(0f, vfxValue.A[0], vfxValue.A[1], vfxValue.A[2], vfxValue.A[3]);
						span[1] = new VfxKey(1f, vfxValue.B[0], vfxValue.B[1], vfxValue.B[2], vfxValue.B[3]);
					}
					else
					{
						int num = 2;
						list = new List<VfxKey>(num);
						CollectionsMarshal.SetCount(list, num);
						Span<VfxKey> span2 = CollectionsMarshal.AsSpan(list);
						span2[0] = new VfxKey(0f, vfxValue.A[0], vfxValue.A[1], vfxValue.A[2], vfxValue.A[3]);
						span2[1] = new VfxKey(1f, vfxValue.A[0], vfxValue.A[1], vfxValue.A[2], vfxValue.A[3]);
					}
					vfxValue.Keys = list;
				}
				if (value.Mode == FxValue.Mode.Curve && value.Keys.Count > 0)
				{
					vfxValue.A = (float[])value.Keys[0].Value.Clone();
					List<VfxKey> keys = value.Keys;
					vfxValue.B = (float[])keys[keys.Count - 1].Value.Clone();
				}
				vfxValue.Mode = selectedIndex;
				changed(vfxValue, "");
				if (selectedIndex == FxValue.Mode.Curve)
				{
					editCurve();
				}
			}
		};
		int shown = (value.Uniform ? 1 : channels);
		switch (value.Mode)
		{
		case FxValue.Mode.Constant:
			stackPanel.Children.Add(Indent(Fields(value.A, second: false, "a")));
			break;
		case FxValue.Mode.Random:
			stackPanel.Children.Add(Row(Loc.T("  min"), Fields(value.A, second: false, "a")));
			stackPanel.Children.Add(Row(Loc.T("  max"), Fields(value.B, second: true, "b")));
			if (color)
			{
				stackPanel.Children.Add(Indent(Check(Loc.T("Each channel drawn apart"), value.PerChannel, (bool on) =>
				{
					VfxValue vfxValue = value.Clone();
					vfxValue.PerChannel = on;
					changed(vfxValue, "");
				})));
			}
			break;
		case FxValue.Mode.StartEnd:
			stackPanel.Children.Add(Row(Loc.T("  start"), Fields(value.A, second: false, "a")));
			stackPanel.Children.Add(Row(Loc.T("  end"), Fields(value.B, second: true, "b")));
			break;
		default:
			stackPanel.Children.Add(Indent(CurveStrip(value, shown, color, editCurve)));
			break;
		}
		return stackPanel;
		UIElement Fields(float[] source, bool second, string tag)
		{
			if (color)
			{
				return ColorButton(source, (float[] rgba) =>
				{
					VfxValue vfxValue = value.Clone();
					float[] array3 = (second ? vfxValue.B : vfxValue.A);
					for (int j = 0; j < 3; j++)
					{
						array3[j] = rgba[j];
					}
					changed(vfxValue, label + tag);
				});
			}
			return Numbers(source, shown, (int c, double x) =>
			{
				VfxValue vfxValue = value.Clone();
				float[] array3 = (second ? vfxValue.B : vfxValue.A);
				if (vfxValue.Uniform)
				{
					for (int j = 0; j < 4; j++)
					{
						array3[j] = (float)x;
					}
				}
				else
				{
					array3[c] = (float)x;
				}
				changed(vfxValue, label + tag + c);
			});
		}
	}

	private static FrameworkElement Indent(UIElement e)
	{
		return new Border
		{
			Child = e,
			Margin = new Thickness(126.0, 0.0, 0.0, 0.0)
		};
	}

	private static Button CurveStrip(VfxValue value, int channels, bool color, Action open)
	{
		Grid grid = new Grid
		{
			Height = 30.0,
			Background = Brush("FieldBackgroundBrush")
		};
		if (color && value.Keys.Count > 0)
		{
			LinearGradientBrush linearGradientBrush = new LinearGradientBrush
			{
				StartPoint = new Point(0f, 0f),
				EndPoint = new Point(1f, 0f)
			};
			foreach (VfxKey key in value.Keys)
			{
				linearGradientBrush.GradientStops.Add(new GradientStop
				{
					Offset = key.Time,
					Color = ToColor(MathF.Pow(Math.Clamp(key.Value[0], 0f, 1f), 0.45454544f), MathF.Pow(Math.Clamp(key.Value[1], 0f, 1f), 0.45454544f), MathF.Pow(Math.Clamp(key.Value[2], 0f, 1f), 0.45454544f))
				});
			}
			grid.Children.Add(new Rectangle
			{
				Fill = linearGradientBrush
			});
		}
		else
		{
			float num = float.MaxValue;
			float num2 = float.MinValue;
			foreach (VfxKey key2 in value.Keys)
			{
				for (int i = 0; i < channels; i++)
				{
					num = MathF.Min(num, key2.Value[i]);
					num2 = MathF.Max(num2, key2.Value[i]);
				}
			}
			if (num2 - num < 0.0001f)
			{
				num2 = num + 1f;
			}
			Viewbox viewbox = new Viewbox
			{
				Stretch = Stretch.Fill
			};
			Canvas canvas = new Canvas
			{
				Width = 100.0,
				Height = 30.0
			};
			for (int j = 0; j < channels; j++)
			{
				Polyline polyline = new Polyline
				{
					Stroke = new SolidColorBrush((channels == 1) ? Colors.White : AxisColors[j]),
					StrokeThickness = 1.5
				};
				foreach (VfxKey key3 in value.Keys)
				{
					polyline.Points.Add(new Point(key3.Time * 100f, 27f - (key3.Value[j] - num) / (num2 - num) * 24f));
				}
				canvas.Children.Add(polyline);
			}
			viewbox.Child = canvas;
			grid.Children.Add(viewbox);
		}
		grid.Children.Add(new TextBlock
		{
			Text = Loc.F("{0} keys · edit", value.Keys.Count),
			FontSize = 10.5,
			Foreground = Brush("TextSecondaryBrush"),
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(0.0, 0.0, 4.0, 1.0)
		});
		Button button = new Button
		{
			Content = grid,
			Padding = new Thickness(0.0),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			VerticalContentAlignment = VerticalAlignment.Stretch
		};
		ToolTipService.SetToolTip(button, Loc.T("Edit the curve below"));
		button.Click += (object _, RoutedEventArgs _) =>
		{
			open();
		};
		return button;
	}

	public static string Summary(VfxValue v, int channels, string unit = "")
	{
		string text = ((unit.Length > 0 && unit != "turns") ? (" " + unit) : "");
		return v.Mode switch
		{
			FxValue.Mode.Random => Vec(v.A) + " – " + Vec(v.B) + text, 
			FxValue.Mode.StartEnd => Vec(v.A) + " → " + Vec(v.B) + text, 
			FxValue.Mode.Curve => Loc.F("curve, {0} keys", v.Keys.Count), 
			_ => Vec(v.A) + text, 
		};
		static string F(float x)
		{
			string text2;
			if (Math.Abs(x) >= 100f)
			{
				text2 = "0";
			}
			else
			{
				text2 = ((Math.Abs(x) >= 10f) ? "0.#" : "0.##");
			}
			return x.ToString(text2, CultureInfo.InvariantCulture);
		}
		string Vec(float[] a)
		{
			if (!v.Uniform && channels != 1)
			{
				return string.Join(" ", a.Take(Math.Min(channels, 3)).Select(F));
			}
			return F(a[0]);
		}
	}
}
