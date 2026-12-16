using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;
using Microsoft.Windows.Globalization;
using NCWE.Core;
using NCWE.Render;
using NCWE.Studio.NCWE_Studio_XamlTypeInfo;
using NCWE.Studio.Session;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.Graphics;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IApplicationOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_AppWinRTTypeDetails))]
public class App : Application, IXamlMetadataProvider
{
	private MainWindow? _window;

	[ThreadStatic]
	private static bool _tracing;

	private static readonly object TraceGate = new object();

	private static readonly ConcurrentDictionary<string, long> TraceSeen = new ConcurrentDictionary<string, long>();

	private static readonly ConcurrentDictionary<string, int> TraceRepeats = new ConcurrentDictionary<string, int>();

	private static string? _lastCrash;

	private static long _lastCrashAt;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private XamlMetaDataProvider __appProvider;

	internal static string[] Arguments { get; private set; } = Array.Empty<string>();

	internal static string SplashState { get; set; } = "none";

	internal static bool? SplashLogos { get; set; }

	internal static bool Background => Arguments.Contains("--background");

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	private XamlMetaDataProvider _AppProvider
	{
		get
		{
			if (__appProvider == null)
			{
				__appProvider = new XamlMetaDataProvider();
			}
			return __appProvider;
		}
	}

