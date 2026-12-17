// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Fx;

public static class VfxCatalog
{
	public const string BlackbodyTemplate = "base\\fx\\shaders\\blackbodyradiation.mt";

	public const string GenericTemplate = "base\\fx\\shaders\\particles_generic_expanded.mt";

	public const string MeshTemplate = "engine\\materials\\metal_base.remt";

	private static readonly VfxParam WorldSpace = T("world_space", "World axes", VfxSlot.WorldSpace, on: false, "Directions in the world's axes (Z up) instead of the emitter's");

	public static readonly VfxModuleDef[] Modules = new VfxModuleDef[30]
	{
		new VfxModuleDef(FxModuleKind.LifeTime, "lifetime", "Lifetime", VfxStage.Spawn, "\ue916", "How long each particle lives.", new VfxParam[1] { V("lifetime", "Lifetime", VfxSlot.A, 1, VfxValue.Random(0.8f, 1.2f), "", color: false, "s") }),
		new VfxModuleDef(FxModuleKind.Position, "position", "Position offset", VfxStage.Spawn, "\ue7b7", "Moves where particles are born.", new VfxParam[2]
		{
			V("offset", "Offset", VfxSlot.A, 3, VfxValue.Of(0f, 0f, 0f), "", color: false, "m"),
			WorldSpace
		}),
		new VfxModuleDef(FxModuleKind.SpawnBox, "spawn_box", "Shape: box", VfxStage.Spawn, "\ue739", "Particles are born inside a box (half sizes).", new VfxParam[3]
		{
			V("extents", "Half size", VfxSlot.A, 3, VfxValue.Of(0.5f, 0.5f, 0.5f), "", color: false, "m"),
			T("surface_only", "Surface only", VfxSlot.SurfaceOnly, on: false),
			WorldSpace
		}),
		new VfxModuleDef(FxModuleKind.SpawnSphere, "spawn_sphere", "Shape: sphere", VfxStage.Spawn, "\uea3a", "Particles are born in a sphere or a shell; they can be pushed out from its centre.", new VfxParam[12]
		{
			V("inner_radius", "Inner radius", VfxSlot.A, 1, VfxValue.Of(0f), "", color: false, "m"),
			V("outer_radius", "Outer radius", VfxSlot.B, 1, VfxValue.Of(0.5f), "", color: false, "m"),
			T("outward", "Push outward", VfxSlot.Outward, on: false, "Gives each particle a speed away from the centre"),
			V("outward_speed", "Outward speed", VfxSlot.C, 1, VfxValue.Of(1f), "", color: false, "m/s"),
			T("surface_only", "Surface only", VfxSlot.SurfaceOnly, on: false),
			T("positive_x", "+X half", VfxSlot.SidePositiveX, on: true),
			T("negative_x", "-X half", VfxSlot.SideNegativeX, on: true),
			T("positive_y", "+Y half", VfxSlot.SidePositiveY, on: true),
			T("negative_y", "-Y half", VfxSlot.SideNegativeY, on: true),
			T("positive_z", "+Z half", VfxSlot.SidePositiveZ, on: true),
			T("negative_z", "-Z half", VfxSlot.SideNegativeZ, on: true),
			WorldSpace
		}),
		new VfxModuleDef(FxModuleKind.SpawnCircle, "spawn_circle", "Shape: ring", VfxStage.Spawn, "\uea3a", "Particles are born on a disc or a ring.", new VfxParam[5]
		{
			V("inner_radius", "Inner radius", VfxSlot.A, 1, VfxValue.Of(0f), "", color: false, "m"),
			V("outer_radius", "Outer radius", VfxSlot.B, 1, VfxValue.Of(0.5f), "", color: false, "m"),
			new VfxParam("normal", "Facing (normal)", VfxParamType.Vector, VfxSlot.CircleNormal, 3, new float[3] { 0f, 0f, 1f }, "The axis the ring turns around", -1f, 1f),
			T("surface_only", "Edge only", VfxSlot.SurfaceOnly, on: false),
			WorldSpace
		}),
		new VfxModuleDef(FxModuleKind.Velocity, "velocity", "Initial velocity", VfxStage.Spawn, "\ue72a", "The speed and direction particles are born with.", new VfxParam[3]
		{
			V("velocity", "Velocity", VfxSlot.A, 3, VfxValue.Random(new Vector3(-0.3f, -0.3f, 1f), new Vector3(0.3f, 0.3f, 2f)), "", color: false, "m/s"),
			N("scale", "Multiplier", VfxSlot.Scale, 1f, -100f, 100f),
			WorldSpace
		}),
		new VfxModuleDef(FxModuleKind.VelocitySpread, "velocity_spread", "Velocity cone", VfxStage.Spawn, "\ue7ad", "Spreads the direction of the speed given so far, keeping its strength (0: none, 1: wide).", new VfxParam[1] { V("spread", "Spread", VfxSlot.A, 1, VfxValue.Of(0.3f)) }),
		new VfxModuleDef(FxModuleKind.Size, "size", "Initial size", VfxStage.Spawn, "\ue740", "Half the width and height of each particle (metres).", new VfxParam[2]
		{
			V("size", "Half size", VfxSlot.A, 3, VfxValue.Random(0.2f, 0.4f).AsUniform(), "", color: false, "m"),
			N("scale", "Multiplier", VfxSlot.Scale, 1f, 0f, 100f)
		}),
		new VfxModuleDef(FxModuleKind.Rotation, "rotation", "Initial rotation", VfxStage.Spawn, "\ue7ad", "The angle of each quad at birth, in turns (1 = 360°).", new VfxParam[1] { V("rotation", "Rotation", VfxSlot.A, 1, VfxValue.Random(0f, 1f), "", color: false, "turns") }),
		new VfxModuleDef(FxModuleKind.RotationRate, "rotation_rate", "Initial spin", VfxStage.Spawn, "\ue895", "How fast each quad turns, in turns per second.", new VfxParam[1] { V("rate", "Spin", VfxSlot.A, 1, VfxValue.Random(-0.2f, 0.2f), "", color: false, "turns/s") }),
		new VfxModuleDef(FxModuleKind.Rotation3D, "rotation_3d", "Initial 3D rotation", VfxStage.Spawn, "\ue7ad", "Mesh particles: their angles at birth, in turns.", new VfxParam[1] { V("rotation", "Rotation", VfxSlot.A, 3, VfxValue.Random(Vector3.Zero, Vector3.One), "", color: false, "turns") }),
		new VfxModuleDef(FxModuleKind.RotationRate3D, "rotation_rate_3d", "Initial 3D spin", VfxStage.Spawn, "\ue895", "Mesh particles: how fast they tumble, in turns per second.", new VfxParam[1] { V("rate", "Spin", VfxSlot.A, 3, VfxValue.Random(new Vector3(-1f), new Vector3(1f)), "", color: false, "turns/s") }),
		new VfxModuleDef(FxModuleKind.Alpha, "alpha", "Initial opacity", VfxStage.Spawn, "\uef3c", "Opacity at birth (0 to 1).", new VfxParam[1] { V("alpha", "Opacity", VfxSlot.A, 1, VfxValue.Of(1f)) }),
		new VfxModuleDef(FxModuleKind.Color, "color", "Initial color", VfxStage.Spawn, "\ue790", "Color at birth. Fire (blackbody): red scales the temperature, green the light scattered.", new VfxParam[1] { V("color", "Color", VfxSlot.A, 3, VfxValue.Of(1f, 1f, 1f), "", color: true) }),
		new VfxModuleDef(FxModuleKind.Acceleration, "acceleration", "Acceleration", VfxStage.Update, "\ue74a", "A constant push: gravity (0, 0, -9.8), wind, buoyancy.", new VfxParam[3]
		{
			V("direction", "Direction", VfxSlot.A, 3, VfxValue.Of(0f, 0f, 1f)),
			V("strength", "Strength", VfxSlot.B, 1, VfxValue.Of(1f), "", color: false, "m/s²"),
			WorldSpace
		}),
		new VfxModuleDef(FxModuleKind.Drag, "drag", "Air drag", VfxStage.Update, "\ue7ef", "Slows particles down, like air.", new VfxParam[2]
		{
			V("drag", "Air drag", VfxSlot.A, 1, VfxValue.Of(1f)),
			N("scale", "Multiplier", VfxSlot.Scale, 1f, 0f, 100f)
		}),
		new VfxModuleDef(FxModuleKind.VelocityOverLife, "velocity_over_life", "Velocity over life", VfxStage.Update, "\ue72a", "Multiplies the speed (or adds to it, or replaces it) along the particle's life.", new VfxParam[4]
		{
			V("velocity", "Velocity", VfxSlot.A, 3, VfxValue.Ramp(Vector3.One, new Vector3(0.2f))),
			N("scale", "Multiplier", VfxSlot.Scale, 1f, -100f, 100f),
			T("modulate", "Multiply", VfxSlot.Modulate, on: true, "On: multiplies the speed; off: adds to it"),
			T("absolute", "Replace", VfxSlot.Absolute, on: false, "The speed becomes this value")
		}),
		new VfxModuleDef(FxModuleKind.SizeOverLife, "size_over_life", "Size over life", VfxStage.Update, "\ue740", "Scales the size along the particle's life.", new VfxParam[3]
		{
			V("size", "Size", VfxSlot.A, 3, VfxValue.Curve((0f, 0.4f), (0.3f, 1f), (1f, 1.4f)).AsUniform()),
			N("scale", "Multiplier", VfxSlot.Scale, 1f, 0f, 100f),
			T("modulate", "Multiply", VfxSlot.Modulate, on: true, "On: multiplies the initial size; off: replaces it")
		}),
		new VfxModuleDef(FxModuleKind.AlphaOverLife, "alpha_over_life", "Opacity over life", VfxStage.Update, "\uef3c", "Fades particles in and out along their life.", new VfxParam[2]
		{
			V("alpha", "Opacity", VfxSlot.A, 1, VfxValue.Curve((0f, 0f), (0.15f, 1f), (0.7f, 1f), (1f, 0f))),
			T("modulate", "Multiply", VfxSlot.Modulate, on: true)
		}),
		new VfxModuleDef(FxModuleKind.ColorOverLife, "color_over_life", "Color over life", VfxStage.Update, "\ue790", "Changes the color along the particle's life.", new VfxParam[2]
		{
			V("color", "Color", VfxSlot.A, 3, VfxValue.Curve((0f, new Vector3(1f, 1f, 1f)), (1f, new Vector3(1f, 0.4f, 0.1f))), "", color: true),
			T("modulate", "Multiply", VfxSlot.Modulate, on: true)
		}),
		new VfxModuleDef(FxModuleKind.RotationOverLife, "rotation_over_life", "Rotation over life", VfxStage.Update, "\ue7ad", "Sets the quad's angle along its life (turns).", new VfxParam[2]
		{
			V("rotation", "Rotation", VfxSlot.A, 1, VfxValue.Ramp(0f, 0.25f), "", color: false, "turns"),
			T("modulate", "Add to initial", VfxSlot.Modulate, on: true)
		}),
		new VfxModuleDef(FxModuleKind.RotationRateOverLife, "rotation_rate_over_life", "Spin over life", VfxStage.Update, "\ue895", "Scales the spin along the particle's life.", new VfxParam[2]
		{
			V("rate", "Spin", VfxSlot.A, 1, VfxValue.Ramp(1f, 0f)),
			T("modulate", "Multiply", VfxSlot.Modulate, on: true)
		}),
		new VfxModuleDef(FxModuleKind.Rotation3DOverLife, "rotation_3d_over_life", "3D rotation over life", VfxStage.Update, "\ue7ad", "Mesh particles: their angles along their life (turns).", new VfxParam[2]
		{
			V("rotation", "Rotation", VfxSlot.A, 3, VfxValue.Ramp(Vector3.Zero, new Vector3(0f, 0f, 1f)), "", color: false, "turns"),
			T("modulate", "Add to initial", VfxSlot.Modulate, on: true)
		}),
		new VfxModuleDef(FxModuleKind.RotationRate3DOverLife, "rotation_rate_3d_over_life", "3D spin over life", VfxStage.Update, "\ue895", "Mesh particles: scales their tumbling along their life.", new VfxParam[1] { V("rate", "Spin", VfxSlot.A, 3, VfxValue.Ramp(Vector3.One, Vector3.Zero)) }),
		new VfxModuleDef(FxModuleKind.TextureAnimation, "texture_animation", "Flipbook", VfxStage.Update, "\ue8b2", "Plays the frames of a sprite sheet (columns and rows are the material's).", new VfxParam[3]
		{
			V("initial_frame", "First frame", VfxSlot.A, 1, VfxValue.Of(0f)),
			V("speed", "Frames", VfxSlot.B, 1, VfxValue.Of(16f), "Over the particle's life, or per second"),
			T("per_second", "Frames per second", VfxSlot.BySpeed, on: false)
		}),
		new VfxModuleDef(FxModuleKind.AlphaByDistance, "alpha_by_distance", "Fade by distance", VfxStage.Update, "\ue7b3", "Fades in between the near distances and out between the far ones (metres from the camera).", new VfxParam[4]
		{
			N("near_start", "Near start", VfxSlot.NearStart, 0f, 0f, 10000f, "", "m"),
			N("near_end", "Near end", VfxSlot.NearEnd, 1f, 0f, 10000f, "", "m"),
			N("far_start", "Far start", VfxSlot.FarStart, 40f, 0f, 10000f, "", "m"),
			N("far_end", "Far end", VfxSlot.FarEnd, 50f, 0f, 10000f, "", "m")
		}),
		new VfxModuleDef(FxModuleKind.SizeByDistance, "size_by_distance", "Size by distance", VfxStage.Update, "\ue740", "Scales particles by their distance to the camera (keeps far sparks visible).", new VfxParam[6]
		{
			N("near_start", "Near start", VfxSlot.NearStart, 0f, 0f, 10000f, "", "m"),
			N("near_end", "Near end", VfxSlot.NearEnd, 2f, 0f, 10000f, "", "m"),
			N("far_start", "Far start", VfxSlot.FarStart, 10f, 0f, 10000f, "", "m"),
			N("far_end", "Far end", VfxSlot.FarEnd, 40f, 0f, 10000f, "", "m"),
			N("near_multiplier", "Near multiplier", VfxSlot.NearMultiplier, 1f, 0f, 100f),
			N("far_multiplier", "Far multiplier", VfxSlot.FarMultiplier, 2f, 0f, 100f)
		}),
		new VfxModuleDef(FxModuleKind.AlphaOverEffect, "alpha_over_effect", "Opacity over effect", VfxStage.Update, "\uef3c", "Lets the effect's own opacity curve fade the particles (the game's effect tracks).", Array.Empty<VfxParam>()),
		new VfxModuleDef(FxModuleKind.VelocityTurbulize, "turbulence", "Turbulence", VfxStage.Update, "\ue945", "Random pushes, renewed every interval: flickering embers, swirling dust.", new VfxParam[5]
		{
			V("strength", "Strength", VfxSlot.A, 3, VfxValue.Of(1f, 1f, 1f), "", color: false, "m/s"),
			V("until", "Until (life)", VfxSlot.B, 1, VfxValue.Of(1f), "Only over the first part of the life (0..1)"),
			N("interval", "Interval", VfxSlot.Interval, 0.2f, 0.01f, 60f, "", "s"),
			N("duration", "Push time", VfxSlot.Duration, 0.2f, 0.01f, 60f, "", "s"),
			WorldSpace
		}),
		new VfxModuleDef(FxModuleKind.Noise, "noise", "Noise", VfxStage.Update, "\ue945", "A smooth noise field moving particles: wobbling smoke, floating magic.", new VfxParam[5]
		{
			V("amplitude", "Amplitude", VfxSlot.A, 3, VfxValue.Of(0.5f, 0.5f, 0.5f)),
			V("frequency", "Frequency", VfxSlot.B, 3, VfxValue.Of(1f, 1f, 1f)),
			V("offset", "Offset", VfxSlot.C, 3, VfxValue.Of(0f, 0f, 0f)),
			N("change_rate", "Change rate", VfxSlot.Interval, 1f, 0f, 100f),
			T("to_position", "Move positions", VfxSlot.ToPosition, on: false, "On: shifts positions; off: changes the speed")
		})
	};

