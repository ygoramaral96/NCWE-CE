// SPDX-License-Identifier: GPL-3.0-only
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaNumber_4 : Regex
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
				if ((uint)num < (uint)inputSpan.Length)
				{
					int num2 = inputSpan.Slice(num).IndexOfNonAsciiOrAny_827A6FFEB792B88B7D0333A27915E34D7CF5233262CB29EF9249DC54FCFBFAD6();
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
				int num7 = 0;
				int num8 = 0;
				int num9 = 0;
				int num10 = 0;
				int num11 = 0;
				int num12 = 0;
				int pos = 0;
				int num13 = 0;
				ReadOnlySpan<char> readOnlySpan = inputSpan.Slice(num);
				if (!readOnlySpan.IsEmpty && readOnlySpan[0] == '-')
				{
					readOnlySpan = readOnlySpan.Slice(1);
					num++;
				}
				num3 = num;
				num4 = num;
				int i;
				for (i = 0; (uint)i < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[i]); i++)
				{
				}
				if (i != 0)
				{
					readOnlySpan = readOnlySpan.Slice(i);
					num += i;
					num5 = num;
					num4++;
					goto IL_00d4;
				}
				goto IL_0190;
				IL_00d4:
				num6 = num;
				if (!readOnlySpan.IsEmpty && readOnlySpan[0] == '.')
				{
					readOnlySpan = readOnlySpan.Slice(1);
					num++;
				}
				num7 = num;
				goto IL_0125;
				IL_0235:
				num2 = 1;
				goto IL_0250;
				IL_0125:
				num8 = num;
				int j;
				for (j = 0; (uint)j < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[j]); j++)
				{
				}
				readOnlySpan = readOnlySpan.Slice(j);
				num += j;
				num9 = num;
				goto IL_0189;
				IL_0189:
				num2 = 0;
				goto IL_0250;
				IL_0190:
				num = num3;
				readOnlySpan = inputSpan.Slice(num);
				if (readOnlySpan.IsEmpty || readOnlySpan[0] != '.')
				{
					return false;
				}
				num++;
				readOnlySpan = inputSpan.Slice(num);
				num10 = num;
				int k;
				for (k = 0; (uint)k < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[k]); k++)
				{
				}
				if (k == 0)
				{
					return false;
				}
				readOnlySpan = readOnlySpan.Slice(k);
				num += k;
				num11 = num;
				num10++;
				goto IL_0235;
				IL_0250:
				while (true)
				{
					num13 = pos;
					num12 = 0;
					while (true)
					{
						_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.StackPush(ref runstack, ref pos, num);
						num12++;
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
							int l;
							for (l = 0; (uint)l < (uint)readOnlySpan.Length && char.IsDigit(readOnlySpan[l]); l++)
							{
							}
							if (l != 0)
							{
								readOnlySpan = readOnlySpan.Slice(l);
								num += l;
								if (num12 == 0)
								{
									continue;
								}
								goto IL_0331;
							}
						}
						if (--num12 < 0)
						{
							break;
						}
						num = runstack[--pos];
						readOnlySpan = inputSpan.Slice(num);
						goto IL_0331;
						IL_0331:
						pos = num13;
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
					goto IL_020e;
				}
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if (num8 >= num9)
				{
					if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (num6 >= num7)
					{
						if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
						{
							CheckTimeout();
						}
						if (num4 < num5)
						{
							num = --num5;
							readOnlySpan = inputSpan.Slice(num);
							goto IL_00d4;
						}
						goto IL_0190;
					}
					num = --num7;
					readOnlySpan = inputSpan.Slice(num);
					goto IL_0125;
				}
				num = --num9;
				readOnlySpan = inputSpan.Slice(num);
				goto IL_0189;
				IL_020e:
				if (_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if (num10 >= num11)
				{
					return false;
				}
				num = --num11;
				readOnlySpan = inputSpan.Slice(num);
				goto IL_0235;
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaNumber_4 Instance = new _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaNumber_4();

	private _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaNumber_4()
	{
		pattern = "-?(?:\\d+\\.?\\d*|\\.\\d+)(?:[eE][-+]?\\d+)?";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