	public App()
	{
		NonPumpingSynchronizationContext.InstallOnCurrentThread();
		CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
		CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
		Arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
		string text = Value("--state-dir");
		if (text != null)
		{
			StudioSettings.StateDirectory = Path.GetFullPath(text);
		}
		Directory.CreateDirectory(StudioSettings.StateDirectory);
		Loc.Initialize(Value("--lang") ?? Environment.GetEnvironmentVariable("NCWE_LANGUAGE") ?? StudioSettings.Load().Language);
		try
		{
			if (Loc.Code != "en")
			{
				ApplicationLanguages.PrimaryLanguageOverride = Loc.Languages.First((Loc.Language l) => l.Code == Loc.Code).Culture;
			}
		}
		catch (Exception ex) when ((ex is COMException || ex is ArgumentException || ex is TypeLoadException) ? true : false)
		{
			TraceLine($"Note: Windows kept its own language for built-in controls (0x{ex.HResult:x8}); NCWE's interface is in '{Loc.Code}' all the same.");
		}
		ImGuiRenderer.Script = Loc.Code;
		CrashReport.Begin();
		TraceLine($"=== NCWE Studio started {DateTime.Now:yyyy-MM-dd HH:mm:ss} (build {BuildStamp()}, PID {Environment.ProcessId}), {RuntimeInformation.OSDescription}, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824} GB RAM{(CrashReport.PreviousExitUnclean ? ", the previous run ended unexpectedly" : "")} ===");
		GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
		AllocationTrace.StartIfRequested();
		GcWatch.Start();
		StallDump.StartIfRequested();
		if (PerfSwitches.Disabled.Length > 0)
		{
			TraceLine("Performance work turned off for this run: " + PerfSwitches.Disabled);
		}
		Heartbeat.Start();
		UnhandledException += (object _, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e) =>
		{
			WriteCrash(e.Exception);
		};
		AppDomain.CurrentDomain.UnhandledException += (object _, System.UnhandledExceptionEventArgs e) =>
		{
			WriteCrash(e.ExceptionObject as Exception);
		};
		AppDomain.CurrentDomain.FirstChanceException += (object? _, FirstChanceExceptionEventArgs e) =>
		{
			TraceException(e.Exception);
		};
		InitializeComponent();
	}

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int index);

	internal static string? Value(string key)
	{
		int num = Array.IndexOf(Arguments, key);
		if (num < 0 || num + 1 >= Arguments.Length)
		{
			return null;
		}
		return Arguments[num + 1];
	}

	private static void TraceException(Exception e)
	{
		bool flag = _tracing;
		if (!flag)
		{
			bool flag2 = ((e is IOException || e is OperationCanceledException || e is UnauthorizedAccessException || e is JsonException || e is FormatException || e is ThreadInterruptedException) ? true : false);
			flag = flag2;
		}
		if (flag || e.GetType().Name == "InvalidRTTIException")
		{
			return;
		}
		string key = e.GetType().FullName + ": " + e.Message;
		long tickCount = Environment.TickCount64;
		if (TraceSeen.TryGetValue(key, out var value) && tickCount - value < 60000)
		{
			TraceRepeats.AddOrUpdate(key, 1, (string _, int n) => n + 1);
			return;
		}
		if (TraceSeen.Count > 4096)
		{
			TraceSeen.Clear();
			TraceRepeats.Clear();
		}
		TraceSeen[key] = tickCount;
		int num = (TraceRepeats.TryRemove(key, out var value2) ? value2 : 0);
		_tracing = true;
		try
		{
			Append(Loc.F("{0:yyyy-MM-dd HH:mm:ss.fff} thread {1}{2}\n{3}: {4}\n{5}\n", DateTime.Now, Environment.CurrentManagedThreadId, (Environment.CurrentManagedThreadId == 1) ? Loc.T(" (UI)") : "", e.GetType().FullName, e.Message, new StackTrace(1, fNeedFileInfo: true)) + ((num > 0) ? $"(the same exception {num} more times since it was last written)\n" : ""));
		}
		catch (Exception)
		{
		}
		finally
		{
			_tracing = false;
		}
	}

	internal static void TraceLine(string line)
	{
		try
		{
			Append(line + "\n");
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	internal static void Breadcrumb(string what)
	{
		TraceLine($"{DateTime.Now:HH:mm:ss.fff} UI: {what}");
	}

	private static void Append(string text)
	{
		string text2 = Path.Combine(StudioSettings.StateDirectory, "exceptions.log");
		if (!Monitor.TryEnter(TraceGate))
		{
			return;
		}
		try
		{
			FileInfo fileInfo = new FileInfo(text2);
			if (fileInfo.Exists && fileInfo.Length > 2097152)
			{
				File.Move(text2, text2 + ".old", overwrite: true);
			}
			File.AppendAllText(text2, text);
		}
		finally
		{
			Monitor.Exit(TraceGate);
		}
	}

	private static string BuildStamp()
	{
		try
		{
			string processPath = Environment.ProcessPath;
			return (processPath != null) ? File.GetLastWriteTime(processPath).ToString("yyyy-MM-dd HH:mm") : "unknown";
		}
		catch (IOException)
		{
			return "unknown";
		}
	}

	internal static void WriteCrash(Exception? e)
	{
		try
		{
			string text = e?.ToString() ?? "Unknown failure";
			long tickCount = Environment.TickCount64;
			if (!(text == _lastCrash) || tickCount - _lastCrashAt >= 10000)
			{
				_lastCrash = text;
				_lastCrashAt = tickCount;
				File.WriteAllText(Path.Combine(StudioSettings.StateDirectory, "last-crash-studio.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{text}");
			}
		}
		catch (Exception)
		{
		}
	}

	protected override void OnLaunched(LaunchActivatedEventArgs args)
	{
		bool flag = Background && Arguments.Contains("--splash");
		if (Background && !flag)
		{
			_window = new MainWindow();
			ShowQuietly(_window);
			return;
		}
		if (Arguments.Contains("--no-splash"))
		{
			_window = new MainWindow();
			_window.Activate();
			return;
		}
		SplashWindow splash = new SplashWindow();
		splash.Painted += () =>
		{
			_window = new MainWindow();
			if (Background)
			{
				ShowQuietly(_window);
			}
			else
			{
				_window.Activate();
			}
			splash.Follow(_window);
		};
		if (Background)
		{
			splash.ShowOffscreen();
		}
		else
		{
			splash.Activate();
		}
	}

	internal static void ShowQuietly(Window window)
	{
		int num = GetSystemMetrics(76) + GetSystemMetrics(78);
		window.AppWindow.Move(new PointInt32(num + 400, 40));
		window.AppWindow.Show(activateWindow: false);
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	internal static void XamlGeneratedCreateApplicationInstance()
	{
		_XamlGeneratedCreateApplicationInstance();
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	private static void _XamlGeneratedCreateApplicationInstance()
	{
		new App();
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///App.xaml");
			Application.LoadComponent(this, resourceLocator);
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public IXamlType GetXamlType(Type type)
	{
		return _AppProvider.GetXamlType(type);
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public IXamlType GetXamlType(string fullName)
	{
		return _AppProvider.GetXamlType(fullName);
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public XmlnsDefinition[] GetXmlnsDefinitions()
	{
		return _AppProvider.GetXmlnsDefinitions();
	}
}