	private static readonly Dictionary<FxModuleKind, VfxModuleDef> ByKind = Modules.ToDictionary((VfxModuleDef m) => m.Kind);

	private static readonly Dictionary<string, VfxModuleDef> ByKey = Modules.ToDictionary((VfxModuleDef m) => m.Key, StringComparer.OrdinalIgnoreCase);

	public static readonly (FxDrawer Drawer, string Label, string Hint)[] Drawers = new (FxDrawer, string, string)[7]
	{
		(FxDrawer.Billboard, "Sprite (faces the camera)", "Camera-facing quads: fire, smoke, glows"),
		(FxDrawer.MotionBlur, "Sprite stretched by speed", "Quads stretched along their motion: sparks, rain, streaks"),
		(FxDrawer.EmitterOrientation, "Sprite in the emitter's plane", "Quads lying in a plane: shockwave rings, ground glows, magic circles"),
		(FxDrawer.Mesh, "Mesh", "Meshes of the game: debris, shards"),
		(FxDrawer.FacingTrail, "Ribbon (faces the camera)", "One ribbon through the particles in the order they are born: trails behind a moving effect, streams, wisps"),
		(FxDrawer.Trail, "Ribbon (game trail)", "The game's other trail, used mostly for marks on the ground and heat haze; drawn here like the facing ribbon"),
		(FxDrawer.Beam, "Beam (exported, not drawn here)", "Beams between points: the game draws them, the editor not yet")
	};

