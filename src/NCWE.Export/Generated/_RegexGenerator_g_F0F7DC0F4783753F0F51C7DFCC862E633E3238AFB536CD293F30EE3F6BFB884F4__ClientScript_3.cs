// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ClientScript_3 : Regex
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
				if (num <= inputSpan.Length - 13)
				{
					if (num <= 0 || inputSpan[num - 1] == '\n')
					{
						goto IL_005a;
					}
					int num2 = inputSpan.Slice(num).IndexOf('\n');
					if ((uint)num2 <= inputSpan.Length - num - 1)
					{
						num += num2 + 1;
						if (num <= inputSpan.Length - 13)
						{
							goto IL_005a;
						}
					}
				}
				goto IL_0077;
				IL_005a:
				int num3 = inputSpan.Slice(num).IndexOfNonAsciiOrAny_193327B9D118DEC7C7B0DE417E3A4DF4F045AF9AE92C22590E18C19B1198FFD8();
				if (num3 >= 0)
				{
					runtextpos = num + num3;
					return true;
				}
				goto IL_0077;
				IL_0077:
				runtextpos = inputSpan.Length;
				return false;
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				int start = num;
				ReadOnlySpan<char> span = inputSpan.Slice(num);
				if (num > 0 && inputSpan[num - 1] != '\n')
				{
					return false;
				}
				int i;
				for (i = 0; (uint)i < (uint)span.Length && char.IsWhiteSpace(span[i]); i++)
				{
				}
				span = span.Slice(i);
				num += i;
				if (!span.StartsWith("client_script"))
				{
					return false;
				}
				if (!_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.IsPostWordCharBoundary(inputSpan, num + 13))
				{
					return false;
				}
				Capture(0, start, runtextpos = num + 13);
				return true;
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ClientScript_3 Instance = new _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ClientScript_3();

	private _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ClientScript_3()
	{
		pattern = "(?m)^\\s*client_script\\b";
		roptions = RegexOptions.CultureInvariant;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
