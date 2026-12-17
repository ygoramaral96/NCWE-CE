// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record InteriorSettings
{
	public bool Sound { get; init; } = true;

	public string Preset { get; init; } = "amb_area_int_default_room_medium";

	public string RoomTone { get; init; } = "";

	public string Reverb { get; init; } = "";

	public float Isolation { get; init; } = 0.98f;

	public int Priority { get; init; } = 11;

	public bool Air { get; init; } = true;

	public float FogDensity { get; init; } = 0.01f;

	public bool Interior { get; init; } = true;

	public const string DefaultPreset = "amb_area_int_default_room_medium";

	public static readonly ImmutableArray<(string Id, string Label)> Presets = ImmutableCollectionsMarshal.AsImmutableArray(new (string, string)[10]
	{
		("amb_area_int_default_room_small", "Small room"),
		("amb_area_int_default_room_medium", "Room"),
		("amb_area_int_default_office_small", "Small office (quiet air conditioning)"),
		("amb_area_int_default_office_medium", "Office (air conditioning)"),
		("amb_area_int_default_office_big", "Large office (air conditioning)"),
		("amb_area_int_default_corridors", "Corridor"),
		("amb_area_int_default_staircase", "Stairwell (echoing)"),
		("amb_area_int_default_staircase_busy", "Stairwell, busy building"),
		("amb_area_int_default_staircase_with_elevator", "Stairwell with a lift nearby"),
		("amb_area_int_default_elevator", "Lift cabin")
	});

	public static readonly ImmutableArray<(string Id, string Label)> Reverbs = ImmutableCollectionsMarshal.AsImmutableArray(new (string, string)[17]
	{
		("revb_interior_room_small", "Small room"),
		("revb_interior_default_small", "Small interior"),
		("revb_interior_elevator_small", "Lift cabin"),
		("revb_interior_room_medium", "Room"),
		("revb_interior_default", "Interior"),
		("revb_interior_room_conference", "Meeting room"),
		("revb_interior_factory_office", "Workshop office"),
		("revb_interior_bright", "Bright, hard walls"),
		("revb_interior_tent", "Tent (muffled)"),
		("revb_interior_room_large", "Large room"),
		("revb_interior_megabuilding_corridors_large", "Long corridors, stairwell"),
		("revb_interior_factory_medium", "Workshop"),
		("revb_interior_warehouse", "Warehouse"),
		("revb_interior_factory_large", "Large hall, factory"),
		("revb_interior_metro_station_large_loud", "Underground station, cave (very resonant)"),
		("revb_exterior_slight_echo", "Outside, slight echo"),
		("revb_exterior_late_echo", "Outside, late echo (canyon)")
	});

	public static readonly Bounds3 UnitBox = new Bounds3(new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 1f));

	public const float MinSize = 0.2f;

	public const float MaxSize = 2000f;

	public InteriorSettings Validated()
	{
		if (!Sound && !Air && !Interior)
		{
			throw new InvalidDataException("An interior zone needs at least one part: sound, air or interior.");
		}
		if (!IsName(Preset) || !IsName(RoomTone) || !IsName(Reverb))
		{
			throw new InvalidDataException("Preset, room tone and reverb are game names: letters, digits and underscores.");
		}
		if (!float.IsFinite(Isolation) || Isolation < 0f || Isolation > 1f)
		{
			throw new InvalidDataException("Isolation goes from 0 (open) to 1 (sealed).");
		}
		if (Priority < 0 || Priority > 100)
		{
			throw new InvalidDataException("Zone priority goes from 0 to 100.");
		}
		if (!float.IsFinite(FogDensity) || FogDensity < 0f || FogDensity > 100f)
		{
			throw new InvalidDataException("Fog density goes from 0 to 100.");
		}
		return this;
	}

	private static bool IsName(string name)
	{
		if (name != null && name.Length <= 96)
		{
			return name.All((char c) =>
			{
				switch (c)
				{
				case '0':
				case '1':
				case '2':
				case '3':
				case '4':
				case '5':
				case '6':
				case '7':
				case '8':
				case '9':
				case 'A':
				case 'B':
				case 'C':
				case 'D':
				case 'E':
				case 'F':
				case 'G':
				case 'H':
				case 'I':
				case 'J':
				case 'K':
				case 'L':
				case 'M':
				case 'N':
				case 'O':
				case 'P':
				case 'Q':
				case 'R':
				case 'S':
				case 'T':
				case 'U':
				case 'V':
				case 'W':
				case 'X':
				case 'Y':
				case 'Z':
				case '_':
				case 'a':
				case 'b':
				case 'c':
				case 'd':
				case 'e':
				case 'f':
				case 'g':
				case 'h':
				case 'i':
				case 'j':
				case 'k':
				case 'l':
				case 'm':
				case 'n':
				case 'o':
				case 'p':
				case 'q':
				case 'r':
				case 's':
				case 't':
				case 'u':
				case 'v':
				case 'w':
				case 'x':
				case 'y':
				case 'z':
					return true;
				default:
					return false;
				}
			});
		}
		return false;
	}

	public static IEnumerable<(string NodeType, string Part)> Parts(InteriorSettings settings)
	{
		if (settings.Sound)
		{
			yield return (NodeType: "worldAmbientAreaNode", Part: "sound");
		}
		if (settings.Air)
		{
			yield return (NodeType: "worldStaticFogVolumeNode", Part: "air");
		}
		if (settings.Interior)
		{
			yield return (NodeType: "worldInteriorAreaNode", Part: "interior");
		}
	}
}
