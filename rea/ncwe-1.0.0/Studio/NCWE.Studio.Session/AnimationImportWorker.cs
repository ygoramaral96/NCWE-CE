using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using NCWE.Core.Animation;
using NCWE.Formats.Animation;

namespace NCWE.Studio.Session;

internal static class AnimationImportWorker
{
	private enum Outcome
	{
		Read,
		Unreadable,
		Crashed,
		Timeout
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct StartupInfo
	{
		public int cb;

		public string? lpReserved;

		public string? lpDesktop;

		public string? lpTitle;

		public int dwX;

		public int dwY;

		public int dwXSize;

		public int dwYSize;

		public int dwXCountChars;

		public int dwYCountChars;

		public int dwFillAttribute;

		public int dwFlags;

		public short wShowWindow;

		public short cbReserved2;

		public nint lpReserved2;

		public nint hStdInput;

		public nint hStdOutput;

		public nint hStdError;
	}

	private struct ProcessInformation
	{
		public nint hProcess;

		public nint hThread;

		public int dwProcessId;

		public int dwThreadId;
	}

	private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

	private const int Attempts = 4;

	private const uint GenericAll = 268435456u;

	private const uint CreateNoWindow = 134217728u;

	private const uint WmCommand = 273u;

	private const nint IdIgnore = 5;

	public static int Run(string[] args)
	{
		int num = Array.IndexOf(args, "--anim-import-worker");
		if (num < 0 || num + 2 >= args.Length)
		{
			return 3;
		}
		string path = args[num + 1];
		string text = args[num + 2];
		try
		{
			AnimSource source = AnimationImporter.Read(path);
			using (FileStream stream = File.Create(text + ".tmp"))
			{
				AnimSourceFile.Write(source, stream);
			}
			File.Move(text + ".tmp", text, overwrite: true);
			return 0;
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			File.WriteAllText(text + ".error", ex.Message);
			return 2;
		}
	}

