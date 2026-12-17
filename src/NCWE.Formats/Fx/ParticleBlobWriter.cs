// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

public static class ParticleBlobWriter
{
	public const uint Version = 12u;

	private static readonly Dictionary<string, (uint Particle, uint Vertex)> DrawerTypes = new Dictionary<string, (uint, uint)>(StringComparer.Ordinal)
	{
		["CParticleDrawerBillboard"] = (0u, 0u),
		["CParticleDrawerScreen"] = (0u, 1u),
		["CParticleDrawerEmitterOrientation"] = (0u, 2u),
		["CParticleDrawerSphereAligned"] = (0u, 3u),
		["CParticleDrawerMotionBlur"] = (0u, 5u),
		["CParticleDrawerTrail"] = (2u, 6u),
		["CParticleDrawerFacingTrail"] = (3u, 8u),
		["CParticleDrawerMesh"] = (4u, 7u),
		["CParticleDrawerBeam"] = (5u, 9u),
		["CParticleDrawerFacingBeam"] = (6u, 10u)
	};

	public static bool CanEncode(CParticleEmitter emitter, out string reason)
	{
		IReadOnlyList<string> refusals = Encode(emitter).Refusals;
		reason = string.Join("; ", refusals);
		return refusals.Count == 0;
	}

	public static rendRenderParticleBlob Build(CParticleEmitter emitter)
	{
		ParticleBlobEncoding particleBlobEncoding = Encode(emitter);
		if (particleBlobEncoding.Refusals.Count > 0)
		{
			throw new InvalidOperationException("particle blob: " + string.Join("; ", particleBlobEncoding.Refusals));
		}
		return particleBlobEncoding.Blob;
	}

