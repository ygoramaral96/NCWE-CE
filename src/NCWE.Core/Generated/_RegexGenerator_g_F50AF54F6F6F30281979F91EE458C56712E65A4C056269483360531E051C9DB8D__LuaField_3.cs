// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaField_3 : Regex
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
					if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
				}
			}

			private bool TryFindNextPossibleStartingPosition(ReadOnlySpan<char> inputSpan)
			{
				int num = runtextpos;
				if (num <= inputSpan.Length - 3)
				{
					int num2 = inputSpan.Slice(num).IndexOfAny(_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_asciiLettersAndUnderscore);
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
				int capturePosition = 0;
				int capturePosition2 = 0;
				int capturePosition3 = 0;
				int capturePosition4 = 0;
				int num7 = 0;
				int num8 = 0;
				int num9 = 0;
				int num10 = 0;
				int num11 = 0;
				int num12 = 0;
				int num13 = 0;
				int num14 = 0;
				int num15 = 0;
				int pos = 0;
				int num16 = 0;
				ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
				num5 = num;
				ulong num17;
				if (readOnlySpan.IsEmpty || (long)((ulong)(-261993005120L << (int)(num17 = (uint)(readOnlySpan[0] - 65))) & (num17 - 64)) >= 0L)
				{
					UncaptureUntil(0);
					return false;
				}
				int i;
				for (i = 1; (uint)i < (uint)readOnlySpan.Length && _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.IsWordChar(readOnlySpan[i]); i++)
				{
				}
				readOnlySpan = readOnlySpan.Slice(i);
				num += i;
				Capture(1, num5, num);
				int j;
				for (j = 0; (uint)j < (uint)readOnlySpan.Length && char.IsWhiteSpace(readOnlySpan[j]); j++)
				{
				}
				readOnlySpan = readOnlySpan.Slice(j);
				num += j;
				if (readOnlySpan.IsEmpty || readOnlySpan[0] != '=')
				{
					UncaptureUntil(0);
					return false;
				}
				int k;
				for (k = 1; (uint)k < (uint)readOnlySpan.Length && char.IsWhiteSpace(readOnlySpan[k]); k++)
				{
				}
				readOnlySpan = readOnlySpan.Slice(k);
				num += k;
				num6 = num;
				if (!readOnlySpan.IsEmpty && readOnlySpan[0] == '-')
				{
					readOnlySpan = readOnlySpan.Slice(1);
					num++;
				}
				num4 = num;
				num3 = Crawlpos();
				num7 = num;
				int l;
				for (l = 0; (uint)l < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[l]); l++)
				{
				}
				if (l != 0)
				{
					readOnlySpan = readOnlySpan.Slice(l);
					num += l;
					num8 = num;
					num7++;
					goto IL_0208;
				}
				goto IL_02ef;
				IL_0383:
				UncaptureUntil(capturePosition4);
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if (num13 >= num14)
				{
					UncaptureUntil(0);
					return false;
				}
				num = --num14;
				readOnlySpan = inputSpan.Slice(num);
				goto IL_03b9;
				IL_02ef:
				num = num4;
				readOnlySpan = inputSpan.Slice(num);
				UncaptureUntil(num3);
				if (readOnlySpan.IsEmpty || readOnlySpan[0] != '.')
				{
					UncaptureUntil(0);
					return false;
				}
				num++;
				readOnlySpan = inputSpan.Slice(num);
				num13 = num;
				int m;
				for (m = 0; (uint)m < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[m]); m++)
				{
				}
				if (m == 0)
				{
					UncaptureUntil(0);
					return false;
				}
				readOnlySpan = readOnlySpan.Slice(m);
				num += m;
				num14 = num;
				num13++;
				goto IL_03b9;
				IL_0208:
				capturePosition = Crawlpos();
				num9 = num;
				if (!readOnlySpan.IsEmpty && readOnlySpan[0] == '.')
				{
					readOnlySpan = readOnlySpan.Slice(1);
					num++;
				}
				num10 = num;
				goto IL_0269;
				IL_0269:
				capturePosition2 = Crawlpos();
				num11 = num;
				int n;
				for (n = 0; (uint)n < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[n]); n++)
				{
				}
				readOnlySpan = readOnlySpan.Slice(n);
				num += n;
				num12 = num;
				goto IL_02e0;
				IL_03b9:
				capturePosition4 = Crawlpos();
				num2 = 1;
				goto IL_03dc;
				IL_02e0:
				capturePosition3 = Crawlpos();
				num2 = 0;
				goto IL_03dc;
				IL_03dc:
				while (true)
				{
					num16 = pos;
					num15 = 0;
					while (true)
					{
						_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.StackPush(ref runstack, ref pos, Crawlpos(), num);
						num15++;
						if (!readOnlySpan.IsEmpty && (readOnlySpan[0] | 0x20) == 101)
						{
							char c;
							if ((uint)readOnlySpan.Length > 1u && (((c = readOnlySpan[1]) == '+') | (c == '-')))
							{
								readOnlySpan = readOnlySpan.Slice(1);
								num++;
							}
							num++;
							readOnlySpan = inputSpan.Slice(num);
							int num18;
							for (num18 = 0; (uint)num18 < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[num18]); num18++)
							{
							}
							if (num18 != 0)
							{
								readOnlySpan = readOnlySpan.Slice(num18);
								num += num18;
								if (num15 == 0)
								{
									continue;
								}
								goto IL_04d7;
							}
						}
						if (--num15 < 0)
						{
							break;
						}
						num = runstack[--pos];
						UncaptureUntil(runstack[--pos]);
						readOnlySpan = inputSpan.Slice(num);
						goto IL_04d7;
						IL_04d7:
						pos = num16;
						Capture(2, num6, num);
						runtextpos = num;
						Capture(0, start, num);
						return true;
					}
					if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (num2 == 0)
					{
						break;
					}
					if (num2 != 1)
					{
						continue;
					}
					goto IL_0383;
				}
				UncaptureUntil(capturePosition3);
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if (num11 >= num12)
				{
					UncaptureUntil(capturePosition2);
					if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (num9 >= num10)
					{
						UncaptureUntil(capturePosition);
						if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
						{
							CheckTimeout();
						}
						if (num7 < num8)
						{
							num = --num8;
							readOnlySpan = inputSpan.Slice(num);
							goto IL_0208;
						}
						goto IL_02ef;
					}
					num = --num10;
					readOnlySpan = inputSpan.Slice(num);
					goto IL_0269;
				}
				num = --num12;
				readOnlySpan = inputSpan.Slice(num);
				goto IL_02e0;
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				void UncaptureUntil(int num19)
				{
					while (Crawlpos() > num19)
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

	internal static readonly _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaField_3 Instance = new _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaField_3();

	private _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaField_3()
	{
		pattern = "([A-Za-z_]\\w*)\\s*=\\s*(-?(?:\\d+\\.?\\d*|\\.\\d+)(?:[eE][-+]?\\d+)?)";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 3;
	}
}
