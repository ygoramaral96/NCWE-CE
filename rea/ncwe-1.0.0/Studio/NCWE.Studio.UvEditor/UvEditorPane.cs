using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NCWE.Core;
using NCWE.Core.MeshEditing;
using NCWE.Studio.Session;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI.Core;

namespace NCWE.Studio.UvEditor;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_SizerGridWinRTTypeDetails))]
public sealed class UvEditorPane : Grid
{
	private enum Drag
	{
		None,
		Box,
		Pan,
		Tweak
	}

	private enum Modal
	{
		None,
		Grab,
		Rotate,
		Scale
	}

	private sealed class MapDrawing
	{
		public required UvMap Map;

		public required int[] EdgeA;

		public required int[] EdgeB;

		public required bool[] EdgeSeam;

		public required int[] VertexCorner;

		public required bool[] Pinned;
	}

	private sealed class Buckets
	{
		public int[] Start = Array.Empty<int>();

		public int[] List = Array.Empty<int>();

		public int[] First = Array.Empty<int>();

		public int[] Last = Array.Empty<int>();

		public int[] Counts = Array.Empty<int>();

		public void Fill(int count, int bands, Func<int, (int First, int Last)> span)
		{
			int num = ((count < 20000) ? 1 : Math.Min(16, Environment.ProcessorCount));
			int per = (count + num - 1) / Math.Max(1, num);
			if (First.Length < count)
			{
				First = new int[count + count / 4];
				Last = new int[First.Length];
			}
			if (Counts.Length < num * bands)
			{
				Counts = new int[num * bands];
			}
			else
			{
				Array.Clear(Counts, 0, num * bands);
			}
			if (Start.Length < bands + 1)
			{
				Start = new int[bands + 1];
			}
			int[] first = First;
			int[] last = Last;
			int[] counts = Counts;
			UiParallel.For(num, (int chunk) =>
			{
				int num6 = chunk * bands;
				int i = chunk * per;
				for (int num7 = Math.Min(count, (chunk + 1) * per); i < num7; i++)
				{
					var (num8, num9) = span(i);
					first[i] = num8;
					last[i] = num9;
					for (int j = num8; j <= num9; j++)
					{
						counts[num6 + j]++;
					}
				}
			});
			int num2 = 0;
			for (int num3 = 0; num3 < bands; num3++)
			{
				Start[num3] = num2;
				for (int num4 = 0; num4 < num; num4++)
				{
					int num5 = counts[num4 * bands + num3];
					counts[num4 * bands + num3] = num2;
					num2 += num5;
				}
			}
			Start[bands] = num2;
			if (List.Length < num2)
			{
				List = new int[num2 + num2 / 4];
			}
			int[] list = List;
			UiParallel.For(num, (int chunk) =>
			{
				int num6 = chunk * bands;
				int i = chunk * per;
				for (int num7 = Math.Min(count, (chunk + 1) * per); i < num7; i++)
				{
					for (int j = first[i]; j <= last[i]; j++)
					{
						list[counts[num6 + j]++] = i;
					}
				}
			});
		}
	}

	private readonly Image _image = new Image
	{
		Stretch = Stretch.None,
		HorizontalAlignment = HorizontalAlignment.Left,
		VerticalAlignment = VerticalAlignment.Top
	};

	private readonly Border _surface = new Border
	{
		Background = new SolidColorBrush(Colors.Transparent)
	};

