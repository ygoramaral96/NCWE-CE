// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class CollisionPresets
{
	public const string Default = "World Static";

	public static readonly ImmutableArray<string> Presets = ImmutableCollectionsMarshal.AsImmutableArray(new string[10] { "World Static", "Simple Environment Collision", "Complex Environment Collision", "Player Blocker", "Block Player and Vehicles", "Vehicle Blocker", "World Dynamic", "Destructible", "Shooting", "Debris" });

	public static readonly ImmutableArray<string> Materials = ImmutableCollectionsMarshal.AsImmutableArray(new string[23]
	{
		"concrete.physmat", "metal.physmat", "metal_painted.physmat", "plaster.physmat", "plastic.physmat", "glass.physmat", "metal_techpiercable.physmat", "default_material.physmat", "metal_hollow.physmat", "metal_heavypiercable.physmat",
		"metal_transparent.physmat", "metal_catwalk.physmat", "plastic_electronics.physmat", "cardboard.physmat", "plexiglass.physmat", "wood.physmat", "asphalt.physmat", "stone.physmat", "grass.physmat", "sand.physmat",
		"dirt.physmat", "ceramic.physmat", "neon.physmat"
	});

	public static readonly ImmutableArray<string> Descriptions = ImmutableCollectionsMarshal.AsImmutableArray(new string[10] { "Blocks everything (walls, floors, props)", "Simplified world collision", "Detailed world collision", "Blocks the player only", "Blocks the player and vehicles", "Blocks vehicles only", "Movable objects", "Destructible objects", "Shot detection only", "Small debris" });

	public static Vector4 Color(string preset)
	{
		switch (preset)
		{
		case "Player Blocker":
		case "Block Player and Vehicles":
			return new Vector4(1f, 0.3f, 0.3f, 1f);
		case "Vehicle Blocker":
			return new Vector4(0.35f, 0.6f, 1f, 1f);
		case "World Dynamic":
		case "Destructible":
		case "Debris":
			return new Vector4(0.95f, 0.85f, 0.3f, 1f);
		case "Shooting":
			return new Vector4(0.75f, 0.45f, 1f, 1f);
		case "Complex Environment Collision":
			return new Vector4(0.35f, 0.85f, 0.55f, 1f);
		default:
			return new Vector4(1f, 0.55f, 0.25f, 1f);
		}
	}
}
