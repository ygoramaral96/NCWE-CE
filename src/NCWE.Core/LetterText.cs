// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;

namespace NCWE.Core;

public static class LetterText
{
	public static ImmutableArray<AuthoredPlacement> Layout(LetterTextOptions options, IReadOnlyDictionary<char, LetterGlyph> glyphs, PlacementTransform origin)
	{
		options = options.Validated();
		origin = origin.Validated();
		if (!glyphs.TryGetValue('A', out LetterGlyph value) || value.Bounds.Size.Y <= 1E-06f)
		{
			throw new InvalidDataException("The Konpeki alphabet is not available in the game archives.");
		}
		float num = options.Height / value.Bounds.Size.Y;
		ImmutableArray<AuthoredPlacement>.Builder builder = ImmutableArray.CreateBuilder<AuthoredPlacement>();
		int num2 = 0;
		string[] array = options.Text.Split('\n');
		foreach (string text in array)
		{
			List<(char, LetterGlyph, Vector3)> list = new List<(char, LetterGlyph, Vector3)>();
			float num4 = 0f;
			string text2 = text;
			foreach (char c in text2)
			{
				if (char.IsWhiteSpace(c))
				{
					num4 += options.Height * ((c == '\t') ? 2f : 0.5f);
					continue;
				}
				if (!glyphs.TryGetValue(c, out LetterGlyph value2))
				{
					throw new InvalidDataException("Missing game letter: " + c);
				}
				Bounds3 bounds = value2.Bounds;
				if (!float.IsFinite(bounds.Size.X) || bounds.Size.X <= 0f || !float.IsFinite(bounds.Min.X))
				{
					throw new InvalidDataException("Invalid letter bounds: " + c);
				}
				float num5 = ((c == '-') ? (options.Height * 0.45f) : 0f);
				list.Add((c, value2, new Vector3(num4 + bounds.Max.X * num, (0f - bounds.Center.Z) * num, (float)(-num2) * options.Height * options.LineSpacing + num5)));
				num4 += bounds.Size.X * num + options.Spacing * options.Height;
			}
			float num6 = num4;
			float num7;
			if (list.Count > 0 && text.Length > 0)
			{
				if (!char.IsWhiteSpace(text[text.Length - 1]))
				{
					num7 = options.Spacing * options.Height;
					goto IL_0243;
				}
			}
			num7 = 0f;
			goto IL_0243;
			IL_0243:
			float num8 = MathF.Max(0f, num6 - num7);
			float x = options.Alignment switch
			{
				LetterTextAlignment.Center => (0f - num8) / 2f, 
				LetterTextAlignment.Right => 0f - num8, 
				_ => 0f, 
			};
			foreach (var item3 in list)
			{
				char item = item3.Item1;
				LetterGlyph item2 = item3.Item2;
				Vector3 vector = item3.Item3 + new Vector3(x, 0f, 0f);
				builder.Add(new AuthoredPlacement(Transform: new PlacementTransform(origin.Position + Vector3.Transform(vector * origin.Scale, origin.Rotation), Quaternion.Normalize(origin.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)Math.PI)), origin.Scale * num), Id: EditorDocument.NewObjectId(), Name: item.ToString(), Mesh: item2.Mesh with
				{
					Appearance = options.Appearance
				}));
			}
			num2++;
		}
		return builder.ToImmutable();
	}
}
