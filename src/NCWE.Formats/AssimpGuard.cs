// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NCWE.Formats;

public static class AssimpGuard
{
	private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

	private static readonly HashSet<uint> Readers = new HashSet<uint>();

	private static Thread? _watcher;

	private static int _ignored;

	public static int Ignored => Volatile.Read(in _ignored);

	public static T Run<T>(Func<T> read)
	{
		if (!OperatingSystem.IsWindows())
		{
			return read();
		}
		uint currentThreadId = GetCurrentThreadId();
		lock (Readers)
		{
			Readers.Add(currentThreadId);
			if (_watcher == null)
			{
				_watcher = new Thread(Watch)
				{
					IsBackground = true,
					Name = "Assimp assertion guard"
				};
				_watcher.Start();
			}
			Monitor.PulseAll(Readers);
		}
		try
		{
			return read();
		}
		finally
		{
			lock (Readers)
			{
				Readers.Remove(currentThreadId);
			}
		}
	}

	private static void Watch()
	{
		while (true)
		{
			uint[] array;
			lock (Readers)
			{
				while (Readers.Count == 0)
				{
					Monitor.Wait(Readers);
				}
				array = Readers.ToArray();
			}
			uint[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				EnumThreadWindows(array2[i], (nint hwnd, nint _) =>
				{
					StringBuilder stringBuilder = new StringBuilder(128);
					GetWindowTextW(hwnd, stringBuilder, stringBuilder.Capacity);
					if (stringBuilder.ToString().StartsWith("Microsoft Visual C++ Runtime Library", StringComparison.Ordinal))
					{
						PostMessageW(hwnd, 273u, 5, 0);
						Interlocked.Increment(ref _ignored);
					}
					return true;
				}, 0);
			}
			Thread.Sleep(15);
		}
	}

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("user32.dll")]
	private static extern bool EnumThreadWindows(uint thread, EnumWindowsProc callback, nint lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowTextW(nint hwnd, StringBuilder text, int count);

	[DllImport("user32.dll")]
	private static extern bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);
}