	public static readonly VfxMaterialParam[] BlackbodyParams = new VfxMaterialParam[17]
	{
		new VfxMaterialParam("Temperature", "Temperature", "scalar", new float[1] { 30.1f }, "Heat of the fire; a particle's red scales it", 0f, 200f),
		new VfxMaterialParam("AdditiveAlphaBlend", "Covers what is behind", "toggle", new float[1] { 1f }, "On: blends over the background (smoke, dust); off: adds light (fire, embers)"),
		new VfxMaterialParam("subUVWidth", "Sheet columns", "scalar", new float[1] { 1f }, "Frames across the picture", 1f, 64f),
		new VfxMaterialParam("subUVHeight", "Sheet rows", "scalar", new float[1] { 1f }, "Frames down the picture", 1f, 64f),
		new VfxMaterialParam("MultiplierExponent", "Heat exponent", "scalar", new float[1] { 1f }, "", 0f, 10f),
		new VfxMaterialParam("AlphaExponent", "Opacity exponent", "scalar", new float[1] { 1f }, "", 0f, 10f),
		new VfxMaterialParam("maxAlpha", "Opacity limit", "scalar", new float[1] { 1f }, "", 0f, 1f),
		new VfxMaterialParam("SoftAlpha", "Soft edges", "scalar", new float[1], "Fades where particles meet surfaces", 0f, 1f),
		new VfxMaterialParam("ScatterAmount", "Scattered light", "scalar", new float[1], "Light the smoke scatters", 0f, 10f),
		new VfxMaterialParam("ScatterPower", "Scatter power", "scalar", new float[1] { 0.730769f }, "", 0f, 10f),
		new VfxMaterialParam("NoAlphaOnTexture", "Ignore the picture's alpha", "toggle", new float[1]),
		new VfxMaterialParam("EatUpOrStraightAlpha", "Burn-away opacity", "toggle", new float[1] { 1f }, "Off: the picture's alpha is used as is"),
		new VfxMaterialParam("Saturation", "Saturation", "scalar", new float[1], "", -1f, 4f),
		new VfxMaterialParam("HueShift", "Hue shift", "scalar", new float[1] { 1f }, "", 0f, 4f),
		new VfxMaterialParam("DoNotApplyLighting", "Unlit", "toggle", new float[1]),
		new VfxMaterialParam("LightSmoke", "Lit smoke color", "color", new float[4]
		{
			117f / 255f,
			117f / 255f,
			117f / 255f,
			1f
		}),
		new VfxMaterialParam("DarkSmoke", "Shadowed smoke color", "color", new float[4]
		{
			75f / 255f,
			75f / 255f,
			75f / 255f,
			1f
		})
	};

