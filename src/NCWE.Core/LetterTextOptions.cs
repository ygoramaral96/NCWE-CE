// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;

namespace NCWE.Core;

public sealed record LetterTextOptions(string Text)
{
	public float Height { get; init; } = 1f;

	public float Spacing { get; init; } = 0.1f;

	public float LineSpacing { get; init; } = 1.4f;

	public LetterTextAlignment Alignment { get; init; }

	public string Appearance { get; init; } = "default";

	public LetterTextOptions Validated()
	{
		if (string.IsNullOrWhiteSpace(Text) || Text.Length > 512)
		{
			throw new InvalidDataException("Enter 1 to 512 characters for the 3D text.");
		}
		if (!float.IsFinite(Height) || Height < 0.01f || Height > 100f || !float.IsFinite(Spacing) || Spacing < 0f || Spacing > 5f || !float.IsFinite(LineSpacing) || LineSpacing < 1f || LineSpacing > 10f || !Enum.IsDefined(Alignment))
		{
			throw new InvalidDataException("Invalid text height, spacing or alignment.");
		}
		string text = Text.Replace("\r\n", "\n").Replace('\r', '\n').ToUpperInvariant();
		char[] array = text.Where((char c) => !char.IsWhiteSpace(c) && AssetPath(c) == null).Distinct().ToArray();
		if (array.Length != 0)
		{
			throw new InvalidDataException("Unsupported letters: " + string.Join(" ", array));
		}
		return this with
		{
			Text = text
		};
	}

	public static string? AssetPath(char c)
	{
		c = char.ToUpperInvariant(c);
		string text;
		switch (c)
		{
		case 'A':
		case 'B':
		case 'C':
		case 'D':
		case 'E':
		case 'F':
		case 'G':
		case 'H':
		case 'I':
		case 'J':
		case 'K':
		case 'L':
		case 'M':
		case 'N':
		case 'O':
		case 'P':
		case 'Q':
		case 'R':
		case 'S':
		case 'T':
		case 'U':
		case 'V':
		case 'W':
		case 'X':
		case 'Y':
		case 'Z':
			text = char.ToLowerInvariant(c).ToString();
			break;
		case '0':
		case '1':
		case '2':
		case '3':
		case '4':
		case '5':
		case '6':
		case '7':
		case '8':
		case '9':
			text = c + "a";
			break;
		case '-':
			text = "dash";
			break;
		case '_':
			text = "underscore";
			break;
		case '/':
			text = "slash";
			break;
		default:
			text = null;
			break;
		}
		string text2 = text;
		if (text2 != null)
		{
			return "base\\environment\\decoration\\advertising\\signage\\konpeki_plaza_facade_logo\\konpeki_letters_" + text2 + ".mesh";
		}
		return null;
	}
}
