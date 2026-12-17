// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Identifier_2 : Regex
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
				ulong num2;
				if (readOnlySpan.IsEmpty || (long)((ulong)(-261993005120L << (int)(num2 = (uint)(readOnlySpan[0] - 65))) & (num2 - 64)) >= 0L)
				{
					return false;
				}
				num++;
				readOnlySpan = inputSpan.Slice(num);
				int i;
				for (i = 0; i < 63 && (uint)i < (uint)readOnlySpan.Length; i++)
				{
					char c;
					if ((c = readOnlySpan[i]) >= '{')
					{
						break;
					}
					if (("\0\0\u2000Ͽ\ufffe蟿\ufffe߿"[(int)c >> 4] & (1 << (c & 0xF))) == 0)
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

	internal static readonly _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Identifier_2 Instance = new _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Identifier_2();

	private _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Identifier_2()
	{
		pattern = "^[A-Za-z_][A-Za-z0-9_-]{0,63}$";
		roptions = RegexOptions.CultureInvariant;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
