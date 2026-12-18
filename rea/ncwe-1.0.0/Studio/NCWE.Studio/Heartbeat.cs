using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace NCWE.Studio;

internal static class Heartbeat
{
	private static Timer? _timer;

	private static readonly Stopwatch Uptime = Stopwatch.StartNew();

	private static string _hooks = "";

	private static readonly string[] HookModules = new string[21]
	{
		"rtss", "nvspcap", "nvcamera", "nvoverlay", "discordhook", "gameoverlayrenderer", "graphics-hook", "overwolf", "ow-graphics", "xsplit",
		"reshade", "fraps", "bdcam", "action_x64", "medal", "nahimic", "sonicsuite", "eosoverlay", "uplay_r", "igo64",
		"razer"
	};

	public static void Start()
	{
		if (_timer == null)
		{
			_timer = new Timer((object? _) =>
			{
				Beat();
			}, null, TimeSpan.FromSeconds(5L), TimeSpan.FromSeconds(20L));
		}
	}

	private static void Beat()
	{
		try
		{
			using Process process = Process.GetCurrentProcess();
			string text = Hooks(process);
			if (text != _hooks)
			{
				_hooks = text;
				App.TraceLine($"{DateTime.Now:HH:mm:ss.fff} Injected modules: {((text.Length == 0) ? "none known" : text)}");
			}
			GCMemoryInfo gCMemoryInfo = GC.GetGCMemoryInfo();
			App.TraceLine($"{DateTime.Now:HH:mm:ss.fff} Heartbeat: up {Uptime.Elapsed:hh\\:mm\\:ss}, private {process.PrivateMemorySize64 >> 20} MB, working set {process.WorkingSet64 >> 20} MB, managed {GC.GetTotalMemory(forceFullCollection: false) >> 20} MB, memory load {((gCMemoryInfo.TotalAvailableMemoryBytes == 0L) ? 0 : (100 * gCMemoryInfo.MemoryLoadBytes / gCMemoryInfo.TotalAvailableMemoryBytes))} %, GC {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}, threads {process.Threads.Count}, handles {process.HandleCount}");
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception || ex is NotSupportedException) ? true : false)
		{
		}
	}

	private static string Hooks(Process process)
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ProcessModule module in process.Modules)
		{
			string name = module.ModuleName.ToLowerInvariant();
			string fileName = module.FileName;
			string text = name;
			bool flag = ((text == "dxgi.dll" || text == "d3d11.dll") ? true : false);
			if (!flag || !fileName.StartsWith(folderPath, StringComparison.OrdinalIgnoreCase))
			{
				text = name;
				flag = ((text == "dxgi.dll" || text == "d3d11.dll") ? true : false);
				if (flag || HookModules.Any((string h) => name.Contains(h, StringComparison.Ordinal)))
				{
					sortedSet.Add(fileName);
				}
			}
		}
		return string.Join(", ", sortedSet);
	}
}
