// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Fx;

public static class VfxCompiler
{
	public static FxSystem ToSystem(VfxAsset asset, bool editor = false)
	{
		bool flag = editor && asset.Emitters.Any((VfxEmitter e) => e.Solo && e.Enabled);
		List<FxEmitter> list = new List<FxEmitter>();
		for (int num = 0; num < asset.Emitters.Count; num++)
		{
			VfxEmitter vfxEmitter = asset.Emitters[num];
			if (vfxEmitter.Enabled && (!flag || vfxEmitter.Solo))
			{
				list.Add(ToEmitter(vfxEmitter, (uint)(num * 7919 + 17)));
			}
		}
		return new FxSystem
		{
			Path = VfxPaths.Particle(IdOr(asset)),
			Emitters = list.ToArray(),
			Prewarm = asset.Prewarm,
			AutoHideDistance = asset.AutoHideDistance,
			Bounds = Bounds(asset)
		};
	}

	public static FxEffect ToEffect(VfxAsset asset)
	{
		float item = ((asset.LoopEnd > asset.LoopStart) ? asset.LoopEnd : asset.Length);
		return new FxEffect
		{
			Path = VfxPaths.Effect(IdOr(asset)),
			Length = asset.Length,
			Loop = (asset.Loop ? new (float, float)?((asset.LoopStart, item)) : (((float, float)?)null)),
			Particles = new FxEffectParticles[1]
			{
				new FxEffectParticles
				{
					System = VfxPaths.Particle(IdOr(asset)),
					Begin = 0f,
					Duration = 0f
				}
			},
			Sounds = (from s in asset.Sounds
				where s.Event.Length > 0
				select new FxEffectSound
				{
					Event = s.Event,
					Begin = s.Begin
				}).ToArray(),
			Lights = (from l in asset.Lights
				where l.Enabled
				select new FxEffectLight
				{
					Begin = l.Begin,
					Duration = ((l.Duration > 0f) ? l.Duration : MathF.Max(0f, asset.Length - l.Begin)),
					Offset = new Vector3(l.Offset[0], l.Offset[1], l.Offset[2]),
					Color = new Vector3(l.Color[0], l.Color[1], l.Color[2]),
					Radius = l.Radius.ToFx(1),
					Intensity = l.Intensity.ToFx(1),
					Ev = l.Ev
				}).ToArray()
		};
	}

	private static string IdOr(VfxAsset asset)
	{
		if (asset.Id.Length <= 0)
		{
			return "unsaved";
		}
		return asset.Id;
	}

	public static FxEmitter ToEmitter(VfxEmitter e, uint seed)
	{
		VfxRenderer renderer = e.Renderer;
		FxMaterial fxMaterial = new FxMaterial
		{
			Shader = ((renderer.Drawer == FxDrawer.Mesh) ? FxShader.Mesh : renderer.Shader),
			Template = renderer.TemplatePath
		};
		string key;
		foreach (KeyValuePair<string, float> scalar in renderer.Scalars)
		{
			scalar.Deconstruct(out key, out var value);
			string key2 = key;
			float value2 = value;
			fxMaterial.Scalars[key2] = value2;
		}
		foreach (KeyValuePair<string, float[]> vector in renderer.Vectors)
		{
			vector.Deconstruct(out key, out var value3);
			string key3 = key;
			float[] array = value3;
			fxMaterial.Vectors[key3] = new Vector4(array[0], array[1], array[2], (array.Length > 3) ? array[3] : 1f);
		}
		foreach (KeyValuePair<string, string> texture in renderer.Textures)
		{
			texture.Deconstruct(out key, out var value4);
			string key4 = key;
			string value5 = value4;
			fxMaterial.Textures[key4] = value5;
		}
		int index = 0;
		return new FxEmitter
		{
			Name = e.Name,
			Drawer = renderer.Drawer,
			PivotOffset = renderer.PivotOffset,
			StretchPerVelocity = ((renderer.Drawer == FxDrawer.MotionBlur) ? renderer.StretchPerVelocity : 0f),
			Orientation = new Vector3(renderer.Orientation[0], renderer.Orientation[1], renderer.Orientation[2]),
			Meshes = ((renderer.Drawer == FxDrawer.Mesh) ? renderer.Meshes.ToArray() : Array.Empty<string>()),
			MeshOrientation = renderer.MeshOrientation,
			Material = fxMaterial,
			MaxParticles = e.MaxParticles,
			Loops = e.Loops,
			Duration = e.Duration,
			DurationLow = e.DurationLow,
			Delay = e.Delay,
			DelayLow = e.DelayLow,
			DelayOnce = e.DelayOnce,
			BirthRate = e.SpawnRate.ToFx(1),
			Bursts = e.Bursts.Select((VfxBurst b) => new FxBurst(b.Time, b.Count, b.TimeRange, b.Repeat)).ToArray(),
			InitialParticles = e.InitialParticles,
			Local = e.Local,
			SubFrameEmission = e.SubFrameEmission,
			Sorted = e.Sorted,
			TexturesPerUnit = renderer.TexturesPerUnit,
			Modules = (from m in e.Modules
				where m.Enabled
				select VfxCatalog.ToFx(m, seed + (uint)(index++ * 131))).ToArray()
		};
	}