	public static AnimSource Read(string path, CancellationToken cancel = default(CancellationToken))
	{
		if (!File.Exists(path))
		{
			throw new FileNotFoundException("The animation file is missing.", path);
		}
		string text = Environment.ProcessPath ?? "";
		if (!OperatingSystem.IsWindows() || !text.EndsWith("NCWE.Studio.exe", StringComparison.OrdinalIgnoreCase))
		{
			return AnimationImporter.Read(path, cancel);
		}
		string text2 = Path.Combine(Path.GetTempPath(), "ncwe-anim-import");
		Directory.CreateDirectory(text2);
		string text3 = Path.Combine(text2, Guid.NewGuid().ToString("N") + ".animsource");
		TimeSpan limit = TimeSpan.FromSeconds(90.0 + (double)new FileInfo(path).Length / 1048576.0 * 6.0);
		string value = null;
		try
		{
			for (int i = 1; i <= 4; i++)
			{
				cancel.ThrowIfCancellationRequested();
				Outcome outcome = RunChild(text, path, text3, limit, cancel);
				string text4;
				switch (outcome)
				{
				case Outcome.Read:
				{
					using FileStream stream = File.OpenRead(text3);
					return AnimSourceFile.Read(stream);
				}
				case Outcome.Unreadable:
					throw new InvalidDataException(File.Exists(text3 + ".error") ? File.ReadAllText(text3 + ".error") : "The file could not be read.");
				default:
					text4 = "the file reader stopped";
					break;
				case Outcome.Timeout:
					text4 = "it took too long";
					break;
				}
				value = text4;
				App.TraceLine($"Animation import of {path}: attempt {i} failed ({outcome}).");
			}
			throw new InvalidDataException($"The file could not be read: {value} ({4} attempts).");
		}
		finally
		{
			string[] array = new string[3]
			{
				text3,
				text3 + ".tmp",
				text3 + ".error"
			};
			foreach (string path2 in array)
			{
				try
				{
					File.Delete(path2);
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
		}
	}

	private static Outcome RunChild(string exe, string input, string output, TimeSpan limit, CancellationToken cancel)
	{
		string text = "ncwe-anim-import-" + Environment.ProcessId;
		nint num = CreateDesktopW(text, 0, 0, 0u, 268435456u, 0);
		if (num == 0)
		{
			throw new Win32Exception(Marshal.GetLastWin32Error(), "A desktop for the file reader could not be made.");
		}
		try
		{
			StartupInfo startup = new StartupInfo
			{
				cb = Marshal.SizeOf<StartupInfo>(),
				lpDesktop = text
			};
			string commandLine = $"{Quote(exe)} --anim-import-worker {Quote(input)} {Quote(output)}";
			if (!CreateProcessW(null, commandLine, 0, 0, inherit: false, 134217728u, 0, AppContext.BaseDirectory, ref startup, out var info))
			{
				throw new Win32Exception(Marshal.GetLastWin32Error(), "The file reader could not be started.");
			}
			CloseHandle(info.hThread);
			try
			{
				using Process process = Process.GetProcessById(info.dwProcessId);
				Stopwatch stopwatch = Stopwatch.StartNew();
				int num2 = 0;
				while (!process.WaitForExit(100))
				{
					if (cancel.IsCancellationRequested)
					{
						Kill(process);
						cancel.ThrowIfCancellationRequested();
					}
					if (stopwatch.Elapsed > limit)
					{
						Kill(process);
						return Outcome.Timeout;
					}
					num2 += IgnoreAssertions(num, (uint)info.dwProcessId);
					if (num2 > 1000)
					{
						Kill(process);
						return Outcome.Crashed;
					}
				}
				if (num2 > 0)
				{
					App.TraceLine($"Animation import of {input}: {num2} reader assertions ignored.");
				}
				GetExitCodeProcess(info.hProcess, out var code);
				uint num3 = code;
				Outcome result;
				if (num3 != 0)
				{
					if (num3 != 2)
					{
						goto IL_01f0;
					}
					result = Outcome.Unreadable;
				}
				else
				{
					if (!File.Exists(output))
					{
						goto IL_01f0;
					}
					result = Outcome.Read;
				}
				goto IL_01f3;
				IL_01f0:
				result = Outcome.Crashed;
				goto IL_01f3;
				IL_01f3:
				return result;
			}
			finally
			{
				CloseHandle(info.hProcess);
			}
		}
		finally
		{
			CloseDesktop(num);
		}
	}

	private static void Kill(Process process)
	{
		try
		{
			process.Kill();
			process.WaitForExit(5000);
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception) ? true : false)
		{
		}
	}

	private static int IgnoreAssertions(nint desktop, uint pid)
	{
		List<nint> boxes = new List<nint>();
		EnumDesktopWindows(desktop, (nint hwnd, nint _) =>
		{
			GetWindowThreadProcessId(hwnd, out var pid2);
			if (pid2 == pid && IsWindowVisible(hwnd))
			{
				boxes.Add(hwnd);
			}
			return true;
		}, 0);
		foreach (nint item in boxes)
		{
			PostMessageW(item, 273u, 5, 0);
		}
		return boxes.Count;
	}

	private static string Quote(string s)
	{
		return "\"" + s.Replace("\"", "\\\"") + "\"";
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint CreateDesktopW(string name, nint device, nint devmode, uint flags, uint access, nint attributes);

	[DllImport("user32.dll")]
	private static extern bool CloseDesktop(nint desktop);

	[DllImport("user32.dll")]
	private static extern bool EnumDesktopWindows(nint desktop, EnumWindowsProc callback, nint lParam);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateProcessW(string? application, string commandLine, nint processAttributes, nint threadAttributes, bool inherit, uint flags, nint environment, string directory, ref StartupInfo startup, out ProcessInformation info);

	[DllImport("kernel32.dll")]
	private static extern bool GetExitCodeProcess(nint process, out uint code);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint handle);
}
