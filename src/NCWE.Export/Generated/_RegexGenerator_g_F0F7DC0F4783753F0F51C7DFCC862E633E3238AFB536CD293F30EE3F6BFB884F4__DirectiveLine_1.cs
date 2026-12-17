// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Collections;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__DirectiveLine_1 : Regex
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
				if (num <= inputSpan.Length - 5 && num == 0)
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
				int num7 = 0;
				int num8 = 0;
				int num9 = 0;
				int num10 = 0;
				ReadOnlySpan<char> span = inputSpan.Slice(num);
				if (num != 0)
				{
					UncaptureUntil(0);
					return false;
				}
				num5 = num;
				int i;
				for (i = 0; (uint)i < (uint)span.Length && char.IsWhiteSpace(span[i]); i++)
				{
				}
				span = span.Slice(i);
				num += i;
				Capture(1, num5, num);
				num6 = num;
				num4 = num;
				num3 = Crawlpos();
				if (!span.StartsWith("resource"))
				{
					goto IL_00b1;
				}
				num2 = 0;
				num += 8;
				span = inputSpan.Slice(num);
				goto IL_029e;
				IL_01a4:
				num = num4;
				span = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!span.StartsWith("client_script"))
				{
					goto IL_01e1;
				}
				num2 = 5;
				num += 13;
				span = inputSpan.Slice(num);
				goto IL_029e;
				IL_0167:
				num = num4;
				span = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!span.StartsWith("server_script"))
				{
					goto IL_01a4;
				}
				num2 = 4;
				num += 13;
				span = inputSpan.Slice(num);
				goto IL_029e;
				IL_00b1:
				num = num4;
				span = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!span.StartsWith("version"))
				{
					goto IL_00ed;
				}
				num2 = 1;
				num += 7;
				span = inputSpan.Slice(num);
				goto IL_029e;
				IL_00ed:
				num = num4;
				span = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!span.StartsWith("preload_mod"))
				{
					goto IL_012a;
				}
				num2 = 2;
				num += 11;
				span = inputSpan.Slice(num);
				goto IL_029e;
				IL_021e:
				num = num4;
				span = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!span.StartsWith("files"))
				{
					UncaptureUntil(0);
					return false;
				}
				num2 = 7;
				num += 5;
				span = inputSpan.Slice(num);
				goto IL_029e;
				IL_012a:
				num = num4;
				span = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!span.StartsWith("dependency"))
				{
					goto IL_0167;
				}
				num2 = 3;
				num += 10;
				span = inputSpan.Slice(num);
				goto IL_029e;
				IL_029e:
				while (true)
				{
					Capture(2, num6, num);
					if (_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.IsPostWordCharBoundary(inputSpan, num))
					{
						num7 = num;
						num9 = num;
						int num11 = span.IndexOf('\n');
						if (num11 < 0)
						{
							num11 = span.Length;
						}
						span = span.Slice(num11);
						num += num11;
						num10 = num;
						while (true)
						{
							num8 = Crawlpos();
							Capture(3, num7, num);
							if (num < inputSpan.Length - 1 || ((uint)num < (uint)inputSpan.Length && inputSpan[num] != '\n'))
							{
								UncaptureUntil(num8);
								if (_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_hasTimeout)
								{
									CheckTimeout();
								}
								if (num9 >= num10)
								{
									break;
								}
								num = --num10;
								span = inputSpan.Slice(num);
								continue;
							}
							runtextpos = num;
							Capture(0, start, num);
							return true;
						}
					}
					if (_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					switch (num2)
					{
					case 0:
						break;
					case 1:
						goto IL_00ed;
					case 2:
						goto IL_012a;
					case 3:
						goto IL_0167;
					case 4:
						goto IL_01a4;
					case 5:
						goto IL_01e1;
					case 6:
						goto IL_021e;
					case 7:
						UncaptureUntil(0);
						return false;
					default:
						continue;
					}
					break;
				}
				goto IL_00b1;
				IL_01e1:
				num = num4;
				span = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (!span.StartsWith("shared_script"))
				{
					goto IL_021e;
				}
				num2 = 6;
				num += 13;
				span = inputSpan.Slice(num);
				goto IL_029e;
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

	internal static readonly _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__DirectiveLine_1 Instance = new _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__DirectiveLine_1();

	private _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__DirectiveLine_1()
	{
		pattern = "^(?<indent>\\s*)(?<key>resource|version|preload_mod|dependency|server_script|client_script|shared_script|files)\\b(?<rest>.*)$";
		roptions = RegexOptions.CultureInvariant;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		CapNames = new Hashtable
		{
			{ "0", 0 },
			{ "indent", 1 },
			{ "key", 2 },
			{ "rest", 3 }
		};
		capslist = new string[4] { "0", "indent", "key", "rest" };
		capsize = 4;
	}
}