	public static Bounds3 Bounds(VfxAsset asset)
	{
		float x = 0.5f;
		foreach (VfxEmitter item in asset.Emitters.Where((VfxEmitter e) => e.Enabled))
		{
			float num = 1f;
			float num2 = 0f;
			float num3 = 0f;
			float num4 = 0.5f;
			float num5 = 0f;
			foreach (VfxModule item2 in item.Modules.Where((VfxModule m) => m.Enabled))
			{
				switch (item2.Kind)
				{
				case FxModuleKind.LifeTime:
					num = MathF.Max(0.01f, item2.Value("lifetime").Magnitude(1));
					break;
				case FxModuleKind.Velocity:
					num2 += item2.Value("velocity").Magnitude(3) * MathF.Abs(item2.Number("scale")) * 1.75f;
					break;
				case FxModuleKind.SpawnSphere:
					num3 = MathF.Max(num3, item2.Value("outer_radius").Magnitude(1));
					if (item2.Flag("outward"))
					{
						num2 += item2.Value("outward_speed").Magnitude(1);
					}
					break;
				case FxModuleKind.SpawnCircle:
					num3 = MathF.Max(num3, item2.Value("outer_radius").Magnitude(1));
					break;
				case FxModuleKind.SpawnBox:
					num3 = MathF.Max(num3, item2.Value("extents").Magnitude(3) * 1.75f);
					break;
				case FxModuleKind.Position:
					num3 += item2.Value("offset").Magnitude(3) * 1.75f;
					break;
				case FxModuleKind.Size:
					num4 = MathF.Max(num4, item2.Value("size").Magnitude(3) * MathF.Max(item2.Number("scale"), 0f));
					break;
				case FxModuleKind.Acceleration:
					num5 += item2.Value("direction").Magnitude(3) * item2.Value("strength").Magnitude(1);
					break;
				}
			}
			x = MathF.Max(x, num3 + num2 * num + 0.5f * num5 * num * num + num4 * 2f);
		}
		x = MathF.Min(x, 500f);
		return new Bounds3(new Vector3(0f - x), new Vector3(x));
	}

	public static VfxAsset FromGame(FxSystem system, string name, string source)
	{
		VfxAsset vfxAsset = new VfxAsset
		{
			Name = name,
			Source = source,
			Prewarm = system.Prewarm,
			AutoHideDistance = system.AutoHideDistance,
			Loop = !system.OneShot,
			Length = 2f
		};
		FxEmitter[] emitters = system.Emitters;
		foreach (FxEmitter e in emitters)
		{
			vfxAsset.Emitters.Add(FromEmitter(e));
		}
		if (system.OneShot)
		{
			vfxAsset.Length = MathF.Max(1f, system.Emitters.Max((FxEmitter fxEmitter) => fxEmitter.Delay + fxEmitter.Duration * MathF.Max(1f, fxEmitter.Loops)) + LongestLife(system));
		}
		return vfxAsset.Validated();
	}