	public static readonly VfxMaterialParam[] GenericParams = new VfxMaterialParam[11]
	{
		new VfxMaterialParam("Color", "Tint", "color", new float[4] { 1f, 1f, 1f, 1f }, "Multiplies the picture's color"),
		new VfxMaterialParam("ColorMultiplier", "Brightness", "scalar", new float[1] { 1f }, "Glow strength (above 1 for bright magic)", 0f, 1000f),
		new VfxMaterialParam("AdditiveAlphaBlend", "Covers what is behind", "toggle", new float[1], "On: blends over the background (dust, debris); off: adds light (glows, sparks, magic)"),
		new VfxMaterialParam("SubUVWidth", "Sheet columns", "scalar", new float[1] { 2f }, "Frames across the picture", 1f, 64f),
		new VfxMaterialParam("SubUVHeight", "Sheet rows", "scalar", new float[1] { 2f }, "Frames down the picture", 1f, 64f),
		new VfxMaterialParam("ColorPower", "Contrast", "scalar", new float[1] { 1f }, "", 0f, 10f),
		new VfxMaterialParam("Desaturate", "Desaturate", "scalar", new float[1], "", 0f, 1f),
		new VfxMaterialParam("AlphaGlobal", "Opacity", "scalar", new float[1] { 1f }, "", 0f, 10f),
		new VfxMaterialParam("AlphaSoft", "Soft edges", "scalar", new float[1] { 0.5f }, "Fades where particles meet surfaces", 0f, 10f),
		new VfxMaterialParam("UseOneChannel", "Picture is a mask (red)", "toggle", new float[1], "The tint gives the color, the picture's red its opacity"),
		new VfxMaterialParam("EVCompensation", "Exposure (EV)", "scalar", new float[1], "", -10f, 20f)
	};

