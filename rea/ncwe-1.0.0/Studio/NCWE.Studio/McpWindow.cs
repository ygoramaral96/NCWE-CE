using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using NCWE.Export;
using NCWE.Studio.Viewport;
using WinRT;
using WinRT.Interop;
using WinRT.NCWE_StudioVtableClasses;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.Markup.IComponentConnector")]
[WinRTExposedType(typeof(NCWE_Studio_MainWindowWinRTTypeDetails))]
public sealed class McpWindow : Window, IComponentConnector
{
	private readonly MainWindow _main;

	private readonly McpEnvironment _environment = McpEnvironment.Current;

	private readonly DispatcherQueueTimer _timer;

	private string _page = "Overview";

	private int _activityShown = -1;

	private int _bridgeShown = -1;

	private McpServerFiles _server;

	private IReadOnlyList<McpClientState> _clients = Array.Empty<McpClientState>();

	private List<McpDiagnostics.Check> _checks = new List<McpDiagnostics.Check>();

	private DateTime? _checkedAt;

	private bool _busy;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid Root;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatusLine;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer OverviewPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer ConnectPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid ActivityPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer DiagnosticsPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer LogScroller;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock LogText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock LogPathText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel ServerList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel CheckList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel ChecksRunning;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock ChecksHint;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button RunChecksButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel ActivityEmpty;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel ActivityList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private CheckBox HidePollsBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private CheckBox ErrorsOnlyBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock ActivitySummary;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel ClientList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock GenericJson;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock GenericCommand;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Border BridgePanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel ClientSummary;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock ServerPath;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button ServerUpdateButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Border ServerChip;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock ServerChipText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatAgents;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatAgentsDetail;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatLast;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatLastDetail;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatRequests;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatErrors;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button BridgeToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock BridgeTitle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock BridgeDetail;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Ellipse BridgeHalo;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon BridgeIcon;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock NavPipe;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Ellipse NavDot;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock NavState;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavOverview;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavConnect;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavActivity;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavDiagnostics;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock NavActivityCount;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ColumnDefinition CaptionColumn;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid DragRegion;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	internal McpWindow(MainWindow main)
	{
		_main = main;
		InitializeComponent();
		Brand.SetIcon(this);
		Loc.Translate(this);
		ExtendsContentIntoTitleBar = true;
		SetTitleBar(DragRegion);
		AppWindowTitleBar titleBar = AppWindow.TitleBar;
		titleBar.ButtonBackgroundColor = Colors.Transparent;
		titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
		titleBar.ButtonForegroundColor = ColorHelper.FromArgb(byte.MaxValue, 236, 239, 244);
		titleBar.ButtonHoverBackgroundColor = ColorHelper.FromArgb(byte.MaxValue, 34, 39, 51);
		titleBar.ButtonPressedBackgroundColor = ColorHelper.FromArgb(byte.MaxValue, 42, 47, 58);
		nint windowHandle = WindowNative.GetWindowHandle(this);
		double num = NativeInput.Dpi(windowHandle);
		CaptionColumn.Width = new GridLength(Math.Max(140.0, (double)titleBar.RightInset / num));
		SetWindowLongPtr(windowHandle, -8, WindowNative.GetWindowHandle(main));
		RectInt32 workArea = DisplayArea.GetFromWindowId(main.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
		int num2 = Math.Min((int)(1240.0 * num), workArea.Width - 40);
		int num3 = Math.Min((int)(840.0 * num), workArea.Height - 40);
		AppWindow.MoveAndResize(new RectInt32(workArea.X + (workArea.Width - num2) / 2, workArea.Y + (workArea.Height - num3) / 2, num2, num3));
		if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
		{
			overlappedPresenter.PreferredMinimumWidth = (int)(900.0 * num);
			overlappedPresenter.PreferredMinimumHeight = (int)(560.0 * num);
		}
		_server = McpClientSetup.Locate(AppContext.BaseDirectory, Environment.GetEnvironmentVariable("NCWE_MCP_EXE"));
		LogPathText.Text = McpDiagnostics.LogPath;
		ShowPage("Overview");
		RefreshSetup();
		RefreshServers();
		RefreshLog();
		_timer = DispatcherQueue.CreateTimer();
		_timer.Interval = TimeSpan.FromMilliseconds(400L);
		_timer.OnTick(Tick, "E:\\SteamLibrary\\steamapps\\common\\Cyberpunk 2077\\ncwe-studio\\src\\NCWE.Studio\\Mcp\\McpWindow.xaml.cs", 72);
		_timer.Start();
		Closed += (object _, WindowEventArgs _) =>
		{
			_timer.Stop();
		};
		Tick();
	}

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
	private static extern nint SetWindowLongPtr(nint window, int index, nint value);

	private void OnNav(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: string tag })
		{
			ShowPage(tag);
		}
	}

	private void OnNavLink(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: string tag })
		{
			ShowPage(tag);
		}
	}

	internal void ShowPage(string page)
	{
		_page = page;
		(string, UIElement, ToggleButton)[] array = new (string, UIElement, ToggleButton)[4]
		{
			("Overview", OverviewPage, NavOverview),
			("Connect", ConnectPage, NavConnect),
			("Activity", ActivityPage, NavActivity),
			("Diagnostics", DiagnosticsPage, NavDiagnostics)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, UIElement, ToggleButton) tuple = array[i];
			string item = tuple.Item1;
			UIElement item2 = tuple.Item2;
			ToggleButton item3 = tuple.Item3;
			item2.Visibility = ((!(item == page)) ? Visibility.Collapsed : Visibility.Visible);
			item3.IsChecked = item == page;
		}
		if (page == "Connect")
		{
			RefreshSetup();
		}
		if (page == "Diagnostics")
		{
			RefreshServers();
			RefreshLog();
		}
		_activityShown = -1;
	}

	private void Tick()
	{
		BridgeActivity bridge = _main.Bridge;
		if (bridge.Version != _bridgeShown)
		{
			_bridgeShown = bridge.Version;
			ShowBridge();
		}
		if (_page == "Activity" && _activityShown != bridge.Version)
		{
			ShowActivity();
		}
		NavActivityCount.Text = ((bridge.Requests > 0) ? bridge.Requests.ToString("N0") : "");
		BridgeActivity.Entry entry = bridge.Last();
		if ((object)entry != null)
		{
			StatLastDetail.Text = Ago(entry.Time) + " · " + entry.Client + (entry.Ok ? "" : Loc.T(" · failed"));
		}
	}

	private void ShowBridge()
	{
		BridgeActivity bridge = _main.Bridge;
		bool bridgeRunning = _main.BridgeRunning;
		(string, string, string) tuple = (bridgeRunning ? bridge.State : BridgeActivity.BridgeState.Stopped) switch
		{
			BridgeActivity.BridgeState.Listening => ("SuccessBrush", Loc.T("AI bridge on"), Loc.F("Agents can drive this Studio. Listening on pipe “{0}” (current Windows user only).", bridge.Pipe)), 
			BridgeActivity.BridgeState.Waiting => ("WarningBrush", Loc.T("AI bridge waiting"), Loc.F("Another NCWE Studio holds the pipe “{0}”: agents talk to it. This one takes over when it closes.", bridge.Pipe)), 
			_ => ("TextTertiaryBrush", Loc.T("AI bridge off"), Loc.T("Agents cannot reach this Studio. Their commands fail until you start it again.")), 
		};
		string item = tuple.Item1;
		string item2 = tuple.Item2;
		string item3 = tuple.Item3;
		Brush brush = Brush(item);
		BridgeTitle.Text = item2;
		BridgeDetail.Text = item3;
		BridgeIcon.Foreground = brush;
		BridgeHalo.Fill = new SolidColorBrush(((SolidColorBrush)brush).Color)
		{
			Opacity = 0.16
		};
		NavDot.Fill = brush;
		NavState.Text = item2;
		NavPipe.Text = (bridgeRunning ? Loc.F("pipe {0}", bridge.Pipe) : Loc.T("Start it on the Overview page"));
		BridgeToggle.Content = (bridgeRunning ? Loc.T("Stop the bridge") : Loc.T("Start the bridge"));
		BridgeToggle.Style = (bridgeRunning ? ((Style)Application.Current.Resources["DefaultButtonStyle"]) : ((Style)Application.Current.Resources["AccentButtonStyle"]));
		StatRequests.Text = bridge.Requests.ToString("N0");
		TextBlock statErrors = StatErrors;
		string text;
		if (bridge.Requests != 0)
		{
			text = ((bridge.Errors == 0) ? Loc.F("no failure · since {0:HH:mm}", bridge.Started) : Loc.F("{0} failed · since {1:HH:mm}", bridge.Errors, bridge.Started));
		}
		else
		{
			text = Loc.F("since {0:HH:mm}", bridge.Started);
		}
		statErrors.Text = text;
		BridgeActivity.Entry entry = bridge.Last();
		if ((object)entry != null)
		{
			StatLast.Text = Describe(entry.Op);
			StatLastDetail.Text = Ago(entry.Time) + " · " + entry.Client;
		}
		else
		{
			StatLast.Text = "—";
			StatLastDetail.Text = Loc.T("No agent command yet");
		}
		(string, DateTime)[] array = (from c in bridge.Clients()
			where !(c.Client == "diagnostics") && !c.Client.StartsWith("ncwe-diagnostics", StringComparison.Ordinal)
			orderby (c.Client == "script") ? 1 : 0, c.Seen descending
			select c).ToArray();
		StatAgents.Text = ((array.Length == 0) ? Loc.T("None yet") : array[0].Item1);
		TextBlock statAgentsDetail = StatAgentsDetail;
		string text2;
		if (array.Length != 0)
		{
			text2 = ((array.Length == 1) ? Loc.F("last seen {0}", Ago(array[0].Item2)) : Loc.F("and {0} more · last seen {1}", array.Length - 1, Ago(array[0].Item2)));
		}
		else
		{
			text2 = Loc.T("They appear when they send commands");
		}
		statAgentsDetail.Text = text2;
		TextBlock statusLine = StatusLine;
		object[] array2 = new object[3] { item2, bridge.Requests, null };
		DateTime? checkedAt = _checkedAt;
		string text3;
		if (checkedAt.HasValue)
		{
			DateTime valueOrDefault = checkedAt.GetValueOrDefault();
			text3 = Loc.F(" · diagnostics {0}", Ago(valueOrDefault));
		}
		else
		{
			text3 = "";
		}
		array2[2] = text3;
		statusLine.Text = Loc.F("{0} · {1:N0} command(s) received{2}", array2);
	}

	private static Brush Brush(string key)
	{
		if (!Application.Current.Resources.TryGetValue(key, out var value) || !(value is Brush result))
		{
			return new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 232, 176, 75));
		}
		return result;
	}

	private static string Ago(DateTime time)
	{
		TimeSpan timeSpan = DateTime.Now - time;
		if (!(timeSpan.TotalSeconds < 5.0))
		{
			if (!(timeSpan.TotalMinutes < 1.0))
			{
				if (!(timeSpan.TotalHours < 1.0))
				{
					return time.ToString("HH:mm");
				}
				return Loc.F("{0} min ago", (int)timeSpan.TotalMinutes);
			}
			return Loc.F("{0} s ago", (int)timeSpan.TotalSeconds);
		}
		return Loc.T("just now");
	}

	private static string Describe(string op)
	{
		if (!op.StartsWith("api.", StringComparison.Ordinal))
		{
			return op;
		}
		return op.Substring(4).Replace('.', ' ').Replace('_', ' ');
	}

	private void OnBridgeToggle(object sender, RoutedEventArgs e)
	{
		if (_main.BridgeRunning)
		{
			_main.StopBridge();
			StatusLine.Text = Loc.T("AI bridge stopped: agents' commands fail until it is started again.");
		}
		else
		{
			_main.StartBridge();
			StatusLine.Text = Loc.T("AI bridge started.");
		}
		_bridgeShown = -1;
		Tick();
	}

	private void ShowServer()
	{
		McpServerFiles server = _server;
		ServerPath.Text = server.Stable + (server.StableExists ? Loc.F("   ·   {0} MB, {1:yyyy-MM-dd HH:mm}", server.StableBytes / 1048576, server.StableDate) : "");
		string text2;
		string key;
		if (server.StableExists)
		{
			if (!server.UpdateAvailable)
			{
				string text = Loc.T("Up to date");
				text2 = text;
				key = "TileBackgroundBrush";
			}
			else
			{
				string text = Loc.T("Update available");
				text2 = text;
				key = "AccentSoftBrush";
			}
		}
		else
		{
			string text = Loc.T("Not installed");
			text2 = text;
			key = "DangerSoftBrush";
		}
		ServerChip.Background = Brush(key);
		ServerChipText.Text = text2;
		ServerUpdateButton.Visibility = ((server.StableExists && !server.UpdateAvailable) ? Visibility.Collapsed : Visibility.Visible);
		ServerUpdateButton.Content = (server.StableExists ? Loc.T("Update") : Loc.T("Install"));
		GenericCommand.Text = server.Stable;
		GenericJson.Text = McpClientSetup.GenericJson(server.Stable);
	}

	private async void OnServerUpdate(object sender, RoutedEventArgs e)
	{
		try
		{
			McpServerFiles files = _server;
			await Task.Run(() =>
			{
				McpClientSetup.Update(files);
			});
			_server = McpClientSetup.Locate(AppContext.BaseDirectory, Environment.GetEnvironmentVariable("NCWE_MCP_EXE"));
			StatusLine.Text = Loc.F("Server program installed at {0}. Running agents use it from their next session.", _server.Stable);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			StatusLine.Text = ex.Message;
			await Message(Loc.T("The server could not be updated"), ex.Message);
		}
		RefreshSetup();
	}

	private void OnServerShow(object sender, RoutedEventArgs e)
	{
		Explore(_server.StableExists ? _server.Stable : System.IO.Path.GetDirectoryName(_server.Stable), _server.StableExists);
	}

	private void OnServerCopy(object sender, RoutedEventArgs e)
	{
		Copy(_server.Stable);
		StatusLine.Text = Loc.T("Path copied.");
	}

	private void RefreshSetup()
	{
		_server = McpClientSetup.Locate(AppContext.BaseDirectory, Environment.GetEnvironmentVariable("NCWE_MCP_EXE"));
		_clients = McpClientSetup.Inspect(_environment, _server.Stable);
		ShowServer();
		ClientSummary.Children.Clear();
		foreach (McpClientState client in _clients)
		{
			ClientSummary.Children.Add(Chip(client));
		}
		ClientList.Children.Clear();
		foreach (McpClientState client2 in _clients)
		{
			ClientList.Children.Add(ClientCard(client2));
		}
	}

	private static (string Brush, string Text, string Glyph) StateLook(McpRegistration state)
	{
		return state switch
		{
			McpRegistration.Registered => (Brush: "SuccessBrush", Text: Loc.T("Connected"), Glyph: "\ue73e"), 
			McpRegistration.Outdated => (Brush: "WarningBrush", Text: Loc.T("Other program"), Glyph: "\ue7ba"), 
			McpRegistration.NotRegistered => (Brush: "AccentBrush", Text: Loc.T("Not connected"), Glyph: "\ue710"), 
			_ => (Brush: "TextTertiaryBrush", Text: Loc.T("Not installed"), Glyph: "\ue711"), 
		};
	}

	private static Border Chip(McpClientState c)
	{
		(string Brush, string Text, string Glyph) tuple = StateLook(c.State);
		string item = tuple.Brush;
		string item2 = tuple.Text;
		string item3 = tuple.Glyph;
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0
		};
		stackPanel.Children.Add(new FontIcon
		{
			Glyph = item3,
			FontSize = 11.0,
			Foreground = Brush(item)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = c.Name,
			FontSize = 12.0
		});
		Border border = new Border
		{
			Background = Brush("TileBackgroundBrush"),
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Child = stackPanel,
			Opacity = ((c.State == McpRegistration.NotInstalled) ? 0.55 : 1.0)
		};
		ToolTipService.SetToolTip(border, c.Name + ": " + item2.ToLowerInvariant());
		return border;
	}

	private Border ClientCard(McpClientState c)
	{
		(string Brush, string Text, string Glyph) tuple = StateLook(c.State);
		string item = tuple.Brush;
		string item2 = tuple.Text;
		string item3 = tuple.Glyph;
		Grid grid = new Grid
		{
			ColumnSpacing = 16.0,
			RowSpacing = 6.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 4.0
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10.0
		};
		stackPanel2.Children.Add(new TextBlock
		{
			Text = c.Name,
			FontSize = 15.0,
			FontWeight = FontWeights.SemiBold
		});
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 5.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel3.Children.Add(new FontIcon
		{
			Glyph = item3,
			FontSize = 11.0,
			Foreground = Brush(item)
		});
		stackPanel3.Children.Add(new TextBlock
		{
			Text = item2,
			FontSize = 12.0,
			Foreground = Brush(item)
		});
		stackPanel2.Children.Add(stackPanel3);
		stackPanel.Children.Add(stackPanel2);
		string text = c.State switch
		{
			McpRegistration.Registered => Loc.F("Runs {0}. {1}", c.RegisteredCommand, c.Restart), 
			McpRegistration.Outdated => Loc.F("Registered with another program: {0}. Update it to use this one.", c.RegisteredCommand), 
			McpRegistration.NotRegistered => c.CanEdit ? Loc.T("Installed on this PC, not connected yet.") : Loc.T("Installed, but its command line was not found: paste the command below by hand."), 
			_ => Loc.T("Not found on this PC."), 
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = text,
			Style = (Style)Application.Current.Resources["CaptionStyle"]
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = c.ConfigPath,
			Style = (Style)Application.Current.Resources["HintStyle"],
			TextTrimming = TextTrimming.CharacterEllipsis,
			IsTextSelectionEnabled = true
		});
		grid.Children.Add(stackPanel);
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			VerticalAlignment = VerticalAlignment.Top
		};
		if (c.CanEdit && c.State != McpRegistration.Registered)
		{
			Button button = new Button
			{
				Content = ((c.State == McpRegistration.Outdated) ? Loc.T("Update") : Loc.T("Connect")),
				Style = (Style)Application.Current.Resources["AccentButtonStyle"],
				MinWidth = 96.0
			};
			button.Click += async (object _, RoutedEventArgs _) =>
			{
				await ClientAction(c, register: true);
			};
			stackPanel4.Children.Add(button);
		}
		bool flag = c.CanEdit;
		if (flag)
		{
			McpRegistration state = c.State;
			bool flag2 = (uint)(state - 2) <= 1u;
			flag = flag2;
		}
		if (flag)
		{
			Button button2 = new Button
			{
				Content = Loc.T("Disconnect")
			};
			button2.Click += async (object _, RoutedEventArgs _) =>
			{
				await ClientAction(c, register: false);
			};
			stackPanel4.Children.Add(button2);
		}
		Button button3 = new Button
		{
			Content = new FontIcon
			{
				Glyph = "\ue8c8",
				FontSize = 14.0
			}
		};
		ToolTipService.SetToolTip(button3, (c.Kind == McpClientKind.ClaudeCode) ? Loc.T("Copy the command") : Loc.T("Copy the configuration to paste by hand"));
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			Copy(c.Snippet);
			StatusLine.Text = Loc.F("{0}: copied to the clipboard.", c.Name);
		};
		stackPanel4.Children.Add(button3);
		if (File.Exists(c.ConfigPath) && c.Kind != McpClientKind.ClaudeCode)
		{
			Button button4 = new Button
			{
				Content = new FontIcon
				{
					Glyph = "\ue838",
					FontSize = 14.0
				}
			};
			ToolTipService.SetToolTip(button4, Loc.T("Show the configuration file"));
			button4.Click += (object _, RoutedEventArgs _) =>
			{
				Explore(c.ConfigPath, select: true);
			};
			stackPanel4.Children.Add(button4);
		}
		Grid.SetColumn(stackPanel4, 1);
		grid.Children.Add(stackPanel4);
		return new Border
		{
			Style = (Style)Root.Resources["PanelStyle"],
			Child = grid,
			Opacity = ((c.State == McpRegistration.NotInstalled) ? 0.6 : 1.0)
		};
	}

	private async Task ClientAction(McpClientState c, bool register)
	{
		if (_busy)
		{
			return;
		}
		if (register && !_server.StableExists)
		{
			if (_server.Bundled == null)
			{
				await Message(Loc.T("The server program is missing"), Loc.T("This Studio build has no NCWE.Mcp.exe next to it."));
				return;
			}
			try
			{
				McpClientSetup.Update(_server);
			}
			catch (IOException ex)
			{
				await Message(Loc.T("The server could not be installed"), ex.Message);
				return;
			}
		}
		_busy = true;
		StatusLine.Text = c.Name + ": " + (register ? Loc.T("connecting") : Loc.T("disconnecting")) + "…";
		try
		{
			McpEnvironment env = _environment;
			string server = _server.Stable;
			string text = await Task.Run(() => (!register) ? McpClientSetup.Unregister(c.Kind, env) : McpClientSetup.Register(c.Kind, env, server));
			StatusLine.Text = c.Name + ": " + text + (register ? (" " + c.Restart) : "");
		}
		catch (Exception ex2) when ((ex2 is InvalidOperationException || ex2 is IOException || ex2 is UnauthorizedAccessException || ex2 is JsonException || ex2 is InvalidDataException || ex2 is TimeoutException) ? true : false)
		{
			StatusLine.Text = c.Name + ": " + ex2.Message;
			await Message(Loc.F("{0} could not be {1}", c.Name, register ? Loc.T("connected") : Loc.T("disconnected")), ex2.Message);
		}
		finally
		{
			_busy = false;
			RefreshSetup();
		}
	}

	private void OnCopyGenericCommand(object sender, RoutedEventArgs e)
	{
		Copy(_server.Stable);
		StatusLine.Text = Loc.T("Command copied.");
	}

	private void OnCopyGenericJson(object sender, RoutedEventArgs e)
	{
		Copy(McpClientSetup.GenericJson(_server.Stable));
		StatusLine.Text = Loc.T("JSON copied.");
	}

	private void ShowActivity()
	{
		BridgeActivity bridge = _main.Bridge;
		_activityShown = bridge.Version;
		bool hidePolls = HidePollsBox.IsChecked == true;
		bool errorsOnly = ErrorsOnlyBox.IsChecked == true;
		BridgeActivity.Entry[] array = bridge.Entries();
		BridgeActivity.Entry[] array2 = array.Where((BridgeActivity.Entry entry) => (!hidePolls || !entry.IsPoll || !entry.Ok) && (!errorsOnly || !entry.Ok)).Take(300).ToArray();
		ActivityList.Children.Clear();
		BridgeActivity.Entry[] array3 = array2;
		foreach (BridgeActivity.Entry e in array3)
		{
			ActivityList.Children.Add(ActivityRow(e));
		}
		ActivityEmpty.Visibility = ((array2.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
		int num2 = array.Count((BridgeActivity.Entry entry) => entry.IsPoll);
		ActivitySummary.Text = Loc.F("{0:N0} command(s) · {1} failed{2}", array.Length, bridge.Errors, (hidePolls && num2 > 0) ? Loc.F(" · {0} status checks hidden", num2) : "");
	}

	private static Grid ActivityRow(BridgeActivity.Entry e)
	{
		Grid grid = new Grid
		{
			Padding = new Thickness(14.0, 6.0, 14.0, 6.0),
			ColumnSpacing = 12.0
		};
		GridLength[] array = new GridLength[4]
		{
			new GridLength(72.0),
			new GridLength(170.0),
			new GridLength(1.0, GridUnitType.Star),
			new GridLength(70.0)
		};
		foreach (GridLength width in array)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = width
			});
		}
		TextBlock item = new TextBlock
		{
			Text = e.Time.ToString("HH:mm:ss"),
			FontFamily = (FontFamily)Application.Current.Resources["MonoFont"],
			FontSize = 11.5,
			Foreground = Brush("TextTertiaryBrush")
		};
		TextBlock textBlock = new TextBlock
		{
			Text = e.Client,
			FontSize = 12.0,
			Foreground = Brush("TextSecondaryBrush"),
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 1.0
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0
		};
		if (!e.Ok)
		{
			stackPanel2.Children.Add(new FontIcon
			{
				Glyph = "\ue783",
				FontSize = 12.0,
				Foreground = Brush("DangerBrush")
			});
		}
		stackPanel2.Children.Add(new TextBlock
		{
			Text = Describe(e.Op),
			FontSize = 12.5
		});
		if (Describe(e.Op) != e.Op)
		{
			stackPanel2.Children.Add(new TextBlock
			{
				Text = e.Op,
				FontSize = 11.0,
				Foreground = Brush("TextTertiaryBrush"),
				VerticalAlignment = VerticalAlignment.Center
			});
		}
		stackPanel.Children.Add(stackPanel2);
		string error = e.Error;
		if (error != null && error.Length > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = error,
				FontSize = 11.5,
				Foreground = Brush("DangerBrush"),
				TextWrapping = TextWrapping.Wrap,
				IsTextSelectionEnabled = true
			});
		}
		TextBlock textBlock2 = new TextBlock();
		textBlock2.Text = ((e.Milliseconds >= 1000.0) ? $"{e.Milliseconds / 1000.0:0.0} s" : Loc.F("{0:0} ms", e.Milliseconds));
		textBlock2.FontSize = 11.5;
		textBlock2.Foreground = Brush("TextTertiaryBrush");
		textBlock2.HorizontalAlignment = HorizontalAlignment.Right;
		TextBlock textBlock3 = textBlock2;
		Grid.SetColumn(textBlock, 1);
		Grid.SetColumn(stackPanel, 2);
		Grid.SetColumn(textBlock3, 3);
		grid.Children.Add(item);
		grid.Children.Add(textBlock);
		grid.Children.Add(stackPanel);
		grid.Children.Add(textBlock3);
		return grid;
	}

	private void OnActivityFilter(object sender, RoutedEventArgs e)
	{
		ShowActivity();
	}

	private void OnActivityClear(object sender, RoutedEventArgs e)
	{
		_main.Bridge.Clear();
		ShowActivity();
	}

	private void OnActivityCopy(object sender, RoutedEventArgs e)
	{
		StringBuilder stringBuilder = new StringBuilder();
		BridgeActivity.Entry[] array = _main.Bridge.Entries();
		foreach (BridgeActivity.Entry entry in array)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(7, 5, stringBuilder2);
			handler.AppendFormatted(entry.Time, "HH:mm:ss");
			handler.AppendLiteral("\t");
			handler.AppendFormatted(entry.Client);
			handler.AppendLiteral("\t");
			handler.AppendFormatted(entry.Op);
			handler.AppendLiteral("\t");
			handler.AppendFormatted(entry.Milliseconds, "0");
			handler.AppendLiteral(" ms\t");
			handler.AppendFormatted(entry.Ok ? "ok" : ("failed: " + entry.Error));
			stringBuilder2.AppendLine(ref handler);
		}
		Copy(stringBuilder.ToString());
		StatusLine.Text = Loc.T("Activity copied.");
	}

	private async void OnRunChecks(object sender, RoutedEventArgs e)
	{
		await RunChecksAsync();
	}

	internal async Task RunChecksAsync()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		RunChecksButton.IsEnabled = false;
		ChecksRunning.Visibility = Visibility.Visible;
		ChecksHint.Visibility = Visibility.Collapsed;
		CheckList.Children.Clear();
		try
		{
			RefreshSetup();
			McpDiagnostics.Context c = new McpDiagnostics.Context(_main.Bridge, _main.BridgeRunning, _main.BridgePipe, _main.GameLoaded, _main.ProjectName, _server, _clients);
			using CancellationTokenSource cancel = new CancellationTokenSource(TimeSpan.FromSeconds(90L));
			_checks = await McpDiagnostics.RunAsync(c, cancel.Token);
			_checkedAt = DateTime.Now;
		}
		finally
		{
			_busy = false;
			RunChecksButton.IsEnabled = true;
			ChecksRunning.Visibility = Visibility.Collapsed;
			ShowChecks();
			RefreshServers();
			RefreshLog();
			_bridgeShown = -1;
		}
	}

	private void ShowChecks()
	{
		CheckList.Children.Clear();
		foreach (McpDiagnostics.Check check in _checks)
		{
			(string, string) tuple = check.Level switch
			{
				McpDiagnostics.Level.Ok => ("\ue73e", "SuccessBrush"), 
				McpDiagnostics.Level.Warning => ("\ue7ba", "WarningBrush"), 
				McpDiagnostics.Level.Error => ("\ue783", "DangerBrush"), 
				_ => ("\ue946", "TextTertiaryBrush"), 
			};
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			Grid grid = new Grid
			{
				Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
				ColumnSpacing = 12.0
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(20.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(150.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			FontIcon item3 = new FontIcon
			{
				Glyph = item,
				FontSize = 15.0,
				Foreground = Brush(item2),
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
			};
			TextBlock textBlock = new TextBlock
			{
				Text = check.Title,
				FontWeight = FontWeights.SemiBold,
				FontSize = 13.0
			};
			TextBlock textBlock2 = new TextBlock
			{
				Text = check.Detail,
				Style = (Style)Application.Current.Resources["CaptionStyle"],
				IsTextSelectionEnabled = true
			};
			Grid.SetColumn(textBlock, 1);
			Grid.SetColumn(textBlock2, 2);
			grid.Children.Add(item3);
			grid.Children.Add(textBlock);
			grid.Children.Add(textBlock2);
			CheckList.Children.Add(grid);
		}
		int num = Enumerable.Count(_checks, (McpDiagnostics.Check c) => c.Level == McpDiagnostics.Level.Error);
		int num2 = Enumerable.Count(_checks, (McpDiagnostics.Check c) => c.Level == McpDiagnostics.Level.Warning);
		ChecksHint.Visibility = Visibility.Visible;
		ChecksHint.Text = ((_checks.Count == 0) ? Loc.T("Run diagnostics to check every link of the chain.") : ($"{_checkedAt:HH:mm:ss} · " + ((num + num2 == 0) ? Loc.T("Everything works: an agent can build in this Studio.") : Loc.F("{0} problem(s), {1} warning(s).", num, num2))));
	}

	private void RefreshServers()
	{
		ServerList.Children.Clear();
		List<McpDiagnostics.ServerProcess> list;
		try
		{
			list = McpDiagnostics.RunningServers();
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception) ? true : false)
		{
			list = new List<McpDiagnostics.ServerProcess>();
		}
		if (list.Count == 0)
		{
			ServerList.Children.Add(new TextBlock
			{
				Text = Loc.T("None running: an AI client starts one when a session uses NCWE."),
				Style = (Style)Application.Current.Resources["HintStyle"]
			});
			return;
		}
		foreach (McpDiagnostics.ServerProcess item in list)
		{
			Grid grid = new Grid
			{
				ColumnSpacing = 12.0,
				Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
				Background = Brush("TileBackgroundBrush"),
				CornerRadius = new CornerRadius(4.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			StackPanel stackPanel = new StackPanel
			{
				Spacing = 1.0
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = Loc.F("Process {0} · started by {1}", item.Id, item.Parent),
				FontSize = 12.5
			});
			UIElementCollection children = stackPanel.Children;
			TextBlock textBlock = new TextBlock();
			TextBlock textBlock2 = textBlock;
			DateTime? started = item.Started;
			string text;
			if (started.HasValue)
			{
				DateTime valueOrDefault = started.GetValueOrDefault();
				text = Loc.F("since {0:HH:mm:ss}", valueOrDefault);
			}
			else
			{
				text = "";
			}
			textBlock2.Text = text + ((item.Path.Length > 0) ? (" · " + item.Path) : "");
			textBlock.Style = (Style)Application.Current.Resources["HintStyle"];
			textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
			children.Add(textBlock);
			Button button = new Button
			{
				Content = Loc.T("Stop")
			};
			int id = item.Id;
			button.Click += async (object _, RoutedEventArgs _) =>
			{
				if (await Confirm(Loc.T("Stop this MCP server?"), Loc.T("The agent using it loses its NCWE tools until its client starts the server again (a new session or /mcp).")))
				{
					try
					{
						McpDiagnostics.Stop(id);
						StatusLine.Text = Loc.F("Server {0} stopped.", id);
					}
					catch (Exception ex2) when ((ex2 is InvalidOperationException || ex2 is ArgumentException || ex2 is Win32Exception) ? true : false)
					{
						StatusLine.Text = ex2.Message;
					}
					RefreshServers();
				}
			};
			Grid.SetColumn(button, 1);
			grid.Children.Add(stackPanel);
			grid.Children.Add(button);
			ServerList.Children.Add(grid);
		}
	}

	private void OnRefreshServers(object sender, RoutedEventArgs e)
	{
		RefreshServers();
	}

	private void RefreshLog()
	{
		List<string> list = McpDiagnostics.ReadLog(200);
		LogText.Text = ((list.Count == 0) ? Loc.T("(empty: no agent has used the server on this PC yet)") : string.Join("\n", list));
		DispatcherQueue.Post(DispatcherQueuePriority.Low, () =>
		{
			LogScroller.ChangeView(0.0, LogScroller.ScrollableHeight, null, disableAnimation: true);
		}, "E:\\SteamLibrary\\steamapps\\common\\Cyberpunk 2077\\ncwe-studio\\src\\NCWE.Studio\\Mcp\\McpWindow.xaml.cs", 432);
	}

	private void OnRefreshLog(object sender, RoutedEventArgs e)
	{
		RefreshLog();
	}

	private void OnOpenLog(object sender, RoutedEventArgs e)
	{
		if (!File.Exists(McpDiagnostics.LogPath))
		{
			StatusLine.Text = Loc.T("No log yet.");
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo("notepad.exe", "\"" + McpDiagnostics.LogPath + "\"")
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex) when ((ex is Win32Exception || ex is InvalidOperationException) ? true : false)
		{
		}
	}

	private void OnOpenLogFolder(object sender, RoutedEventArgs e)
	{
		Explore(File.Exists(McpDiagnostics.LogPath) ? McpDiagnostics.LogPath : System.IO.Path.GetDirectoryName(McpDiagnostics.LogPath), File.Exists(McpDiagnostics.LogPath));
	}

	private void OnCopyReport(object sender, RoutedEventArgs e)
	{
		Copy(Report());
		StatusLine.Text = Loc.T("Report copied: paste it into an issue or a message.");
	}

	internal string Report()
	{
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(55, 5, stringBuilder2);
		handler.AppendLiteral("NCWE Studio ");
		handler.AppendFormatted(Brand.BuildLabel);
		handler.AppendLiteral(" · AI bridge ");
		handler.AppendFormatted(_main.BridgeRunning ? _main.Bridge.State.ToString().ToLowerInvariant() : "off");
		handler.AppendLiteral(" on pipe ");
		handler.AppendFormatted(_main.BridgePipe);
		handler.AppendLiteral(" · ");
		handler.AppendFormatted(_main.Bridge.Requests);
		handler.AppendLiteral(" commands, ");
		handler.AppendFormatted(_main.Bridge.Errors);
		handler.AppendLiteral(" failed");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(19, 3, stringBuilder2);
		handler.AppendLiteral("Server program: ");
		handler.AppendFormatted(_server.Stable);
		handler.AppendLiteral(" (");
		handler.AppendFormatted(_server.StableExists ? $"{_server.StableBytes:N0} bytes, {_server.StableDate:yyyy-MM-dd HH:mm}" : "missing");
		handler.AppendFormatted(_server.UpdateAvailable ? ", update available" : "");
		handler.AppendLiteral(")");
		stringBuilder4.AppendLine(ref handler);
		foreach (McpClientState client in _clients)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(2, 3, stringBuilder2);
			handler.AppendFormatted(client.Name);
			handler.AppendLiteral(": ");
			handler.AppendFormatted(client.State);
			string registeredCommand = client.RegisteredCommand;
			handler.AppendFormatted((registeredCommand != null) ? (" → " + registeredCommand) : "");
			stringBuilder5.AppendLine(ref handler);
		}
		if (_checks.Count > 0)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
			handler.AppendLiteral("Checks (");
			handler.AppendFormatted(_checkedAt, "HH:mm:ss");
			handler.AppendLiteral("):");
			stringBuilder6.AppendLine(ref handler);
			foreach (McpDiagnostics.Check check in _checks)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder7 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(7, 3, stringBuilder2);
				handler.AppendLiteral("  [");
				handler.AppendFormatted(check.Level);
				handler.AppendLiteral("] ");
				handler.AppendFormatted(check.Title);
				handler.AppendLiteral(": ");
				handler.AppendFormatted(check.Detail);
				stringBuilder7.AppendLine(ref handler);
			}
		}
		stringBuilder.AppendLine("Log (last 40 lines):");
		foreach (string item in McpDiagnostics.ReadLog(40))
		{
			stringBuilder.AppendLine("  " + item);
		}
		return stringBuilder.ToString();
	}

	private static void Copy(string text)
	{
		DataPackage dataPackage = new DataPackage();
		dataPackage.SetText(text);
		Clipboard.SetContent(dataPackage);
	}

	private static void Explore(string path, bool select)
	{
		try
		{
			Process.Start(new ProcessStartInfo("explorer.exe", select ? ("/select,\"" + path + "\"") : ("\"" + path + "\""))
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex) when ((ex is Win32Exception || ex is InvalidOperationException) ? true : false)
		{
		}
	}

	private async Task Message(string title, string text)
	{
		await new ContentDialog
		{
			XamlRoot = Root.XamlRoot,
			Title = title,
			Content = new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap
			},
			CloseButtonText = Loc.T("OK")
		}.ShowAsync();
	}

	private async Task<bool> Confirm(string title, string text)
	{
		return await new ContentDialog
		{
			XamlRoot = Root.XamlRoot,
			Title = title,
			Content = new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap
			},
			PrimaryButtonText = Loc.T("Stop it"),
			CloseButtonText = Loc.T("Cancel"),
			DefaultButton = ContentDialogButton.Close
		}.ShowAsync() == ContentDialogResult.Primary;
	}

	internal async Task<object> Ui(string action, string? page)
	{
		switch (action)
		{
		case "page":
			ShowPage(page ?? "Overview");
			break;
		case "diagnostics":
			ShowPage("Diagnostics");
			RunChecksAsync();
			await Task.Delay(50);
			break;
		default:
			throw new ArgumentException("Unknown MCP window action " + action);
		case "state":
			break;
		}
		Tick();
		return new
		{
			ok = true,
			page = _page,
			bridge = BridgeTitle.Text,
			requests = _main.Bridge.Requests,
			running = _busy,
			server = new
			{
				Stable = _server.Stable,
				StableExists = _server.StableExists,
				UpdateAvailable = _server.UpdateAvailable,
				bundled = _server.Bundled
			},
			clients = _clients.Select((McpClientState c) => new
			{
				Name = c.Name,
				state = c.State.ToString(),
				RegisteredCommand = c.RegisteredCommand
			}).ToArray(),
			checks = _checks.Select((McpDiagnostics.Check c) => new
			{
				Title = c.Title,
				level = c.Level.ToString(),
				Detail = c.Detail
			}).ToArray(),
			activity = (from e in _main.Bridge.Entries().Take(8)
				select $"{e.Client} {e.Op} {(e.Ok ? "ok" : "failed")}").ToArray()
		};
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///Mcp/McpWindow.xaml");
			Application.LoadComponent(this, resourceLocator, ComponentResourceLocation.Application);
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void Connect(int connectionId, object target)
	{
		switch (connectionId)
		{
		case 2:
			Root = target.As<Grid>();
			break;
		case 3:
			StatusLine = target.As<TextBlock>();
			break;
		case 4:
			OverviewPage = target.As<ScrollViewer>();
			break;
		case 5:
			ConnectPage = target.As<ScrollViewer>();
			break;
		case 6:
			ActivityPage = target.As<Grid>();
			break;
		case 7:
			DiagnosticsPage = target.As<ScrollViewer>();
			break;
		case 8:
			LogScroller = target.As<ScrollViewer>();
			break;
		case 9:
			LogText = target.As<TextBlock>();
			break;
		case 10:
			target.As<Button>().Click += OnRefreshLog;
			break;
		case 11:
			target.As<Button>().Click += OnOpenLog;
			break;
		case 12:
			target.As<Button>().Click += OnOpenLogFolder;
			break;
		case 13:
			LogPathText = target.As<TextBlock>();
			break;
		case 14:
			ServerList = target.As<StackPanel>();
			break;
		case 15:
			target.As<Button>().Click += OnRefreshServers;
			break;
		case 16:
			CheckList = target.As<StackPanel>();
			break;
		case 17:
			ChecksRunning = target.As<StackPanel>();
			break;
		case 18:
			ChecksHint = target.As<TextBlock>();
			break;
		case 19:
			RunChecksButton = target.As<Button>();
			RunChecksButton.Click += OnRunChecks;
			break;
		case 20:
			target.As<Button>().Click += OnCopyReport;
			break;
		case 21:
			ActivityEmpty = target.As<StackPanel>();
			break;
		case 22:
			ActivityList = target.As<StackPanel>();
			break;
		case 23:
			HidePollsBox = target.As<CheckBox>();
			HidePollsBox.Click += OnActivityFilter;
			break;
		case 24:
			ErrorsOnlyBox = target.As<CheckBox>();
			ErrorsOnlyBox.Click += OnActivityFilter;
			break;
		case 25:
			ActivitySummary = target.As<TextBlock>();
			break;
		case 26:
			target.As<Button>().Click += OnActivityCopy;
			break;
		case 27:
			target.As<Button>().Click += OnActivityClear;
			break;
		case 28:
			ClientList = target.As<StackPanel>();
			break;
		case 29:
			target.As<Button>().Click += OnCopyGenericJson;
			break;
		case 30:
			GenericJson = target.As<TextBlock>();
			break;
		case 31:
			target.As<Button>().Click += OnCopyGenericCommand;
			break;
		case 32:
			GenericCommand = target.As<TextBlock>();
			break;
		case 33:
			BridgePanel = target.As<Border>();
			break;
		case 34:
			ClientSummary = target.As<StackPanel>();
			break;
		case 35:
			target.As<HyperlinkButton>().Click += OnNavLink;
			break;
		case 36:
			ServerPath = target.As<TextBlock>();
			break;
		case 37:
			ServerUpdateButton = target.As<Button>();
			ServerUpdateButton.Click += OnServerUpdate;
			break;
		case 38:
			target.As<Button>().Click += OnServerShow;
			break;
		case 39:
			target.As<Button>().Click += OnServerCopy;
			break;
		case 40:
			ServerChip = target.As<Border>();
			break;
		case 41:
			ServerChipText = target.As<TextBlock>();
			break;
		case 42:
			StatAgents = target.As<TextBlock>();
			break;
		case 43:
			StatAgentsDetail = target.As<TextBlock>();
			break;
		case 44:
			StatLast = target.As<TextBlock>();
			break;
		case 45:
			StatLastDetail = target.As<TextBlock>();
			break;
		case 46:
			StatRequests = target.As<TextBlock>();
			break;
		case 47:
			StatErrors = target.As<TextBlock>();
			break;
		case 48:
			BridgeToggle = target.As<Button>();
			BridgeToggle.Click += OnBridgeToggle;
			break;
		case 49:
			BridgeTitle = target.As<TextBlock>();
			break;
		case 50:
			BridgeDetail = target.As<TextBlock>();
			break;
		case 51:
			BridgeHalo = target.As<Ellipse>();
			break;
		case 52:
			BridgeIcon = target.As<FontIcon>();
			break;
		case 53:
			NavPipe = target.As<TextBlock>();
			break;
		case 54:
			NavDot = target.As<Ellipse>();
			break;
		case 55:
			NavState = target.As<TextBlock>();
			break;
		case 56:
			NavOverview = target.As<ToggleButton>();
			NavOverview.Click += OnNav;
			break;
		case 57:
			NavConnect = target.As<ToggleButton>();
			NavConnect.Click += OnNav;
			break;
		case 58:
			NavActivity = target.As<ToggleButton>();
			NavActivity.Click += OnNav;
			break;
		case 59:
			NavDiagnostics = target.As<ToggleButton>();
			NavDiagnostics.Click += OnNav;
			break;
		case 60:
			NavActivityCount = target.As<TextBlock>();
			break;
		case 61:
			CaptionColumn = target.As<ColumnDefinition>();
			break;
		case 62:
			DragRegion = target.As<Grid>();
			break;
		}
		_contentLoaded = true;
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public IComponentConnector GetBindingConnector(int connectionId, object target)
	{
		return null;
	}
}
