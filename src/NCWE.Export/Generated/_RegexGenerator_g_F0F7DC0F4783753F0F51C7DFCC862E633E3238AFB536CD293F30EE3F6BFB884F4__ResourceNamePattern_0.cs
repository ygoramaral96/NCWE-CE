// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ResourceNamePattern_0 : Regex
{
	private sealed class RunnerFactory : RegexRunnerFactory
	{
		private sealed class Runner : RegexRunner
		{
			protected override void Scan(ReadOnlySpan<char> inputSpan)
			{
				if (TryFindNextPossibleStartingPosition(inputSpan) && !TryMatchAtCurrentPosition(inputSpan))
				{
					runtextpos = inputSpan.Length;
				}
			}

			private bool TryFindNextPossibleStartingPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				if ((uint)num < (uint)inputSpan.Length && num == 0)
				{
					return true;
				}
				runtextpos = inputSpan.Length;
				return false;
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				int start = num;
				ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
				if (num != 0)
				{
					return false;
				}
				char c;
				if (readOnlySpan.IsEmpty || (((uint)((c = readOnlySpan[0]) - 48) > 9u) & ((uint)(c - 97) > 25u)))
				{
					return false;
				}
				num++;
				readOnlySpan = inputSpan.Slice(num);
				int i;
				for (i = 0; i < 63 && (uint)i < (uint)readOnlySpan.Length; i++)
				{
					if ((c = readOnlySpan[i]) >= '{')
					{
						break;
					}
					if (("\0\0\u2000Ͽ\0耀\ufffe߿"[(int)c >> 4] & (1 << (c & 0xF))) == 0)
					{
						break;
					}
				}
				readOnlySpan = readOnlySpan.Slice(i);
				num += i;
				if (num < inputSpan.Length - 1 || ((uint)num < (uint)inputSpan.Length && inputSpan[num] != '\n'))
				{
					return false;
				}
				runtextpos = num;
				Capture(0, start, num);
				return true;
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ResourceNamePattern_0 Instance = new _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ResourceNamePattern_0();

	private _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__ResourceNamePattern_0()
	{
		pattern = "^[a-z0-9][a-z0-9_-]{0,63}$";
		roptions = RegexOptions.CultureInvariant;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