	private readonly Grid _view = new Grid
	{
		Background = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 27, 28, 32))
	};

	private readonly TextBlock _title = new TextBlock
	{
		FontSize = 13.0,
		FontWeight = FontWeights.SemiBold,
		VerticalAlignment = VerticalAlignment.Center,
		TextTrimming = TextTrimming.CharacterEllipsis
	};

	private readonly TextBlock _status = new TextBlock
	{
		FontSize = 11.5,
		TextWrapping = TextWrapping.Wrap,
		Opacity = 0.85
	};

	private readonly TextBlock _modalText = new TextBlock
	{
		FontSize = 12.0,
		Margin = new Thickness(8.0, 6.0, 8.0, 6.0),
		Foreground = new SolidColorBrush(Colors.White)
	};

	private readonly Border _modalBadge;

	private readonly ToggleButton[] _modes = new ToggleButton[4];

	private readonly ToggleButton _sync = new ToggleButton();

	private readonly ComboBox _pivot = new ComboBox();

	private readonly ComboBox _channel = new ComboBox();

	private readonly ComboBox _background = new ComboBox();

	private readonly ComboBox _stretch = new ComboBox();

	private readonly ComboBox _textureSize = new ComboBox();

	private readonly ComboBox _material = new ComboBox();

	private string _materialsShown = "";

	private readonly NumberBox _centerU = new NumberBox();

	private readonly NumberBox _centerV = new NumberBox();

	private readonly NumberBox _density = new NumberBox();

	private WriteableBitmap? _bitmap;

	private readonly UvRaster _raster = new UvRaster();

	private float _scale = 300f;

	private Vector2 _origin = new Vector2(40f, 40f);

	private bool _framed;

	private bool _syncing;

	private long _drawnVersion = -1L;

	private bool _redrawQueued;

	private object? _drawnMap;

	private UvBackground _backgroundMode;

	private UvStretchView _stretchMode;

	private SurfaceTexture? _image2;

	private string? _imagePath;

	private Drag _drag;

	private Vector2 _pressAt;

	private Vector2 _pointer;

	private bool _pressShift;

	private bool _pressCtrl;

	private Modal _modal;

	private int _axis;

	private string _typed = "";

	private Vector2 _modalStart;

	private Vector2 _modalPivot;

	private List<int> _modalCorners = new List<int>();

	private Vector2[] _modalBase = Array.Empty<Vector2>();

	private Vector2[] _modalResult = Array.Empty<Vector2>();

	private bool _modalFromDrag;

	private static readonly Vector4 Edge = new Vector4(0.85f, 0.87f, 0.9f, 0.55f);

	private static readonly Vector4 EdgeSelected = new Vector4(1f, 0.6f, 0.15f, 1f);

	private static readonly Vector4 Seam = new Vector4(1f, 0.25f, 0.25f, 1f);

	private static readonly Vector4 VertexColor = new Vector4(0.9f, 0.92f, 0.95f, 0.9f);

	private static readonly Vector4 FaceSelected = new Vector4(1f, 0.55f, 0.1f, 0.22f);

	private static readonly Vector4 Pin = new Vector4(1f, 0.2f, 0.2f, 1f);

	private static readonly Vector4 Grid1 = new Vector4(0.95f, 0.95f, 0.95f, 0.35f);

	private static readonly Vector4 Grid8 = new Vector4(0.95f, 0.95f, 0.95f, 0.08f);

	private static readonly Vector4 Hover = new Vector4(1f, 1f, 1f, 0.5f);

	private int _hoverFace = -1;

	private MapDrawing? _drawing;

	private (Vector2[] Uv, UvStretchView Mode, Vector4[] Colors)? _stretchColors;

	private readonly Buckets _edgeBuckets = new Buckets();

	private readonly Buckets _faceBuckets = new Buckets();

	private readonly Buckets _vertexBuckets = new Buckets();

	private Vector2[] _screen = Array.Empty<Vector2>();

	private bool[] _selectedFlags = Array.Empty<bool>();

	private (UvMap Map, Vector2[] Uv, long Version, int Texture)? _statsKey;

	private string _statsText = "";

	private object? _drawnMaterials;

	private object? _drawnAdded;

	internal static int BenchBands;

	internal Func<StudioSession?>? Session { get; set; }

	internal Action? Closed { get; set; }

	internal Func<Task<string?>>? PickImage { get; set; }

	public bool IsOpen => Visibility == Visibility.Visible;

	internal int TextureSize
	{
		get
		{
			if (_textureSize.SelectedItem is ComboBoxItem { Tag: var tag } && tag is int)
			{
				return (int)tag;
			}
			return 1024;
		}
	}

	internal bool UnwrapCutAtIslands { get; set; } = true;

	internal bool UnwrapPack { get; set; } = true;

	internal float PackMargin { get; set; } = 0.005f;

	internal Vector2 ViewSize => new Vector2((float)_view.ActualWidth, (float)_view.ActualHeight);

	internal string? ImagePath => _imagePath;

	public UvEditorPane()
	{
		Background = (Brush)Application.Current.Resources["SidebarBackgroundBrush"];
		RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		IsTabStop = true;
		UseSystemFocusVisuals = false;
		Grid grid = new Grid
		{
			Padding = new Thickness(10.0, 6.0, 6.0, 4.0),
			ColumnSpacing = 8.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(new FontIcon
		{
			Glyph = "\ue8b3",
			FontSize = 14.0
		});
		Grid.SetColumn(_title, 1);
		grid.Children.Add(_title);
		Button button = new Button
		{
			Content = new FontIcon
			{
				Glyph = "\ue711",
				FontSize = 11.0
			},
			Padding = new Thickness(6.0, 4.0, 6.0, 4.0),
			Background = new SolidColorBrush(Colors.Transparent),
			BorderThickness = new Thickness(0.0)
		};
		ToolTipService.SetToolTip(button, Loc.T("Close the UV editor"));
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Closed?.Invoke();
		};
		Grid.SetColumn(button, 2);
		grid.Children.Add(button);
		Children.Add(grid);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Spacing = 4.0,
			Padding = new Thickness(8.0, 0.0, 8.0, 6.0)
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 2.0
		};
		stackPanel2.Children.Add(MenuButton(Loc.T("View"), ViewMenu));
		stackPanel2.Children.Add(MenuButton(Loc.T("Select"), SelectMenu));
		stackPanel2.Children.Add(MenuButton(Loc.T("UV"), UvMenu));
		stackPanel2.Children.Add(MenuButton(Loc.T("Island"), IslandMenu));
		stackPanel2.Children.Add(new Border
		{
			Width = 8.0
		});
		string[] array = new string[4] { "\ue91f", "\ue879", "\ue81e", "\ue8a9" };
		string[] array2 = new string[4] { "UV vertices (1)", "UV edges (2)", "Faces (3)", "Islands (4)" };
		for (int num = 0; num < 4; num++)
		{
			int mode = num;
			ToggleButton toggleButton = (_modes[num] = new ToggleButton
			{
				Content = new FontIcon
				{
					Glyph = array[num],
					FontSize = 13.0
				},
				Padding = new Thickness(7.0, 4.0, 7.0, 4.0),
				MinWidth = 0.0
			});
			ToolTipService.SetToolTip(toggleButton, Loc.T(array2[num]));
			toggleButton.Click += (object _, RoutedEventArgs _) =>
			{
				SetMode((UvSelectMode)mode);
			};
			stackPanel2.Children.Add(toggleButton);
		}
		_sync.Content = new FontIcon
		{
			Glyph = "\ue895",
			FontSize = 13.0
		};
		_sync.Padding = new Thickness(7.0, 4.0, 7.0, 4.0);
		_sync.MinWidth = 0.0;
		_sync.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		ToolTipService.SetToolTip(_sync, Loc.T("Sync selection: the UV editor shows every face and its face selection is the 3D view's"));
		_sync.Click += (object _, RoutedEventArgs _) =>
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null)
			{
				studioSession.UvSync = _sync.IsChecked == true;
				Redraw(force: true);
			}
		};
		stackPanel2.Children.Add(_sync);
		stackPanel.Children.Add(stackPanel2);
		Grid quick = new Grid
		{
			ColumnSpacing = 4.0
		};
		for (int num2 = 0; num2 < 3; num2++)
		{
			quick.ColumnDefinitions.Add(new ColumnDefinition());
		}
		Quick("Fit to texture", 0, FitTexture);
		Quick("Cube projection", 1, CubeFit);
		Quick("Unwrap", 2, Unwrap);
		stackPanel.Children.Add(quick);
		_material.HorizontalAlignment = HorizontalAlignment.Stretch;
		ToolTipService.SetToolTip(_material, Loc.T("The material whose UVs are shown and edited: each material of the mesh has its own texture, so its UVs are laid out over that one (all materials: every face, over the biggest one's texture)"));
		_material.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_syncing)
			{
				StudioSession studioSession = Session?.Invoke();
				if (studioSession != null && _material.SelectedItem is ComboBoxItem comboBoxItem)
				{
					studioSession.UvMaterial = comboBoxItem.Tag as string;
					_framed = false;
					Redraw(force: true);
				}
			}
		};
		stackPanel.Children.Add(_material);
		Grid grid2 = new Grid
		{
			ColumnSpacing = 4.0
		};
		double[] array3 = new double[4] { 1.4, 0.8, 1.1, 0.8 };
		foreach (double value in array3)
		{
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(value, GridUnitType.Star)
			});
		}
		Choice(_pivot, grid2, 0, "Pivot", new (string, UvPivot)[4]
		{
			("Bounding box", UvPivot.BoundingBox),
			("Median", UvPivot.Median),
			("2D cursor", UvPivot.Cursor),
			("Individual", UvPivot.Individual)
		}, (UvPivot v) =>
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null)
			{
				studioSession.UvPivot = v;
			}
		});
		Choice(_channel, grid2, 1, "UV set", new (string, int)[2]
		{
			("UV 0", 0),
			("UV 1", 1)
		}, (int v) =>
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null)
			{
				studioSession.UvChannel = v;
				_framed = false;
				Redraw(force: true);
			}
		});
		Choice(_background, grid2, 2, "Background", new (string, UvBackground)[4]
		{
			("Material", UvBackground.Material),
			("Checker", UvBackground.Checker),
			("Image…", UvBackground.Image),
			("None", UvBackground.None)
		}, (UvBackground v) =>
		{
			SetBackground(v);
		});
		Choice(_stretch, grid2, 3, "Stretch", new (string, UvStretchView)[3]
		{
			("Off", UvStretchView.Off),
			("Area", UvStretchView.Area),
			("Angle", UvStretchView.Angle)
		}, (UvStretchView v) =>
		{
			_stretchMode = v;
			Redraw(force: true);
		});
		ToolTipService.SetToolTip(_pivot, Loc.T("What G, R, S turn and scale around: the selection's bounding box centre, its median point, the 2D cursor (Shift right click) or each island's own centre"));
		ToolTipService.SetToolTip(_channel, Loc.T("UV 0 places the textures; UV 1 is the second set some materials read (masks, details)"));
		ToolTipService.SetToolTip(_background, Loc.T("Under the UVs: the mesh's material (a multilayered one shows its layers' mask), a checker, a picture of yours or nothing"));
		ToolTipService.SetToolTip(_stretch, Loc.T("Colours each face by how much its texture is distorted: blue none, red a lot (area: its size against the mesh's average; angle: its shape)"));
		stackPanel.Children.Add(grid2);
		Grid.SetRow(stackPanel, 1);
		Children.Add(stackPanel);
		_view.Children.Add(_image);
		_view.Children.Add(_surface);
		_modalBadge = new Border
		{
			Child = _modalText,
			Background = new SolidColorBrush(ColorHelper.FromArgb(200, 20, 20, 24)),
			CornerRadius = new CornerRadius(4.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(8.0),
			Visibility = Visibility.Collapsed,
			IsHitTestVisible = false
		};
		_view.Children.Add(_modalBadge);
		Grid.SetRow(_view, 2);
		Children.Add(_view);
		_view.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			Redraw(force: true);
		};
		_surface.PointerPressed += OnPressed;
		_surface.PointerMoved += OnMoved;
		_surface.PointerReleased += OnReleased;
		_surface.PointerWheelChanged += OnWheel;
		_surface.PointerCaptureLost += (object _, PointerRoutedEventArgs _) =>
		{
			if (_drag != Drag.None && _modal == Modal.None)
			{
				_drag = Drag.None;
				Redraw(force: true);
			}
		};
		PreviewKeyDown += OnKey;
		StackPanel stackPanel3 = new StackPanel
		{
			Spacing = 6.0,
			Padding = new Thickness(8.0, 6.0, 8.0, 8.0)
		};
		Grid grid3 = new Grid
		{
			ColumnSpacing = 6.0
		};
		array3 = new double[4] { 1.0, 1.0, 1.2, 1.0 };
		foreach (double value2 in array3)
		{
			grid3.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(value2, GridUnitType.Star)
			});
		}
		Number(_centerU, grid3, 0, "U", "The selection's centre along U: type a value to move it there");
		Number(_centerV, grid3, 1, "V", "The selection's centre along V: type a value to move it there");
		Number(_density, grid3, 2, "px / m", "Texel density: pixels of the texture per metre of surface. Type a value to scale the selected islands to it");
		_textureSize.Header = Loc.T("Texture");
		_textureSize.HorizontalAlignment = HorizontalAlignment.Stretch;
		int[] array4 = new int[5] { 256, 512, 1024, 2048, 4096 };
		for (int num3 = 0; num3 < array4.Length; num3++)
		{
			int num4 = array4[num3];
			_textureSize.Items.Add(new ComboBoxItem
			{
				Content = num4.ToString(CultureInfo.InvariantCulture),
				Tag = num4
			});
		}
		_textureSize.SelectedIndex = 2;
		ToolTipService.SetToolTip(_textureSize, Loc.T("The texture's size in pixels: for the texel density and for snapping to pixels"));
		_textureSize.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Redraw(force: true);
		};
		Grid.SetColumn(_textureSize, 3);
		grid3.Children.Add(_textureSize);
		stackPanel3.Children.Add(grid3);
		stackPanel3.Children.Add(_status);
		Grid.SetRow(stackPanel3, 3);
		Children.Add(stackPanel3);
		_centerU.ValueChanged += (NumberBox _, NumberBoxValueChangedEventArgs e) =>
		{
			if (!_syncing && !double.IsNaN(e.NewValue))
			{
				MoveCenterTo((float)e.NewValue);
			}
		};
		_centerV.ValueChanged += (NumberBox _, NumberBoxValueChangedEventArgs e) =>
		{
			if (!_syncing && !double.IsNaN(e.NewValue))
			{
				float? v = (float)e.NewValue;
				MoveCenterTo(null, v);
			}
		};
		_density.ValueChanged += (NumberBox _, NumberBoxValueChangedEventArgs e) =>
		{
			if (!_syncing && !double.IsNaN(e.NewValue) && e.NewValue > 0.0)
			{
				SetDensity((float)e.NewValue);
			}
		};
		void Quick(string label, int column, Action run)
		{
			Button button2 = new Button
			{
				Content = Loc.T(label),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				Padding = new Thickness(5.0, 4.0, 5.0, 4.0)
			};
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				run();
			};
			Grid.SetColumn(button2, column);
			quick.Children.Add(button2);
		}
	}

	private static Button MenuButton(string text, Action<MenuFlyout> fill)
	{
		Button button = new Button
		{
			Content = new TextBlock
			{
				Text = text,
				FontSize = 12.0
			},
			Padding = new Thickness(9.0, 4.0, 9.0, 4.0),
			Background = new SolidColorBrush(Colors.Transparent),
			BorderThickness = new Thickness(0.0)
		};
		MenuFlyout flyout = new MenuFlyout();
		flyout.Opening += (object? _, object _) =>
		{
			flyout.Items.Clear();
			fill(flyout);
		};
		button.Flyout = flyout;
		return button;
	}

	private static MenuFlyoutItem Item(string text, string glyph, Action run, string keys = "")
	{
		MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
		{
			Text = Loc.T(text),
			Icon = new FontIcon
			{
				Glyph = glyph
			}
		};
		if (keys.Length > 0)
		{
			menuFlyoutItem.KeyboardAcceleratorTextOverride = keys;
		}
		menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
		{
			run();
		};
		return menuFlyoutItem;
	}

	private void Choice<T>(ComboBox box, Grid grid, int column, string header, (string Label, T Value)[] options, Action<T> chosen)
	{
		box.Header = Loc.T(header);
		box.HorizontalAlignment = HorizontalAlignment.Stretch;
		for (int i = 0; i < options.Length; i++)
		{
			var (english, val) = options[i];
			box.Items.Add(new ComboBoxItem
			{
				Content = Loc.T(english),
				Tag = val
			});
		}
		box.SelectedIndex = 0;
		box.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_syncing && box.SelectedItem is ComboBoxItem { Tag: var tag } && tag is T obj)
			{
				chosen(obj);
			}
		};
		Grid.SetColumn(box, column);
		grid.Children.Add(box);
	}

	private static void Number(NumberBox box, Grid grid, int column, string header, string tip)
	{
		box.Header = Loc.T(header);
		box.SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden;
		box.HorizontalAlignment = HorizontalAlignment.Stretch;
		ToolTipService.SetToolTip(box, Loc.T(tip));
		Grid.SetColumn(box, column);
		grid.Children.Add(box);
	}

	public void Open()
	{
		Visibility = Visibility.Visible;
		_framed = false;
		Redraw(force: true);
		Focus(FocusState.Programmatic);
	}

	public void Close()
	{
		CancelModal();
		Visibility = Visibility.Collapsed;
	}

	public void Refresh()
	{
		if (IsOpen)
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null && (studioSession.UvVersion != _drawnVersion || studioSession.UvMap != _drawnMap || _drawnMaterials != studioSession.Document.Project.Changes.Materials || _drawnAdded != studioSession.Document.Project.Changes.Added))
			{
				_drawnMaterials = studioSession.Document.Project.Changes.Materials;
				_drawnAdded = studioSession.Document.Project.Changes.Added;
				Redraw(force: false);
			}
		}
	}

	private void SetMode(UvSelectMode mode)
	{
		StudioSession s = Session?.Invoke();
		if (s == null)
		{
			return;
		}
		s.UvSelectMode = mode;
		UvMap uvMap = s.UvMap;
		if (uvMap != null && s.UvSelected.Count > 0)
		{
			switch (mode)
			{
			case UvSelectMode.Face:
				s.UvSelect(UvTools.Corners(from f in s.UvTargetFaces(uvMap)
					where s.UvSelected.Contains(f * 3) && s.UvSelected.Contains(f * 3 + 1) && s.UvSelected.Contains(f * 3 + 2)
					select f));
				break;
			case UvSelectMode.Island:
				s.UvSelect(UvTools.Corners(uvMap.IslandFaces(UvMap.FacesOfCorners(s.UvSelected))));
				break;
			}
		}
		s.UvTouch();
		Redraw(force: true);
	}

	private async Task SetBackground(UvBackground mode)
	{
		if (mode == UvBackground.Image)
		{
			Func<Task<string>> pickImage = PickImage;
			string text = ((pickImage == null) ? null : (await pickImage()));
			string path = text;
			if (path == null)
			{
				_syncing = true;
				_background.SelectedIndex = (int)_backgroundMode;
				_syncing = false;
				return;
			}
			try
			{
				_image2 = await LoadImage(path);
				_imagePath = path;
			}
			catch (Exception ex)
			{
				StudioSession studioSession = Session?.Invoke();
				if (studioSession != null)
				{
					studioSession.Error = Loc.F("The picture could not be read: {0}", ex.Message);
				}
				return;
			}
		}
		_backgroundMode = mode;
		Redraw(force: true);
	}

	internal static async Task<SurfaceTexture> LoadImage(string path)
	{
		using IRandomAccessStream stream = await (await StorageFile.GetFileFromPathAsync(path)).OpenAsync(FileAccessMode.Read);
		BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
		PixelDataProvider pixelDataProvider = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight, new BitmapTransform
		{
			ScaledWidth = Math.Min(decoder.PixelWidth, 2048u),
			ScaledHeight = Math.Min(decoder.PixelHeight, 2048u)
		}, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
		return new SurfaceTexture(path, (int)Math.Min(decoder.PixelWidth, 2048u), (int)Math.Min(decoder.PixelHeight, 2048u), pixelDataProvider.DetachPixelData());
	}

	internal void SetBackgroundImage(SurfaceTexture texture)
	{
		_image2 = texture;
		_backgroundMode = UvBackground.Image;
		_syncing = true;
		_background.SelectedIndex = 2;
		_syncing = false;
		Redraw(force: true);
	}

	internal void SetBackgroundMode(UvBackground mode)
	{
		_backgroundMode = mode;
		_syncing = true;
		_background.SelectedIndex = (int)mode;
		_syncing = false;
		Redraw(force: true);
	}

	internal void SetStretchMode(UvStretchView mode)
	{
		_stretchMode = mode;
		_syncing = true;
		_stretch.SelectedIndex = (int)mode;
		_syncing = false;
		Redraw(force: true);
	}

	internal void SetTextureSize(int size)
	{
		for (int i = 0; i < _textureSize.Items.Count; i++)
		{
			if (_textureSize.Items[i] is ComboBoxItem { Tag: var tag } && tag is int num && num == size)
			{
				_textureSize.SelectedIndex = i;
			}
		}
	}

	private Vector2 ToScreen(Vector2 uv)
	{
		return _origin + uv * _scale;
	}

	private Vector2 ToUv(Vector2 screen)
	{
		return (screen - _origin) / _scale;
	}

	public void FrameAll(bool selected = false)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap uvMap = studioSession.UvMap;
		if (uvMap != null)
		{
			Vector2[] uv = studioSession.UvPreview ?? uvMap.Uv;
			IEnumerable<int> enumerable;
			if (!selected || studioSession.UvSelected.Count <= 0)
			{
				enumerable = Enumerable.Range(0, uvMap.CornerCount);
			}
			else
			{
				IEnumerable<int> uvSelected = studioSession.UvSelected;
				enumerable = uvSelected;
			}
			IEnumerable<int> source = enumerable;
			(Vector2, Vector2) tuple = ((selected && studioSession.UvSelected.Count > 0) ? UvMap.Bounds(source.Select((int c) => uv[c])) : UvMap.Bounds(source.Select((int c) => uv[c]).Append(Vector2.Zero).Append(Vector2.One)));
			Vector2 vector = Vector2.Max(tuple.Item2 - tuple.Item1, new Vector2(0.001f));
			float num = (float)Math.Max(50.0, _view.ActualWidth);
			float num2 = (float)Math.Max(50.0, _view.ActualHeight);
			_scale = MathF.Min((num - 40f) / vector.X, (num2 - 40f) / vector.Y);
			_scale = Math.Clamp(_scale, 2f, 1000000f);
			_origin = new Vector2(num, num2) / 2f - (tuple.Item1 + tuple.Item2) / 2f * _scale;
			_framed = true;
			Redraw(force: true);
		}
	}

	private void SyncMaterials(StudioSession? s)
	{
		IReadOnlyList<StudioSession.UvMaterialEntry> readOnlyList = s?.UvMaterials() ?? Array.Empty<StudioSession.UvMaterialEntry>();
		string text = s?.MeshEditId + "|" + string.Join("|", readOnlyList.Select((StudioSession.UvMaterialEntry m) => m.Name + ":" + m.Faces)) + "|" + s?.UvMaterial;
		if (text == _materialsShown)
		{
			return;
		}
		_materialsShown = text;
		_syncing = true;
		_material.Items.Clear();
		_material.Items.Add(new ComboBoxItem
		{
			Content = Loc.F("All materials ({0})", readOnlyList.Count),
			Tag = null
		});
		foreach (StudioSession.UvMaterialEntry item in readOnlyList)
		{
			_material.Items.Add(new ComboBoxItem
			{
				Content = Loc.F("{0} · {1} faces", item.Name, item.Faces),
				Tag = item.Name
			});
		}
		string name = s?.UvMaterial;
		int val = ((name != null) ? (readOnlyList.ToList().FindIndex((StudioSession.UvMaterialEntry m) => m.Name == name) + 1) : 0);
		_material.SelectedIndex = Math.Max(0, val);
		_material.Visibility = ((readOnlyList.Count <= 1) ? Visibility.Collapsed : Visibility.Visible);
		_syncing = false;
	}

	private void RequestRedraw()
	{
		if (!_redrawQueued)
		{
			_redrawQueued = true;
			DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
			{
				_redrawQueued = false;
				Redraw(force: true);
			});
		}
	}

	public void Redraw(bool force)
	{
		if (!IsOpen)
		{
			return;
		}
		long timestamp = Stopwatch.GetTimestamp();
		try
		{
			DrawNow();
		}
		finally
		{
			FrameProfile.Record("uv.redraw", Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
		}
	}

	private MapDrawing DrawingOf(UvMap map)
	{
		MapDrawing drawing = _drawing;
		if (drawing != null && drawing.Map == map)
		{
			return drawing;
		}
		long timestamp = Stopwatch.GetTimestamp();
		try
		{
			return _drawing = PrepareDrawing(map);
		}
		finally
		{
			FrameProfile.Record("uv.prepare", Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
		}
	}

	private static MapDrawing PrepareDrawing(UvMap map)
	{
		HashSet<long> hashSet = new HashSet<long>(map.CornerCount, MixedKeys.Instance);
		List<int> list = new List<int>(map.CornerCount);
		List<int> list2 = new List<int>(map.CornerCount);
		List<bool> list3 = new List<bool>(map.CornerCount);
		for (int i = 0; i < map.FaceCount; i++)
		{
			for (int j = 0; j < 3; j++)
			{
				int num = i * 3 + j;
				int num2 = i * 3 + (j + 1) % 3;
				int val = map.UvVertex[num];
				int val2 = map.UvVertex[num2];
				if (hashSet.Add(((long)Math.Min(val, val2) << 32) | (uint)Math.Max(val, val2)))
				{
					list.Add(num);
					list2.Add(num2);
					list3.Add(map.IsSeam(num, num2));
				}
			}
		}
		int[] array = new int[map.UvVertexCount];
		Array.Fill(array, -1);
		for (int k = 0; k < map.CornerCount; k++)
		{
			if (array[map.UvVertex[k]] < 0)
			{
				array[map.UvVertex[k]] = k;
			}
		}
		bool[] array2 = new bool[map.CornerCount];
		if (map.Pins.Count > 0)
		{
			for (int l = 0; l < map.CornerCount; l++)
			{
				array2[l] = map.IsPinned(l);
			}
		}
		return new MapDrawing
		{
			Map = map,
			EdgeA = list.ToArray(),
			EdgeB = list2.ToArray(),
			EdgeSeam = list3.ToArray(),
			VertexCorner = array,
			Pinned = array2
		};
	}

	private void DrawNow()
	{
		StudioSession studioSession = Session?.Invoke();
		int num = (int)Math.Max(1.0, _view.ActualWidth);
		int num2 = (int)Math.Max(1.0, _view.ActualHeight);
		double num3 = XamlRoot?.RasterizationScale ?? 1.0;
		int num4 = (int)((double)num * num3);
		int ph = (int)((double)num2 * num3);
		if (num4 < 4 || ph < 4)
		{
			return;
		}
		_raster.Resize(num4, ph);
		UvMap uvMap = studioSession?.UvMap;
		_title.Text = ((studioSession == null || !studioSession.MeshEditing) ? Loc.T("UV editor") : Loc.F("UV editor · {0}", studioSession.Document.TryGetObject(studioSession.MeshEditId)?.Name ?? ""));
		SyncMaterials(studioSession);
		if (uvMap != null && !_framed)
		{
			FrameAll();
			return;
		}
		Vector2[] array = studioSession?.UvPreview ?? uvMap?.Uv;
		float k = (float)num3;
		SurfaceTexture texture = null;
		if (studioSession != null && uvMap != null && _backgroundMode == UvBackground.Material && uvMap.FaceCount > 0)
		{
			bool flag = false;
			foreach (IGrouping<int, UvMap.FaceRef> item3 in from f in uvMap.Faces
				group f by f.Part into g
				orderby g.Count() descending
				select g)
			{
				texture = studioSession.UvTexture(item3.Key, out var loading);
				flag |= loading;
				if (((object)texture != null) | loading)
				{
					break;
				}
			}
			if (flag)
			{
				DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, async () =>
				{
					await Task.Delay(400);
					Redraw(force: true);
				});
			}
		}
		else if (_backgroundMode == UvBackground.Image)
		{
			texture = _image2;
		}
		int num5 = 0;
		MapDrawing drawing = null;
		bool[] selected = null;
		Vector2[] screen = null;
		Vector4[] stretch = null;
		UvSelectMode mode = studioSession?.UvSelectMode ?? UvSelectMode.Vertex;
		UvSelectMode uvSelectMode = mode;
		bool flag2 = (uint)(uvSelectMode - 2) <= 1u;
		bool faceMode = flag2;
		if (studioSession != null && uvMap != null && array != null)
		{
			drawing = DrawingOf(uvMap);
			if (_selectedFlags.Length < uvMap.CornerCount)
			{
				_selectedFlags = new bool[uvMap.CornerCount + uvMap.CornerCount / 4];
			}
			else
			{
				Array.Clear(_selectedFlags, 0, uvMap.CornerCount);
			}
			selected = _selectedFlags;
			foreach (int item4 in studioSession.UvSelected)
			{
				if (item4 < uvMap.CornerCount)
				{
					selected[item4] = true;
				}
			}
			if (_screen.Length < uvMap.CornerCount)
			{
				_screen = new Vector2[uvMap.CornerCount + uvMap.CornerCount / 4];
			}
			screen = _screen;
			Vector2 vector = _origin * k;
			float num6 = _scale * k;
			for (int num7 = 0; num7 < uvMap.CornerCount; num7++)
			{
				screen[num7] = vector + array[num7] * num6;
			}
			for (int num8 = 0; num8 < uvMap.FaceCount; num8++)
			{
				if (selected[num8 * 3] && selected[num8 * 3 + 1] && selected[num8 * 3 + 2])
				{
					num5++;
				}
			}
			if (_stretchMode != UvStretchView.Off)
			{
				(Vector2[], UvStretchView, Vector4[])? stretchColors = _stretchColors;
				if (stretchColors.HasValue)
				{
					(Vector2[], UvStretchView, Vector4[]) valueOrDefault = stretchColors.GetValueOrDefault();
					if (valueOrDefault.Item1 == array && valueOrDefault.Item2 == _stretchMode)
					{
						stretch = valueOrDefault.Item3;
						goto IL_0576;
					}
				}
				float density = uvMap.Density(Enumerable.Range(0, uvMap.FaceCount), array);
				stretch = new Vector4[uvMap.FaceCount];
				for (int num9 = 0; num9 < uvMap.FaceCount; num9++)
				{
					(float Area, float Angle) tuple = uvMap.Stretch(num9, density, array);
					float item = tuple.Area;
					float item2 = tuple.Angle;
					float num10 = ((_stretchMode == UvStretchView.Area) ? item : item2);
					stretch[num9] = new Vector4(MathF.Min(1f, num10 * 2f), MathF.Min(1f, 2f - num10 * 2f) * 0.55f + 0.2f, 1f - num10, 0.45f);
				}
				_stretchColors = (array, _stretchMode, stretch);
			}
		}
		goto IL_0576;
		IL_0576:
		flag2 = drawing != null;
		if (flag2)
		{
			uvSelectMode = mode;
			bool flag3 = (uint)uvSelectMode <= 1u;
			flag2 = flag3;
		}
		bool dots = flag2 && (float)uvMap.UvVertexCount * 16f < (float)num4 * (float)ph;
		Vector2 lo = ToUv(Vector2.Zero);
		Vector2 hi = ToUv(new Vector2(num, num2));
		bool fine = _scale / 8f > 12f;
		Vector2 bgScale = new Vector2(1f / (_scale * k));
		Vector2 bgOffset = -_origin / _scale;
		bool checker = _backgroundMode == UvBackground.Checker;
		bool none = _backgroundMode == UvBackground.None;
		int hover = _hoverFace;
		long timestamp = Stopwatch.GetTimestamp();
		int bands = ((drawing == null || uvMap.FaceCount < 3000) ? 1 : Math.Clamp(ph / 12, 8, 96));
		if (BenchBands > 0)
		{
			bands = BenchBands;
		}
		int rowsPer = (ph + bands - 1) / bands;
		bool flag4 = (stretch != null) | faceMode;
		int[] edgeStart = null;
		int[] edgeList = null;
		int[] faceStart = null;
		int[] faceList = null;
		int[] vertexStart = null;
		int[] vertexList = null;
		if (drawing != null && screen != null && selected != null)
		{
			bool[] flags = selected;
			_edgeBuckets.Fill(drawing.EdgeA.Length, bands, (int e) =>
			{
				float y = screen[drawing.EdgeA[e]].Y;
				float y2 = screen[drawing.EdgeB[e]].Y;
				float num13 = MathF.Min(y, y2);
				float num14 = MathF.Max(y, y2);
				return ((int First, int Last))((!Off(num13, num14) && float.IsFinite(num13 + num14)) ? Span(num13, num14) : (First: 1, Last: 0));
			});
			int[] start = _edgeBuckets.Start;
			int[] list = _edgeBuckets.List;
			edgeList = list;
			edgeStart = start;
			if (flag4)
			{
				_faceBuckets.Fill(drawing.Map.FaceCount, bands, (int f) =>
				{
					if (stretch == null && (!flags[f * 3] || !flags[f * 3 + 1] || !flags[f * 3 + 2]) && f != hover)
					{
						return (First: 1, Last: 0);
					}
					float y = screen[f * 3].Y;
					float y2 = screen[f * 3 + 1].Y;
					float y3 = screen[f * 3 + 2].Y;
					float num13 = MathF.Min(y, MathF.Min(y2, y3));
					float num14 = MathF.Max(y, MathF.Max(y2, y3));
					return ((int First, int Last))((!Off(num13, num14) && float.IsFinite(num13 + num14)) ? Span(num13, num14) : (First: 1, Last: 0));
				});
				list = _faceBuckets.Start;
				start = _faceBuckets.List;
				faceList = start;
				faceStart = list;
			}
			uvSelectMode = mode;
			flag2 = (uint)uvSelectMode <= 1u;
			bool vertexModes = flag2;
			_vertexBuckets.Fill(drawing.VertexCorner.Length, bands, (int v) =>
			{
				int num13 = drawing.VertexCorner[v];
				if (num13 < 0 || (!drawing.Pinned[num13] && (!vertexModes || (!dots && !flags[num13]))))
				{
					return (First: 1, Last: 0);
				}
				float y = screen[num13].Y;
				return ((int First, int Last))((!Off(y, y) && float.IsFinite(y)) ? Span(y, y) : (First: 1, Last: 0));
			});
			start = _vertexBuckets.Start;
			list = _vertexBuckets.List;
			vertexList = list;
			vertexStart = start;
		}
		float dotSmall = 1.6f * k;
		float dotSelected = 2.6f * k;
		float dotPin = 3.5f * k;
		UiParallel.For(bands, (int i) =>
		{
			UvRaster.Band band = _raster.Rows(i * rowsPer, (i + 1) * rowsPer);
			if (band.Y0 < band.Y1)
			{
				if (none)
				{
					FillBand(band, new Vector4(0.11f, 0.115f, 0.13f, 1f));
				}
				else
				{
					_raster.Background(band, bgScale, bgOffset, texture, checker, 0.45f);
				}
				for (float num13 = MathF.Floor(lo.X * 8f) / 8f; num13 <= hi.X; num13 += 0.125f)
				{
					bool flag5 = MathF.Abs(num13 - MathF.Round(num13)) < 0.0001f;
					if (flag5 | fine)
					{
						band.Line(Px(new Vector2(num13, lo.Y)), Px(new Vector2(num13, hi.Y)), flag5 ? Grid1 : Grid8);
					}
					if (hi.X - lo.X > 400f)
					{
						break;
					}
				}
				for (float num14 = MathF.Floor(lo.Y * 8f) / 8f; num14 <= hi.Y; num14 += 0.125f)
				{
					bool flag6 = MathF.Abs(num14 - MathF.Round(num14)) < 0.0001f;
					if (flag6 | fine)
					{
						band.Line(Px(new Vector2(lo.X, num14)), Px(new Vector2(hi.X, num14)), flag6 ? Grid1 : Grid8);
					}
					if (hi.Y - lo.Y > 400f)
					{
						break;
					}
				}
				if (drawing != null && screen != null && selected != null)
				{
					if (faceStart != null)
					{
						for (int j = faceStart[i]; j < faceStart[i + 1]; j++)
						{
							int num15 = faceList[j];
							Vector2 a = screen[num15 * 3];
							Vector2 b = screen[num15 * 3 + 1];
							Vector2 c = screen[num15 * 3 + 2];
							if (stretch != null)
							{
								band.Triangle(a, b, c, stretch[num15]);
							}
							if (faceMode)
							{
								if (selected[num15 * 3] && selected[num15 * 3 + 1] && selected[num15 * 3 + 2])
								{
									band.Triangle(a, b, c, FaceSelected);
								}
								if (num15 == hover)
								{
									Vector4 hover2 = Hover;
									hover2.W = 0.12f;
									band.Triangle(a, b, c, hover2);
								}
							}
						}
					}
					for (int l = edgeStart[i]; l < edgeStart[i + 1]; l++)
					{
						int num16 = edgeList[l];
						int num17 = drawing.EdgeA[num16];
						int num18 = drawing.EdgeB[num16];
						bool flag7 = selected[num17] && selected[num18];
						if (drawing.EdgeSeam[num16])
						{
							band.ThickLine(screen[num17], screen[num18], flag7 ? EdgeSelected : Seam, 2f);
						}
						else
						{
							band.Line(screen[num17], screen[num18], flag7 ? EdgeSelected : Edge);
						}
					}
					for (int m = vertexStart[i]; m < vertexStart[i + 1]; m++)
					{
						int num19 = drawing.VertexCorner[vertexList[m]];
						Vector2 p = screen[num19];
						if (drawing.Pinned[num19])
						{
							band.Dot(p, dotPin, Pin);
						}
						else
						{
							UvSelectMode uvSelectMode2 = mode;
							if ((uint)uvSelectMode2 <= 1u)
							{
								if (selected[num19])
								{
									band.Dot(p, dots ? dotSelected : dotSmall, EdgeSelected);
								}
								else if (dots)
								{
									band.Dot(p, dotSmall, VertexColor);
								}
							}
						}
					}
				}
			}
		}, bands);
		long timestamp2 = Stopwatch.GetTimestamp();
		FrameProfile.Record("uv.bands", Stopwatch.GetElapsedTime(timestamp, timestamp2).TotalMilliseconds);
		UvRaster.Band all = _raster.All;
		if (studioSession != null && uvMap != null && array != null)
		{
			Vector2 vector2 = Px(studioSession.UvCursor);
			float num11 = 7f * k;
			for (int num12 = 0; num12 < 16; num12++)
			{
				float x = (float)num12 * ((float)Math.PI * 2f) / 16f;
				float x2 = (float)(num12 + 1) * ((float)Math.PI * 2f) / 16f;
				all.Line(vector2 + new Vector2(MathF.Cos(x), MathF.Sin(x)) * num11, vector2 + new Vector2(MathF.Cos(x2), MathF.Sin(x2)) * num11, (num12 % 2 == 0) ? new Vector4(1f, 0.25f, 0.25f, 1f) : new Vector4(1f, 1f, 1f, 1f));
			}
			all.Line(vector2 - new Vector2(num11 * 1.6f, 0f), vector2 - new Vector2(num11 * 0.5f, 0f), new Vector4(1f, 1f, 1f, 0.9f));
			all.Line(vector2 + new Vector2(num11 * 0.5f, 0f), vector2 + new Vector2(num11 * 1.6f, 0f), new Vector4(1f, 1f, 1f, 0.9f));
			all.Line(vector2 - new Vector2(0f, num11 * 1.6f), vector2 - new Vector2(0f, num11 * 0.5f), new Vector4(1f, 1f, 1f, 0.9f));
			all.Line(vector2 + new Vector2(0f, num11 * 0.5f), vector2 + new Vector2(0f, num11 * 1.6f), new Vector4(1f, 1f, 1f, 0.9f));
			_drawnVersion = studioSession.UvVersion;
			_drawnMap = uvMap;
		}
		if (_drag == Drag.Box)
		{
			all.Rectangle(_pressAt * k, _pointer * k, new Vector4(1f, 1f, 1f, 0.9f), new Vector4(1f, 1f, 1f, 0.07f));
		}
		if ((object)_bitmap == null || _bitmap.PixelWidth != num4 || _bitmap.PixelHeight != ph)
		{
			_bitmap = new WriteableBitmap(num4, ph);
			_image.Source = _bitmap;
			_image.Width = num;
			_image.Height = num2;
		}
		using (Stream stream = _bitmap.PixelBuffer.AsStream())
		{
			stream.Write(_raster.Pixels, 0, _raster.Pixels.Length);
		}
		_bitmap.Invalidate();
		long timestamp3 = Stopwatch.GetTimestamp();
		FrameProfile.Record("uv.blit", Stopwatch.GetElapsedTime(timestamp2, timestamp3).TotalMilliseconds);
		UpdateStatus(studioSession, uvMap, array, num5);
		FrameProfile.Record("uv.status", Stopwatch.GetElapsedTime(timestamp3).TotalMilliseconds);
		bool Off(float min, float max)
		{
			if (!(max < -4f))
			{
				return min > (float)(ph + 4);
			}
			return true;
		}
		Vector2 Px(Vector2 p)
		{
			return (_origin + p * _scale) * k;
		}
		(int, int) Span(float min, float max)
		{
			return (Math.Clamp((int)MathF.Floor((min - 4f) / (float)rowsPer), 0, bands - 1), Math.Clamp((int)MathF.Floor((max + 4f) / (float)rowsPer), 0, bands - 1));
		}
	}

	private void FillBand(UvRaster.Band band, Vector4 color)
	{
		byte b = (byte)(color.Z * 255f);
		byte b2 = (byte)(color.Y * 255f);
		byte b3 = (byte)(color.X * 255f);
		byte[] pixels = _raster.Pixels;
		for (int i = band.Y0 * _raster.Width * 4; i < band.Y1 * _raster.Width * 4; i += 4)
		{
			pixels[i] = b;
			pixels[i + 1] = b2;
			pixels[i + 2] = b3;
			pixels[i + 3] = byte.MaxValue;
		}
	}

	private void UpdateStatus(StudioSession? s, UvMap? map, Vector2[]? uv, int selectedFaces)
	{
		_syncing = true;
		try
		{
			for (int i = 0; i < 4; i++)
			{
				_modes[i].IsChecked = s != null && s.UvSelectMode == (UvSelectMode)i;
			}
			_sync.IsChecked = s?.UvSync ?? false;
			if (s == null || map == null || uv == null)
			{
				_statsKey = null;
				_statsText = "";
				_status.Text = Loc.T("Edit a mesh (its Edit button, or Tab on a selected mesh): its UVs show here.");
				_centerU.Value = double.NaN;
				_centerV.Value = double.NaN;
				_density.Value = double.NaN;
				return;
			}
			(UvMap, Vector2[], long, int) value = (map, uv, s.UvVersion, TextureSize);
			(UvMap, Vector2[], long, int)? statsKey = _statsKey;
			if (!statsKey.HasValue)
			{
				goto IL_0141;
			}
			(UvMap, Vector2[], long, int) valueOrDefault = statsKey.GetValueOrDefault();
			if (valueOrDefault.Item1 != map || valueOrDefault.Item2 != uv || valueOrDefault.Item3 != s.UvVersion || valueOrDefault.Item4 != TextureSize)
			{
				goto IL_0141;
			}
			goto end_IL_0014;
			IL_0141:
			_statsKey = value;
			IReadOnlyCollection<int> corners;
			if (s.UvSelected.Count <= 0)
			{
				IReadOnlyCollection<int> readOnlyCollection = Enumerable.Range(0, map.CornerCount).ToList();
				corners = readOnlyCollection;
			}
			else
			{
				IReadOnlyCollection<int> readOnlyCollection = s.UvSelected;
				corners = readOnlyCollection;
			}
			Vector2 vector = UvTools.Center(corners, uv);
			if (_centerU.FocusState == FocusState.Unfocused)
			{
				_centerU.Value = Math.Round(vector.X, 4);
			}
			if (_centerV.FocusState == FocusState.Unfocused)
			{
				_centerV.Value = Math.Round(vector.Y, 4);
			}
			if (_modal == Modal.None)
			{
				float num = UvTools.PixelsPerMetre(map, s.UvTargetFaces(map), uv, TextureSize);
				if (_density.FocusState == FocusState.Unfocused)
				{
					_density.Value = Math.Round(num, 1);
				}
			}
			UvSelectMode uvSelectMode = s.UvSelectMode;
			bool flag = (uint)(uvSelectMode - 2) <= 1u;
			string text = (flag ? Loc.F("{0} faces", selectedFaces) : Loc.F("{0} UV vertices", (s.UvSelected.Count != 0) ? s.UvSelected.Select((int c) => map.UvVertex[c]).Distinct().Count() : 0));
			_statsText = Loc.F("{0} faces · {1} islands · {2} selected · U {3:0.###} V {4:0.###}", map.FaceCount, map.IslandCount, text, "{U}", "{V}");
			end_IL_0014:;
		}
		finally
		{
			_syncing = false;
		}
		UpdatePointerText();
	}

	private void UpdatePointerText()
	{
		if (_statsText.Length != 0)
		{
			Vector2 vector = ToUv(_pointer);
			string text = _statsText.Replace("{U}", vector.X.ToString("0.###", CultureInfo.CurrentCulture)).Replace("{V}", vector.Y.ToString("0.###", CultureInfo.CurrentCulture)) + "\n" + Loc.T("G, R, S move, turn, scale (X / Y one axis, Ctrl steps) · click, Shift click, drag a box · L linked · U unwrap · wheel zoom, middle drag pan · Shift right click: 2D cursor");
			if (_status.Text != text)
			{
				_status.Text = text;
			}
		}
	}

	private List<int> Pick(Vector2 pixel)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession != null)
		{
			UvMap uvMap = studioSession.UvMap;
			if (uvMap != null)
			{
				Vector2[] array = studioSession.UvPreview ?? uvMap.Uv;
				switch (studioSession.UvSelectMode)
				{
				case UvSelectMode.Vertex:
				{
					int num7 = -1;
					float num8 = 10f;
					for (int k = 0; k < uvMap.CornerCount; k++)
					{
						float num9 = Vector2.Distance(ToScreen(array[k]), pixel);
						if (num9 < num8)
						{
							num8 = num9;
							num7 = k;
						}
					}
					if (num7 >= 0)
					{
						return uvMap.CornersOf[uvMap.UvVertex[num7]].ToList();
					}
					return new List<int>();
				}
				case UvSelectMode.Edge:
				{
					(int, int) tuple = (-1, -1);
					float num3 = 8f;
					for (int i = 0; i < uvMap.FaceCount; i++)
					{
						for (int j = 0; j < 3; j++)
						{
							int num4 = i * 3 + j;
							int num5 = i * 3 + (j + 1) % 3;
							float num6 = SegmentDistance(pixel, ToScreen(array[num4]), ToScreen(array[num5]));
							if (num6 < num3)
							{
								num3 = num6;
								tuple = (num4, num5);
							}
						}
					}
					if (tuple.Item1 >= 0)
					{
						return uvMap.Sticky(new _003C_003Ez__ReadOnlyArray<int>(new int[2] { tuple.Item1, tuple.Item2 })).ToList();
					}
					return new List<int>();
				}
				default:
				{
					int num = FaceAt(uvMap, array, ToUv(pixel));
					if (num < 0)
					{
						return new List<int>();
					}
					if (studioSession.UvSelectMode != UvSelectMode.Island)
					{
						int num2 = 3;
						List<int> list = new List<int>(num2);
						CollectionsMarshal.SetCount(list, num2);
						Span<int> span = CollectionsMarshal.AsSpan(list);
						span[0] = num * 3;
						span[1] = num * 3 + 1;
						span[2] = num * 3 + 2;
						return list;
					}
					return UvTools.Corners(uvMap.IslandFaces(new _003C_003Ez__ReadOnlySingleElementList<int>(num))).ToList();
				}
				}
			}
		}
		return new List<int>();
	}

	private static int FaceAt(UvMap map, Vector2[] uv, Vector2 p)
	{
		for (int num = map.FaceCount - 1; num >= 0; num--)
		{
			Vector2 vector = uv[num * 3];
			Vector2 vector2 = uv[num * 3 + 1];
			Vector2 vector3 = uv[num * 3 + 2];
			float num2 = Cross(vector2 - vector, p - vector);
			float num3 = Cross(vector3 - vector2, p - vector2);
			float num4 = Cross(vector - vector3, p - vector3);
			bool flag = num2 < 0f || num3 < 0f || num4 < 0f;
			bool flag2 = num2 > 0f || num3 > 0f || num4 > 0f;
			if (!(flag & flag2))
			{
				return num;
			}
		}
		return -1;
	}

	private static float Cross(Vector2 a, Vector2 b)
	{
		return a.X * b.Y - a.Y * b.X;
	}

	private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 vector = b - a;
		float num = vector.LengthSquared();
		float num2 = ((num < 1E-09f) ? 0f : Math.Clamp(Vector2.Dot(p - a, vector) / num, 0f, 1f));
		return Vector2.Distance(p, a + vector * num2);
	}

	private List<int> PickBox(Vector2 a, Vector2 b)
	{
		StudioSession studioSession = Session?.Invoke();
		Vector2 min;
		Vector2 max;
		if (studioSession != null)
		{
			UvMap uvMap = studioSession.UvMap;
			if (uvMap != null)
			{
				Vector2[] uv = studioSession.UvPreview ?? uvMap.Uv;
				min = Vector2.Min(a, b);
				max = Vector2.Max(a, b);
				List<int> list = new List<int>();
				UvSelectMode uvSelectMode = studioSession.UvSelectMode;
				if ((uint)uvSelectMode <= 1u)
				{
					for (int i = 0; i < uvMap.CornerCount; i++)
					{
						if (Inside(uv[i]))
						{
							list.Add(i);
						}
					}
					return uvMap.Sticky(list).ToList();
				}
				List<int> faces = (from f in Enumerable.Range(0, uvMap.FaceCount)
					where Inside((uv[f * 3] + uv[f * 3 + 1] + uv[f * 3 + 2]) / 3f)
					select f).ToList();
				if (studioSession.UvSelectMode != UvSelectMode.Island)
				{
					return UvTools.Corners(faces).ToList();
				}
				return UvTools.Corners(uvMap.IslandFaces(faces)).ToList();
			}
		}
		return new List<int>();
		bool Inside(Vector2 p)
		{
			Vector2 vector = ToScreen(p);
			if (vector.X >= min.X && vector.Y >= min.Y && vector.X <= max.X)
			{
				return vector.Y <= max.Y;
			}
			return false;
		}
	}

	private void OnPressed(object sender, PointerRoutedEventArgs e)
	{
		Focus(FocusState.Pointer);
		PointerPoint currentPoint = e.GetCurrentPoint(_surface);
		Vector2 vector = new Vector2((float)currentPoint.Position.X, (float)currentPoint.Position.Y);
		PointerPointProperties properties = currentPoint.Properties;
		VirtualKeyModifiers keyModifiers = e.KeyModifiers;
		_pointer = vector;
		if (_modal != Modal.None)
		{
			if (properties.IsLeftButtonPressed)
			{
				ConfirmModal();
			}
			else if (properties.IsRightButtonPressed)
			{
				CancelModal();
			}
			e.Handled = true;
			return;
		}
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		if (properties.IsMiddleButtonPressed || (properties.IsLeftButtonPressed && keyModifiers.HasFlag(VirtualKeyModifiers.Menu)))
		{
			_drag = Drag.Pan;
			_pressAt = vector;
			_surface.CapturePointer(e.Pointer);
			e.Handled = true;
		}
		else if (properties.IsRightButtonPressed)
		{
			if (keyModifiers.HasFlag(VirtualKeyModifiers.Shift))
			{
				studioSession.UvCursor = ToUv(vector);
				studioSession.UvTouch();
				Redraw(force: true);
			}
			else
			{
				MenuFlyout menuFlyout = new MenuFlyout();
				UvMenu(menuFlyout);
				menuFlyout.ShowAt(_surface, new FlyoutShowOptions
				{
					Position = currentPoint.Position
				});
			}
			e.Handled = true;
		}
		else
		{
			if (!properties.IsLeftButtonPressed)
			{
				return;
			}
			_pressAt = vector;
			_pressShift = keyModifiers.HasFlag(VirtualKeyModifiers.Shift);
			_pressCtrl = keyModifiers.HasFlag(VirtualKeyModifiers.Control);
			List<int> list = Pick(vector);
			if (list.Count > 0)
			{
				bool flag = list.All(studioSession.UvSelected.Contains);
				if (_pressShift)
				{
					studioSession.UvSelect(list, !flag, flag);
				}
				else if (_pressCtrl)
				{
					studioSession.UvSelect(list, additive: false, subtract: true);
				}
				else if (!flag)
				{
					studioSession.UvSelect(list);
				}
				_drag = Drag.Tweak;
			}
			else
			{
				_drag = Drag.Box;
			}
			_surface.CapturePointer(e.Pointer);
			Redraw(force: true);
			e.Handled = true;
		}
	}

	private void OnMoved(object sender, PointerRoutedEventArgs e)
	{
		Point position = e.GetCurrentPoint(_surface).Position;
		Vector2 vector = new Vector2((float)position.X, (float)position.Y);
		Vector2 pointer = _pointer;
		_pointer = vector;
		if (_modal != Modal.None)
		{
			UpdateModal(e.KeyModifiers.HasFlag(VirtualKeyModifiers.Control));
			return;
		}
		switch (_drag)
		{
		case Drag.Pan:
			_origin += vector - pointer;
			RequestRedraw();
			return;
		case Drag.Box:
			RequestRedraw();
			return;
		case Drag.Tweak:
			if (Vector2.Distance(vector, _pressAt) > 4f)
			{
				StudioSession studioSession = Session?.Invoke();
				if (studioSession != null && studioSession.UvSelected.Count > 0)
				{
					_drag = Drag.None;
					StartModal(Modal.Grab, fromDrag: true, _pressAt);
					UpdateModal(steps: false);
				}
			}
			return;
		}
		StudioSession studioSession2 = Session?.Invoke();
		if (studioSession2 == null)
		{
			return;
		}
		UvMap uvMap = studioSession2.UvMap;
		if (uvMap != null)
		{
			UvSelectMode uvSelectMode = studioSession2.UvSelectMode;
			bool flag = (uint)(uvSelectMode - 2) <= 1u;
			int num = (flag ? FaceAt(uvMap, studioSession2.UvPreview ?? uvMap.Uv, ToUv(vector)) : (-1));
			if (num != _hoverFace)
			{
				_hoverFace = num;
				RequestRedraw();
			}
			else
			{
				UpdatePointerText();
			}
		}
	}

	private void OnReleased(object sender, PointerRoutedEventArgs e)
	{
		Point position = e.GetCurrentPoint(_surface).Position;
		_pointer = new Vector2((float)position.X, (float)position.Y);
		if (_modal != Modal.None)
		{
			if (_modalFromDrag)
			{
				ConfirmModal();
			}
			_surface.ReleasePointerCapture(e.Pointer);
			return;
		}
		Drag drag = _drag;
		_drag = Drag.None;
		if (drag == Drag.Box)
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null)
			{
				List<int> list = ((Vector2.Distance(_pressAt, _pointer) < 3f) ? new List<int>() : PickBox(_pressAt, _pointer));
				if (list.Count == 0 && Vector2.Distance(_pressAt, _pointer) < 3f && !_pressShift && !_pressCtrl)
				{
					studioSession.UvSelectNone();
				}
				else
				{
					studioSession.UvSelect(list, _pressShift, _pressCtrl);
				}
			}
		}
		_surface.ReleasePointerCapture(e.Pointer);
		Redraw(force: true);
	}

	private void OnWheel(object sender, PointerRoutedEventArgs e)
	{
		PointerPoint currentPoint = e.GetCurrentPoint(_surface);
		Vector2 vector = new Vector2((float)currentPoint.Position.X, (float)currentPoint.Position.Y);
		Vector2 vector2 = ToUv(vector);
		float num = MathF.Pow(1.15f, (float)currentPoint.Properties.MouseWheelDelta / 120f);
		_scale = Math.Clamp(_scale * num, 2f, 1000000f);
		_origin = vector - vector2 * _scale;
		RequestRedraw();
		e.Handled = true;
	}

	private void StartModal(Modal kind, bool fromDrag = false, Vector2? start = null)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap uvMap = studioSession.UvMap;
		if (uvMap != null)
		{
			if (studioSession.UvSelected.Count == 0)
			{
				studioSession.Status = Loc.T("Select UVs first (click, or drag a box).");
				return;
			}
			_modal = kind;
			_axis = 0;
			_typed = "";
			_modalFromDrag = fromDrag;
			_modalStart = start ?? _pointer;
			_modalBase = (Vector2[])uvMap.Uv.Clone();
			UvSelectMode uvSelectMode = studioSession.UvSelectMode;
			bool flag = (uint)uvSelectMode <= 1u;
			_modalCorners = (flag ? uvMap.Sticky(studioSession.UvSelected).ToList() : studioSession.UvSelected.ToList());
			_modalPivot = studioSession.UvPivotOf(uvMap, _modalCorners, _modalBase);
			_modalResult = (Vector2[])_modalBase.Clone();
			_modalBadge.Visibility = Visibility.Visible;
			UpdateModal(steps: false);
		}
	}

	private void UpdateModal(bool steps)
	{
		if (_modal == Modal.None)
		{
			return;
		}
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap map = studioSession.UvMap;
		if (map == null)
		{
			return;
		}
		Vector2[] array = (Vector2[])_modalBase.Clone();
		float? num = ((_typed.Length > 0 && float.TryParse(_typed, NumberStyles.Float, CultureInfo.InvariantCulture, out var result)) ? new float?(result) : ((float?)null));
		Vector2 vector = ToScreen(_modalPivot);
		List<IGrouping<int, int>> list = ((studioSession.UvPivot == UvPivot.Individual) ? (from c in _modalCorners
			group c by map.Island[c / 3]).ToList() : null);
		string text;
		switch (_modal)
		{
		case Modal.Grab:
		{
			Vector2 vector4 = (_pointer - _modalStart) / _scale;
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				vector4 = ((_axis == 2) ? new Vector2(0f, valueOrDefault2) : new Vector2(valueOrDefault2, 0f));
			}
			if (steps)
			{
				float num5 = 1f / 64f;
				vector4 = new Vector2(MathF.Round(vector4.X / num5) * num5, MathF.Round(vector4.Y / num5) * num5);
			}
			if (_axis == 1)
			{
				vector4.Y = 0f;
			}
			else if (_axis == 2)
			{
				vector4.X = 0f;
			}
			foreach (int modalCorner in _modalCorners)
			{
				array[modalCorner] += vector4;
			}
			text = Loc.F("Move  U {0:0.####}  V {1:0.####}", vector4.X, vector4.Y);
			break;
		}
		case Modal.Rotate:
		{
			Vector2 vector5 = _modalStart - vector;
			Vector2 vector6 = _pointer - vector;
			float num6 = MathF.Atan2(Cross(vector5, vector6), Vector2.Dot(vector5, vector6));
			if (num.HasValue)
			{
				float valueOrDefault3 = num.GetValueOrDefault();
				num6 = valueOrDefault3 * (float)Math.PI / 180f;
			}
			if (steps)
			{
				num6 = MathF.Round(num6 / ((float)Math.PI / 36f)) * 5f * (float)Math.PI / 180f;
			}
			if (list != null)
			{
				foreach (IGrouping<int, int> item in list)
				{
					Vector2 centerPoint = UvTools.Center(item.ToList(), _modalBase);
					foreach (int item2 in item)
					{
						array[item2] = Vector2.Transform(_modalBase[item2], Matrix3x2.CreateRotation(num6, centerPoint));
					}
				}
			}
			else
			{
				foreach (int modalCorner2 in _modalCorners)
				{
					array[modalCorner2] = Vector2.Transform(_modalBase[modalCorner2], Matrix3x2.CreateRotation(num6, _modalPivot));
				}
			}
			text = Loc.F("Turn  {0:0.##}°", num6 * 180f / (float)Math.PI);
			break;
		}
		default:
		{
			float num2 = Vector2.Distance(_modalStart, vector);
			float num3 = Vector2.Distance(_pointer, vector);
			float num4 = ((num2 > 1f) ? (num3 / num2) : 1f);
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				num4 = valueOrDefault;
			}
			if (steps)
			{
				num4 = MathF.Round(num4 * 10f) / 10f;
			}
			Vector2 vector2;
			if (_axis == 1)
			{
				vector2 = new Vector2(num4, 1f);
			}
			else
			{
				vector2 = ((_axis == 2) ? new Vector2(1f, num4) : new Vector2(num4));
			}
			if (list != null)
			{
				foreach (IGrouping<int, int> item3 in list)
				{
					Vector2 vector3 = UvTools.Center(item3.ToList(), _modalBase);
					foreach (int item4 in item3)
					{
						array[item4] = vector3 + (_modalBase[item4] - vector3) * vector2;
					}
				}
			}
			else
			{
				foreach (int modalCorner3 in _modalCorners)
				{
					array[modalCorner3] = _modalPivot + (_modalBase[modalCorner3] - _modalPivot) * vector2;
				}
			}
			text = Loc.F("Scale  {0:0.###}", num4);
			break;
		}
		}
		_modalResult = array;
		string text2;
		if (_axis == 1)
		{
			text2 = Loc.T(" · along U");
		}
		else
		{
			text2 = ((_axis == 2) ? Loc.T(" · along V") : "");
		}
		_modalText.Text = text + text2 + ((_typed.Length > 0) ? ("  [" + _typed + "]") : "") + "\n" + Loc.T("Click or Enter: done · right click or Esc: cancel · X / Y: one axis · type a value");
		studioSession.UvShowPreview(array, ModalLabel());
		RequestRedraw();
	}

	private string ModalLabel()
	{
		return _modal switch
		{
			Modal.Grab => "Move UVs", 
			Modal.Rotate => "Turn UVs", 
			_ => "Scale UVs", 
		};
	}

	private void ConfirmModal()
	{
		if (_modal != Modal.None)
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null)
			{
				Vector2[] modalResult = _modalResult;
				string label = ModalLabel();
				_modal = Modal.None;
				_modalBadge.Visibility = Visibility.Collapsed;
				studioSession.UvCommit(modalResult, label);
				Redraw(force: true);
			}
		}
	}

	private void CancelModal()
	{
		if (_modal != Modal.None)
		{
			_modal = Modal.None;
			_modalBadge.Visibility = Visibility.Collapsed;
			Session?.Invoke()?.UvShowPreview(null);
			Redraw(force: true);
		}
	}

	public bool HasFocusWithin()
	{
		if ((object)XamlRoot == null)
		{
			return false;
		}
		DependencyObject dependencyObject = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
		while ((object)dependencyObject != null)
		{
			if ((object)dependencyObject == this)
			{
				return true;
			}
			dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
		}
		return false;
	}

	private static bool Down(VirtualKey key)
	{
		return InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
	}

	private void OnKey(object sender, KeyRoutedEventArgs e)
	{
		object focusedElement = FocusManager.GetFocusedElement(XamlRoot);
		if ((focusedElement is TextBox || focusedElement is NumberBox) ? true : false)
		{
			return;
		}
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		bool flag = Down(VirtualKey.Control);
		bool flag2 = Down(VirtualKey.Shift);
		bool flag3 = Down(VirtualKey.Menu);
		VirtualKey key = e.Key;
		e.Handled = true;
		if (_modal != Modal.None)
		{
			switch (key)
			{
			case VirtualKey.Escape:
				CancelModal();
				return;
			case VirtualKey.Enter:
				ConfirmModal();
				return;
			case VirtualKey.X:
				_axis = ((_axis != 1) ? 1 : 0);
				UpdateModal(steps: false);
				return;
			case VirtualKey.Y:
				_axis = ((_axis != 2) ? 2 : 0);
				UpdateModal(steps: false);
				return;
			case VirtualKey.Back:
				if (_typed.Length > 0)
				{
					string typed = _typed;
					_typed = typed.Substring(0, typed.Length - 1);
				}
				UpdateModal(steps: false);
				return;
			case VirtualKey.G:
				CancelModal();
				StartModal(Modal.Grab);
				return;
			case VirtualKey.R:
				CancelModal();
				StartModal(Modal.Rotate);
				return;
			case VirtualKey.S:
				CancelModal();
				StartModal(Modal.Scale);
				return;
			}
			char? c;
			switch (key)
			{
			case VirtualKey.Number0:
			case VirtualKey.Number1:
			case VirtualKey.Number2:
			case VirtualKey.Number3:
			case VirtualKey.Number4:
			case VirtualKey.Number5:
			case VirtualKey.Number6:
			case VirtualKey.Number7:
			case VirtualKey.Number8:
			case VirtualKey.Number9:
				c = (char)(48 + (key - 48));
				break;
			case VirtualKey.NumberPad0:
			case VirtualKey.NumberPad1:
			case VirtualKey.NumberPad2:
			case VirtualKey.NumberPad3:
			case VirtualKey.NumberPad4:
			case VirtualKey.NumberPad5:
			case VirtualKey.NumberPad6:
			case VirtualKey.NumberPad7:
			case VirtualKey.NumberPad8:
			case VirtualKey.NumberPad9:
				c = (char)(48 + (key - 96));
				break;
			case VirtualKey.Decimal:
			case (VirtualKey)188:
			case (VirtualKey)190:
				c = '.';
				break;
			case VirtualKey.Subtract:
			case (VirtualKey)189:
				c = '-';
				break;
			default:
				c = null;
				break;
			}
			char? c2 = c;
			if (c2.HasValue)
			{
				char valueOrDefault = c2.GetValueOrDefault();
				_typed += valueOrDefault;
				UpdateModal(steps: false);
			}
			return;
		}
		bool flag4 = flag;
		if (flag4)
		{
			bool flag5 = ((key == VirtualKey.E || key == VirtualKey.I || (uint)(key - 76) <= 1u) ? true : false);
			flag4 = !flag5;
		}
		if (flag4)
		{
			e.Handled = false;
			return;
		}
		UvMap uvMap = studioSession.UvMap;
		if (uvMap == null)
		{
			e.Handled = false;
			return;
		}
		switch (key)
		{
		case VirtualKey.G:
			StartModal(Modal.Grab);
			return;
		case VirtualKey.R:
			StartModal(Modal.Rotate);
			return;
		case VirtualKey.S:
			StartModal(Modal.Scale);
			return;
		case VirtualKey.A:
			if (flag3)
			{
				studioSession.UvSelectNone();
				Redraw(force: true);
			}
			else
			{
				studioSession.UvSelectAll(uvMap);
				Redraw(force: true);
			}
			return;
		case VirtualKey.I:
			if (flag)
			{
				studioSession.UvSelectInvert(uvMap);
				Redraw(force: true);
				return;
			}
			break;
		case VirtualKey.L:
		{
			if (flag)
			{
				SelectLinked();
				return;
			}
			int num = FaceAt(uvMap, studioSession.UvPreview ?? uvMap.Uv, ToUv(_pointer));
			if (num >= 0)
			{
				studioSession.UvSelect(UvTools.Corners(uvMap.IslandFaces(new _003C_003Ez__ReadOnlySingleElementList<int>(num))), additive: true, flag2);
			}
			Redraw(force: true);
			return;
		}
		case VirtualKey.U:
			Unwrap();
			return;
		case VirtualKey.P:
			if (flag3)
			{
				Pins(clear: true);
			}
			else
			{
				Pins(clear: false);
			}
			return;
		case VirtualKey.M:
			if (flag)
			{
				Mirror(!flag2);
				return;
			}
			break;
		case VirtualKey.E:
			if (flag)
			{
				Seams(flag2);
				return;
			}
			break;
		case VirtualKey.V:
			if (!flag)
			{
				Stitch();
				return;
			}
			break;
		case VirtualKey.Home:
			FrameAll();
			return;
		case VirtualKey.F:
		case VirtualKey.Decimal:
			FrameAll(selected: true);
			return;
		case VirtualKey.Number1:
			SetMode(UvSelectMode.Vertex);
			return;
		case VirtualKey.Number2:
			SetMode(UvSelectMode.Edge);
			return;
		case VirtualKey.Number3:
			SetMode(UvSelectMode.Face);
			return;
		case VirtualKey.Number4:
			SetMode(UvSelectMode.Island);
			return;
		case VirtualKey.Escape:
			if (studioSession.UvSelected.Count > 0)
			{
				studioSession.UvSelectNone();
				Redraw(force: true);
			}
			else
			{
				e.Handled = false;
			}
			return;
		}
		e.Handled = false;
	}

	private void ViewMenu(MenuFlyout m)
	{
		m.Items.Add(Item("Frame all", "\ue9a6", () =>
		{
			FrameAll();
		}, "Home"));
		m.Items.Add(Item("Frame selected", "\ue71e", () =>
		{
			FrameAll(selected: true);
		}, "F"));
		m.Items.Add(new MenuFlyoutSeparator());
		m.Items.Add(Item("Background: the material", "\ue7b8", () =>
		{
			SetBackgroundMode(UvBackground.Material);
		}));
		m.Items.Add(Item("Background: checker", "\ue80a", () =>
		{
			SetBackgroundMode(UvBackground.Checker);
		}));
		m.Items.Add(Item("Background: a picture…", "\ueb9f", () =>
		{
			_syncing = true;
			_background.SelectedIndex = 2;
			_syncing = false;
			SetBackground(UvBackground.Image);
		}));
		m.Items.Add(Item("Background: none", "\ue711", () =>
		{
			SetBackgroundMode(UvBackground.None);
		}));
		m.Items.Add(new MenuFlyoutSeparator());
		m.Items.Add(Item("Show stretch: area", "\ue9d9", () =>
		{
			SetStretchMode(UvStretchView.Area);
		}));
		m.Items.Add(Item("Show stretch: angle", "\ue9d9", () =>
		{
			SetStretchMode(UvStretchView.Angle);
		}));
		m.Items.Add(Item("Hide stretch", "\ue7b3", () =>
		{
			SetStretchMode(UvStretchView.Off);
		}));
		m.Items.Add(new MenuFlyoutSeparator());
		m.Items.Add(Item("Put the 2D cursor at the selection", "\ue81d", () =>
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null)
			{
				UvMap uvMap = studioSession.UvMap;
				if (uvMap != null)
				{
					studioSession.UvCursor = UvTools.Center(studioSession.UvTargetCorners(uvMap), uvMap.Uv);
					studioSession.UvTouch();
					Redraw(force: true);
				}
			}
		}));
		m.Items.Add(Item("Put the 2D cursor at the origin", "\ue81d", () =>
		{
			StudioSession studioSession = Session?.Invoke();
			if (studioSession != null)
			{
				studioSession.UvCursor = Vector2.Zero;
				studioSession.UvTouch();
				Redraw(force: true);
			}
		}));
	}

	private void SelectMenu(MenuFlyout m)
	{
		StudioSession s = Session?.Invoke();
		UvMap map = s?.UvMap;
		if (s == null || map == null)
		{
			m.Items.Add(new MenuFlyoutItem
			{
				Text = Loc.T("Edit a mesh first."),
				IsEnabled = false
			});
			return;
		}
		m.Items.Add(Item("All", "\ue8b3", () =>
		{
			s.UvSelectAll(map);
			Redraw(force: true);
		}, "A"));
		m.Items.Add(Item("None", "\ue8e6", () =>
		{
			s.UvSelectNone();
			Redraw(force: true);
		}, "Alt+A"));
		m.Items.Add(Item("Invert", "\ue895", () =>
		{
			s.UvSelectInvert(map);
			Redraw(force: true);
		}, "Ctrl+I"));
		m.Items.Add(Item("Linked (whole islands)", "\ue71b", SelectLinked, "Ctrl+L"));
		m.Items.Add(new MenuFlyoutSeparator());
		m.Items.Add(Item("Overlapping faces", "\ue8a9", () =>
		{
			List<int> list = UvTools.Overlapping(map, map.Uv);
			s.UvSelect(UvTools.Corners(list));
			s.Status = Loc.F("{0} faces overlap others.", list.Count);
			Redraw(force: true);
		}));
		m.Items.Add(Item("Flipped faces (mirrored texture)", "\ue8ab", () =>
		{
			List<int> list = UvTools.Flipped(map);
			s.UvSelect(UvTools.Corners(list));
			s.Status = Loc.F("{0} faces show their texture mirrored.", list.Count);
			Redraw(force: true);
		}));
		m.Items.Add(Item("Pinned", "\ue718", () =>
		{
			s.UvSelect(Enumerable.Range(0, map.CornerCount).Where(map.IsPinned));
			Redraw(force: true);
		}));
		m.Items.Add(Item("Faces selected in the 3D view", "\ue7f4", () =>
		{
			ImmutableArray<PartIndices> meshSelectedFaces = s.MeshSelectedFaces;
			HashSet<(int Part, int Index)> set = MeshSelection.Flatten(meshSelectedFaces).ToHashSet();
			s.UvSelect(UvTools.Corners(from f in Enumerable.Range(0, map.FaceCount)
				where set.Contains((map.Faces[f].Part, map.Faces[f].Face))
				select f));
			Redraw(force: true);
		}));
	}

	private void FitTexture()
	{
		StudioSession s = Session?.Invoke();
		if (s != null)
		{
			Run("Fit to texture", (UvMap map, Vector2[] uv) =>
			{
				UvTools.FitToTile(s.UvTargetCorners(map), uv);
			});
			FrameAll();
			Redraw(force: true);
		}
	}

	private void CubeFit()
	{
		StudioSession s = Session?.Invoke();
		if (s != null)
		{
			Run("Cube projection", (UvMap map, Vector2[] uv) =>
			{
				List<int> faces = s.UvTargetFaces(map);
				UvTools.Cube(map, faces, uv, 1f, Center3(map, faces));
				UvTools.FitToTile(UvTools.Corners(faces), uv);
			});
			FrameAll();
			Redraw(force: true);
		}
	}

	private void UvMenu(MenuFlyout m)
	{
		StudioSession s = Session?.Invoke();
		if (s?.UvMap == null)
		{
			m.Items.Add(new MenuFlyoutItem
			{
				Text = Loc.T("Edit a mesh first."),
				IsEnabled = false
			});
			return;
		}
		m.Items.Add(Item("Unwrap", "\ue8b3", Unwrap, "U"));
		m.Items.Add(Item("Fit to texture", "\ue72c", FitTexture));
		m.Items.Add(Item("Fill texture (stretch)", "\ue72c", () =>
		{
			Run("Fill texture (stretch)", (UvMap map, Vector2[] uv) =>
			{
				UvTools.FitToTile(s.UvTargetCorners(map), uv, preserveAspect: false);
			});
		}));
		m.Items.Add(Item("Cube projection (fit)", "\uf158", CubeFit));
		MenuFlyoutSubItem menuFlyoutSubItem = new MenuFlyoutSubItem
		{
			Text = Loc.T("Unwrap options"),
			Icon = new FontIcon
			{
				Glyph = "\ue713"
			}
		};
		ToggleMenuFlyoutItem cut = new ToggleMenuFlyoutItem
		{
			Text = Loc.T("Cut at the islands' borders too"),
			IsChecked = UnwrapCutAtIslands
		};
		cut.Click += (object _, RoutedEventArgs _) =>
		{
			UnwrapCutAtIslands = cut.IsChecked;
		};
		ToggleMenuFlyoutItem pack = new ToggleMenuFlyoutItem
		{
			Text = Loc.T("Pack into the texture square"),
			IsChecked = UnwrapPack
		};
		pack.Click += (object _, RoutedEventArgs _) =>
		{
			UnwrapPack = pack.IsChecked;
		};
		menuFlyoutSubItem.Items.Add(cut);
		menuFlyoutSubItem.Items.Add(pack);
		m.Items.Add(menuFlyoutSubItem);
		m.Items.Add(Item("Smart UV project", "\ue945", () =>
		{
			Run("Smart UV project", (UvMap map, Vector2[] uv) =>
			{
				UvTools.Smart(map, s.UvTargetFaces(map), uv);
			});
		}));
		MenuFlyoutSubItem menuFlyoutSubItem2 = new MenuFlyoutSubItem
		{
			Text = Loc.T("Project"),
			Icon = new FontIcon
			{
				Glyph = "\ue7b8"
			}
		};
		menuFlyoutSubItem2.Items.Add(Item("Planar (along the faces)", "\ue7b8", () =>
		{
			Run("Planar projection", (UvMap map, Vector2[] uv) =>
			{
				List<int> faces = s.UvTargetFaces(map);
				float density = Density(map);
				UvTools.Planar(map, faces, uv, null, density);
			});
		}));
		menuFlyoutSubItem2.Items.Add(Item("Cube", "\uf158", () =>
		{
			Run("Cube projection", (UvMap map, Vector2[] uv) =>
			{
				UvTools.Cube(map, s.UvTargetFaces(map), uv, 1f / MathF.Max(0.001f, Density(map)));
			});
		}));
		menuFlyoutSubItem2.Items.Add(Item("Cylinder", "\ue9f9", () =>
		{
			Run("Cylinder projection", (UvMap map, Vector2[] uv) =>
			{
				List<int> faces = s.UvTargetFaces(map);
				UvTools.Cylinder(map, faces, uv, Vector3.UnitY, Center3(map, faces));
				UvTools.ScaleToDensity(map, faces, uv, Density(map));
			});
		}));
		menuFlyoutSubItem2.Items.Add(Item("Sphere", "\ue909", () =>
		{
			Run("Sphere projection", (UvMap map, Vector2[] uv) =>
			{
				List<int> faces = s.UvTargetFaces(map);
				UvTools.Sphere(map, faces, uv, Vector3.UnitY, Center3(map, faces));
			});
		}));
		menuFlyoutSubItem2.Items.Add(Item("From the 3D view", "\ue890", () =>
		{
			FromView(fit: false);
		}));
		menuFlyoutSubItem2.Items.Add(Item("From the 3D view, fit to the square", "\ue890", () =>
		{
			FromView(fit: true);
		}));
		m.Items.Add(menuFlyoutSubItem2);
		m.Items.Add(Item("Reset (each quad fills the square)", "\ue72c", () =>
		{
			Run("Reset UVs", (UvMap map, Vector2[] uv) =>
			{
				UvTools.Reset(map, s.UvTargetFaces(map), uv);
			});
		}));
		m.Items.Add(new MenuFlyoutSeparator());
		m.Items.Add(Item("Mark seam", "\ue70f", () =>
		{
			Seams(clear: false);
		}, "Ctrl+E"));
		m.Items.Add(Item("Clear seam", "\ue894", () =>
		{
			Seams(clear: true);
		}, "Ctrl+Shift+E"));
		m.Items.Add(Item("Seams from islands", "\ue71b", () =>
		{
			UvMap uvMap = s.UvMap;
			if (uvMap != null)
			{
				s.UvSeams(UvTools.SeamsFromIslands(uvMap), clear: false, "Seams from islands");
			}
			Redraw(force: true);
		}));
		m.Items.Add(Item("Pin", "\ue718", () =>
		{
			Pins(clear: false);
		}, "P"));
		m.Items.Add(Item("Unpin", "\ue77a", () =>
		{
			Pins(clear: true);
		}, "Alt+P"));
		m.Items.Add(new MenuFlyoutSeparator());
		m.Items.Add(Item("Minimize stretch", "\ue9d9", () =>
		{
			Run("Minimize stretch", (UvMap map, Vector2[] uv) =>
			{
				UvTools.Relax(map, s.UvTargetCorners(map), uv, 40);
			});
		}));
		m.Items.Add(Item("Weld (to their centre)", "\ue71b", () =>
		{
			Run("Weld UVs", (UvMap map, Vector2[] uv) =>
			{
				UvTools.Weld(s.UvTargetCorners(map), uv);
			});
		}));
		m.Items.Add(Item("Merge by distance", "\ue71b", () =>
		{
			Run("Merge UVs by distance", (UvMap map, Vector2[] uv) =>
			{
				UvTools.MergeByDistance(s.UvTargetCorners(map), uv, 0.5f / (float)TextureSize);
			});
		}));
		m.Items.Add(Item("Stitch to the other islands", "\ue8af", Stitch, "V"));
		m.Items.Add(Item("Snap to pixels", "\ue80a", () =>
		{
			Run("Snap UVs to pixels", (UvMap map, Vector2[] uv) =>
			{
				UvTools.SnapToPixels(s.UvTargetCorners(map), uv, TextureSize);
			});
		}));
		MenuFlyoutSubItem menuFlyoutSubItem3 = new MenuFlyoutSubItem
		{
			Text = Loc.T("Align"),
			Icon = new FontIcon
			{
				Glyph = "\ue8e4"
			}
		};
		(string, UvAlign)[] array = new (string, UvAlign)[6]
		{
			("Left", UvAlign.Left),
			("Right", UvAlign.Right),
			("Top", UvAlign.Top),
			("Bottom", UvAlign.Bottom),
			("Centre on U", UvAlign.CenterU),
			("Centre on V", UvAlign.CenterV)
		};
		for (int num = 0; num < array.Length; num++)
		{
			(string, UvAlign) tuple = array[num];
			string item = tuple.Item1;
			UvAlign item2 = tuple.Item2;
			UvAlign chosen = item2;
			menuFlyoutSubItem3.Items.Add(Item(item, "\ue8e4", () =>
			{
				Run("Align UVs", (UvMap map, Vector2[] uv) =>
				{
					UvTools.Align(Selected(map), uv, chosen);
				});
			}));
		}
		m.Items.Add(menuFlyoutSubItem3);
		m.Items.Add(Item("Mirror along U", "\ue8ab", () =>
		{
			Mirror(u: true);
		}, "Ctrl+M"));
		m.Items.Add(Item("Mirror along V", "\ue8ab", () =>
		{
			Mirror(u: false);
		}, "Ctrl+Shift+M"));
		m.Items.Add(Item("Turn 90° left", "\ue7ad", () =>
		{
			Turn(-90f);
		}));
		m.Items.Add(Item("Turn 90° right", "\ue7ad", () =>
		{
			Turn(90f);
		}));
	}

	private void IslandMenu(MenuFlyout m)
	{
		StudioSession s = Session?.Invoke();
		if (s?.UvMap == null)
		{
			m.Items.Add(new MenuFlyoutItem
			{
				Text = Loc.T("Edit a mesh first."),
				IsEnabled = false
			});
			return;
		}
		m.Items.Add(Item("Pack islands", "\ue8a9", () =>
		{
			Run("Pack islands", (UvMap map, Vector2[] uv) =>
			{
				UvPack.Pack(map, UvTools.Islands(map, s.UvTargetFaces(map)), uv, PackMargin);
			});
		}));
		m.Items.Add(Item("Average islands scale", "\ue740", () =>
		{
			Run("Average islands scale", (UvMap map, Vector2[] uv) =>
			{
				UvTools.AverageScale(map, UvTools.Islands(map, s.UvTargetFaces(map)), uv);
			});
		}));
		m.Items.Add(Item("Set texel density (from the box below)", "\ue9d9", () =>
		{
			UvEditorPane uvEditorPane = this;
			double value = _density.Value;
			uvEditorPane.SetDensity((float)((!double.IsNaN(value)) ? value : 512.0));
		}));
		m.Items.Add(Item("Select linked", "\ue71b", SelectLinked, "Ctrl+L"));
	}

	private void Run(string label, Action<UvMap, Vector2[]> tool)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession != null)
		{
			CancelModal();
			studioSession.UvRun(label, tool);
			Redraw(force: true);
		}
	}

	private List<int> Selected(UvMap map)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return new List<int>();
		}
		return map.Sticky(studioSession.UvTargetCorners(map)).ToList();
	}

	private float Density(UvMap map)
	{
		StudioSession studioSession = Session?.Invoke();
		float num = ((studioSession != null) ? map.Density(studioSession.UvTargetFaces(map)) : 0f);
		if (!(num > 1E-06f))
		{
			return 1f;
		}
		return num;
	}

	private static Vector3 Center3(UvMap map, IEnumerable<int> faces)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		foreach (int item in UvTools.Corners(faces))
		{
			vector = Vector3.Min(vector, map.Position[item]);
			vector2 = Vector3.Max(vector2, map.Position[item]);
		}
		if (!float.IsFinite(vector.X))
		{
			return Vector3.Zero;
		}
		return (vector + vector2) / 2f;
	}

	private void Unwrap()
	{
		StudioSession s = Session?.Invoke();
		if (s == null || s.UvMap == null)
		{
			return;
		}
		UnwrapOptions options = new UnwrapOptions
		{
			CutAtIslands = UnwrapCutAtIslands,
			Pack = UnwrapPack,
			Margin = PackMargin
		};
		Run("Unwrap", (UvMap map, Vector2[] uv) =>
		{
			List<int> list = s.UvTargetFaces(map);
			if (list.Count == map.FaceCount)
			{
				Array.Copy(UvUnwrap.Unwrap(map, options), uv, uv.Length);
			}
			else
			{
				UvMap uvMap = new UvMap(s.UvMesh, list.Select((int f) => (Part: map.Faces[f].Part, Face: map.Faces[f].Face)), map.Channel);
				Vector2[] array = UvUnwrap.Unwrap(uvMap, options);
				Dictionary<(int, int), int> dictionary = new Dictionary<(int, int), int>();
				for (int num = 0; num < map.FaceCount; num++)
				{
					dictionary[(map.Faces[num].Part, map.Faces[num].Face)] = num;
				}
				for (int num2 = 0; num2 < uvMap.FaceCount; num2++)
				{
					if (dictionary.TryGetValue((uvMap.Faces[num2].Part, uvMap.Faces[num2].Face), out var value))
					{
						for (int num3 = 0; num3 < 3; num3++)
						{
							uv[value * 3 + num3] = array[num2 * 3 + num3];
						}
					}
				}
			}
		});
	}

	private void FromView(bool fit)
	{
		StudioSession s = Session?.Invoke();
		if (s != null)
		{
			Matrix4x4? matrix4x = s.UvMeshToClip();
			if (matrix4x.HasValue)
			{
				Matrix4x4 matrix = matrix4x.GetValueOrDefault();
				Run(fit ? "Project from view (fit)" : "Project from view", (UvMap map, Vector2[] uv) =>
				{
					UvTools.FromView(map, s.UvTargetFaces(map), uv, matrix, fit);
				});
				return;
			}
		}
		StudioSession studioSession = Session?.Invoke();
		if (studioSession != null)
		{
			studioSession.Status = Loc.T("The 3D view has not drawn yet.");
		}
	}

	private void Mirror(bool u)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap uvMap = studioSession.UvMap;
		if (uvMap != null)
		{
			List<int> corners = Selected(uvMap);
			Vector2 pivot = studioSession.UvPivotOf(uvMap, corners, uvMap.Uv);
			Run(u ? "Mirror UVs along U" : "Mirror UVs along V", (UvMap _, Vector2[] uv) =>
			{
				UvTools.Mirror(corners, uv, u, pivot);
			});
		}
	}

	private void Turn(float degrees)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap uvMap = studioSession.UvMap;
		if (uvMap != null)
		{
			List<int> corners = Selected(uvMap);
			Vector2 pivot = studioSession.UvPivotOf(uvMap, corners, uvMap.Uv);
			Run("Turn UVs", (UvMap _, Vector2[] uv) =>
			{
				UvTools.Rotate(corners, uv, degrees, pivot);
			});
		}
	}

	private void Stitch()
	{
		StudioSession s = Session?.Invoke();
		if (s == null || s.UvMap == null)
		{
			return;
		}
		if (s.UvSelected.Count == 0)
		{
			s.Status = Loc.T("Select the border UVs to stitch (on one island or both).");
			return;
		}
		Run("Stitch", (UvMap map, Vector2[] uv) =>
		{
			HashSet<int> hashSet = new HashSet<int>(s.UvSelected);
			HashSet<int> hashSet2 = s.UvSelected.Select((int c) => map.PositionVertex[c]).ToHashSet();
			for (int num = 0; num < map.CornerCount; num++)
			{
				if (hashSet2.Contains(map.PositionVertex[num]))
				{
					hashSet.Add(num);
				}
			}
			UvTools.Stitch(map, hashSet, uv);
		});
	}

	private void Seams(bool clear)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession != null)
		{
			UvMap uvMap = studioSession.UvMap;
			if (uvMap != null)
			{
				studioSession.UvSeams(UvTools.SelectedEdges(uvMap, studioSession.UvSelected), clear, clear ? "Clear seams" : "Mark seams");
				Redraw(force: true);
			}
		}
	}

	private void Pins(bool clear)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap map = studioSession.UvMap;
		if (map != null)
		{
			studioSession.UvPins(studioSession.UvSelected.Select((int c) => map.Position[c]), clear, clear ? "Unpin UVs" : "Pin UVs");
			Redraw(force: true);
		}
	}

	private void SelectLinked()
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession != null)
		{
			UvMap uvMap = studioSession.UvMap;
			if (uvMap != null)
			{
				studioSession.UvSelect(UvTools.Corners(uvMap.IslandFaces(UvMap.FacesOfCorners(studioSession.UvSelected))), additive: true);
				Redraw(force: true);
			}
		}
	}

	private void MoveCenterTo(float? u = null, float? v = null)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap uvMap = studioSession.UvMap;
		if (uvMap == null)
		{
			return;
		}
		List<int> corners = Selected(uvMap);
		Vector2 vector = UvTools.Center(corners, uvMap.Uv);
		float x;
		if (u.HasValue)
		{
			float valueOrDefault = u.GetValueOrDefault();
			x = valueOrDefault - vector.X;
		}
		else
		{
			x = 0f;
		}
		float y;
		if (v.HasValue)
		{
			float valueOrDefault2 = v.GetValueOrDefault();
			y = valueOrDefault2 - vector.Y;
		}
		else
		{
			y = 0f;
		}
		Vector2 d = new Vector2(x, y);
		if (d.LengthSquared() < 1E-14f)
		{
			return;
		}
		Run("Move UVs", (UvMap _, Vector2[] uv) =>
		{
			foreach (int item in corners)
			{
				uv[item] += d;
			}
		});
	}

	private void SetDensity(float pixelsPerMetre)
	{
		StudioSession studioSession = Session?.Invoke();
		if (studioSession == null)
		{
			return;
		}
		UvMap uvMap = studioSession.UvMap;
		if (uvMap == null)
		{
			return;
		}
		List<List<int>> islands = UvTools.Islands(uvMap, studioSession.UvTargetFaces(uvMap));
		if (!(MathF.Abs(UvTools.PixelsPerMetre(uvMap, islands.SelectMany((List<int> i) => i), uvMap.Uv, TextureSize) - pixelsPerMetre) < 0.05f))
		{
			int size = TextureSize;
			Run("Set texel density", (UvMap m, Vector2[] uv) =>
			{
				UvTools.SetDensity(m, islands, uv, pixelsPerMetre, size);
			});
		}
	}

	internal (byte[] Pixels, int Width, int Height) Capture()
	{
		return (Pixels: (byte[])_raster.Pixels.Clone(), Width: _raster.Width, Height: _raster.Height);
	}

	internal void StartTransform(char kind)
	{
		StartModal(kind switch
		{
			'R' => Modal.Rotate, 
			'S' => Modal.Scale, 
			_ => Modal.Grab, 
		});
	}

	internal bool DriveTransform(char kind, Vector2 from, Vector2 to)
	{
		_pointer = from;
		StartTransform(kind);
		if (_modal == Modal.None)
		{
			return false;
		}
		_pointer = to;
		UpdateModal(steps: false);
		ConfirmModal();
		return true;
	}
}