	public static readonly VfxMaterialParam[] MeshParams = new VfxMaterialParam[5]
	{
		new VfxMaterialParam("BaseColorScale", "Color", "color", new float[4] { 0.42f, 0.4f, 0.38f, 1f }),
		new VfxMaterialParam("RoughnessScale", "Roughness", "scalar", new float[1] { 0.8f }, "", 0f, 1f),
		new VfxMaterialParam("MetalnessScale", "Metalness", "scalar", new float[1], "", 0f, 1f),
		new VfxMaterialParam("EmissiveColor", "Glow color", "color", new float[4] { 0f, 0f, 0f, 1f }),
		new VfxMaterialParam("EmissiveEV", "Glow (EV)", "scalar", new float[1], "", -4f, 12f)
	};

	public static readonly (string Path, string Label, FxShader Shader, int Columns, int Rows)[] SuggestedTextures = new (string, string, FxShader, int, int)[16]
	{
		("base\\fx\\_textures\\fire\\fx_gasalin_fire_detail_big_8x8.xbm", "Fire, big flames", FxShader.Blackbody, 8, 8),
		("base\\fx\\_textures\\fire\\fx_fire_dense_8x8.xbm", "Fire, dense", FxShader.Blackbody, 8, 8),
		("base\\fx\\_textures\\fire\\fx_explosion_v001_8x8_d.xbm", "Explosion", FxShader.Blackbody, 8, 8),
		("base\\fx\\_textures\\smoke\\fx_smoke_medium_8x8_d.xbm", "Smoke", FxShader.Blackbody, 8, 8),
		("base\\fx\\_textures\\smoke\\fx_smoke_puff_8x8.xbm", "Smoke puff", FxShader.Blackbody, 8, 8),
		("base\\fx\\_textures\\smoke\\fx_vent_steam__8x8.xbm", "Steam", FxShader.Blackbody, 8, 8),
		("base\\fx\\_textures\\sparks\\fx_sparks_motion_blur_01_2x2_d.xbm", "Sparks (streaks)", FxShader.Generic, 2, 2),
		("base\\fx\\_textures\\sparks\\fx_sparks_round_01_2x2_d.xbm", "Sparks (round)", FxShader.Generic, 2, 2),
		("base\\fx\\_textures\\flares\\fx_round_flare_01_d.xbm", "Glow", FxShader.Generic, 1, 1),
		("base\\fx\\_textures\\flares\\flare_intense_center.xbm", "Bright core", FxShader.Generic, 1, 1),
		("base\\fx\\_textures\\flares\\fx_anamorphic_flare_01_d.xbm", "Lens streak", FxShader.Generic, 1, 1),
		("base\\fx\\_textures\\masks\\shapes\\fx_circle_01_d.xbm", "Ring", FxShader.Generic, 1, 1),
		("base\\fx\\_textures\\masks\\shapes\\hexagon_tile.xbm", "Hexagons", FxShader.Generic, 1, 1),
		("base\\fx\\_textures\\electricity\\fx_electric_spark_tiny_2x2_d.xbm", "Electric sparks", FxShader.Generic, 2, 2),
		("base\\fx\\_textures\\dust\\fx_dust_motes_round_01_2x2_d.xbm", "Dust motes", FxShader.Generic, 2, 2),
		("base\\fx\\_textures\\masks\\noise\\fx_starfield.xbm", "Star field", FxShader.Generic, 1, 1)
	};

