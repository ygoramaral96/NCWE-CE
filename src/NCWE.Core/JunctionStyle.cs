// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace NCWE.Core;

public sealed record JunctionStyle(StreetLayer Asphalt, StreetLayer Sidewalk, StreetLayer Curb)
{
	public StreetLayer this[int part] => part switch
	{
		0 => Asphalt, 
		1 => Sidewalk, 
		_ => Curb, 
	};

	public static readonly JunctionStyle Default = new JunctionStyle(Layer(0), Layer(1), Layer(2));

	private static StreetLayer Layer(int part)
	{
		return new StreetLayer(RoadJunctions.Materials[part].Setup, RoadJunctions.Materials[part].Mask);
	}

	public static JunctionStyle? Of(IEnumerable<StreetLayer> layers)
	{
		StreetLayer? streetLayer = null;
		StreetLayer? streetLayer2 = null;
		StreetLayer? streetLayer3 = null;
		foreach (StreetLayer layer in layers)
		{
			string text = layer.Setup.Replace('/', '\\');
			if (string.IsNullOrEmpty(layer.Mask) || !text.Contains("\\street\\", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (text.Contains("\\sidewalk\\", StringComparison.OrdinalIgnoreCase))
			{
				StreetLayer valueOrDefault = streetLayer2.GetValueOrDefault();
				if (!streetLayer2.HasValue)
				{
					valueOrDefault = layer;
					streetLayer2 = valueOrDefault;
				}
			}
			else if (text.Contains("\\misc\\", StringComparison.OrdinalIgnoreCase))
			{
				StreetLayer valueOrDefault = streetLayer3.GetValueOrDefault();
				if (!streetLayer3.HasValue)
				{
					valueOrDefault = layer;
					streetLayer3 = valueOrDefault;
				}
			}
			else if (text.Contains("asphalt", StringComparison.OrdinalIgnoreCase))
			{
				StreetLayer valueOrDefault = streetLayer.GetValueOrDefault();
				if (!streetLayer.HasValue)
				{
					valueOrDefault = layer;
					streetLayer = valueOrDefault;
				}
			}
		}
		if (streetLayer.HasValue || streetLayer2.HasValue || streetLayer3.HasValue)
		{
			return new JunctionStyle(streetLayer ?? Default.Asphalt, streetLayer2 ?? Default.Sidewalk, streetLayer3 ?? Default.Curb);
		}
		return null;
	}

	[CompilerGenerated]
	private bool PrintMembers(StringBuilder builder)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		builder.Append("Asphalt = ");
		builder.Append(Asphalt.ToString());
		builder.Append(", Sidewalk = ");
		builder.Append(Sidewalk.ToString());
		builder.Append(", Curb = ");
		builder.Append(Curb.ToString());
		return true;
	}
}
