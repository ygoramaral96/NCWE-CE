// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Collections;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Quoted_2 : Regex
{
	private sealed class RunnerFactory : RegexRunnerFactory
	{
		private sealed class Runner : RegexRunner
		{
			protected override void Scan(ReadOnlySpan<char> inputSpan)
			{
				while (TryFindNextPossibleStartingPosition(inputSpan) && !TryMatchAtCurrentPosition(inputSpan) && runtextpos != inputSpan.Length)
				{
					runtextpos++;
					if (_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
				}
			}

			private bool TryFindNextPossibleStartingPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				if ((uint)num < (uint)inputSpan.Length)
				{
					int num2 = inputSpan.Slice(num).IndexOfAny('"', '\'');
					if (num2 >= 0)
					{
						runtextpos = num + num2;
						return true;
					}
				}
				runtextpos = inputSpan.Length;
				return false;
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				int start = num;
				int num2 = 0;
				int num3 = 0;
				int num4 = 0;
				int num5 = 0;
				int num6 = 0;
				ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
				num2 = num;
				char c;
				if (readOnlySpan.IsEmpty || (((c = readOnlySpan[0]) != '"') & (c != '\'')))
				{
					UncaptureUntil(0);
					return false;
				}
				num++;
				readOnlySpan = inputSpan.Slice(num);
				Capture(1, num2, num);
				num3 = num;
				num5 = num;
				while (true)
				{
					num4 = Crawlpos();
					Capture(2, num3, num);
					if (IsMatched(1))
					{
						num6 = MatchLength(1);
						if (readOnlySpan.Length >= num6 && inputSpan.Slice(MatchIndex(1), num6).SequenceEqual(readOnlySpan.Slice(0, num6)))
						{
							break;
						}
					}
					UncaptureUntil(num4);
					if (_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					num = num5;
					readOnlySpan = inputSpan.Slice(num);
					if (readOnlySpan.IsEmpty || readOnlySpan[0] == '\n')
					{
						UncaptureUntil(0);
						return false;
					}
					num++;
					readOnlySpan = inputSpan.Slice(num);
					num5 = num;
				}
				num += num6;
				readOnlySpan = inputSpan.Slice(num);
				runtextpos = num;
				Capture(0, start, num);
				return true;
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				void UncaptureUntil(int capturePosition)
				{
					while (Crawlpos() > capturePosition)
					{
						Uncapture();
					}
				}
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Quoted_2 Instance = new _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Quoted_2();

	private _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Quoted_2()
	{
		pattern = "(['\"])(?<v>.*?)\\1";
		roptions = RegexOptions.CultureInvariant;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		CapNames = new Hashtable
		{
			{ "0", 0 },
			{ "1", 1 },
			{ "v", 2 }
		};
		capslist = new string[3] { "0", "1", "v" };
		capsize = 3;
	}
}