	public static string DefaultTemplate(FxShader shader, FxDrawer drawer)
	{
		if (drawer != FxDrawer.Mesh)
		{
			switch (shader)
			{
			default:
				return "base\\fx\\shaders\\particles_generic_expanded.mt";
			case FxShader.Blackbody:
				return "base\\fx\\shaders\\blackbodyradiation.mt";
			case FxShader.Mesh:
				break;
			}
		}
		return "engine\\materials\\metal_base.remt";
	}

	private static VfxParam V(string key, string label, VfxSlot slot, int channels, VfxValue value, string hint = "", bool color = false, string unit = "")
	{
		return new VfxParam(key, label, VfxParamType.Value, slot, channels, null, hint, -100000f, 100000f, color, unit)
		{
			DefaultValue = value
		};
	}

	private static VfxParam N(string key, string label, VfxSlot slot, float value, float min, float max, string hint = "", string unit = "")
	{
		return new VfxParam(key, label, VfxParamType.Number, slot, 1, new float[1] { value }, hint, min, max, Color: false, unit);
	}

	private static VfxParam T(string key, string label, VfxSlot slot, bool on, string hint = "")
	{
		return new VfxParam(key, label, VfxParamType.Toggle, slot, 1, new float[1] { on ? 1 : 0 }, hint, 0f, 1f);
	}

	public static bool Has(FxModuleKind kind)
	{
		return ByKind.ContainsKey(kind);
	}

	public static VfxModuleDef Module(FxModuleKind kind)
	{
		if (!ByKind.TryGetValue(kind, out VfxModuleDef value))
		{
			throw new ArgumentException("No such module: " + kind);
		}
		return value;
	}

	public static VfxModuleDef? Module(string key)
	{
		if (!ByKey.TryGetValue(key, out VfxModuleDef value))
		{
			if (!Enum.TryParse<FxModuleKind>(key, ignoreCase: true, out var result) || !ByKind.TryGetValue(result, out value))
			{
				return null;
			}
			return value;
		}
		return value;
	}

	public static VfxMaterialParam[] MaterialParams(FxShader shader)
	{
		return shader switch
		{
			FxShader.Blackbody => BlackbodyParams, 
			FxShader.Mesh => MeshParams, 
			_ => GenericParams, 
		};
	}

