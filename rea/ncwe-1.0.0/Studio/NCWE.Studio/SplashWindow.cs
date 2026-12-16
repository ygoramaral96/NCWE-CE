using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using NCWE.Studio.Viewport;
using WinRT;
using WinRT.Interop;
using WinRT.NCWE_StudioVtableClasses;
using Windows.Graphics;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.Markup.IComponentConnector")]
[WinRTExposedType(typeof(NCWE_Studio_MainWindowWinRTTypeDetails))]
public sealed class SplashWindow : Window, IComponentConnector
{
	private const double MinimumSeconds = 2.2;

	private const double MaximumSeconds = 12.0;

	private readonly DispatcherQueueTimer _timer;

	private readonly long _shownAt = Environment.TickCount64;

	private MainWindow? _main;

	private bool _closed;

	private bool _painted;

	private bool _started;

	private int _logosPending;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid Root;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ProgressBar Progress;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatusText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock BuildText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Image NcweLogo;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Image Logo;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private HyperlinkButton SiteLink;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	public event Action? Painted;

	public SplashWindow()
	{
		InitializeComponent();
		Brand.SetIcon(this);
		Loc.Translate(this);
		nint windowHandle = WindowNative.GetWindowHandle(this);
		if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
		{
			overlappedPresenter.IsResizable = false;
			overlappedPresenter.IsMaximizable = false;
			overlappedPresenter.IsMinimizable = false;
			overlappedPresenter.IsAlwaysOnTop = true;
			overlappedPresenter.SetBorderAndTitleBar(hasBorder: false, hasTitleBar: false);
		}
		AppWindow.IsShownInSwitchers = false;
		double num = NativeInput.Dpi(windowHandle);
		RectInt32 workArea = DisplayArea.Primary.WorkArea;
		int num2 = (int)(640.0 * num);
		int num3 = (int)(360.0 * num);
		AppWindow.MoveAndResize(new RectInt32(workArea.X + (workArea.Width - num2) / 2, workArea.Y + (workArea.Height - num3) / 2, num2, num3));
		int value = 2;
		DwmSetWindowAttribute(windowHandle, 33, ref value, 4);
		BuildText.Text = Brand.BuildLabel;
		Root.PointerReleased += (object _, PointerRoutedEventArgs _) =>
		{
			Dismiss();
		};
		Image[] array = new Image[2] { NcweLogo, Logo };
		foreach (Image obj in array)
		{
			_logosPending++;
			obj.ImageOpened += (object _, RoutedEventArgs _) =>
			{
				_logosPending--;
			};
			obj.ImageFailed += (object _, ExceptionRoutedEventArgs _) =>
			{
				_logosPending--;
			};
		}
		CompositionTarget.Rendering += OnRendering;
		DispatcherQueueTimer dispatcherQueueTimer = DispatcherQueue.CreateTimer();
		dispatcherQueueTimer.Interval = TimeSpan.FromSeconds(2L);
		dispatcherQueueTimer.IsRepeating = false;
		dispatcherQueueTimer.OnTick(Start, "E:\\SteamLibrary\\steamapps\\common\\Cyberpunk 2077\\ncwe-studio\\src\\NCWE.Studio\\SplashWindow.xaml.cs", 63);
		dispatcherQueueTimer.Start();
		App.SplashState = "shown";
		_timer = DispatcherQueue.CreateTimer();
		_timer.Interval = TimeSpan.FromMilliseconds(150L);
		_timer.OnTick(Tick, "E:\\SteamLibrary\\steamapps\\common\\Cyberpunk 2077\\ncwe-studio\\src\\NCWE.Studio\\SplashWindow.xaml.cs", 68);
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

	private void OnRendering(object? sender, object e)
	{
		if (!_painted && _logosPending <= 0)
		{
			_painted = true;
			CompositionTarget.Rendering -= OnRendering;
			DispatcherQueue.Post(DispatcherQueuePriority.Low, Start, "E:\\SteamLibrary\\steamapps\\common\\Cyberpunk 2077\\ncwe-studio\\src\\NCWE.Studio\\SplashWindow.xaml.cs", 80);
		}
	}

	private void Start()
	{
		if (!_started)
		{
			_started = true;
			App.SplashState = "painted";
			App.SplashLogos = _logosPending == 0;
			Painted?.Invoke();
		}
	}

	public void Follow(MainWindow main)
	{
		_main = main;
		_timer.Start();
	}

	private void Tick()
	{
		if (!_closed && (object)_main != null)
		{
			double num = (double)(Environment.TickCount64 - _shownAt) / 1000.0;
			StatusText.Text = _main.StartupStatus;
			if ((num >= 2.2 && _main.HasRendered) || num >= 12.0)
			{
				Dismiss();
			}
		}
	}

	private void OnSite(object sender, RoutedEventArgs e)
	{
		Brand.OpenOpen77Site();
	}

	internal void ShowOffscreen()
	{
		if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
		{
			overlappedPresenter.IsAlwaysOnTop = false;
		}
		App.ShowQuietly(this);
	}

	private void Dismiss()
	{
		if (!_closed)
		{
			Start();
			_closed = true;
			_timer.Stop();
			CompositionTarget.Rendering -= OnRendering;
			Close();
			App.SplashState = "closed";
			if (!App.Background)
			{
				_main?.Activate();
			}
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///SplashWindow.xaml");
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
			Progress = target.As<ProgressBar>();
			break;
		case 4:
			StatusText = target.As<TextBlock>();
			break;
		case 5:
			BuildText = target.As<TextBlock>();
			break;
		case 6:
			NcweLogo = target.As<Image>();
			break;
		case 7:
			Logo = target.As<Image>();
			break;
		case 8:
			SiteLink = target.As<HyperlinkButton>();
			SiteLink.Click += OnSite;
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