	public static VfxAsset FromGame(FxEffect effect, Func<string, FxSystem?> systems, string name)
	{
		VfxAsset vfxAsset = new VfxAsset
		{
			Name = name,
			Source = "game:" + effect.Path,
			Length = effect.Length,
			Loop = effect.Loop.HasValue,
			LoopStart = (effect.Loop?.Start ?? 0f),
			LoopEnd = (effect.Loop?.End ?? 0f)
		};
		FxEffectParticles[] particles = effect.Particles;
		foreach (FxEffectParticles fxEffectParticles in particles)
		{
			FxSystem fxSystem = systems(fxEffectParticles.System);
			if (fxSystem == null)
			{
				continue;
			}
			vfxAsset.Prewarm = MathF.Max(vfxAsset.Prewarm, fxSystem.Prewarm);
			FxEmitter[] emitters = fxSystem.Emitters;
			for (int j = 0; j < emitters.Length; j++)
			{
				VfxEmitter vfxEmitter = FromEmitter(emitters[j]);
				vfxEmitter.Delay += fxEffectParticles.Begin;
				vfxEmitter.Name = vfxAsset.UniqueEmitterName(vfxEmitter.Name);
				vfxAsset.Emitters.Add(vfxEmitter);
				if (vfxAsset.Emitters.Count >= 32)
				{
					break;
				}
			}
		}
		FxEffectSound[] sounds = effect.Sounds;
		foreach (FxEffectSound fxEffectSound in sounds)
		{
			vfxAsset.Sounds.Add(new VfxSound
			{
				Event = fxEffectSound.Event,
				Begin = fxEffectSound.Begin
			});
		}
		FxEffectLight[] lights = effect.Lights;
		foreach (FxEffectLight fxEffectLight in lights)
		{
			vfxAsset.Lights.Add(new VfxLight
			{
				Begin = fxEffectLight.Begin,
				Duration = fxEffectLight.Duration,
				Offset = new float[3]
				{
					fxEffectLight.Offset.X,
					fxEffectLight.Offset.Y,
					fxEffectLight.Offset.Z
				},
				Color = new float[3]
				{
					fxEffectLight.Color.X,
					fxEffectLight.Color.Y,
					fxEffectLight.Color.Z
				},
				Radius = VfxValue.FromFx(fxEffectLight.Radius, 1),
				Intensity = VfxValue.FromFx(fxEffectLight.Intensity, 1),
				Ev = fxEffectLight.Ev
			});
		}
		return vfxAsset.Validated();
	}

	private static float LongestLife(FxSystem system)
	{
		float x = 1f;
		FxEmitter[] emitters = system.Emitters;
		for (int i = 0; i < emitters.Length; i++)
		{
			FxModule[] modules = emitters[i].Modules;
			foreach (FxModule fxModule in modules)
			{
				if (fxModule.Kind == FxModuleKind.LifeTime)
				{
					x = MathF.Max(x, fxModule.A.Magnitude());
				}
			}
		}
		return MathF.Min(x, 30f);
	}

	public static VfxEmitter FromEmitter(FxEmitter e)
	{
		VfxRenderer vfxRenderer = new VfxRenderer();
		vfxRenderer.Drawer = e.Drawer;
		vfxRenderer.Shader = e.Material.Shader;
		vfxRenderer.Template = e.Material.Template;
		vfxRenderer.PivotOffset = e.PivotOffset;
		vfxRenderer.StretchPerVelocity = e.StretchPerVelocity;
		vfxRenderer.Orientation = new float[3]
		{
			e.Orientation.X,
			e.Orientation.Y,
			e.Orientation.Z
		};
		vfxRenderer.Meshes = e.Meshes.ToList();
		vfxRenderer.MeshOrientation = e.MeshOrientation;
		vfxRenderer.TexturesPerUnit = e.TexturesPerUnit;
		VfxRenderer vfxRenderer2 = vfxRenderer;
		string key;
		foreach (KeyValuePair<string, float> scalar in e.Material.Scalars)
		{
			scalar.Deconstruct(out key, out var value);
			string key2 = key;
			float value2 = value;
			vfxRenderer2.Scalars[key2] = value2;
		}
		foreach (KeyValuePair<string, Vector4> vector2 in e.Material.Vectors)
		{
			vector2.Deconstruct(out key, out var value3);
			string key3 = key;
			Vector4 vector = value3;
			vfxRenderer2.Vectors[key3] = new float[4] { vector.X, vector.Y, vector.Z, vector.W };
		}
		foreach (KeyValuePair<string, string> texture in e.Material.Textures)
		{
			texture.Deconstruct(out key, out var value4);
			string key4 = key;
			string value5 = value4;
			vfxRenderer2.Textures[key4] = value5;
		}
		return new VfxEmitter
		{
			Name = ((e.Name.Length > 0) ? e.Name : "Emitter"),
			MaxParticles = e.MaxParticles,
			Loops = e.Loops,
			Duration = e.Duration,
			DurationLow = e.DurationLow,
			Delay = e.Delay,
			DelayLow = e.DelayLow,
			DelayOnce = e.DelayOnce,
			SpawnRate = VfxValue.FromFx(e.BirthRate, 1),
			Bursts = e.Bursts.Select((FxBurst b) => new VfxBurst
			{
				Time = b.Time,
				Count = b.Count,
				TimeRange = b.TimeRange,
				Repeat = b.Repeat
			}).ToList(),
			InitialParticles = e.InitialParticles,
			Local = e.Local,
			SubFrameEmission = e.SubFrameEmission,
			Sorted = e.Sorted,
			Renderer = vfxRenderer2,
			Modules = e.Modules.Where((FxModule m) => VfxCatalog.Has(m.Kind)).Select(VfxCatalog.FromFx).ToList()
		};
	}
}
