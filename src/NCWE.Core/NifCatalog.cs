// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class NifCatalog
{
	public static readonly ImmutableArray<NifType> Types = ImmutableCollectionsMarshal.AsImmutableArray(new NifType[20]
	{
		new NifType("wardrobe", "Wardrobe", false),
		new NifType("couch", "Couch / TV", true, Flag("enableTVControls", "TV controls", value: false), Ref("tvRef", "TV", required: true, "enableTVControls"), Choice("sitType", "Sitting animation", 1, "Legs normal", "Legs wide", "Legs crossed")),
		new NifType("chair", "Chair", true),
		new NifType("lean", "Lean / smoke", true, Flag("enableSmoke", "Smoking")),
		new NifType("coffee", "Coffee", true, Ref("coffeeMugRef", "Coffee mug"), Ref("coffeeMachineRef", "Coffee machine")),
		new NifType("tea", "Tea", true, Ref("teapotRef", "Teapot"), Ref("teacupRef", "Teacup")),
		new NifType("bed", "Bed", true, Flag("allowBedrot", "Stay in bed", value: false)),
		new NifType("shower", "Shower", true, Ref("showerRef", "Shower device")),
		new NifType("bar", "Bar stool / drink / smoke", true, Flag("enableDrink", "Drinking"), Flag("enableSmoke", "Smoking"), Ref("glassRef", "Glass", required: true, "enableDrink"), Flag("isDrinkWhiskey", "Whiskey"), Flag("isDrinkAlcohol", "Alcohol"), Number("resetDistance", "Reset distance (m)", 15, 1, 1000)),
		new NifType("incense", "Incense", true, Ref("incenseRef", "Incense"), Number("resetDistance", "Reset distance (m)", 8, 1, 1000)),
		new NifType("guitar", "Guitar", true, Ref("guitarRef", "Guitar")),
		new NifType("mirror", "Mirror", true, Ref("mirrorDeviceRef", "Mirror device"), Ref("mirrorMeshRef", "Mirror mesh")),
		new NifType("biliard", "Pool table", true, Ref("stickRef", "Cue stick"), Ref("ballRef", "Ball"), Ref("cueBallRef", "Cue ball"), Number("resetDistance", "Reset distance (m)", 10, 1, 1000)),
		new NifType("meditate", "Meditation", true),
		new NifType("dance", "Dance", true),
		new NifType("netrunnerChair", "Netrunner chair", true, Choice("appearanceOption", "Appearance option", 0, "None", "Hairdresser", "Ripperdoc", "New game")),
		new NifType("iguana", "Pet iguana", true, Ref("iguanaRef", "Iguana")),
		new NifType("yakitori", "Eat yakitori", true, Ref("stickRef", "Yakitori skewer"), Number("resetDistance", "Reset distance (m)", 15, 1, 1000)),
		new NifType("basketball", "Basketball", true, Ref("basketballRef", "Basketball")),
		new NifType("appearance", "Change appearance", false, Choice("appearanceOption", "Appearance option", 0, "Hairdresser", "Ripperdoc", "New game"))
	});

	private static NifField Ref(string key, string label, bool required = true, string? when = null)
	{
		return new NifField(key, label, "reference", "\"\"", 0.0, 1000.0, required, when);
	}

	private static NifField Flag(string key, string label, bool value = true)
	{
		return new NifField(key, label, "boolean", value ? "true" : "false");
	}

	private static NifField Number(string key, string label, int value, int min, int max)
	{
		return new NifField(key, label, "number", value.ToString(CultureInfo.InvariantCulture), min, max);
	}

	private static NifField Choice(string key, string label, int first, params string[] choices)
	{
		return new NifField(key, label, "choice", first.ToString(CultureInfo.InvariantCulture), first, first + choices.Length - 1, Required: false, null, choices);
	}

	public static NifType Get(string id)
	{
		return Types.FirstOrDefault((NifType t) => t.Id == id) ?? throw new InvalidDataException("Unsupported NIF interaction type: " + id);
	}
}
