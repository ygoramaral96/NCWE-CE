// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NCWE.Core.MeshEditing;

internal sealed class CompactUvs : JsonConverter<ImmutableArray<Vector2>>
{
	public override ImmutableArray<Vector2> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
	{
		if (reader.TokenType == JsonTokenType.Null)
		{
			return default;
		}
		if (reader.TokenType != JsonTokenType.StartArray)
		{
			throw new JsonException("A list of UVs was expected.");
		}
		ImmutableArray<Vector2>.Builder builder = ImmutableArray.CreateBuilder<Vector2>();
		float? num = null;
		while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
		{
			if (reader.TokenType == JsonTokenType.Number)
			{
				float single = reader.GetSingle();
				if (num.HasValue)
				{
					float valueOrDefault = num.GetValueOrDefault();
					builder.Add(new Vector2(valueOrDefault, single));
					num = null;
				}
				else
				{
					num = single;
				}
				continue;
			}
			if (reader.TokenType != JsonTokenType.StartObject)
			{
				throw new JsonException("A UV was expected.");
			}
			float x = 0f;
			float y = 0f;
			while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
			{
				string a = reader.GetString();
				reader.Read();
				if (string.Equals(a, "X", StringComparison.OrdinalIgnoreCase))
				{
					x = reader.GetSingle();
				}
				else if (string.Equals(a, "Y", StringComparison.OrdinalIgnoreCase))
				{
					y = reader.GetSingle();
				}
				else
				{
					reader.Skip();
				}
			}
			builder.Add(new Vector2(x, y));
		}
		if (num.HasValue)
		{
			throw new JsonException("UVs come in u, v pairs.");
		}
		return builder.ToImmutable();
	}

	public override void Write(Utf8JsonWriter writer, ImmutableArray<Vector2> value, JsonSerializerOptions options)
	{
		if (value.IsDefault)
		{
			writer.WriteNullValue();
			return;
		}
		StringBuilder stringBuilder = new StringBuilder(value.Length * 20 + 2).Append('[');
		for (int i = 0; i < value.Length; i++)
		{
			if (i > 0)
			{
				stringBuilder.Append(',');
			}
			stringBuilder.Append(value[i].X.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(value[i].Y.ToString("R", CultureInfo.InvariantCulture));
		}
		writer.WriteRawValue(stringBuilder.Append(']').ToString(), skipInputValidation: true);
	}
}
