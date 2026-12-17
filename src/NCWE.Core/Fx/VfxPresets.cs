// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core.Fx;

public static class VfxPresets
{
	public sealed record Preset(string Key, string Label, string Glyph, string Description, Func<VfxEmitter> Make);

	public sealed record EffectPreset(string Key, string Label, string Glyph, string Description, Func<VfxAsset> Make);

	public static readonly Preset[] Emitters = new Preset[10]
	{
		new Preset("empty", "Empty sprite", "\ue7c3", "A plain emitter of glowing dots to start from.", Empty),
		new Preset("fire", "Fire", "\uecad", "Flames rising from a disc (blackbody fire).", Fire),
		new Preset("smoke", "Smoke", "\ue9ca", "Slow, growing puffs of smoke.", Smoke),
		new Preset("sparks", "Sparks", "\ue945", "Fast streaks thrown up and falling back.", Sparks),
		new Preset("embers", "Embers", "\ue7b5", "Small glowing points drifting up and flickering.", Embers),
		new Preset("glow", "Glow", "\ue706", "A soft halo of light that pulses.", Glow),
		new Preset("magic_burst", "Magic burst", "\ue734", "Bright particles thrown out of a sphere, once.", MagicBurst),
		new Preset("shockwave", "Shockwave ring", "\uea3a", "A flat ring that grows and fades on the ground.", Shockwave),
		new Preset("orbit_motes", "Floating motes", "\ue81e", "Points wandering around a centre: a magic aura.", Motes),
		new Preset("electric", "Electric crackle", "\ue945", "Short electric sparks around a point.", Electric)
	};

	public static readonly EffectPreset[] Effects = new EffectPreset[4]
	{
		new EffectPreset("empty", "Empty effect", "\ue7c3", "One emitter of glowing dots.", () => Asset("New effect", true, 2f, Empty())),
		new EffectPreset("campfire", "Campfire", "\uecad", "Fire, smoke and embers, looping.", () => Asset("Campfire", true, 4f, Fire(), Smoke(), Embers())),
		new EffectPreset("magic_orb", "Magic orb", "\ue706", "A glowing core with wandering motes: a spell in the hand or a projectile.", () =>
		{
			VfxAsset vfxAsset = Asset("Magic orb", true, 3f, Glow(), Motes(), Embers());
			vfxAsset.Emitters[2].Name = "Trail sparks";
			Tint(vfxAsset.Emitters[0], 0.35f, 0.7f, 1f);
			Tint(vfxAsset.Emitters[1], 0.5f, 0.85f, 1f);
			Tint(vfxAsset.Emitters[2], 0.4f, 0.75f, 1f);
			vfxAsset.Lights.Add(new VfxLight
			{
				Name = "Orb light",
				Color = new float[3] { 0.4f, 0.7f, 1f },
				Radius = VfxValue.Of(5f),
				Intensity = VfxValue.Of(1f),
				Ev = 3f,
				Offset = new float[3]
			});
			return vfxAsset;
		}),
		new EffectPreset("impact", "Spell impact", "\ue734", "A flash, a burst of sparks and a ring on the ground, once.", () =>
		{
			VfxAsset vfxAsset = Asset("Spell impact", false, 2.5f, Glow(), MagicBurst(), Shockwave(), Sparks());
			VfxEmitter vfxEmitter = vfxAsset.Emitters[0];
			vfxEmitter.Name = "Flash";
			vfxEmitter.Loops = 1;
			vfxEmitter.Duration = 0.1f;
			vfxEmitter.SpawnRate = VfxValue.Of(0f);
			int num = 1;
			List<VfxBurst> list = new List<VfxBurst>(num);
			CollectionsMarshal.SetCount(list, num);
			CollectionsMarshal.AsSpan(list)[0] = new VfxBurst
			{
				Time = 0f,
				Count = 3
			};
			vfxEmitter.Bursts = list;
			vfxEmitter.Find(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(0.25f, 0.35f));
			vfxEmitter.Find(FxModuleKind.Size).Set("size", VfxValue.Random(1.2f, 1.6f).AsUniform());
			VfxEmitter vfxEmitter2 = vfxAsset.Emitters[3];
			vfxEmitter2.Loops = 1;
			vfxEmitter2.Duration = 0.1f;
			vfxEmitter2.SpawnRate = VfxValue.Of(0f);
			num = 1;
			List<VfxBurst> list2 = new List<VfxBurst>(num);
			CollectionsMarshal.SetCount(list2, num);
			CollectionsMarshal.AsSpan(list2)[0] = new VfxBurst
			{
				Time = 0f,
				Count = 40
			};
			vfxEmitter2.Bursts = list2;
			vfxAsset.Lights.Add(new VfxLight
			{
				Name = "Flash light",
				Color = new float[3] { 1f, 0.8f, 0.5f },
				Duration = 0.6f,
				Radius = VfxValue.Of(8f),
				Intensity = VfxValue.Ramp(1f, 0f),
				Ev = 5f,
				Offset = new float[3] { 0f, 0f, 0.5f }
			});
			return vfxAsset;
		})
	};

