using System;
using System.Collections.Immutable;

namespace NCWE.Formats;

public sealed record PopulationCharacter(string Record, string Template, string Appearance, ImmutableArray<string> Appearances, bool Crowd)
{
	public string Label
	{
		get
		{
			if (!Record.StartsWith("Character.", StringComparison.Ordinal))
			{
				return Record;
			}
			return Record.Substring(10);
		}
	}

	public override string ToString()
	{
		return Label;
	}
}
