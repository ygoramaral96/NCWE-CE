// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace NCWE.Core;

public sealed record VariantSelection(bool All, ImmutableHashSet<string> Names)
{
	public static readonly VariantSelection Default = new VariantSelection(All: false, ImmutableHashSet.Create((IEqualityComparer<string>?)StringComparer.OrdinalIgnoreCase));

	public static VariantSelection Of(bool all, IEnumerable<string>? names)
	{
		return new VariantSelection(all, ImmutableHashSet.CreateRange(StringComparer.OrdinalIgnoreCase, from n in names ?? Array.Empty<string>()
			where !string.IsNullOrWhiteSpace(n)
			select n.Trim()));
	}

	public bool Shows(string name)
	{
		if (!All)
		{
			return Names.Contains(name);
		}
		return true;
	}

	public bool SameAs(VariantSelection other)
	{
		if (All == other.All)
		{
			return Names.SetEquals(other.Names);
		}
		return false;
	}
}