	public static string[] TextureSlots(FxShader shader)
	{
		return shader switch
		{
			FxShader.Blackbody => new string[2] { "FireScatterAlpha", "MaskTexture" }, 
			FxShader.Generic => new string[3] { "Diffuse", "AlphaMask", "Distortion" }, 
			_ => Array.Empty<string>(), 
		};
	}

	public static string TextureLabel(string slot)
	{
		return slot switch
		{
			"FireScatterAlpha" => "Fire picture (R heat, G scatter, B shade, A opacity)", 
			"MaskTexture" => "Mask", 
			"Diffuse" => "Picture", 
			"AlphaMask" => "Opacity mask", 
			"Distortion" => "Distortion", 
			_ => slot, 
		};
	}

	public static FxModule ToFx(VfxModule m, uint seed)
	{
		VfxModuleDef def = m.Def;
		int sides = (int)((Flag(VfxSlot.SidePositiveX, fallback: true) ? 1u : 0u) | (uint)(Flag(VfxSlot.SideNegativeX, fallback: true) ? 2 : 0) | (uint)(Flag(VfxSlot.SidePositiveY, fallback: true) ? 4 : 0) | (uint)(Flag(VfxSlot.SideNegativeY, fallback: true) ? 8 : 0) | (uint)(Flag(VfxSlot.SidePositiveZ, fallback: true) ? 16 : 0)) | (Flag(VfxSlot.SideNegativeZ, fallback: true) ? 32 : 0);
		Matrix4x4 frame = Matrix4x4.Identity;
		VfxParam vfxParam = def.Params.FirstOrDefault((VfxParam p) => p.Slot == VfxSlot.CircleNormal);
		if ((object)vfxParam != null)
		{
			frame = CircleFrame(new Vector3(m.Number(vfxParam.Key), m.Number(vfxParam.Key, 1), m.Number(vfxParam.Key, 2)));
		}
		return new FxModule
		{
			Kind = m.Kind,
			A = Value(VfxSlot.A),
			B = Value(VfxSlot.B),
			C = Value(VfxSlot.C),
			Scale = Number(VfxSlot.Scale, 1f),
			WorldSpace = Flag(VfxSlot.WorldSpace, fallback: false),
			Modulate = Flag(VfxSlot.Modulate, fallback: true),
			Absolute = Flag(VfxSlot.Absolute, fallback: false),
			SurfaceOnly = Flag(VfxSlot.SurfaceOnly, fallback: false),
			Outward = Flag(VfxSlot.Outward, fallback: false),
			BySpeed = Flag(VfxSlot.BySpeed, fallback: false),
			Interval = Number(VfxSlot.Interval, 0f),
			Duration = Number(VfxSlot.Duration, 0f),
			ToPosition = Flag(VfxSlot.ToPosition, fallback: false),
			Distances = new Vector4(Number(VfxSlot.NearStart, 0f), Number(VfxSlot.NearEnd, 0f), Number(VfxSlot.FarStart, 0f), Number(VfxSlot.FarEnd, 0f)),
			Multipliers = new Vector2(Number(VfxSlot.NearMultiplier, 1f), Number(VfxSlot.FarMultiplier, 1f)),
			Sides = sides,
			Frame = frame,
			Seed = seed
		};
		bool Flag(VfxSlot slot, bool fallback)
		{
			VfxParam vfxParam2 = def.Params.FirstOrDefault((VfxParam x) => x.Slot == slot && x.Type == VfxParamType.Toggle);
			if ((object)vfxParam2 != null)
			{
				return m.Flag(vfxParam2.Key);
			}
			return fallback;
		}
		float Number(VfxSlot slot, float fallback)
		{
			VfxParam vfxParam2 = def.Params.FirstOrDefault((VfxParam x) =>
			{
				bool flag = x.Slot == slot;
				if (flag)
				{
					VfxParamType type = x.Type;
					bool flag2 = (uint)(type - 1) <= 1u;
					flag = flag2;
				}
				return flag;
			});
			if ((object)vfxParam2 != null)
			{
				return m.Number(vfxParam2.Key);
			}
			return fallback;
		}
		FxValue Value(VfxSlot slot)
		{
			VfxParam vfxParam2 = def.Params.FirstOrDefault((VfxParam x) => x.Slot == slot && x.Type == VfxParamType.Value);
			if ((object)vfxParam2 != null)
			{
				return m.Value(vfxParam2.Key).ToFx(vfxParam2.Channels);
			}
			return FxValue.Zero;
		}
	}

