using System.Buffers;
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
internal static class _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__Utilities
{
	internal static readonly TimeSpan s_defaultTimeout = ((AppContext.GetData("REGEX_DEFAULT_MATCH_TIMEOUT") is TimeSpan timeSpan) ? timeSpan : Regex.InfiniteMatchTimeout);

	internal static readonly bool s_hasTimeout = s_defaultTimeout != Regex.InfiniteMatchTimeout;

	internal static readonly SearchValues<char> s_asciiExceptDigits = SearchValues.Create("\0\u0001\u0002\u0003\u0004\u0005\u0006\a\b\t\n\v\f\r\u000e\u000f\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001a\u001b\u001c\u001d\u001e\u001f !\"#$%&'()*+,-./:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~\u007f");

	internal static readonly SearchValues<char> s_asciiLettersLowerAndDigits = SearchValues.Create("0123456789abcdefghijklmnopqrstuvwxyz");

	internal static readonly SearchValues<char> s_ascii_120FF03FEFFFF87FEFFFF07 = SearchValues.Create(" -0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz");

	internal static readonly SearchValues<string> s_indexOfString_69DB39B0CE4A961049A50862A99604718877D64E4FFFE66A7F63C7A0F6E1D60C = SearchValues.Create(new ReadOnlySpan<string>("Event["), StringComparison.Ordinal);

	internal static readonly SearchValues<string> s_indexOfString_E220C70484CEB0DB8C72ACF7A81710497FC8A33437F8C607B70EFCC429FCA6BD = SearchValues.Create(new ReadOnlySpan<string>("\"path\""), StringComparison.Ordinal);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static int IndexOfAnyDigit(this ReadOnlySpan<char> span)
	{
		int num = span.IndexOfAnyExcept(s_asciiExceptDigits);
		if ((uint)num < (uint)span.Length)
		{
			if (char.IsAscii(span[num]))
			{
				return num;
			}
			do
			{
				if (char.IsDigit(span[num]))
				{
					return num;
				}
				num++;
			}
			while ((uint)num < (uint)span.Length);
		}
		return -1;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static int IndexOfNonAsciiOrAny_5C72EC08AC96B16041476B6874CCB9FF0EC2726A1FA864331D62CEF87B35FC72(this ReadOnlySpan<char> span)
	{
		int num = span.IndexOfAnyExcept(s_ascii_120FF03FEFFFF87FEFFFF07);
		if ((uint)num < (uint)span.Length)
		{
			if (char.IsAscii(span[num]))
			{
				return num;
			}
			do
			{
				char c;
				if (((c = span[num]) < '\u0080') ? (("\uffff\uffff\udffeﰀ\u0001砀\u0001\uf800"[(int)c >> 4] & (1 << (c & 0xF))) != 0) : RegexRunner.CharInClass(c, "\u0001\u0004\n !-.\0\u0002\u0004\u0005\u0003\u0001\u0006\t\u0013\0"))
				{
					return num;
				}
				num++;
			}
			while ((uint)num < (uint)span.Length);
		}
		return -1;
	}
}
