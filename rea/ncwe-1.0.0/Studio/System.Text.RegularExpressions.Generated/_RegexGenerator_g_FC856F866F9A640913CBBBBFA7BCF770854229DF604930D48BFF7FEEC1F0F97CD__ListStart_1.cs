using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__ListStart_1 : Regex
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
				if (num <= inputSpan.Length - 2 && num == 0)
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
				int num2 = 0;
				int num3 = 0;
				int num4 = 0;
				int num5 = 0;
				ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
				if (num != 0)
				{
					UncaptureUntil(0);
					return false;
				}
				int i;
				for (i = 0; (uint)i < (uint)readOnlySpan.Length && char.IsWhiteSpace(readOnlySpan[i]); i++)
				{
				}
				readOnlySpan = readOnlySpan.Slice(i);
				num += i;
				num5 = num;
				num4 = num;
				num3 = Crawlpos();
				int j;
				for (j = 0; (uint)j < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[j]); j++)
				{
				}
				char c;
				if (j != 0)
				{
					readOnlySpan = readOnlySpan.Slice(j);
					num += j;
					if (!readOnlySpan.IsEmpty && !(((c = readOnlySpan[0]) != ')') & (c != '.')))
					{
						num2 = 0;
						num++;
						readOnlySpan = inputSpan.Slice(num);
						goto IL_0265;
					}
				}
				goto IL_00e5;
				IL_0265:
				while (true)
				{
					Capture(1, num5, num);
					if (readOnlySpan.IsEmpty || !char.IsWhiteSpace(readOnlySpan[0]))
					{
						if (_003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities.s_hasTimeout)
						{
							CheckTimeout();
						}
						switch (num2)
						{
						case 0:
							break;
						case 1:
							goto IL_0146;
						case 2:
							goto IL_01d5;
						case 3:
							UncaptureUntil(0);
							return false;
						default:
							continue;
						}
						break;
					}
					Capture(0, start, runtextpos = num + 1);
					return true;
				}
				goto IL_00e5;
				IL_01d5:
				num = num4;
				readOnlySpan = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (readOnlySpan.IsEmpty || (((c = readOnlySpan[0]) != '*') & (c != '-') & (c != '•')))
				{
					UncaptureUntil(0);
					return false;
				}
				num2 = 3;
				num++;
				readOnlySpan = inputSpan.Slice(num);
				goto IL_0265;
				IL_0146:
				num = num4;
				readOnlySpan = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!readOnlySpan.IsEmpty && readOnlySpan[0] == '(')
				{
					int num6 = readOnlySpan.Slice(1).IndexOfAnyExcept(_003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities.s_asciiLettersLowerAndDigits);
					if (num6 < 0)
					{
						num6 = readOnlySpan.Length - 1;
					}
					if (num6 != 0)
					{
						readOnlySpan = readOnlySpan.Slice(num6);
						num += num6;
						if ((uint)readOnlySpan.Length >= 2u && readOnlySpan[1] == ')')
						{
							num2 = 2;
							num += 2;
							readOnlySpan = inputSpan.Slice(num);
							goto IL_0265;
						}
					}
				}
				goto IL_01d5;
				IL_00e5:
				num = num4;
				readOnlySpan = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if ((uint)readOnlySpan.Length < 2u || !char.IsAsciiLetterLower(readOnlySpan[0]) || (((c = readOnlySpan[1]) != ')') & (c != '.')))
				{
					goto IL_0146;
				}
				num2 = 1;
				num += 2;
				readOnlySpan = inputSpan.Slice(num);
				goto IL_0265;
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

	internal static readonly _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__ListStart_1 Instance = new _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__ListStart_1();

	private _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__ListStart_1()
	{
		pattern = "^\\s*(\\d+[.)]|[a-z][.)]|\\([a-z0-9]+\\)|[-*•])\\s";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 2;
	}
}
