using System;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;

namespace NCWE.Studio;

internal static class UiDispatch
{
	public static bool Post(this DispatcherQueue queue, Action action, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
	{
		return queue.TryEnqueue(() =>
		{
			Guarded(action, file, line);
		});
	}

	public static bool Post(this DispatcherQueue queue, DispatcherQueuePriority priority, Action action, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
	{
		return queue.TryEnqueue(priority, () =>
		{
			Guarded(action, file, line);
		});
	}

	public static void OnTick(this DispatcherQueueTimer timer, Action action, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
	{
		timer.Tick += (DispatcherQueueTimer _, object _) =>
		{
			Guarded(action, file, line);
		};
	}

	private static void Guarded(Action action, string file, int line)
	{
		try
		{
			action();
		}
		catch (Exception innerException)
		{
			App.WriteCrash(new InvalidOperationException($"UI callback {Path.GetFileName(file)}:{line} failed; the Studio kept running.", innerException));
		}
	}
}
