// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace NCWE.Core;

public static class UiParallel
{
	private sealed class LoopState(int count, Action<int> body)
	{
		private int _next = -1;

		public int InFlight;

		public Exception? Error;

		public void Run()
		{
			while (true)
			{
				Interlocked.Increment(ref InFlight);
				int num = Interlocked.Increment(ref _next);
				if (num >= count)
				{
					break;
				}
				try
				{
					body(num);
				}
				catch (Exception value)
				{
					Interlocked.CompareExchange(ref Error, value, null);
					Volatile.Write(ref _next, count);
				}
				finally
				{
					Interlocked.Decrement(ref InFlight);
				}
			}
			Interlocked.Decrement(ref InFlight);
		}
	}

	private sealed class Crew
	{
		private readonly SemaphoreSlim _signal = new SemaphoreSlim(0);

		private readonly int _size;

		private volatile LoopState? _current;

		public Crew(int size)
		{
			_size = size;
			for (int i = 0; i < size; i++)
			{
				Thread thread = new Thread(Work);
				thread.IsBackground = true;
				thread.Name = $"NCWE frame helper {i + 1}";
				thread.Priority = ThreadPriority.AboveNormal;
				thread.Start();
			}
		}

		public void Offer(LoopState state, int helpers)
		{
			_current = state;
			int num = Math.Min(helpers, _size);
			if (num > 0)
			{
				_signal.Release(num);
			}
		}

		public void Withdraw()
		{
			_current = null;
		}

		private void Work()
		{
			while (true)
			{
				_signal.Wait();
				_current?.Run();
			}
		}
	}

	private static readonly bool OwnHelpers = PerfSwitches.On("frame-crew");

	private static readonly Lazy<Crew> Helpers = new Lazy<Crew>(() => new Crew(Math.Clamp(Environment.ProcessorCount / 2 - 1, 1, 11)));

	private static int _busy;

	public static void For(int count, Action<int> body, int maximumDegree = 0)
	{
		if (count <= 0)
		{
			return;
		}
		if (count == 1)
		{
			body(0);
			return;
		}
		int val = ((maximumDegree > 0) ? maximumDegree : Environment.ProcessorCount);
		int num = Math.Min(count, val) - 1;
		LoopState loopState = new LoopState(count, body);
		if (OwnHelpers && Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
		{
			try
			{
				Helpers.Value.Offer(loopState, num);
				loopState.Run();
				SpinWait spinWait = default;
				while (Volatile.Read(in loopState.InFlight) > 0)
				{
					spinWait.SpinOnce(-1);
				}
			}
			finally
			{
				Helpers.Value.Withdraw();
				Volatile.Write(ref _busy, 0);
			}
			Exception error = loopState.Error;
			if (error != null)
			{
				ExceptionDispatchInfo.Throw(error);
			}
			return;
		}
		for (int i = 0; i < num; i++)
		{
			ThreadPool.UnsafeQueueUserWorkItem((LoopState s) =>
			{
				s.Run();
			}, loopState, preferLocal: false);
		}
		loopState.Run();
		SpinWait spinWait2 = default;
		while (Volatile.Read(in loopState.InFlight) > 0)
		{
			spinWait2.SpinOnce(-1);
		}
		Exception error2 = loopState.Error;
		if (error2 != null)
		{
			ExceptionDispatchInfo.Throw(error2);
		}
	}
}
