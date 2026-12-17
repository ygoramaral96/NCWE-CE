// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record DoorSettings
{
	public bool Decorative { get; init; }

	public string DoorType { get; init; } = "INTERACTIVE";

	public string InitialState { get; init; } = "CLOSED";

	public string Opening { get; init; } = "SLIDING_HORIZONTALLY";

	public bool ClosesAutomatically { get; init; } = true;

	public float CloseDelay { get; init; } = 3f;

	public float OpeningSpeed { get; init; } = 1f;

	public bool PlayerCanToggleLock { get; init; }

	public static readonly ImmutableArray<string> Types = ImmutableCollectionsMarshal.AsImmutableArray(new string[5] { "INTERACTIVE", "AUTOMATIC", "PHYSICAL", "REMOTELY_CONTROLLED", "NONE" });

	public static readonly ImmutableArray<string> States = ImmutableCollectionsMarshal.AsImmutableArray(new string[4] { "CLOSED", "OPENED", "LOCKED", "SEALED" });

	public static readonly ImmutableArray<string> Openings = ImmutableCollectionsMarshal.AsImmutableArray(new string[6] { "SLIDING_HORIZONTALLY", "SLIDING_VERTICALLY", "HINGED", "GATE", "HINGED_SIDE_ONE", "HINGED_SIDE_TWO" });

	public DoorSettings Validated()
	{
		if (!Types.Contains(DoorType))
		{
			throw new InvalidDataException("Unknown door type " + DoorType + ".");
		}
		if (!States.Contains(InitialState))
		{
			throw new InvalidDataException("Unknown door state " + InitialState + ".");
		}
		if (!Openings.Contains(Opening))
		{
			throw new InvalidDataException("Unknown door opening " + Opening + ".");
		}
		if (!float.IsFinite(CloseDelay) || CloseDelay < 0f || CloseDelay > 600f)
		{
			throw new InvalidDataException("Door close delay must be between 0 and 600 s.");
		}
		if (!float.IsFinite(OpeningSpeed) || OpeningSpeed <= 0f || OpeningSpeed > 20f)
		{
			throw new InvalidDataException("Door opening speed must be between 0 and 20.");
		}
		return this;
	}

	public static string Label(string value)
	{
		return value switch
		{
			"SLIDING_HORIZONTALLY" => "Sliding (sideways)", 
			"SLIDING_VERTICALLY" => "Sliding (up)", 
			"HINGED" => "Hinged", 
			"GATE" => "Gate", 
			"HINGED_SIDE_ONE" => "Hinged, opens to side one", 
			"HINGED_SIDE_TWO" => "Hinged, opens to side two", 
			"INTERACTIVE" => "Interactive (press to open)", 
			"AUTOMATIC" => "Automatic (opens when approached)", 
			"PHYSICAL" => "Physical (pushed open)", 
			"REMOTELY_CONTROLLED" => "Remote (terminal or quest)", 
			"NONE" => "None (never opens)", 
			"CLOSED" => "Closed", 
			"OPENED" => "Open", 
			"LOCKED" => "Locked", 
			"SEALED" => "Sealed", 
			_ => value, 
		};
	}
}
