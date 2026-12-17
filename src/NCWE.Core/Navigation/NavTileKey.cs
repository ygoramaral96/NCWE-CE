// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace NCWE.Core.Navigation;

public readonly record struct NavTileKey(NavAgent Agent, int X, int Y, int Slot)
{
	public (int X, int Y) Block => (X: NavTile.Block(X), Y: NavTile.Block(Y));

	public override string ToString()
	{
		IFormatProvider invariantCulture = CultureInfo.InvariantCulture;
		DefaultInterpolatedStringHandler handler = new DefaultInterpolatedStringHandler(3, 4, invariantCulture);
		handler.AppendFormatted((Agent == NavAgent.Vehicle) ? 'v' : 'h');
		handler.AppendLiteral("_");
		handler.AppendFormatted(X);
		handler.AppendLiteral("_");
		handler.AppendFormatted(Y);
		handler.AppendLiteral("_");
		handler.AppendFormatted(Slot);
		return string.Create(invariantCulture, ref handler);
	}

	public static NavTileKey Parse(string key)
	{
		string[] array = key.Split('_');
		bool flag = array.Length != 4;
		if (!flag)
		{
			string text = array[0];
			bool flag2 = ((text == "h" || text == "v") ? true : false);
			flag = !flag2;
		}
		if (flag || !int.TryParse(array[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result) || !int.TryParse(array[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result2) || !int.TryParse(array[3], NumberStyles.None, CultureInfo.InvariantCulture, out var result3))
		{
			throw new FormatException("Not a navigation tile key: " + key);
		}
		return new NavTileKey((array[0] == "v") ? NavAgent.Vehicle : NavAgent.Human, result, result2, result3);
	}
}