	public static VfxModule FromFx(FxModule f)
	{
		VfxModule vfxModule = new VfxModule(f.Kind);
		if (!Has(f.Kind))
		{
			return vfxModule;
		}
		VfxParam[] array = vfxModule.Def.Params;
		foreach (VfxParam vfxParam in array)
		{
			string key;
			switch (vfxParam.Type)
			{
			case VfxParamType.Value:
			{
				Dictionary<string, VfxValue> values = vfxModule.Values;
				key = vfxParam.Key;
				values[key] = VfxValue.FromFx(vfxParam.Slot switch
				{
					VfxSlot.A => f.A, 
					VfxSlot.B => f.B, 
					_ => f.C, 
				}, vfxParam.Channels);
				continue;
			}
			case VfxParamType.Toggle:
			{
				Dictionary<string, bool> flags = vfxModule.Flags;
				key = vfxParam.Key;
				bool value2;
				switch (vfxParam.Slot)
				{
				case VfxSlot.WorldSpace:
					value2 = f.WorldSpace;
					break;
				case VfxSlot.Modulate:
					value2 = f.Modulate;
					break;
				case VfxSlot.Absolute:
					value2 = f.Absolute;
					break;
				case VfxSlot.SurfaceOnly:
					value2 = f.SurfaceOnly;
					break;
				case VfxSlot.Outward:
					value2 = f.Outward;
					break;
				case VfxSlot.BySpeed:
					value2 = f.BySpeed;
					break;
				case VfxSlot.ToPosition:
					value2 = f.ToPosition;
					break;
				case VfxSlot.SidePositiveX:
					value2 = (f.Sides & 1) != 0;
					break;
				case VfxSlot.SideNegativeX:
					value2 = (f.Sides & 2) != 0;
					break;
				case VfxSlot.SidePositiveY:
					value2 = (f.Sides & 4) != 0;
					break;
				case VfxSlot.SideNegativeY:
					value2 = (f.Sides & 8) != 0;
					break;
				case VfxSlot.SidePositiveZ:
					value2 = (f.Sides & 0x10) != 0;
					break;
				case VfxSlot.SideNegativeZ:
					value2 = (f.Sides & 0x20) != 0;
					break;
				default:
				{
					float[] array2 = vfxParam.Default;
					value2 = array2 != null && array2.Length >= 1 && array2[0] > 0.5f;
					break;
				}
				}
				flags[key] = value2;
				continue;
			}
			case VfxParamType.Vector:
				if (vfxParam.Slot == VfxSlot.CircleNormal)
				{
					Vector3 value = new Vector3(f.Frame.M31, f.Frame.M32, f.Frame.M33);
					if (value.LengthSquared() < 1E-06f)
					{
						value = Vector3.Cross(new Vector3(f.Frame.M11, f.Frame.M12, f.Frame.M13), new Vector3(f.Frame.M21, f.Frame.M22, f.Frame.M23));
					}
					value = ((value.LengthSquared() > 1E-06f) ? Vector3.Normalize(value) : Vector3.UnitZ);
					vfxModule.Numbers[vfxParam.Key] = new float[3] { value.X, value.Y, value.Z };
					continue;
				}
				break;
			}
			Dictionary<string, float[]> numbers = vfxModule.Numbers;
			key = vfxParam.Key;
			float num = vfxParam.Slot switch
			{
				VfxSlot.Scale => f.Scale, 
				VfxSlot.Interval => f.Interval, 
				VfxSlot.Duration => f.Duration, 
				VfxSlot.NearStart => f.Distances.X, 
				VfxSlot.NearEnd => f.Distances.Y, 
				VfxSlot.FarStart => f.Distances.Z, 
				VfxSlot.FarEnd => f.Distances.W, 
				VfxSlot.NearMultiplier => f.Multipliers.X, 
				VfxSlot.FarMultiplier => f.Multipliers.Y, 
				_ => vfxParam.Default[0], 
			};
			numbers[key] = new float[1] { num };
		}
		vfxModule.Validate();
		return vfxModule;
	}

	public static Matrix4x4 CircleFrame(Vector3 normal)
	{
		normal = ((normal.LengthSquared() > 1E-06f) ? Vector3.Normalize(normal) : Vector3.UnitZ);
		Vector3 vector = ((MathF.Abs(normal.Z) < 0.9f) ? Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, normal)) : Vector3.UnitX);
		if (MathF.Abs(normal.Z) >= 0.9f && normal.Z < 0f)
		{
			vector = -vector;
		}
		Vector3 vector2 = Vector3.Cross(normal, vector);
		return new Matrix4x4(vector.X, vector.Y, vector.Z, 0f, vector2.X, vector2.Y, vector2.Z, 0f, normal.X, normal.Y, normal.Z, 0f, 0f, 0f, 0f, 1f);
	}
}