	public static ParticleBlobEncoding Encode(CParticleEmitter emitter)
	{
		List<string> refusals = new List<string>();
		string text = emitter.ParticleDrawer?.Chunk?.GetType().Name;
		if (text == null || !DrawerTypes.TryGetValue(text, out (uint, uint) value))
		{
			Refuse((text == null) ? "no particle drawer" : ("unknown particle drawer " + text));
			value = (0u, 0u);
		}
		int item = (int)value.Item1;
		List<IParticleModule> modules = (from h in emitter.Modules
			select h?.Chunk into m
			where m != null && (bool)m.IsEnabled
			select m).Cast<IParticleModule>().ToList();
		List<ParticleBlobBlock> list = new List<ParticleBlobBlock>();
		List<ParticleBlobBlock> list2 = new List<ParticleBlobBlock>();
		foreach (IParticleModule item2 in modules)
		{
			if (item2 is IParticleEvent)
			{
				continue;
			}
			if (!(item2 is IParticleInitializer))
			{
				Refuse("unknown module " + item2.GetType().Name);
				continue;
			}
			bool flag = ((item == 2 || (uint)(item - 5) <= 1u) ? true : false);
			bool flag2 = flag;
			if (flag2)
			{
				bool flag3 = ((item2 is CParticleInitializerRotation || item2 is CParticleInitializerRotationRate || item2 is CParticleModificatorRotationOverLife || item2 is CParticleModificatorRotationRateOverLife) ? true : false);
				flag2 = flag3;
			}
			if (flag2)
			{
				Refuse("2D rotation on a trail or beam (not observed in game data)");
			}
			try
			{
				(int, byte[])[] array = ParticleBlobModules.Initializer(item2, item);
				if (array == null)
				{
					Refuse("unsupported initializer " + Short(item2.GetType().Name));
				}
				else
				{
					(int, byte[])[] array2 = array;
					for (int num = 0; num < array2.Length; num++)
					{
						var (bit, data) = array2[num];
						list.Add(new ParticleBlobBlock(bit, data, item2));
					}
				}
			}
			catch (ParticleBlobRefusal particleBlobRefusal)
			{
				Refuse(particleBlobRefusal.Message);
			}
			try
			{
				(int, byte[])[] array3 = ParticleBlobModules.Modifier(item2, item);
				if (array3 == null)
				{
					Refuse("unsupported modifier " + Short(item2.GetType().Name) + Unknown(item2));
					continue;
				}
				(int, byte[])[] array2 = array3;
				for (int num = 0; num < array2.Length; num++)
				{
					var (bit2, data2) = array2[num];
					list2.Add(new ParticleBlobBlock(bit2, data2, item2));
				}
			}
			catch (ParticleBlobRefusal particleBlobRefusal2)
			{
				Refuse(particleBlobRefusal2.Message);
			}
		}
		foreach (IGrouping<int, ParticleBlobBlock> item3 in from b in list
			group b by b.Bit into g
			where g.Count() > 1
			select g)
		{
			Refuse($"two modules on initializer bit {item3.Key} ({Short(item3.First().Module.GetType().Name)})");
		}
		foreach (IGrouping<int, ParticleBlobBlock> item4 in from b in list2
			group b by b.Bit into g
			where g.Count() > 1
			select g)
		{
			Refuse($"two modules on modifier bit {item4.Key} ({Short(item4.First().Module.GetType().Name)})");
		}
		list = list.OrderBy((ParticleBlobBlock b) => b.Bit).ToList();
		list2 = list2.OrderBy((ParticleBlobBlock b) => Array.IndexOf(ParticleBlobModules.ModifierOrder, b.Bit)).ToList();
		ulong num2 = 0uL;
		ulong num3 = 0uL;
		foreach (ParticleBlobBlock item5 in list)
		{
			num2 |= (ulong)(1L << item5.Bit);
		}
		foreach (ParticleBlobBlock item6 in list2)
		{
			num3 |= (ulong)(1L << item6.Bit);
		}
		byte[] array4 = list.SelectMany((ParticleBlobBlock b) => b.Data).ToArray();
		byte[] data3 = array4.Concat(list2.SelectMany((ParticleBlobBlock b) => b.Data)).ToArray();
		rendRenderParticleBlobEmitterInfo rendRenderParticleBlobEmitterInfo2 = new rendRenderParticleBlobEmitterInfo
		{
			EmitterHash = 0uL,
			SimulationHash = 0uL,
			SimulationType = 0u,
			ParticleType = value.Item1,
			VertexDrawerType = value.Item2,
			InitializerSetMask = num2,
			NumInitializers = (uint)list.Count,
			ModifierSetMask = num3,
			NumModifiers = (uint)list2.Count,
			EventSetMask = (ushort)0,
			MaxParticles = (ushort)emitter.MaxParticles,
			InitialParticleCount = emitter.InitialParticleCount,
			EmitterLoops = emitter.EmitterLoops,
			KeepSimulationLocal = emitter.KeepSimulationLocal,
			KillOnCollision = emitter.KillOnCollision,
			UseSubFrameEmission = emitter.UseSubFrameEmission,
			WindInfluence = emitter.WindInfluence,
			InternalPriority = emitter.InternalPriority,
			DiffuseWrapFactor = emitter.DiffuseWrapFactor,
			BackLightingFactor = emitter.BackLightingFactor,
			LightingMipBias = emitter.LightingMipBias,
			MaskInsideCar = emitter.MaskInsideCar,
			MaskInsideInterior = emitter.MaskInsideInterior,
			MaskAboveWater = emitter.MaskAboveWater,
			MaskUnderWater = emitter.MaskUnderWater,
			EnvColorGroup = (uint)(Enums.EEnvColorGroup)emitter.EnvColorGroup,
			EmitterGroup = (uint)(Enums.EEmitterGroup)emitter.EmitterGroup,
			RenderObjectType = (((Enums.ERenderObjectType)emitter.RenderObjectType != Enums.ERenderObjectType.ROT_Particle) ? ((Enums.ERenderObjectType)emitter.RenderObjectType) : Enums.ERenderObjectType.ROT_Static),
			VolumetricParticleEnabled = emitter.Enabled,
			VolumetricParticleRelative = emitter.Relative,
			VolumetricParticleUseFogColor = emitter.UseEnvironmentFogColor,
			VolumetricParticleColor = VolumetricColor(emitter.Color),
			VolumetricParticleSize = emitter.Size,
			VolumetricParticleDensity = emitter.Density,
			VolumetricParticleFalloff = emitter.Falloff,
			VolumetricParticleNoiseScale = emitter.NoiseScale,
			VolumetricParticleNoiseThreshold = emitter.NoiseThreshold
		};
		Vector3 noiseVelocity = emitter.NoiseVelocity;
		rendRenderParticleBlobEmitterInfo2.VolumetricParticleNoiseVelocity = ((noiseVelocity != null) ? new Vector3
		{
			X = noiseVelocity.X,
			Y = noiseVelocity.Y,
			Z = noiseVelocity.Z
		} : new Vector3());
		rendRenderParticleBlobEmitterInfo rendRenderParticleBlobEmitterInfo3 = rendRenderParticleBlobEmitterInfo2;
		rendRenderParticleBlobEmitterInfo3.Seeds = new CArray<CUInt32>();
		foreach (ParticleBlobBlock item7 in list)
		{
			rendRenderParticleBlobEmitterInfo3.Seeds.Add(((IParticleInitializer)item7.Module).Seed);
		}
		rendRenderParticleBlobEmitterInfo3.Lods = new CArray<rendEmitterLOD>();
		foreach (SParticleEmitterLODLevel lod in emitter.Lods)
		{
			if (lod == null)
			{
				continue;
			}
			rendEmitterLOD rendEmitterLOD2 = new rendEmitterLOD
			{
				LodSwitchDistance = lod.LodSwitchDistance,
				SortingMode = lod.SortingMode,
				IsEnabled = lod.IsEnabled,
				EmitterDurationSettings = new rendEmitterDurationSettings
				{
					EmitterDuration = (lod.EmitterDurationSettings?.EmitterDuration ?? ((CFloat)0f)),
					EmitterDurationLow = (lod.EmitterDurationSettings?.EmitterDurationLow ?? ((CFloat)0f)),
					UseEmitterDurationRange = (lod.EmitterDurationSettings?.UseEmitterDurationRange ?? ((CBool)false))
				},
				EmitterDelaySettings = new rendEmitterDelaySettings
				{
					EmitterDelay = (lod.EmitterDelaySettings?.EmitterDelay ?? ((CFloat)0f)),
					EmitterDelayLow = (lod.EmitterDelaySettings?.EmitterDelayLow ?? ((CFloat)0f)),
					UseEmitterDelayRange = (lod.EmitterDelaySettings?.UseEmitterDelayRange ?? ((CBool)false)),
					UseEmitterDelayOnce = (lod.EmitterDelaySettings?.UseEmitterDelayOnce ?? ((CBool)false))
				},
				BurstList = new CArray<rendParticleBurst>(),
				BirthRate = new CArray<CFloat>()
			};
			foreach (ParticleBurst burst in lod.BurstList)
			{
				if (burst != null)
				{
					rendEmitterLOD2.BurstList.Add(new rendParticleBurst
					{
						BurstTime = burst.BurstTime,
						SpawnCount = burst.SpawnCount,
						SpawnTimeRange = burst.SpawnTimeRange,
						RepeatTime = burst.RepeatTime
					});
				}
			}
			IEvaluatorFloat evaluatorFloat = lod.BirthRate?.Chunk;
			if (evaluatorFloat != null)
			{
				try
				{
					float[][] array5 = ParticleBlobEvaluators.Rows(evaluatorFloat, 1);
					foreach (float[] array6 in array5)
					{
						rendEmitterLOD2.BirthRate.Add(array6[0]);
					}
				}
				catch (ParticleBlobRefusal particleBlobRefusal3)
				{
					Refuse("LOD birth rate: " + particleBlobRefusal3.Message);
				}
			}
			rendRenderParticleBlobEmitterInfo3.Lods.Add(rendEmitterLOD2);
		}
		rendRenderParticleUpdaterData rendRenderParticleUpdaterData2 = new rendRenderParticleUpdaterData
		{
			Data = new DataBuffer(data3),
			ModifOffset = (uint)array4.Length,
			AnimFrameInit = new CArray<CFloat>(),
			CollisionMask = 0uL,
			CollisionDynamicFriction = 0f,
			CollisionStaticFriction = 0f,
			CollisionRestitution = 0f,
			CollisionVelocityDamp = 0f,
			CollisionRadius = 0.1f,
			CollisionEffectMask = 0u,
			MaxCollisions = (byte)6,
			RandomPerChannel = true,
			NoiseType = (byte)0
		};
		if (First<CParticleModificatorTextureAnimation>() is CParticleModificatorTextureAnimation { InitialFrame: var initialFrame })
		{
			IEvaluatorFloat evaluatorFloat2 = initialFrame?.Chunk;
			if (evaluatorFloat2 != null)
			{
				try
				{
					float[][] array7 = ParticleBlobEvaluators.Rows(evaluatorFloat2, 1);
					if (array7.Length != 0)
					{
						rendRenderParticleUpdaterData2.AnimFrameInit.Add(array7[0][0]);
						rendRenderParticleUpdaterData2.AnimFrameInit.Add(array7[^1][0]);
					}
				}
				catch (ParticleBlobRefusal particleBlobRefusal4)
				{
					Refuse("TextureAnimation.initialFrame: " + particleBlobRefusal4.Message);
				}
			}
		}
		if (item != 4 && First<CParticleModificatorVelocityTurbulize>() is CParticleModificatorVelocityTurbulize cParticleModificatorVelocityTurbulize)
		{
			rendRenderParticleUpdaterData2.TurbulenceNoiseInterval = cParticleModificatorVelocityTurbulize.NoiseInterval;
			rendRenderParticleUpdaterData2.TurbulenceDuration = cParticleModificatorVelocityTurbulize.Duration;
		}
		if (First<CParticleModificatorNoise>() is CParticleModificatorNoise cParticleModificatorNoise)
		{
			rendRenderParticleUpdaterData rendRenderParticleUpdaterData3 = rendRenderParticleUpdaterData2;
			rendRenderParticleUpdaterData3.NoiseType = ((Enums.ENoiseType)cParticleModificatorNoise.NoiseType) switch
			{
				Enums.ENoiseType.NT_Simplex2D => (byte)1, 
				Enums.ENoiseType.NT_Simplex3D => (byte)2, 
				_ => (byte)0, 
			};
		}
		if (First<CParticleInitializerColor>() is CParticleInitializerColor { Color: var color } && color?.Chunk is CEvaluatorColorRandom cEvaluatorColorRandom)
		{
			rendRenderParticleUpdaterData2.RandomPerChannel = cEvaluatorColorRandom.RandomPerChannel;
		}
		List<IParticleEvent> list3 = modules.OfType<IParticleEvent>().ToList();
		if (list3.Count > 1)
		{
			Refuse("more than one event module (not observed in game data)");
		}
		ushort num4 = 0;
		if (list3.FirstOrDefault() is CParticleEventGenerator cParticleEventGenerator)
		{
			num4 = ((Enums.EParticleEventType)cParticleEventGenerator.EvtType) switch
			{
				Enums.EParticleEventType.PET_Death => (ushort)1, 
				Enums.EParticleEventType.PET_OverLife => (ushort)2, 
				Enums.EParticleEventType.PET_OverDistance => (ushort)4, 
				Enums.EParticleEventType.PET_Collision => (ushort)8, 
				Enums.EParticleEventType.PET_Any => (ushort)15, 
				Enums.EParticleEventType.PET_PlayOneShotSoundOnSpawn => (ushort)256, 
				_ => (ushort)0, 
			};
			if (num4 == 0)
			{
				Refuse("unknown particle event type");
			}
			rendRenderParticleUpdaterData2.EventGenerate = cParticleEventGenerator.EventName;
			rendRenderParticleUpdaterData2.EventFrequency = cParticleEventGenerator.Frequency;
			rendRenderParticleUpdaterData2.EventProbability = cParticleEventGenerator.Probability;
		}
		else if (list3.FirstOrDefault() is CParticleEventReceiverSpawn cParticleEventReceiverSpawn)
		{
			if ((Enums.EParticleEventSpawnObject)cParticleEventReceiverSpawn.SpawnObject != Enums.EParticleEventSpawnObject.PESO_Particle)
			{
				Refuse("event receiver spawning decals (not observed in game data)");
			}
			num4 = 240;
			rendRenderParticleUpdaterData2.EventReceive = cParticleEventReceiverSpawn.EventName;
			rendRenderParticleUpdaterData2.EventFrequency = 1f;
			rendRenderParticleUpdaterData2.EventProbability = 1f;
		}
		else if (list3.Count > 0)
		{
			Refuse("unknown event module " + list3[0].GetType().Name);
		}
		rendRenderParticleBlobEmitterInfo3.EventSetMask = num4;
		rendRenderParticleBlob blob = new rendRenderParticleBlob
		{
			Header = new rendRenderParticleBlobHeader
			{
				Version = 12u,
				EmitterInfo = rendRenderParticleBlobEmitterInfo3
			},
			UpdaterData = rendRenderParticleUpdaterData2,
			GpuSimShaders = new rendEmitterSimulationShaders()
		};
		return new ParticleBlobEncoding
		{
			Blob = blob,
			Refusals = refusals,
			Initializers = list,
			Modifiers = list2
		};
		IParticleModule? First<T>() where T : IParticleModule
		{
			return modules.FirstOrDefault((IParticleModule m) => m.GetType() == typeof(T));
		}
		void Refuse(string reason)
		{
			if (!refusals.Contains(reason))
			{
				refusals.Add(reason);
			}
		}
	}

	private static HDRColor VolumetricColor(HDRColor? c)
	{
		if (c != null && ((float)c.Red != 1f || (float)c.Green != 1f || (float)c.Blue != 1f || (float)c.Alpha != 1f))
		{
			return new HDRColor
			{
				Red = c.Red,
				Green = c.Green,
				Blue = c.Blue,
				Alpha = c.Alpha
			};
		}
		return new HDRColor
		{
			Red = 0f,
			Green = 0f,
			Blue = 0f,
			Alpha = 0f
		};
	}

	private static string Short(string type)
	{
		return type.Replace("CParticleInitializer", "I.").Replace("CParticleModificator", "M.");
	}

	private static string Unknown(IParticleModule m)
	{
		if (!(m is CParticleModificatorTargetNode))
		{
			if (m is CParticleModificatorVectorFieldAttractor)
			{
				return " (modifier bit 29?)";
			}
			return " (no bit known)";
		}
		return " (modifier bit 23?)";
	}
}
