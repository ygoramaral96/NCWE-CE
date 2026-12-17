// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__HelperChannel_0 : Regex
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
				if (num <= inputSpan.Length - 20 && num == 0)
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
				int num6 = 0;
				ReadOnlySpan<char> span = inputSpan.Slice(num);
				if (num != 0)
				{
					UncaptureUntil(0);
					return false;
				}
				num2 = num;
				num5 = num;
				int num7 = span.IndexOf('\n');
				if (num7 < 0)
				{
					num7 = span.Length;
				}
				span = span.Slice(num7);
				num += num7;
				num6 = num;
				while (true)
				{
					num4 = Crawlpos();
					Capture(1, num2, num);
					if (span.StartsWith("_$AssimpFbx$_"))
					{
						num += 13;
						span = inputSpan.Slice(num);
						num3 = num;
						if (!span.IsEmpty)
						{
							switch (span[0])
							{
							case 'T':
								if (!span.Slice(1).StartsWith("ranslation"))
								{
									break;
								}
								num += 11;
								span = inputSpan.Slice(num);
								goto IL_01b6;
							case 'R':
								if (!span.Slice(1).StartsWith("otation"))
								{
									break;
								}
								num += 8;
								span = inputSpan.Slice(num);
								goto IL_01b6;
							case 'S':
								{
									if (!span.Slice(1).StartsWith("caling"))
									{
										break;
									}
									num += 7;
									span = inputSpan.Slice(num);
									goto IL_01b6;
								}
								IL_01b6:
								Capture(2, num3, num);
								if (num >= inputSpan.Length - 1 && ((uint)num >= (uint)inputSpan.Length || inputSpan[num] == '\n'))
								{
									runtextpos = num;
									Capture(0, start, num);
									return true;
								}
								break;
							}
						}
					}
					UncaptureUntil(num4);
					if (_003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (num5 >= num6 || (num6 = inputSpan.Slice(num5, Math.Min(inputSpan.Length, num6 + 12) - num5).LastIndexOf("_$AssimpFbx$_")) < 0)
					{
						break;
					}
					num6 += num5;
					num = num6;
					span = inputSpan.Slice(num);
				}
				UncaptureUntil(0);
				return false;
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

	internal static readonly _003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__HelperChannel_0 Instance = new _003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__HelperChannel_0();

	private _003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__HelperChannel_0()
	{
		pattern = "^(.*)_\\$AssimpFbx\\$_(Translation|Rotation|Scaling)$";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 3;
	}
}