	public static Preset? Emitter(string key)
	{
		return Emitters.FirstOrDefault((Preset p) => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
	}

	public static EffectPreset? Effect(string key)
	{
		return Effects.FirstOrDefault((EffectPreset p) => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
	}

	private static VfxAsset Asset(string name, bool loop, float length, params VfxEmitter[] emitters)
	{
		VfxAsset vfxAsset = new VfxAsset
		{
			Name = name,
			Loop = loop,
			Length = length
		};
		foreach (VfxEmitter vfxEmitter in emitters)
		{
			vfxEmitter.Name = vfxAsset.UniqueEmitterName(vfxEmitter.Name);
			vfxAsset.Emitters.Add(vfxEmitter);
		}
		return vfxAsset.Validated();
	}

	public static void Tint(VfxEmitter e, float r, float g, float b)
	{
		if (e.Renderer.Shader == FxShader.Generic)
		{
			e.Renderer.Vectors["Color"] = new float[4] { r, g, b, 1f };
		}
		else
		{
			(e.Find(FxModuleKind.Color) ?? Add(e, new VfxModule(FxModuleKind.Color))).Set("color", VfxValue.Of(r, g, b));
		}
	}

	private static VfxModule Add(VfxEmitter e, VfxModule m)
	{
		e.Modules.Add(m);
		return m;
	}

	private static VfxRenderer Generic(string texture, int columns, int rows, bool covers, float brightness, Vector3 tint, FxDrawer drawer = FxDrawer.Billboard)
	{
		VfxRenderer vfxRenderer = new VfxRenderer();
		vfxRenderer.Drawer = drawer;
		vfxRenderer.Shader = FxShader.Generic;
		vfxRenderer.Scalars = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
		{
			["AdditiveAlphaBlend"] = (covers ? 1 : 0),
			["ColorMultiplier"] = brightness,
			["SubUVWidth"] = columns,
			["SubUVHeight"] = rows,
			["AlphaSoft"] = 0.5f
		};
		vfxRenderer.Vectors = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase) { ["Color"] = new float[4] { tint.X, tint.Y, tint.Z, 1f } };
		vfxRenderer.Textures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Diffuse"] = texture };
		return vfxRenderer;
	}

	private static VfxRenderer Blackbody(string texture, int columns, int rows, bool covers, float temperature)
	{
		return new VfxRenderer
		{
			Drawer = FxDrawer.Billboard,
			Shader = FxShader.Blackbody,
			Scalars = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
			{
				["AdditiveAlphaBlend"] = (covers ? 1 : 0),
				["Temperature"] = temperature,
				["subUVWidth"] = columns,
				["subUVHeight"] = rows,
				["MultiplierExponent"] = 0.6f,
				["AlphaExponent"] = 1f,
				["maxAlpha"] = 1f,
				["SoftAlpha"] = 0.5f,
				["EatUpOrStraightAlpha"] = 1f,
				["NoAlphaOnTexture"] = ((!covers) ? 1 : 0)
			},
			Textures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["FireScatterAlpha"] = texture }
		};
	}

