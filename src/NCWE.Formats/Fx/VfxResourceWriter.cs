// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Formats.CustomMeshes;
using SixLabors.ImageSharp;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

public static class VfxResourceWriter
{
	private sealed class Ruids(string seed)
	{
		private readonly HashSet<ulong> _used = new HashSet<ulong>();

		private int _n;

		public CRUID Next()
		{
			ulong num;
			do
			{
				num = CustomMeshInfo.Fnv1a64($"ncwe-vfx/{seed}/{_n++}") & 0x3FFFFFFFFFFFFFFFL;
			}
			while (num == 0L || !_used.Add(num));
			return num;
		}
	}

	public const string EmitterMaterial = "engine\\materials\\particles_generic.remt";

	public const int MaxTextureSide = 2048;

	private static readonly HashSet<string> ColorNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Albedo", "ArtifactColor", "Color", "ColorBlue", "ColorParam", "ColorThick", "ColorThin", "DarkSmoke", "DarkSmoke0", "DarkSmoke1",
		"EmissiveColor", "GlassSpecularColor", "GridColor", "LightSmoke", "LightSmoke0", "LightSmoke1", "Recolor", "ScatteringColorThick", "ScatteringColorThin", "Tint",
		"TintColor"
	};

	private static readonly HashSet<string> VectorNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"AlphaTexCoordSpeed", "BaseColorScale", "CoverAnimParams", "DistortTilingAndScrolling", "GlitchTexCoordSpeed", "MaskTilingAndSpeed", "MixAlpha", "NormalTilingAndScrolling", "RefractionTextureOffset", "RefractionTextureSpeed",
		"ShiftAnimParams", "ShiftCellSizeDepth", "SignalFrequencyParams", "StencilOffset", "TexCoordDistortSpeed", "TexCoordDtortScale", "TexCoordDtortSpeed", "TexCoordScale", "TexCoordSpeed", "VectorColor"
	};

	public static IReadOnlyList<CookedFile> Cook(VfxAsset asset, Func<string, byte[]?> texturePng, List<string>? notes = null)
	{
		ArgumentNullException.ThrowIfNull(asset, "asset");
		ArgumentNullException.ThrowIfNull(texturePng, "texturePng");
		asset = asset.Clone();
		if (asset.Id.Length == 0)
		{
			Note("The effect has no library id: written as \"unsaved\".");
		}
		else if (!CustomMeshPaths.IsValidId(asset.Id))
		{
			Note("The id \"" + asset.Id + "\" is not a valid depot name.");
		}
		FxSystem fxSystem = VfxCompiler.ToSystem(asset);
		FxEffect fxEffect = VfxCompiler.ToEffect(asset);
		List<CookedFile> list = new List<CookedFile>
		{
			new CookedFile(fxSystem.Path, CustomCr2w.Write(BuildSystem(fxSystem, Note))),
			new CookedFile(fxEffect.Path, CustomCr2w.Write(BuildEffect(fxEffect, asset.Id)))
		};
		if (fxSystem.Emitters.Length == 0)
		{
			Note("No enabled emitter: the particle system is empty.");
		}
		foreach (string item in (from n in fxSystem.Emitters.SelectMany((FxEmitter e) => e.Material.Textures.Values).Select(VfxPaths.TextureName)
			where n != null
			select (n)).Distinct(StringComparer.Ordinal))
		{
			byte[] array = texturePng(item);
			if (array == null)
			{
				Note($"Picture \"{item}\" is missing from the library: {VfxPaths.Texture(item)} is referenced but not written.");
				continue;
			}
			try
			{
				list.Add(new CookedFile(VfxPaths.Texture(item), CustomCr2w.Write(BuildTexture(TextureFiles.Load(array)))));
			}
			catch (Exception ex) when ((ex is ArgumentException || ex is InvalidDataException || ex is NotSupportedException || ex is ImageFormatException) ? true : false)
			{
				Note($"Picture \"{item}\" could not be read ({ex.Message}): not written.");
			}
		}
		return list;
		void Note(string text)
		{
			if (notes != null && !notes.Contains(text))
			{
				notes.Add(text);
			}
		}
	}

	public static CBitmapTexture BuildTexture(RgbaImage image)
	{
		CBitmapTexture cBitmapTexture = XbmWriter.Build(TextureFiles.Fit(image, 2048), TextureKind.ColorAlpha);
		cBitmapTexture.Setup.IsGamma = false;
		return cBitmapTexture;
	}

	public static CParticleSystem BuildSystem(FxSystem system, Action<string>? note = null)
	{
		Bounds3 bounds = system.Bounds;
		CParticleSystem cParticleSystem = new CParticleSystem
		{
			PrewarmingTime = system.Prewarm,
			AutoHideDistance = system.AutoHideDistance,
			AutoHideRange = 0f,
			LastLODFadeoutRange = 10f,
			RenderingPlane = Enums.ERenderingPlane.RPl_Scene,
			CookingPlatform = Enums.ECookingPlatform.PLATFORM_PC,
			BoundingBox = new Box
			{
				Min = new WolvenKit.RED4.Types.Vector4
				{
					X = bounds.Min.X,
					Y = bounds.Min.Y,
					Z = bounds.Min.Z,
					W = 1f
				},
				Max = new WolvenKit.RED4.Types.Vector4
				{
					X = bounds.Max.X,
					Y = bounds.Max.Y,
					Z = bounds.Max.Z,
					W = 1f
				}
			}
		};
		FxEmitter[] emitters = system.Emitters;
		foreach (FxEmitter e in emitters)
		{
			cParticleSystem.Emitters.Add(new CHandle<CParticleEmitter>(BuildEmitter(e, system.AutoHideDistance, note)));
		}
		return cParticleSystem;
	}

	public static CParticleEmitter BuildEmitter(FxEmitter e, float autoHideDistance, Action<string>? note = null)
	{
		string text = "Emitter \"" + e.Name + "\"";
		if (e.Loops > 127)
		{
			note?.Invoke($"{text}: {e.Loops} cycles written as {sbyte.MaxValue} (the game's limit).");
		}
		if (e.InitialParticles > 255)
		{
			note?.Invoke($"{text}: {e.InitialParticles} initial particles written as {byte.MaxValue} (the game's limit).");
		}
		CParticleEmitter cParticleEmitter = new CParticleEmitter
		{
			EditorName = e.Name,
			IsEnabled = true,
			MaxParticles = (ushort)Math.Clamp(e.MaxParticles, 1, 65535),
			EmitterLoops = (sbyte)Math.Clamp(e.Loops, 0, 127),
			InitialParticleCount = (byte)Math.Clamp(e.InitialParticles, 0, 255),
			KeepSimulationLocal = e.Local,
			UseSubFrameEmission = e.SubFrameEmission,
			DiffuseWrapFactor = 0.65f,
			BackLightingFactor = 0.5f,
			RenderObjectType = Enums.ERenderObjectType.ROT_Particle,
			EnvColorGroup = Enums.EEnvColorGroup.ECG_Default,
			EmitterGroup = Enums.EEmitterGroup.EG_Default,
			Color = new HDRColor
			{
				Red = 1f,
				Green = 1f,
				Blue = 1f,
				Alpha = 1f
			},
			Size = 1f,
			Density = 1f,
			Falloff = 1f,
			NoiseScale = 1f,
			Material = new CResourceReference<IMaterial>("engine\\materials\\particles_generic.remt"),
			ParticleDrawer = new CHandle<IParticleDrawer>(VfxResourceModules.Drawer(e))
		};
		FxModule[] modules = e.Modules;
		for (int i = 0; i < modules.Length; i++)
		{
			IParticleModule particleModule = VfxResourceModules.Module(modules[i], note, text);
			if (particleModule != null)
			{
				cParticleEmitter.Modules.Add(new CHandle<IParticleModule>(particleModule));
			}
		}
		SParticleEmitterLODLevel sParticleEmitterLODLevel = new SParticleEmitterLODLevel
		{
			EmitterDurationSettings = new EmitterDurationSettings
			{
				EmitterDuration = e.Duration,
				EmitterDurationLow = ((e.DurationLow >= 0f) ? e.DurationLow : 0f),
				UseEmitterDurationRange = (e.DurationLow >= 0f)
			},
			EmitterDelaySettings = new EmitterDelaySettings
			{
				EmitterDelay = e.Delay,
				EmitterDelayLow = ((e.DelayLow >= 0f) ? e.DelayLow : 0f),
				UseEmitterDelayRange = (e.DelayLow >= 0f),
				UseEmitterDelayOnce = e.DelayOnce
			},
			BirthRate = new CHandle<IEvaluatorFloat>(VfxResourceModules.Float(e.BirthRate)),
			SortingMode = (e.Sorted ? Enums.rendEParticleSortingMode.PSM_Regular : Enums.rendEParticleSortingMode.PSM_None),
			LodSwitchDistance = autoHideDistance,
			IsEnabled = true
		};
		FxBurst[] bursts = e.Bursts;
		for (int i = 0; i < bursts.Length; i++)
		{
			FxBurst fxBurst = bursts[i];
			sParticleEmitterLODLevel.BurstList.Add(new ParticleBurst
			{
				BurstTime = fxBurst.Time,
				SpawnCount = (uint)Math.Max(0, fxBurst.Count),
				SpawnTimeRange = fxBurst.TimeRange,
				RepeatTime = fxBurst.Repeat
			});
		}
		cParticleEmitter.Lods.Add(sParticleEmitterLODLevel);
		cParticleEmitter.LocalMaterialInstance = new CHandle<IMaterial>(MaterialInstance(e, note, text));
		try
		{
			if (ParticleBlobWriter.CanEncode(cParticleEmitter, out string reason))
			{
				cParticleEmitter.RenderResourceBlob = new CHandle<IRenderResourceBlob>(ParticleBlobWriter.Build(cParticleEmitter));
			}
			else
			{
				note?.Invoke(text + ": no cooked particle blob (" + reason + "); the game plays the blob, not the modules.");
			}
		}
		catch (Exception ex) when ((ex is NotImplementedException || ex is NotSupportedException || ex is InvalidOperationException || ex is ArgumentException) ? true : false)
		{
			cParticleEmitter.RenderResourceBlob = null;
			note?.Invoke(text + ": the particle blob could not be built (" + ex.Message + ").");
		}
		return cParticleEmitter;
	}

	public static CMaterialInstance MaterialInstance(FxEmitter e, Action<string>? note = null, string where = "")
	{
		FxMaterial material = e.Material;
		CMaterialInstance cMaterialInstance = new CMaterialInstance
		{
			BaseMaterial = new CResourceReference<IMaterial>(material.Template),
			ResourceVersion = (byte)4,
			CookingPlatform = Enums.ECookingPlatform.PLATFORM_None
		};
		Dictionary<string, float> dictionary = new Dictionary<string, float>(material.Scalars, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, System.Numerics.Vector4> dictionary2 = new Dictionary<string, System.Numerics.Vector4>(material.Vectors, StringComparer.OrdinalIgnoreCase);
		if (material.Shader == FxShader.Generic && dictionary2.TryGetValue("Color", out var value))
		{
			float num = MathF.Max(value.X, MathF.Max(value.Y, value.Z));
			if (num > 1f && float.IsFinite(num))
			{
				float valueOrDefault = dictionary.GetValueOrDefault("ColorPower", 1f);
				dictionary2["Color"] = new System.Numerics.Vector4(value.X / num, value.Y / num, value.Z / num, value.W);
				dictionary["ColorMultiplier"] = dictionary.GetValueOrDefault("ColorMultiplier", 1f) * MathF.Pow(num, valueOrDefault);
			}
		}
		string key;
		foreach (KeyValuePair<string, float> item in dictionary.OrderBy((KeyValuePair<string, float> p) => p.Key, StringComparer.Ordinal))
		{
			item.Deconstruct(out key, out var value2);
			string text = key;
			float num2 = value2;
			cMaterialInstance.Values.Add(new CKeyValuePair(text, (CFloat)num2));
		}
		foreach (KeyValuePair<string, System.Numerics.Vector4> item2 in dictionary2.OrderBy((KeyValuePair<string, System.Numerics.Vector4> p) => p.Key, StringComparer.Ordinal))
		{
			item2.Deconstruct(out key, out var value3);
			string text2 = key;
			System.Numerics.Vector4 vector = value3;
			if (IsColorParameter(material.Shader, text2))
			{
				float value2 = vector.X;
				bool flag = ((value2 < 0f || value2 > 1f) ? true : false);
				bool flag2 = flag;
				if (!flag2)
				{
					float y = vector.Y;
					bool flag3 = ((y < 0f || y > 1f) ? true : false);
					flag2 = flag3;
				}
				bool flag4 = flag2;
				if (!flag4)
				{
					float y = vector.Z;
					bool flag3 = ((y < 0f || y > 1f) ? true : false);
					flag4 = flag3;
				}
				bool flag5 = flag4;
				if (!flag5)
				{
					float y = vector.W;
					bool flag3 = ((y < 0f || y > 1f) ? true : false);
					flag5 = flag3;
				}
				if (flag5)
				{
					note?.Invoke(where + ": material colour " + text2 + " beyond 0..1 is clamped (the template takes a byte colour).");
				}
				cMaterialInstance.Values.Add(new CKeyValuePair(text2, VfxResourceModules.ByteWithAlpha(vector)));
			}
			else
			{
				cMaterialInstance.Values.Add(new CKeyValuePair(text2, VfxResourceModules.V(vector)));
			}
		}
		foreach (KeyValuePair<string, string> item3 in material.Textures.OrderBy((KeyValuePair<string, string> p) => p.Key, StringComparer.Ordinal))
		{
			item3.Deconstruct(out key, out var value4);
			string text3 = key;
			string text4 = value4;
			if (text4.Length > 0)
			{
				cMaterialInstance.Values.Add(new CKeyValuePair(text3, new CResourceReference<ITexture>(text4)));
			}
		}
		if (material.Shader == FxShader.Unsupported)
		{
			note?.Invoke(where + ": template " + material.Template + " is kept with its values; the editor does not draw it.");
		}
		return cMaterialInstance;
	}

	public static bool IsColorParameter(FxShader shader, string name)
	{
		if (ColorNames.Contains(name))
		{
			return true;
		}
		if (VectorNames.Contains(name))
		{
			return false;
		}
		VfxMaterialParam vfxMaterialParam = VfxCatalog.MaterialParams(shader).FirstOrDefault((VfxMaterialParam p) => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		if ((object)vfxMaterialParam != null)
		{
			return vfxMaterialParam.Kind == "color";
		}
		if (name.Contains("color", StringComparison.OrdinalIgnoreCase) || name.Contains("tint", StringComparison.OrdinalIgnoreCase))
		{
			return !name.Contains("scale", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static worldEffect BuildEffect(FxEffect effect, string id = "")
	{
		worldEffect o = new worldEffect
		{
			Length = effect.Length,
			CookingPlatform = Enums.ECookingPlatform.PLATFORM_PC
		};
		effectTrackGroup root = new effectTrackGroup();
		Ruids ruids = new Ruids((id.Length > 0) ? id : effect.Path);
		(float, float)? loop = effect.Loop;
		if (loop.HasValue)
		{
			(float, float) valueOrDefault = loop.GetValueOrDefault();
			o.EffectLoops.Add(new effectLoopData
			{
				StartTime = valueOrDefault.Item1,
				EndTime = valueOrDefault.Item2
			});
			Track(new effectTrackItemLoopMarker
			{
				TimeBegin = valueOrDefault.Item1,
				TimeDuration = MathF.Max(0f, valueOrDefault.Item2 - valueOrDefault.Item1)
			});
		}
		FxEffectParticles[] particles = effect.Particles;
		foreach (FxEffectParticles fxEffectParticles in particles)
		{
			Track(new effectTrackItemParticles
			{
				ParticleSystem = new CResourceReference<CParticleSystem>(fxEffectParticles.System),
				TimeBegin = fxEffectParticles.Begin,
				TimeDuration = ((fxEffectParticles.Duration > 0f) ? fxEffectParticles.Duration : MathF.Max(0f, effect.Length - fxEffectParticles.Begin)),
				EmissionScale = Parameter(fxEffectParticles.EmissionScale),
				Alpha = Parameter(fxEffectParticles.Alpha),
				Size = Parameter(fxEffectParticles.Size),
				Velocity = Parameter(fxEffectParticles.Velocity),
				SoundPositionOffset = new WolvenKit.RED4.Types.Vector3(),
				RenderLayerMask = Enums.RenderSceneLayerMask.Default
			});
		}
		FxEffectLight[] lights = effect.Lights;
		foreach (FxEffectLight fxEffectLight in lights)
		{
			Track(new effectTrackItemPointLight
			{
				TimeBegin = fxEffectLight.Begin,
				TimeDuration = fxEffectLight.Duration,
				Offset = new WolvenKit.RED4.Types.Vector3
				{
					X = fxEffectLight.Offset.X,
					Y = fxEffectLight.Offset.Y,
					Z = fxEffectLight.Offset.Z
				},
				Color = VfxResourceModules.Byte(new System.Numerics.Vector4(fxEffectLight.Color, 1f)),
				Radius = Parameter(fxEffectLight.Radius),
				Intensity = Parameter(fxEffectLight.Intensity),
				EV = fxEffectLight.Ev,
				Tint = new effectEffectParameterEvaluatorColor
				{
					Evaluator = new CHandle<IEvaluatorColor>(new CEvaluatorColorConst
					{
						Value = new CColor()
					})
				},
				EnvColorGroup = Enums.EEnvColorGroup.ECG_Default,
				ColorGroupSaturation = (byte)100,
				UseInTransparents = true,
				UseInParticles = true,
				SceneDiffuse = true,
				SceneSpecular = true,
				Flicker = new rendSLightFlickering
				{
					FlickerPeriod = 0.2f,
					FlickerStrength = 0f,
					PositionOffset = 0f
				}
			});
		}
		FxEffectSound[] sounds = effect.Sounds;
		foreach (FxEffectSound fxEffectSound in sounds)
		{
			Track(new effectTrackItemSound
			{
				EventName = fxEffectSound.Event,
				TimeBegin = fxEffectSound.Begin,
				TimeDuration = 0.1f,
				RtpcValue = new CHandle<IEvaluatorFloat>(new CEvaluatorFloatConst
				{
					Value = 0f
				})
			});
		}
		o.TrackRoot = new CHandle<effectTrackGroup>(root);
		return o;
		void Track(effectTrackItem item)
		{
			item.Ruid = ruids.Next();
			effectTrack chunk = new effectTrack
			{
				Items = 
				{
					new CHandle<effectTrackItem>(item)
				}
			};
			root.Tracks.Add(new CHandle<effectTrackBase>(chunk));
			o.Events.Add(new CHandle<effectTrackItem>(item));
		}
	}

	private static effectEffectParameterEvaluatorFloat Parameter(FxValue v)
	{
		return new effectEffectParameterEvaluatorFloat
		{
			Evaluator = new CHandle<IEvaluatorFloat>(VfxResourceModules.Float(v))
		};
	}
}
