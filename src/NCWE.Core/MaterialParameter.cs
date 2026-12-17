// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record MaterialParameter(string Name, MaterialParameterType Type)
{
	public ImmutableArray<float> Numbers { get; init; } = ImmutableArray<float>.Empty;

	public string Text { get; init; } = "";

	public string ResourceType { get; init; } = "ITexture";

	[JsonIgnore]
	public string? File
	{
		get
		{
			if (Type != MaterialParameterType.Resource || !Text.StartsWith("file:", StringComparison.Ordinal))
			{
				return null;
			}
			return Text.Substring("file:".Length);
		}
	}

	[JsonIgnore]
	public bool IsTexture
	{
		get
		{
			bool flag = Type == MaterialParameterType.Resource;
			if (flag)
			{
				string resourceType = ResourceType;
				bool flag2 = ((resourceType == "ITexture" || resourceType == "CBitmapTexture") ? true : false);
				flag = flag2;
			}
			return flag;
		}
	}

	public const string FilePrefix = "file:";

	public static int NumberCount(MaterialParameterType type)
	{
		switch (type)
		{
		case MaterialParameterType.Float:
		case MaterialParameterType.Bool:
			return 1;
		case MaterialParameterType.Color:
		case MaterialParameterType.Vector:
			return 4;
		default:
			return 0;
		}
	}

	public MaterialParameter Validated()
	{
		if (string.IsNullOrWhiteSpace(Name) || Name.Length > 128)
		{
			throw new InvalidDataException("A material parameter needs a name (128 characters at most).");
		}
		if (!Enum.IsDefined(Type))
		{
			throw new InvalidDataException("Material parameter " + Name + ": unknown type.");
		}
		ImmutableArray<float> immutableArray = (Numbers.IsDefault ? ImmutableArray<float>.Empty : Numbers);
		if (immutableArray.Length != NumberCount(Type))
		{
			throw new InvalidDataException($"Material parameter {Name}: {NumberCount(Type)} number(s) expected.");
		}
		if (immutableArray.Any((float n) => !float.IsFinite(n)))
		{
			throw new InvalidDataException("Material parameter " + Name + ": numbers must be finite.");
		}
		if (Type == MaterialParameterType.Color && immutableArray.Any((float n) => (n < 0f || n > 255f) ? true : false))
		{
			throw new InvalidDataException("Material parameter " + Name + ": colour channels are 0 to 255.");
		}
		bool flag = Text.Length > 512;
		if (!flag)
		{
			int length = ResourceType.Length;
			bool flag2 = ((length > 64 || length == 0) ? true : false);
			flag = flag2;
		}
		if (flag || !ResourceType.All((char c) => char.IsAsciiLetterOrDigit(c) || c == '_'))
		{
			throw new InvalidDataException("Material parameter " + Name + ": invalid value or resource type.");
		}
		return this with
		{
			Numbers = immutableArray
		};
	}
}
