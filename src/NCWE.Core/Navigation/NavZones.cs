// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace NCWE.Core.Navigation;

public static class NavZones
{
	public static NavZone[] For(IEnumerable<NavZone> zones, NavAgent agent, int x, int y)
	{
		float west = NavTile.Edge(x);
		float south = NavTile.Edge(y);
		float east = west + 32.4f;
		float north = south + 32.4f;
		return (from z in zones
			where z.For(agent) && Touches(z, west, south, east, north)
			orderby z.Kind switch
			{
				NavZoneKind.Rebuild => 0, 
				NavZoneKind.Walkable => 1, 
				NavZoneKind.Block => 2, 
				_ => 3, 
			}
			select z).ThenBy((NavZone z) => z.Id, StringComparer.Ordinal).ToArray();
	}

	private static bool Touches(NavZone zone, float west, float south, float east, float north)
	{
		var (vector, vector2) = zone.FlatBounds();
		if (vector.X < east && vector2.X > west && vector.Y < north)
		{
			return vector2.Y > south;
		}
		return false;
	}

	public static string Signature(IEnumerable<NavZone> zones)
	{
		StringBuilder stringBuilder = new StringBuilder("ncwe-nav-1");
		foreach (NavZone zone in zones)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			IFormatProvider invariantCulture = CultureInfo.InvariantCulture;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(11, 11, stringBuilder2, invariantCulture);
			handler.AppendLiteral("|");
			handler.AppendFormatted(zone.Id);
			handler.AppendLiteral(":");
			handler.AppendFormatted((int)zone.Kind);
			handler.AppendLiteral(":");
			handler.AppendFormatted(zone.Position.X, "R");
			handler.AppendLiteral(":");
			handler.AppendFormatted(zone.Position.Y, "R");
			handler.AppendLiteral(":");
			handler.AppendFormatted(zone.Position.Z, "R");
			handler.AppendLiteral(":");
			handler.AppendFormatted(zone.Size.X, "R");
			handler.AppendLiteral(":");
			handler.AppendFormatted(zone.Size.Y, "R");
			handler.AppendLiteral(":");
			handler.AppendFormatted(zone.Size.Z, "R");
			handler.AppendLiteral(":");
			handler.AppendFormatted(zone.Yaw, "R");
			handler.AppendLiteral(":");
			handler.AppendFormatted((int)zone.Area);
			handler.AppendLiteral(":");
			handler.AppendFormatted((int)zone.Agents);
			stringBuilder2.Append(invariantCulture, ref handler);
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).Substring(0, 16);
	}
}
