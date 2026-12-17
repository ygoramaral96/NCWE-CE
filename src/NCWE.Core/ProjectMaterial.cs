// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record ProjectMaterial(string Id, string Name, CustomMaterial Material)
{
	public string? BankId { get; init; }

	[JsonIgnore]
	public string Key
	{
		get
		{
			if (!Id.StartsWith("m:", StringComparison.Ordinal))
			{
				return Id;
			}
			return Id.Substring("m:".Length);
		}
	}

	public const string Prefix = "m:";

	public static string NewId()
	{
		return "m:" + Guid.NewGuid().ToString("N");
	}

	public ProjectMaterial Validated()
	{
		bool flag = !Id.StartsWith("m:", StringComparison.Ordinal);
		if (!flag)
		{
			int length = Key.Length;
			bool flag2 = ((length > 64 || length == 0) ? true : false);
			flag = flag2;
		}
		if (flag || !Key.All(char.IsAsciiHexDigitLower))
		{
			throw new InvalidDataException("A project material needs an m: identity.");
		}
		if (string.IsNullOrWhiteSpace(Name))
		{
			throw new InvalidDataException("A material needs a name.");
		}
		return this with
		{
			Name = ((Name.Length > 200) ? Name.Substring(0, 200) : Name),
			Material = MaterialDefinitions.Validated(Material)
		};
	}
}
