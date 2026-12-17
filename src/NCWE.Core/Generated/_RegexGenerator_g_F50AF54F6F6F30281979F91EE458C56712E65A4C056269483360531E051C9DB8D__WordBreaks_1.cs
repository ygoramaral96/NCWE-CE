// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__WordBreaks_1 : Regex
{
	private sealed class RunnerFactory : RegexRunnerFactory
	{
		private sealed class Runner : RegexRunner
		{
			protected override void Scan(ReadOnlySpan<char> inputSpan)
			{
				while (!TryMatchAtCurrentPosition(inputSpan) && runtextpos != inputSpan.Length)
				{
					runtextpos++;
					if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
				}
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				int start = num;
				ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
				int num2 = num;
				readOnlySpan = inputSpan.Slice(num);
				int num3 = num;
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if ((uint)(num - 1) < inputSpan.Length && char.IsAsciiLetterLower(inputSpan[num - 1]))
				{
					num--;
					num = num3;
					readOnlySpan = inputSpan.Slice(num);
					readOnlySpan = inputSpan.Slice(num);
					int num4 = num;
					if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (!readOnlySpan.IsEmpty && char.IsAsciiLetterUpper(readOnlySpan[0]))
					{
						num = num4;
						readOnlySpan = inputSpan.Slice(num);
						goto IL_01cd;
					}
				}
				num = num2;
				readOnlySpan = inputSpan.Slice(num);
				readOnlySpan = inputSpan.Slice(num);
				int num5 = num;
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if ((uint)(num - 1) < inputSpan.Length && char.IsAsciiLetter(inputSpan[num - 1]))
				{
					num--;
					num = num5;
					readOnlySpan = inputSpan.Slice(num);
					readOnlySpan = inputSpan.Slice(num);
					int num6 = num;
					if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (!readOnlySpan.IsEmpty && char.IsAsciiDigit(readOnlySpan[0]))
					{
						num = num6;
						readOnlySpan = inputSpan.Slice(num);
						goto IL_01cd;
					}
				}
				num = num2;
				readOnlySpan = inputSpan.Slice(num);
				readOnlySpan = inputSpan.Slice(num);
				int num7 = num;
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if ((uint)(num - 1) >= inputSpan.Length || !char.IsAsciiDigit(inputSpan[num - 1]))
				{
					return false;
				}
				num--;
				num = num7;
				readOnlySpan = inputSpan.Slice(num);
				readOnlySpan = inputSpan.Slice(num);
				int num8 = num;
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if (readOnlySpan.IsEmpty || !char.IsAsciiLetter(readOnlySpan[0]))
				{
					return false;
				}
				num = num8;
				readOnlySpan = inputSpan.Slice(num);
				goto IL_01cd;
				IL_01cd:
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

	internal static readonly _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__WordBreaks_1 Instance = new _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__WordBreaks_1();

	private _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__WordBreaks_1()
	{
		pattern = "(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z])(?=[0-9])|(?<=[0-9])(?=[A-Za-z])";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
