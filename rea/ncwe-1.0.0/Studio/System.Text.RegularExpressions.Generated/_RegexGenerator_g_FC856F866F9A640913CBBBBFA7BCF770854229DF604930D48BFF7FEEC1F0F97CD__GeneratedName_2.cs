using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__GeneratedName_2 : Regex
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
					if (_003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
				}
			}

			private bool TryFindNextPossibleStartingPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				if (num <= inputSpan.Length - 7)
				{
					ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
					int num2;
					for (num2 = 0; num2 < readOnlySpan.Length - 6; num2++)
					{
						int num3 = readOnlySpan.Slice(num2).IndexOfAnyDigit();
						if (num3 < 0)
						{
							break;
						}
						num2 += num3;
						if ((uint)(num2 + 2) >= (uint)readOnlySpan.Length)
						{
							break;
						}
						if (char.IsDigit(readOnlySpan[num2 + 1]) && char.IsDigit(readOnlySpan[num2 + 2]))
						{
							runtextpos = num + num2;
							return true;
						}
					}
				}
				runtextpos = inputSpan.Length;
				return false;
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				int start = num;
				ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
				int i;
				for (i = 0; (uint)i < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[i]); i++)
				{
				}
				if (i < 7)
				{
					return false;
				}
				readOnlySpan = readOnlySpan.Slice(i);
				Capture(0, start, runtextpos = num + i);
				return true;
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__GeneratedName_2 Instance = new _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__GeneratedName_2();

	private _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__GeneratedName_2()
	{
		pattern = "\\d{7,}";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