	public static VfxEmitter Empty()
	{
		VfxEmitter vfxEmitter = new VfxEmitter
		{
			Name = "Sprites",
			MaxParticles = 60,
			SpawnRate = VfxValue.Of(12f)
		};
		int num = 4;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(1f, 1.5f));
		span[1] = new VfxModule(FxModuleKind.Velocity).Set("velocity", VfxValue.Random(new Vector3(-0.3f, -0.3f, 0.6f), new Vector3(0.3f, 0.3f, 1.2f)));
		span[2] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.08f, 0.14f).AsUniform());
		span[3] = new VfxModule(FxModuleKind.AlphaOverLife);
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\flares\\fx_round_flare_01_d.xbm", 1, 1, covers: false, 4f, new Vector3(1f, 0.85f, 0.6f));
		return vfxEmitter;
	}

	public static VfxEmitter Fire()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Fire";
		vfxEmitter.MaxParticles = 24;
		vfxEmitter.SpawnRate = VfxValue.Of(9f);
		vfxEmitter.Local = true;
		int num = 11;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(0.8f, 1.2f));
		span[1] = new VfxModule(FxModuleKind.Rotation).Set("rotation", VfxValue.Random(-0.5f, 0.5f));
		span[2] = new VfxModule(FxModuleKind.RotationRate).Set("rate", VfxValue.Random(-0.02f, 0.02f));
		span[3] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.25f, 0.5f).AsUniform());
		span[4] = new VfxModule(FxModuleKind.SpawnCircle).Set("outer_radius", VfxValue.Of(0.2f)).Set("world_space", flag: true);
		span[5] = new VfxModule(FxModuleKind.Velocity).Set("velocity", VfxValue.Random(new Vector3(0f, 0f, 0.6f), new Vector3(0f, 0f, 1.4f))).Set("world_space", flag: true);
		span[6] = new VfxModule(FxModuleKind.Acceleration).Set("direction", VfxValue.Of(0f, 0f, 1f)).Set("strength", VfxValue.Of(1.5f)).Set("world_space", flag: true);
		span[7] = new VfxModule(FxModuleKind.ColorOverLife).Set("color", VfxValue.Curve((0f, new Vector3(0.2f, 1f, 1f)), (0.15f, new Vector3(1f, 1f, 1f)), (0.6f, new Vector3(0.8f, 1f, 1f)), (1f, new Vector3(0.1f, 1f, 1f))));
		span[8] = new VfxModule(FxModuleKind.SizeOverLife).Set("size", VfxValue.Ramp(0.85f, 0.8f).AsUniform()).Set("scale", 1.25f);
		span[9] = new VfxModule(FxModuleKind.TextureAnimation).Set("speed", VfxValue.Of(64f));
		span[10] = new VfxModule(FxModuleKind.Drag).Set("drag", VfxValue.Of(1f)).Set("scale", 1.5f);
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Blackbody("base\\fx\\_textures\\fire\\fx_gasalin_fire_detail_big_8x8.xbm", 8, 8, covers: false, 35f);
		return vfxEmitter;
	}

	public static VfxEmitter Smoke()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Smoke";
		vfxEmitter.MaxParticles = 40;
		vfxEmitter.SpawnRate = VfxValue.Of(5f);
		vfxEmitter.Sorted = true;
		int num = 12;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(3f, 4.5f));
		span[1] = new VfxModule(FxModuleKind.Position).Set("offset", VfxValue.Of(0f, 0f, 0.8f));
		span[2] = new VfxModule(FxModuleKind.SpawnSphere).Set("outer_radius", VfxValue.Of(0.25f));
		span[3] = new VfxModule(FxModuleKind.Velocity).Set("velocity", VfxValue.Random(new Vector3(-0.15f, -0.15f, 0.5f), new Vector3(0.15f, 0.15f, 0.9f))).Set("world_space", flag: true);
		span[4] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.35f, 0.5f).AsUniform());
		span[5] = new VfxModule(FxModuleKind.Rotation);
		span[6] = new VfxModule(FxModuleKind.RotationRate).Set("rate", VfxValue.Random(-0.05f, 0.05f));
		span[7] = new VfxModule(FxModuleKind.Color).Set("color", VfxValue.Of(0f, 0f, 1f));
		span[8] = new VfxModule(FxModuleKind.SizeOverLife).Set("size", VfxValue.Ramp(1f, 3.2f).AsUniform());
		span[9] = new VfxModule(FxModuleKind.AlphaOverLife).Set("alpha", VfxValue.Curve((0f, 0f), (0.2f, 0.55f), (1f, 0f)));
		span[10] = new VfxModule(FxModuleKind.TextureAnimation).Set("speed", VfxValue.Of(63f));
		span[11] = new VfxModule(FxModuleKind.Drag).Set("drag", VfxValue.Of(0.4f));
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Blackbody("base\\fx\\_textures\\smoke\\fx_smoke_medium_8x8_d.xbm", 8, 8, covers: true, 0f);
		return vfxEmitter;
	}

	public static VfxEmitter Sparks()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Sparks";
		vfxEmitter.MaxParticles = 120;
		vfxEmitter.SpawnRate = VfxValue.Of(40f);
		int num = 7;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(0.4f, 0.9f));
		span[1] = new VfxModule(FxModuleKind.Velocity).Set("velocity", VfxValue.Random(new Vector3(-2.5f, -2.5f, 2.5f), new Vector3(2.5f, 2.5f, 5.5f))).Set("world_space", flag: true);
		span[2] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.012f, 0.025f).AsUniform());
		span[3] = new VfxModule(FxModuleKind.Acceleration).Set("direction", VfxValue.Of(0f, 0f, -1f)).Set("strength", VfxValue.Of(9.8f)).Set("world_space", flag: true);
		span[4] = new VfxModule(FxModuleKind.Drag).Set("drag", VfxValue.Of(0.6f));
		span[5] = new VfxModule(FxModuleKind.AlphaOverLife).Set("alpha", VfxValue.Curve((0f, 1f), (0.7f, 1f), (1f, 0f)));
		span[6] = new VfxModule(FxModuleKind.ColorOverLife).Set("color", VfxValue.Curve((0f, new Vector3(1f, 0.95f, 0.8f)), (1f, new Vector3(1f, 0.35f, 0.05f))));
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\sparks\\fx_sparks_motion_blur_01_2x2_d.xbm", 2, 2, covers: false, 12f, new Vector3(1f, 0.8f, 0.5f), FxDrawer.MotionBlur);
		return vfxEmitter;
	}

	public static VfxEmitter Embers()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Embers";
		vfxEmitter.MaxParticles = 60;
		vfxEmitter.SpawnRate = VfxValue.Of(10f);
		int num = 7;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(1.5f, 3f));
		span[1] = new VfxModule(FxModuleKind.SpawnSphere).Set("outer_radius", VfxValue.Of(0.3f));
		span[2] = new VfxModule(FxModuleKind.Velocity).Set("velocity", VfxValue.Random(new Vector3(-0.2f, -0.2f, 0.5f), new Vector3(0.2f, 0.2f, 1.3f))).Set("world_space", flag: true);
		span[3] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.02f, 0.04f).AsUniform());
		span[4] = new VfxModule(FxModuleKind.VelocityTurbulize).Set("strength", VfxValue.Of(0.8f, 0.8f, 0.4f)).Set("interval", 0.25f).Set("duration", 0.25f);
		span[5] = new VfxModule(FxModuleKind.AlphaOverLife).Set("alpha", VfxValue.Curve((0f, 0f), (0.1f, 1f), (0.8f, 0.8f), (1f, 0f)));
		span[6] = new VfxModule(FxModuleKind.ColorOverLife).Set("color", VfxValue.Ramp(new Vector3(1f, 0.7f, 0.3f), new Vector3(1f, 0.25f, 0.05f)));
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\flares\\fx_round_flare_01_d.xbm", 1, 1, covers: false, 14f, new Vector3(1f, 0.6f, 0.25f));
		return vfxEmitter;
	}

	public static VfxEmitter Glow()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Glow";
		vfxEmitter.MaxParticles = 8;
		vfxEmitter.SpawnRate = VfxValue.Of(4f);
		vfxEmitter.Local = true;
		int num = 5;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(0.6f, 0.9f));
		span[1] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.35f, 0.5f).AsUniform());
		span[2] = new VfxModule(FxModuleKind.Rotation);
		span[3] = new VfxModule(FxModuleKind.SizeOverLife).Set("size", VfxValue.Curve((0f, 0.7f), (0.5f, 1f), (1f, 0.8f)).AsUniform());
		span[4] = new VfxModule(FxModuleKind.AlphaOverLife).Set("alpha", VfxValue.Curve((0f, 0f), (0.3f, 0.8f), (1f, 0f)));
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\flares\\fx_round_flare_01_d.xbm", 1, 1, covers: false, 6f, new Vector3(1f, 0.75f, 0.45f));
		return vfxEmitter;
	}

	public static VfxEmitter MagicBurst()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Burst";
		vfxEmitter.MaxParticles = 160;
		vfxEmitter.SpawnRate = VfxValue.Of(0f);
		vfxEmitter.Loops = 1;
		vfxEmitter.Duration = 0.2f;
		int num = 1;
		List<VfxBurst> list = new List<VfxBurst>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = new VfxBurst
		{
			Time = 0f,
			Count = 120
		};
		vfxEmitter.Bursts = list;
		num = 6;
		List<VfxModule> list2 = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list2, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list2);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(0.5f, 1.1f));
		span[1] = new VfxModule(FxModuleKind.SpawnSphere).Set("outer_radius", VfxValue.Of(0.15f)).Set("outward", flag: true).Set("outward_speed", VfxValue.Random(2f, 6f));
		span[2] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.05f, 0.1f).AsUniform());
		span[3] = new VfxModule(FxModuleKind.Drag).Set("drag", VfxValue.Of(3f));
		span[4] = new VfxModule(FxModuleKind.AlphaOverLife).Set("alpha", VfxValue.Curve((0f, 1f), (0.6f, 0.9f), (1f, 0f)));
		span[5] = new VfxModule(FxModuleKind.SizeOverLife).Set("size", VfxValue.Ramp(1f, 0.3f).AsUniform());
		vfxEmitter.Modules = list2;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\flares\\fx_round_flare_01_d.xbm", 1, 1, covers: false, 18f, new Vector3(0.55f, 0.8f, 1f));
		return vfxEmitter;
	}

	public static VfxEmitter Shockwave()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Shockwave";
		vfxEmitter.MaxParticles = 4;
		vfxEmitter.SpawnRate = VfxValue.Of(0f);
		vfxEmitter.Loops = 1;
		vfxEmitter.Duration = 0.2f;
		int num = 1;
		List<VfxBurst> list = new List<VfxBurst>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = new VfxBurst
		{
			Time = 0f,
			Count = 1
		};
		vfxEmitter.Bursts = list;
		num = 5;
		List<VfxModule> list2 = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list2, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list2);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Of(0.7f));
		span[1] = new VfxModule(FxModuleKind.Position).Set("offset", VfxValue.Of(0f, 0f, 0.05f));
		span[2] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Of(0.3f).AsUniform());
		span[3] = new VfxModule(FxModuleKind.SizeOverLife).Set("size", VfxValue.Curve((0f, 0.2f), (0.4f, 6f), (1f, 9f)).AsUniform());
		span[4] = new VfxModule(FxModuleKind.AlphaOverLife).Set("alpha", VfxValue.Curve((0f, 1f), (0.3f, 0.8f), (1f, 0f)));
		vfxEmitter.Modules = list2;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\masks\\shapes\\fx_circle_01_d.xbm", 1, 1, covers: false, 8f, new Vector3(0.55f, 0.8f, 1f), FxDrawer.EmitterOrientation);
		return vfxEmitter;
	}

	public static VfxEmitter Motes()
	{
		VfxEmitter vfxEmitter = new VfxEmitter();
		vfxEmitter.Name = "Motes";
		vfxEmitter.MaxParticles = 80;
		vfxEmitter.SpawnRate = VfxValue.Of(20f);
		vfxEmitter.Local = true;
		int num = 5;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(1.2f, 2f));
		span[1] = new VfxModule(FxModuleKind.SpawnSphere).Set("inner_radius", VfxValue.Of(0.15f)).Set("outer_radius", VfxValue.Of(0.35f));
		span[2] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.025f, 0.05f).AsUniform());
		span[3] = new VfxModule(FxModuleKind.Noise).Set("amplitude", VfxValue.Of(0.6f, 0.6f, 0.6f)).Set("frequency", VfxValue.Of(2f, 2f, 2f)).Set("change_rate", 1.5f);
		span[4] = new VfxModule(FxModuleKind.AlphaOverLife).Set("alpha", VfxValue.Curve((0f, 0f), (0.2f, 1f), (1f, 0f)));
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\flares\\fx_round_flare_01_d.xbm", 1, 1, covers: false, 16f, new Vector3(0.6f, 0.9f, 1f));
		return vfxEmitter;
	}

	public static VfxEmitter Electric()
	{
		VfxEmitter vfxEmitter = new VfxEmitter
		{
			Name = "Crackle",
			MaxParticles = 30,
			SpawnRate = VfxValue.Of(18f)
		};
		int num = 5;
		List<VfxModule> list = new List<VfxModule>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<VfxModule> span = CollectionsMarshal.AsSpan(list);
		span[0] = new VfxModule(FxModuleKind.LifeTime).Set("lifetime", VfxValue.Random(0.06f, 0.15f));
		span[1] = new VfxModule(FxModuleKind.SpawnSphere).Set("outer_radius", VfxValue.Of(0.4f));
		span[2] = new VfxModule(FxModuleKind.Size).Set("size", VfxValue.Random(0.08f, 0.2f).AsUniform());
		span[3] = new VfxModule(FxModuleKind.Rotation);
		span[4] = new VfxModule(FxModuleKind.TextureAnimation).Set("initial_frame", VfxValue.Random(0f, 4f)).Set("speed", VfxValue.Of(0f));
		vfxEmitter.Modules = list;
		vfxEmitter.Renderer = Generic("base\\fx\\_textures\\electricity\\fx_electric_spark_tiny_2x2_d.xbm", 2, 2, covers: false, 14f, new Vector3(0.5f, 0.75f, 1f));
		return vfxEmitter;
	}
}
