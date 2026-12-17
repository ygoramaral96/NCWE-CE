// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NCWE.Core.MeshEditing;

internal sealed class CompactInts : JsonConverter<ImmutableArray<int>>
{
	public override ImmutableArray<int> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
	{
		if (reader.TokenType == JsonTokenType.Null)
		{
			return default;
		}
		if (reader.TokenType != JsonTokenType.StartArray)
		{
			throw new JsonException("A list of numbers was expected.");
		}
		ImmutableArray<int>.Builder builder = ImmutableArray.CreateBuilder<int>();
		while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
		{
			builder.Add(reader.GetInt32());
		}
		return builder.ToImmutable();
	}

	public override void Write(Utf8JsonWriter writer, ImmutableArray<int> value, JsonSerializerOptions options)
	{
		if (value.IsDefault)
		{
			writer.WriteNullValue();
			return;
		}
		StringBuilder stringBuilder = new StringBuilder(value.Length * 6 + 2).Append('[');
		for (int i = 0; i < value.Length; i++)
		{
			if (i > 0)
			{
				stringBuilder.Append(',');
			}
			stringBuilder.Append(value[i].ToString(CultureInfo.InvariantCulture));
		}
		writer.WriteRawValue(stringBuilder.Append(']').ToString(), skipInputValidation: true);
	}
}
