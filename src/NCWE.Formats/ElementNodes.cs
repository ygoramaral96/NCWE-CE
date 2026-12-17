// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using NCWE.Core;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class ElementNodes
{
	public static worldNode Create(AuthoredElement element, worldNode? template, entEntityTemplate? doorTemplate = null)
	{
		ElementProperties properties = element.Properties;
		worldNode worldNode2 = template;
		if (worldNode2 == null)
		{
			worldNode worldNode3;
			switch (properties.Kind)
			{
			case ElementKind.Door:
			case ElementKind.Entity:
				worldNode3 = new worldEntityNode
				{
					IoPriority = Enums.entEntitySpawnPriority.Immediate
				};
				break;
			case ElementKind.Occluder:
				worldNode3 = new worldStaticOccluderMeshNode
				{
					IsVisibleInGame = true
				};
				break;
			case ElementKind.Light:
				worldNode3 = NewLight();
				break;
			case ElementKind.ReflectionProbe:
				worldNode3 = new worldReflectionProbeNode
				{
					IsVisibleInGame = true
				};
				break;
			case ElementKind.Particle:
				worldNode3 = new worldStaticParticleNode
				{
					ForcedAutoHideDistance = -1f,
					ForcedAutoHideRange = -1f
				};
				break;
			case ElementKind.Effect:
				worldNode3 = new worldEffectNode();
				break;
			case ElementKind.Decal:
				worldNode3 = new worldStaticDecalNode
				{
					AutoHideDistance = 25f,
					ForcedAutoHideDistance = 25f,
					OrderNo = (ushort)1,
					IsStretchingEnabled = false,
					NormalsBlendingMode = Enums.RenderDecalNormalsBlendingMode.AlphaBlending,
					DecalRenderMode = Enums.EDecalRenderMode.DRM_AllStatic
				};
				break;
			default:
				throw new InvalidDataException("A sound emitter needs a template node.");
			}
			worldNode2 = worldNode3;
		}
		worldNode worldNode4 = worldNode2;
		bool flag = worldNode4.GetType().Name != properties.NodeType();
		if (flag)
		{
			ElementKind kind = properties.Kind;
			bool flag2 = (uint)(kind - 5) <= 1u;
			flag = !flag2 || !(worldNode4 is worldEntityNode);
		}
		if (flag)
		{
			throw new InvalidDataException($"Template for {element.Name} is not a {properties.NodeType()}.");
		}
		worldNode4.DebugName = element.Name;
		worldNode2 = worldNode4;
		if (!(worldNode2 is worldReflectionProbeNode worldReflectionProbeNode2))
		{
			if (!(worldNode2 is worldStaticLightNode worldStaticLightNode2))
			{
				if (!(worldNode2 is worldStaticParticleNode worldStaticParticleNode2))
				{
					if (!(worldNode2 is worldEffectNode worldEffectNode2))
					{
						if (!(worldNode2 is worldStaticSoundEmitterNode worldStaticSoundEmitterNode2))
						{
							if (!(worldNode2 is worldEntityNode worldEntityNode2))
							{
								if (!(worldNode2 is worldStaticOccluderMeshNode worldStaticOccluderMeshNode2))
								{
									if (worldNode2 is worldStaticDecalNode worldStaticDecalNode2)
									{
										if (template == null)
										{
											CFloat autoHideDistance = (worldStaticDecalNode2.ForcedAutoHideDistance = DecalDistances.AutoHide(element.Transform.Scale));
											worldStaticDecalNode2.AutoHideDistance = autoHideDistance;
										}
										worldStaticDecalNode2.Material = new CResourceAsyncReference<IMaterial>(properties.Resource);
										worldStaticDecalNode2.Alpha = properties.Alpha;
										worldStaticDecalNode2.DiffuseColorScale = new HDRColor
										{
											Red = properties.Color.X,
											Green = properties.Color.Y,
											Blue = properties.Color.Z,
											Alpha = 1f
										};
									}
								}
								else
								{
									worldStaticOccluderMeshNode2.Mesh = new CResourceAsyncReference<CMesh>(properties.Resource);
									worldStaticOccluderMeshNode2.OccluderType = Enum.Parse<Enums.visWorldOccluderType>(properties.OccluderType);
									worldStaticOccluderMeshNode2.AutohideDistanceScale = (byte)properties.AutohideScale;
								}
							}
							else
							{
								ElementKind kind = properties.Kind;
								if ((uint)(kind - 5) <= 1u)
								{
									worldEntityNode2.EntityTemplate = new CResourceAsyncReference<entEntityTemplate>(properties.Resource);
									worldEntityNode2.AppearanceName = ((properties.Appearance.Length > 0) ? properties.Appearance : "default");
									DoorSettings door = properties.Door;
									if ((object)door != null && !door.Decorative)
									{
										ApplyDoor(worldEntityNode2, door, doorTemplate);
									}
								}
							}
						}
						else
						{
							worldStaticSoundEmitterNode2.Radius = properties.Radius;
						}
					}
					else
					{
						worldEffectNode2.Effect = new CResourceAsyncReference<worldEffect>(properties.Resource);
					}
				}
				else
				{
					worldStaticParticleNode2.ParticleSystem = new CResourceAsyncReference<CParticleSystem>(properties.Resource);
				}
			}
			else
			{
				worldStaticLightNode worldStaticLightNode3 = worldStaticLightNode2;
				worldStaticLightNode3.Type = properties.LightType switch
				{
					LightKind.Spot => Enums.ELightType.LT_Spot, 
					LightKind.Area => Enums.ELightType.LT_Area, 
					_ => Enums.ELightType.LT_Point, 
				};
				worldStaticLightNode2.Color = new CColor
				{
					Red = Byte(properties.Color.X),
					Green = Byte(properties.Color.Y),
					Blue = Byte(properties.Color.Z),
					Alpha = byte.MaxValue
				};
				worldStaticLightNode2.Temperature = properties.Temperature;
				worldStaticLightNode2.Intensity = properties.Intensity;
				worldStaticLightNode2.Radius = properties.Radius;
				worldStaticLightNode2.InnerAngle = properties.InnerAngle;
				worldStaticLightNode2.OuterAngle = properties.OuterAngle;
				worldStaticLightNode2.EnableLocalShadows = properties.Shadows;
				if (template == null)
				{
					worldStaticLightNode2.AutoHideDistance = Math.Max(30f, properties.Radius * 8f);
				}
			}
		}
		else
		{
			ReflectionProbeSettings reflectionProbeSettings = (properties.Probe ?? new ReflectionProbeSettings()).Validated();
			worldReflectionProbeNode2.ProbeDataRef = new CResourceAsyncReference<CReflectionProbeDataResource>(properties.Resource);
			worldReflectionProbeNode2.EdgeScale = new Vector3
			{
				X = reflectionProbeSettings.EdgeScale.X,
				Y = reflectionProbeSettings.EdgeScale.Y,
				Z = reflectionProbeSettings.EdgeScale.Z
			};
			worldReflectionProbeNode2.AmbientMode = Enum.Parse<Enums.envUtilsReflectionProbeAmbientContributionMode>(reflectionProbeSettings.AmbientMode);
			worldReflectionProbeNode2.NeighborMode = Enum.Parse<Enums.envUtilsNeighborMode>(reflectionProbeSettings.NeighborMode);
			worldReflectionProbeNode2.EmissiveScale = reflectionProbeSettings.EmissiveScale;
			worldReflectionProbeNode2.StreamingDistance = reflectionProbeSettings.StreamingDistance;
			worldReflectionProbeNode2.Priority = (byte)reflectionProbeSettings.Priority;
			worldReflectionProbeNode2.AllInShadow = reflectionProbeSettings.AllInShadow;
			worldReflectionProbeNode2.LightChannels = (Enums.rendLightChannel)reflectionProbeSettings.LightChannels;
			worldReflectionProbeNode2.VolumeChannels = (Enums.rendLightChannel)reflectionProbeSettings.VolumeChannels;
		}
		return worldNode4;
	}

	private static byte Byte(float v)
	{
		return (byte)Math.Clamp(MathF.Round(v * 255f), 0f, 255f);
	}

	public static void ApplyDoor(worldEntityNode node, DoorSettings door, entEntityTemplate? template)
	{
		entEntityInstanceData entEntityInstanceData2 = node.InstanceData?.Chunk;
		if (entEntityInstanceData2 == null)
		{
			entEntityInstanceData2 = new entEntityInstanceData();
			node.InstanceData = new CHandle<entEntityInstanceData>(entEntityInstanceData2);
		}
		entEntityInstanceData entEntityInstanceData3 = entEntityInstanceData2;
		if (entEntityInstanceData3.Buffer == null)
		{
			DataBuffer dataBuffer = (entEntityInstanceData3.Buffer = new DataBuffer());
		}
		RedPackage redPackage = entEntityInstanceData2.Buffer.Data as RedPackage;
		if (redPackage == null)
		{
			redPackage = (RedPackage)(entEntityInstanceData2.Buffer.Data = new RedPackage());
		}
		DoorController doorController = redPackage.Chunks.OfType<DoorController>().FirstOrDefault();
		if (doorController == null)
		{
			object obj;
			if (template == null)
			{
				obj = null;
			}
			else
			{
				CArray<entIComponent> components = template.Components;
				obj = ((components != null) ? components.OfType<DoorController>().FirstOrDefault() : null);
			}
			DoorController doorController2 = (DoorController)obj;
			if (doorController2 != null)
			{
				redPackage.Chunks.Add(doorController2);
				doorController = doorController2;
			}
		}
		if (doorController?.PersistentState?.Chunk is DoorControllerPS doorControllerPS)
		{
			DoorControllerPS doorControllerPS2 = doorControllerPS;
			DoorSetup doorSetup = doorControllerPS2.DoorProperties ?? (doorControllerPS2.DoorProperties = new DoorSetup());
			doorSetup.DoorType = Enum.Parse<Enums.EDoorType>(door.DoorType);
			doorSetup.InitialDoorState = Enum.Parse<Enums.EDoorStatus>(door.InitialState);
			doorSetup.AutomaticallyClosesItself = door.ClosesAutomatically;
			doorSetup.OpeningSpeed = door.OpeningSpeed;
			doorSetup.CanPlayerToggleLockState = door.PlayerCanToggleLock;
		}
		Door door2 = redPackage.Chunks.OfType<Door>().FirstOrDefault();
		if (door2 == null && template?.Entity?.Chunk is Door { DoorOpeningType: var doorOpeningType } door3 && (doorOpeningType.ToString() != door.Opening || MathF.Abs(door3.AutomaticCloseDelay - door.CloseDelay) > 0.001f))
		{
			redPackage.Chunks.Insert(0, door3);
			door2 = door3;
		}
		if (door2 != null)
		{
			door2.DoorOpeningType = Enum.Parse<Enums.EDoorOpeningType>(door.Opening);
			door2.AutomaticCloseDelay = door.CloseDelay;
			if (redPackage.Chunks.IndexOf(door2) > 0)
			{
				redPackage.Chunks.Remove(door2);
				redPackage.Chunks.Insert(0, door2);
			}
		}
	}

	private static worldStaticLightNode NewLight()
	{
		worldStaticLightNode worldStaticLightNode2 = new worldStaticLightNode
		{
			Unit = Enums.ELightUnit.LU_Lumen,
			SceneDiffuse = true,
			SceneSpecularScale = (byte)100,
			ScaleEnvProbes = (byte)100,
			UseInTransparents = true,
			UseInParticles = true,
			Attenuation = Enums.rendLightAttenuation.LA_InverseSquare,
			ClampAttenuation = true,
			Group = Enums.rendLightGroup.LG_Group0,
			AreaShape = Enums.EAreaLightShape.ALS_Capsule,
			AreaTwoSided = true,
			SourceRadius = 0.05f,
			CapsuleLength = 1f,
			AreaRectSideA = 1f,
			AreaRectSideB = 1f,
			Softness = 2f,
			ContactShadows = Enums.rendContactShadowReciever.CSR_None,
			ShadowAngle = -1f,
			ShadowRadius = -1f,
			ShadowFadeDistance = 10f,
			ShadowFadeRange = 5f,
			ShadowSoftnessMode = Enums.ELightShadowSoftnessMode.LSSM_Default,
			RayTracedShadowsPlatform = Enums.rendRayTracedShadowsPlatform.RLSP_All,
			RayTracingLightSourceRadius = -1f,
			RayTracingContactShadowRange = -1f,
			EnvColorGroup = Enums.EEnvColorGroup.ECG_Default,
			ColorGroupSaturation = (byte)100,
			RayTracingIntensityScale = 1f,
			PathTracingLightUsage = Enums.rendEPathTracingLightUsage.PTLU_Everywhere,
			PathTracingOverrideScaleGI = true,
			RtxdiShadowStartingDistance = -1f,
			IsVisibleInGame = true
		};
		Enums.rendLightChannel rendLightChannel = (Enums.rendLightChannel)0;
		Enums.rendLightChannel[] values = Enum.GetValues<Enums.rendLightChannel>();
		foreach (Enums.rendLightChannel rendLightChannel2 in values)
		{
			rendLightChannel |= rendLightChannel2;
		}
		worldStaticLightNode2.LightChannel = rendLightChannel;
		worldStaticLightNode2.Flicker = new rendSLightFlickering
		{
			PositionOffset = 0f,
			FlickerStrength = 0f,
			FlickerPeriod = 0.2f
		};
		return worldStaticLightNode2;
	}
}
