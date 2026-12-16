using System;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NCWE.Core;
using NCWE.Core.Fx;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

public static class ParticleReader
{
	public static FxSystem ReadSystem(CParticleSystem system, string path, Func<string, CMaterialInstance?>? instances = null)
	{
		List<FxEmitter> list = new List<FxEmitter>();
		foreach (CHandle<CParticleEmitter> emitter in system.Emitters)
		{
			CParticleEmitter chunk = emitter.Chunk;
			if (chunk != null && (bool)chunk.IsEnabled)
			{
				FxEmitter fxEmitter = Emitter(chunk, instances);
				if (fxEmitter != null)
				{
					list.Add(fxEmitter);
				}
			}
		}
		Box boundingBox = system.BoundingBox;
		return new FxSystem
		{
			Path = path,
			Emitters = list.ToArray(),
			Prewarm = Math.Clamp(system.PrewarmingTime, 0f, 30f),
			AutoHideDistance = (((float)system.AutoHideDistance > 0f) ? system.AutoHideDistance : ((CFloat)50f)),
			Bounds = new Bounds3(new System.Numerics.Vector3(boundingBox.Min.X, boundingBox.Min.Y, boundingBox.Min.Z), new System.Numerics.Vector3(boundingBox.Max.X, boundingBox.Max.Y, boundingBox.Max.Z))
		};
	}

	private static FxEmitter? Emitter(CParticleEmitter e, Func<string, CMaterialInstance?>? instances)
	{
		SParticleEmitterLODLevel sParticleEmitterLODLevel = ((e.Lods.Count > 0) ? e.Lods[0] : null);
		if (sParticleEmitterLODLevel == null || !sParticleEmitterLODLevel.IsEnabled)
		{
			return null;
		}
		List<FxModule> list = new List<FxModule>();
		foreach (CHandle<IParticleModule> module in e.Modules)
		{
			IParticleModule chunk = module.Chunk;
			if (chunk != null && (bool)chunk.IsEnabled)
			{
				FxModule fxModule = Module(chunk);
				if (fxModule != null)
				{
					list.Add(fxModule);
				}
			}
		}
		IParticleDrawer particleDrawer = e.ParticleDrawer?.Chunk;
		FxDrawer fxDrawer = particleDrawer?.GetType().Name switch
		{
			"CParticleDrawerMotionBlur" => FxDrawer.MotionBlur, 
			"CParticleDrawerMesh" => FxDrawer.Mesh, 
			"CParticleDrawerScreen" => FxDrawer.Screen, 
			"CParticleDrawerEmitterOrientation" => FxDrawer.EmitterOrientation, 
			"CParticleDrawerSphereAligned" => FxDrawer.SphereAligned, 
			"CParticleDrawerFacingTrail" => FxDrawer.FacingTrail, 
			"CParticleDrawerTrail" => FxDrawer.Trail, 
			"CParticleDrawerFacingBeam" => FxDrawer.FacingBeam, 
			"CParticleDrawerBeam" => FxDrawer.Beam, 
			_ => FxDrawer.Billboard, 
		};
		EmitterDurationSettings emitterDurationSettings = sParticleEmitterLODLevel.EmitterDurationSettings;
		EmitterDelaySettings emitterDelaySettings = sParticleEmitterLODLevel.EmitterDelaySettings;
		string[] meshes = ((particleDrawer is CParticleDrawerMesh { Meshes: var meshes2 }) ? (from m in meshes2
			select m.DepotPath.GetResolvedText() ?? "" into m
			where m.Length > 0
			select m).ToArray() : Array.Empty<string>());
		FxEmitter fxEmitter = new FxEmitter
		{
			Name = (e.EditorName.ToString() ?? ""),
			Modules = list.ToArray(),
			Drawer = fxDrawer,
			PivotOffset = Number(particleDrawer, "pivotOffset"),
			StretchPerVelocity = ((fxDrawer == FxDrawer.MotionBlur) ? Number(particleDrawer, "stretchPerVelocity") : 0f),
			Orientation = ((particleDrawer is CParticleDrawerEmitterOrientation cParticleDrawerEmitterOrientation) ? new System.Numerics.Vector3(cParticleDrawerEmitterOrientation.CoordinateSystem.Pitch, cParticleDrawerEmitterOrientation.CoordinateSystem.Yaw, cParticleDrawerEmitterOrientation.CoordinateSystem.Roll) : default(System.Numerics.Vector3)),
			Meshes = meshes
		};
		FxEmitter fxEmitter2 = fxEmitter;
		FxMeshOrientation meshOrientation;
		if (particleDrawer is CParticleDrawerMesh { OrientationMode: var orientationMode })
		{
			string text = orientationMode.ToString();
			FxMeshOrientation fxMeshOrientation = ((text == "MPOM_MovementDirection") ? FxMeshOrientation.MovementDirection : ((text == "MPOM_NoRotation") ? FxMeshOrientation.NoRotation : FxMeshOrientation.Normal));
			meshOrientation = fxMeshOrientation;
		}
		else
		{
			meshOrientation = FxMeshOrientation.Normal;
		}
		fxEmitter2.MeshOrientation = meshOrientation;
		FxEmitter fxEmitter3 = fxEmitter;
		bool flag = (uint)(fxDrawer - 6) <= 3u;
		fxEmitter3.TexturesPerUnit = (flag ? Number(particleDrawer, "texturesPerUnit", 1f) : 1f);
		fxEmitter.Material = Material(e, fxDrawer, instances);
		fxEmitter.MaxParticles = (int)Math.Clamp((ushort)e.MaxParticles, 1u, 4096u);
		fxEmitter.Loops = (sbyte)e.EmitterLoops;
		fxEmitter.Duration = Math.Max(emitterDurationSettings?.EmitterDuration ?? ((CFloat)1f), 0.001f);
		fxEmitter.DurationLow = ((emitterDurationSettings != null && (bool)emitterDurationSettings.UseEmitterDurationRange) ? emitterDurationSettings.EmitterDurationLow : ((CFloat)(-1f)));
		fxEmitter.Delay = Math.Max(emitterDelaySettings?.EmitterDelay ?? ((CFloat)0f), 0f);
		fxEmitter.DelayLow = ((emitterDelaySettings != null && (bool)emitterDelaySettings.UseEmitterDelayRange) ? emitterDelaySettings.EmitterDelayLow : ((CFloat)(-1f)));
		fxEmitter.DelayOnce = emitterDelaySettings != null && (bool)emitterDelaySettings.UseEmitterDelayOnce;
		fxEmitter.BirthRate = Float(sParticleEmitterLODLevel.BirthRate?.Chunk);
		fxEmitter.Bursts = sParticleEmitterLODLevel.BurstList.Select((ParticleBurst b) => new FxBurst(b.BurstTime, (int)Math.Min(b.SpawnCount, 4096u), b.SpawnTimeRange, b.RepeatTime)).ToArray();
		fxEmitter.InitialParticles = (int)Math.Min((byte)e.InitialParticleCount, 4096u);
		fxEmitter.Local = e.KeepSimulationLocal;
		fxEmitter.SubFrameEmission = e.UseSubFrameEmission;
		fxEmitter.Sorted = sParticleEmitterLODLevel.SortingMode.ToString() != "PSM_None";
		return fxEmitter;
	}

	private static float Number(IParticleDrawer? drawer, string property, float fallback = 0f)
	{
		if (drawer == null || !(drawer.GetProperty(property) is CFloat cFloat))
		{
			return fallback;
		}
		return cFloat;
	}

	private static FxModule? Module(IParticleModule module)
	{
		if (!(module is CParticleInitializerLifeTime cParticleInitializerLifeTime))
		{
			if (!(module is CParticleInitializerPosition cParticleInitializerPosition))
			{
				if (!(module is CParticleInitializerSpawnBox cParticleInitializerSpawnBox))
				{
					if (!(module is CParticleInitializerSpawnSphere cParticleInitializerSpawnSphere))
					{
						if (!(module is CParticleInitializerSpawnCircle cParticleInitializerSpawnCircle))
						{
							if (!(module is CParticleInitializerVelocity cParticleInitializerVelocity))
							{
								if (!(module is CParticleInitializerVelocitySpread cParticleInitializerVelocitySpread))
								{
									if (!(module is CParticleInitializerSize cParticleInitializerSize))
									{
										if (!(module is CParticleInitializerRotation cParticleInitializerRotation))
										{
											if (!(module is CParticleInitializerRotationRate cParticleInitializerRotationRate))
											{
												if (!(module is CParticleInitializerRotation3D cParticleInitializerRotation3D))
												{
													if (!(module is CParticleInitializerRotationRate3D cParticleInitializerRotationRate3D))
													{
														if (!(module is CParticleInitializerAlpha cParticleInitializerAlpha))
														{
															if (!(module is CParticleInitializerColor cParticleInitializerColor))
															{
																if (!(module is CParticleModificatorAcceleration cParticleModificatorAcceleration))
																{
																	if (!(module is CParticleModificatorDrag cParticleModificatorDrag))
																	{
																		if (!(module is CParticleModificatorVelocityOverLife cParticleModificatorVelocityOverLife))
																		{
																			if (!(module is CParticleModificatorSizeOverLife cParticleModificatorSizeOverLife))
																			{
																				if (!(module is CParticleModificatorAlphaOverLife cParticleModificatorAlphaOverLife))
																				{
																					if (!(module is CParticleModificatorColorOverLife cParticleModificatorColorOverLife))
																					{
																						if (!(module is CParticleModificatorRotationOverLife cParticleModificatorRotationOverLife))
																						{
																							if (!(module is CParticleModificatorRotationRateOverLife cParticleModificatorRotationRateOverLife))
																							{
																								if (!(module is CParticleModificatorRotation3DOverLife cParticleModificatorRotation3DOverLife))
																								{
																									if (!(module is CParticleModificatorRotationRate3DOverLife cParticleModificatorRotationRate3DOverLife))
																									{
																										if (!(module is CParticleModificatorTextureAnimation cParticleModificatorTextureAnimation))
																										{
																											if (!(module is CParticleModificatorAlphaByDistance cParticleModificatorAlphaByDistance))
																											{
																												if (!(module is CParticleModificatorSizeByDistance cParticleModificatorSizeByDistance))
																												{
																													if (!(module is CParticleModificatorAlphaOverEffect))
																													{
																														if (!(module is CParticleModificatorVelocityTurbulize cParticleModificatorVelocityTurbulize))
																														{
																															if (module is CParticleModificatorNoise cParticleModificatorNoise)
																															{
																																return new FxModule
																																{
																																	Kind = FxModuleKind.Noise,
																																	A = Vector(cParticleModificatorNoise.Amplitude?.Chunk),
																																	B = Vector(cParticleModificatorNoise.Frequency?.Chunk),
																																	C = Vector(cParticleModificatorNoise.Offset?.Chunk),
																																	ToPosition = cParticleModificatorNoise.ApplyToPosition,
																																	Interval = MathF.Max(MathF.Abs(cParticleModificatorNoise.ChangeRate.X), MathF.Max(MathF.Abs(cParticleModificatorNoise.ChangeRate.Y), MathF.Abs(cParticleModificatorNoise.ChangeRate.Z)))
																																};
																															}
																															return null;
																														}
																														return new FxModule
																														{
																															Kind = FxModuleKind.VelocityTurbulize,
																															A = Vector(cParticleModificatorVelocityTurbulize.Scale?.Chunk),
																															B = Float(cParticleModificatorVelocityTurbulize.TimelifeLimit?.Chunk),
																															Interval = cParticleModificatorVelocityTurbulize.NoiseInterval,
																															Duration = cParticleModificatorVelocityTurbulize.Duration,
																															WorldSpace = cParticleModificatorVelocityTurbulize.WorldSpace
																														};
																													}
																													return new FxModule
																													{
																														Kind = FxModuleKind.AlphaOverEffect
																													};
																												}
																												return new FxModule
																												{
																													Kind = FxModuleKind.SizeByDistance,
																													Distances = new System.Numerics.Vector4(Float(cParticleModificatorSizeByDistance.NearDistanceRangeStart?.Chunk).A.X, Float(cParticleModificatorSizeByDistance.NearDistanceRangeEnd?.Chunk).A.X, Float(cParticleModificatorSizeByDistance.FarDistanceRangeStart?.Chunk).A.X, Float(cParticleModificatorSizeByDistance.FarDistanceRangeEnd?.Chunk).A.X),
																													Multipliers = new System.Numerics.Vector2(Float(cParticleModificatorSizeByDistance.NearDistanceSizeMultiplier?.Chunk).A.X, Float(cParticleModificatorSizeByDistance.FarDistanceSizeMultiplier?.Chunk).A.X)
																												};
																											}
																											return new FxModule
																											{
																												Kind = FxModuleKind.AlphaByDistance,
																												Distances = new System.Numerics.Vector4(cParticleModificatorAlphaByDistance.NearBlendDistance.X, cParticleModificatorAlphaByDistance.NearBlendDistance.Y, cParticleModificatorAlphaByDistance.FarBlendDistance.X, cParticleModificatorAlphaByDistance.FarBlendDistance.Y)
																											};
																										}
																										return new FxModule
																										{
																											Kind = FxModuleKind.TextureAnimation,
																											A = Float(cParticleModificatorTextureAnimation.InitialFrame?.Chunk),
																											B = Float(cParticleModificatorTextureAnimation.AnimationSpeed?.Chunk),
																											BySpeed = (cParticleModificatorTextureAnimation.AnimationMode.ToString() == "TAM_Speed")
																										};
																									}
																									return new FxModule
																									{
																										Kind = FxModuleKind.RotationRate3DOverLife,
																										A = Vector(cParticleModificatorRotationRate3DOverLife.RotationRate?.Chunk)
																									};
																								}
																								return new FxModule
																								{
																									Kind = FxModuleKind.Rotation3DOverLife,
																									A = Vector(cParticleModificatorRotation3DOverLife.Rotation?.Chunk),
																									Modulate = cParticleModificatorRotation3DOverLife.Modulate
																								};
																							}
																							return new FxModule
																							{
																								Kind = FxModuleKind.RotationRateOverLife,
																								A = Float(cParticleModificatorRotationRateOverLife.RotationRate?.Chunk),
																								Modulate = cParticleModificatorRotationRateOverLife.Modulate
																							};
																						}
																						return new FxModule
																						{
																							Kind = FxModuleKind.RotationOverLife,
																							A = Float(cParticleModificatorRotationOverLife.Rotation?.Chunk),
																							Modulate = cParticleModificatorRotationOverLife.Modulate
																						};
																					}
																					return new FxModule
																					{
																						Kind = FxModuleKind.ColorOverLife,
																						A = Color(cParticleModificatorColorOverLife.Color?.Chunk),
																						Modulate = cParticleModificatorColorOverLife.Modulate
																					};
																				}
																				return new FxModule
																				{
																					Kind = FxModuleKind.AlphaOverLife,
																					A = Float(cParticleModificatorAlphaOverLife.Alpha?.Chunk),
																					Modulate = cParticleModificatorAlphaOverLife.Modulate
																				};
																			}
																			return new FxModule
																			{
																				Kind = FxModuleKind.SizeOverLife,
																				A = Vector(cParticleModificatorSizeOverLife.Size?.Chunk),
																				Scale = cParticleModificatorSizeOverLife.Scale,
																				Modulate = cParticleModificatorSizeOverLife.Modulate
																			};
																		}
																		return new FxModule
																		{
																			Kind = FxModuleKind.VelocityOverLife,
																			A = Vector(cParticleModificatorVelocityOverLife.Velocity?.Chunk),
																			Scale = cParticleModificatorVelocityOverLife.Scale,
																			Modulate = cParticleModificatorVelocityOverLife.Modulate,
																			Absolute = cParticleModificatorVelocityOverLife.Absolute
																		};
																	}
																	return new FxModule
																	{
																		Kind = FxModuleKind.Drag,
																		A = Float(cParticleModificatorDrag.DragCoefficient?.Chunk),
																		Scale = cParticleModificatorDrag.Scale
																	};
																}
																return new FxModule
																{
																	Kind = FxModuleKind.Acceleration,
																	A = Vector(cParticleModificatorAcceleration.Direction?.Chunk),
																	B = Float(cParticleModificatorAcceleration.Scale?.Chunk),
																	WorldSpace = cParticleModificatorAcceleration.WorldSpace
																};
															}
															return new FxModule
															{
																Kind = FxModuleKind.Color,
																A = Color(cParticleInitializerColor.Color?.Chunk),
																Seed = cParticleInitializerColor.Seed
															};
														}
														return new FxModule
														{
															Kind = FxModuleKind.Alpha,
															A = Float(cParticleInitializerAlpha.Alpha?.Chunk),
															Seed = cParticleInitializerAlpha.Seed
														};
													}
													return new FxModule
													{
														Kind = FxModuleKind.RotationRate3D,
														A = Vector(cParticleInitializerRotationRate3D.RotationRate?.Chunk),
														Seed = cParticleInitializerRotationRate3D.Seed
													};
												}
												return new FxModule
												{
													Kind = FxModuleKind.Rotation3D,
													A = Vector(cParticleInitializerRotation3D.Rotation?.Chunk),
													Seed = cParticleInitializerRotation3D.Seed
												};
											}
											return new FxModule
											{
												Kind = FxModuleKind.RotationRate,
												A = Float(cParticleInitializerRotationRate.RotationRate?.Chunk),
												Seed = cParticleInitializerRotationRate.Seed
											};
										}
										return new FxModule
										{
											Kind = FxModuleKind.Rotation,
											A = Float(cParticleInitializerRotation.Rotation?.Chunk),
											Seed = cParticleInitializerRotation.Seed
										};
									}
									return new FxModule
									{
										Kind = FxModuleKind.Size,
										A = Vector(cParticleInitializerSize.Size?.Chunk),
										Scale = cParticleInitializerSize.Scale,
										Seed = cParticleInitializerSize.Seed
									};
								}
								return new FxModule
								{
									Kind = FxModuleKind.VelocitySpread,
									A = Float(cParticleInitializerVelocitySpread.Scale?.Chunk),
									Seed = cParticleInitializerVelocitySpread.Seed
								};
							}
							return new FxModule
							{
								Kind = FxModuleKind.Velocity,
								A = Vector(cParticleInitializerVelocity.Velocity?.Chunk),
								Scale = cParticleInitializerVelocity.Scale,
								WorldSpace = cParticleInitializerVelocity.WorldSpace,
								Seed = cParticleInitializerVelocity.Seed
							};
						}
						return new FxModule
						{
							Kind = FxModuleKind.SpawnCircle,
							A = Float(cParticleInitializerSpawnCircle.InnerRadius?.Chunk),
							B = Float(cParticleInitializerSpawnCircle.OuterRadius?.Chunk),
							SurfaceOnly = cParticleInitializerSpawnCircle.SurfaceOnly,
							WorldSpace = cParticleInitializerSpawnCircle.WorldSpace,
							Seed = cParticleInitializerSpawnCircle.Seed,
							Frame = new Matrix4x4(cParticleInitializerSpawnCircle.SpawnToLocal.X.X, cParticleInitializerSpawnCircle.SpawnToLocal.X.Y, cParticleInitializerSpawnCircle.SpawnToLocal.X.Z, 0f, cParticleInitializerSpawnCircle.SpawnToLocal.Y.X, cParticleInitializerSpawnCircle.SpawnToLocal.Y.Y, cParticleInitializerSpawnCircle.SpawnToLocal.Y.Z, 0f, cParticleInitializerSpawnCircle.SpawnToLocal.Z.X, cParticleInitializerSpawnCircle.SpawnToLocal.Z.Y, cParticleInitializerSpawnCircle.SpawnToLocal.Z.Z, 0f, 0f, 0f, 0f, 1f)
						};
					}
					return new FxModule
					{
						Kind = FxModuleKind.SpawnSphere,
						A = Float(cParticleInitializerSpawnSphere.InnerRadius?.Chunk),
						B = Float(cParticleInitializerSpawnSphere.OuterRadius?.Chunk),
						C = Float(cParticleInitializerSpawnSphere.ForceScale?.Chunk),
						SurfaceOnly = cParticleInitializerSpawnSphere.SurfaceOnly,
						WorldSpace = cParticleInitializerSpawnSphere.WorldSpace,
						Outward = cParticleInitializerSpawnSphere.Velocity,
						Seed = cParticleInitializerSpawnSphere.Seed,
						Sides = ((int)((((bool)cParticleInitializerSpawnSphere.SpawnPositiveX) ? 1u : 0u) | (uint)(cParticleInitializerSpawnSphere.SpawnNegativeX ? 2 : 0) | (uint)(cParticleInitializerSpawnSphere.SpawnPositiveY ? 4 : 0) | (uint)(cParticleInitializerSpawnSphere.SpawnNegativeY ? 8 : 0) | (uint)(cParticleInitializerSpawnSphere.SpawnPositiveZ ? 16 : 0)) | (cParticleInitializerSpawnSphere.SpawnNegativeZ ? 32 : 0))
					};
				}
				return new FxModule
				{
					Kind = FxModuleKind.SpawnBox,
					A = Vector(cParticleInitializerSpawnBox.Extents?.Chunk),
					SurfaceOnly = cParticleInitializerSpawnBox.SurfaceOnly,
					WorldSpace = cParticleInitializerSpawnBox.WorldSpace,
					Seed = cParticleInitializerSpawnBox.Seed
				};
			}
			return new FxModule
			{
				Kind = FxModuleKind.Position,
				A = Vector(cParticleInitializerPosition.Position?.Chunk),
				WorldSpace = cParticleInitializerPosition.WorldSpace,
				Seed = cParticleInitializerPosition.Seed
			};
		}
		return new FxModule
		{
			Kind = FxModuleKind.LifeTime,
			A = Float(cParticleInitializerLifeTime.LifeTime?.Chunk),
			Seed = cParticleInitializerLifeTime.Seed
		};
	}

	public static FxValue Float(IEvaluatorFloat? evaluator)
	{
		if (!(evaluator is CEvaluatorFloatConst cEvaluatorFloatConst))
		{
			if (!(evaluator is CEvaluatorFloatRandomUniform cEvaluatorFloatRandomUniform))
			{
				if (!(evaluator is CEvaluatorFloatStartEnd cEvaluatorFloatStartEnd))
				{
					if (evaluator is CEvaluatorFloatCurve cEvaluatorFloatCurve)
					{
						return Curve(cEvaluatorFloatCurve.Curves, 1);
					}
					return FxValue.Zero;
				}
				return new FxValue
				{
					Kind = FxValue.Mode.StartEnd,
					A = new System.Numerics.Vector4(cEvaluatorFloatStartEnd.Start),
					B = new System.Numerics.Vector4(cEvaluatorFloatStartEnd.End)
				};
			}
			return new FxValue
			{
				Kind = FxValue.Mode.Random,
				A = new System.Numerics.Vector4(cEvaluatorFloatRandomUniform.Min),
				B = new System.Numerics.Vector4(cEvaluatorFloatRandomUniform.Max),
				PerChannel = false
			};
		}
		return FxValue.Constant(cEvaluatorFloatConst.Value);
	}

	public static FxValue Vector(IEvaluatorVector? evaluator)
	{
		if (!(evaluator is CEvaluatorVectorConst cEvaluatorVectorConst))
		{
			if (!(evaluator is CEvaluatorVectorRandomUniform cEvaluatorVectorRandomUniform))
			{
				if (!(evaluator is CEvaluatorVectorStartEnd cEvaluatorVectorStartEnd))
				{
					if (!(evaluator is CEvaluatorVectorCurve cEvaluatorVectorCurve))
					{
						if (evaluator is CEvaluatorVectorMultiCurve cEvaluatorVectorMultiCurve)
						{
							return With(MultiCurve(cEvaluatorVectorMultiCurve.Curves), Axes(cEvaluatorVectorMultiCurve.FreeAxes), cEvaluatorVectorMultiCurve.Spill);
						}
						return FxValue.Zero;
					}
					return With(Curve(cEvaluatorVectorCurve.Curves, 4), Axes(cEvaluatorVectorCurve.FreeAxes), cEvaluatorVectorCurve.Spill);
				}
				return new FxValue
				{
					Kind = FxValue.Mode.StartEnd,
					A = V(cEvaluatorVectorStartEnd.Start),
					B = V(cEvaluatorVectorStartEnd.End),
					FreeAxes = Axes(cEvaluatorVectorStartEnd.FreeAxes),
					Spill = cEvaluatorVectorStartEnd.Spill
				};
			}
			return new FxValue
			{
				Kind = FxValue.Mode.Random,
				A = V(cEvaluatorVectorRandomUniform.Min),
				B = V(cEvaluatorVectorRandomUniform.Max),
				FreeAxes = Axes(cEvaluatorVectorRandomUniform.FreeAxes),
				Spill = cEvaluatorVectorRandomUniform.Spill,
				LockX = cEvaluatorVectorRandomUniform.LockX,
				LockY = cEvaluatorVectorRandomUniform.LockY,
				LockZ = cEvaluatorVectorRandomUniform.LockZ,
				LockW = cEvaluatorVectorRandomUniform.LockW
			};
		}
		return new FxValue
		{
			Kind = FxValue.Mode.Constant,
			A = V(cEvaluatorVectorConst.Value),
			FreeAxes = Axes(cEvaluatorVectorConst.FreeAxes),
			Spill = cEvaluatorVectorConst.Spill
		};
	}

	public static FxValue Color(IEvaluatorColor? evaluator)
	{
		if (!(evaluator is CEvaluatorColorConst cEvaluatorColorConst))
		{
			if (!(evaluator is CEvaluatorColorRandom cEvaluatorColorRandom))
			{
				if (!(evaluator is CEvaluatorColorStartEnd cEvaluatorColorStartEnd))
				{
					if (!(evaluator is CEvaluatorColorCurve cEvaluatorColorCurve))
					{
						if (evaluator is CEvaluatorColorMultiCurve cEvaluatorColorMultiCurve)
						{
							return MultiCurve(cEvaluatorColorMultiCurve.Curves);
						}
						return FxValue.One;
					}
					return Curve(cEvaluatorColorCurve.Curves, 4);
				}
				return new FxValue
				{
					Kind = FxValue.Mode.StartEnd,
					A = C(cEvaluatorColorStartEnd.Start),
					B = C(cEvaluatorColorStartEnd.End)
				};
			}
			return new FxValue
			{
				Kind = FxValue.Mode.Random,
				A = C(cEvaluatorColorRandom.Min),
				B = C(cEvaluatorColorRandom.Max),
				PerChannel = cEvaluatorColorRandom.RandomPerChannel
			};
		}
		return FxValue.Constant(C(cEvaluatorColorConst.Value));
	}

	private static FxValue With(FxValue value, int axes, bool spill)
	{
		return new FxValue
		{
			Kind = value.Kind,
			A = value.A,
			B = value.B,
			Times = value.Times,
			Values = value.Values,
			FreeAxes = axes,
			Spill = spill
		};
	}

	private static int Axes(Enum free)
	{
		return free.ToString() switch
		{
			"FVA_One" => 1, 
			"FVA_Two" => 2, 
			"FVA_Three" => 3, 
			_ => 4, 
		};
	}

	private static System.Numerics.Vector4 V(WolvenKit.RED4.Types.Vector4 v)
	{
		return new System.Numerics.Vector4(v.X, v.Y, v.Z, v.W);
	}

	private static System.Numerics.Vector4 C(CColor c)
	{
		return new System.Numerics.Vector4((float)(int)(byte)c.Red / 255f, (float)(int)(byte)c.Green / 255f, (float)(int)(byte)c.Blue / 255f, (float)(int)(byte)c.Alpha / 255f);
	}

	private static FxValue Curve(IEnumerable? points, int channels)
	{
		if (points == null)
		{
			if (channels != 1)
			{
				return FxValue.Constant(System.Numerics.Vector4.Zero);
			}
			return FxValue.Zero;
		}
		List<(float, System.Numerics.Vector4)> list = new List<(float, System.Numerics.Vector4)>();
		foreach (object point in points)
		{
			if (point is IRedCurvePoint redCurvePoint)
			{
				IRedType value = redCurvePoint.GetValue();
				System.Numerics.Vector4 vector;
				if (value is CFloat cFloat)
				{
					vector = new System.Numerics.Vector4(cFloat);
				}
				else if (value is WolvenKit.RED4.Types.Vector4 v)
				{
					vector = V(v);
				}
				else if (value is WolvenKit.RED4.Types.Vector3 vector2)
				{
					vector = new System.Numerics.Vector4(vector2.X, vector2.Y, vector2.Z, 0f);
				}
				else if (value is HDRColor hDRColor)
				{
					vector = new System.Numerics.Vector4(hDRColor.Red, hDRColor.Green, hDRColor.Blue, hDRColor.Alpha);
				}
				else
				{
					vector = ((!(value is CColor c)) ? default(System.Numerics.Vector4) : C(c));
				}
				System.Numerics.Vector4 item = vector;
				list.Add((redCurvePoint.GetPoint(), item));
			}
		}
		if (list.Count == 0)
		{
			return FxValue.Zero;
		}
		list.Sort(((float Time, System.Numerics.Vector4 Value) a, (float Time, System.Numerics.Vector4 Value) b) => a.Time.CompareTo(b.Time));
		if (list.Count == 1)
		{
			return FxValue.Constant(list[0].Item2);
		}
		float[] element = list.Select(((float Time, System.Numerics.Vector4 Value) k) => k.Time).ToArray();
		float[][] array = new float[channels][];
		int c2;
		for (c2 = 0; c2 < channels; c2++)
		{
			array[c2] = list.Select(((float Time, System.Numerics.Vector4 Value) k) => c2 switch
			{
				0 => k.Value.X, 
				1 => k.Value.Y, 
				2 => k.Value.Z, 
				_ => k.Value.W, 
			}).ToArray();
		}
		return new FxValue
		{
			Kind = FxValue.Mode.Curve,
			Times = Enumerable.Repeat(element, channels).ToArray(),
			Values = array,
			FreeAxes = ((channels == 1) ? 1 : 4)
		};
	}

	private static FxValue MultiCurve(IRedMultiChannelCurve? curve)
	{
		if (curve == null)
		{
			return FxValue.Zero;
		}
		byte[] data = curve.Data;
		int num = (int)Math.Min(curve.NumChannels, 4u);
		if (data == null || num == 0 || data.Length < num * 12)
		{
			return FxValue.Zero;
		}
		float[][] array = new float[num][];
		float[][] array2 = new float[num][];
		List<int> list = new List<int> { data.Length };
		for (int i = 0; i < (int)curve.NumChannels && i * 12 + 12 <= data.Length; i++)
		{
			list.Add(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i * 12 + 4)));
			list.Add(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i * 12 + 8)));
		}
		list.Sort();
		for (int j = 0; j < num; j++)
		{
			int num2 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(j * 12));
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(j * 12 + 4));
			int valueAt = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(j * 12 + 8));
			if (num2 <= 0 || num2 > 4096 || num3 < 0 || valueAt < 0 || num3 + 4 * num2 > data.Length)
			{
				array[j] = new float[1];
				array2[j] = new float[1];
				continue;
			}
			int num4 = list.First((int o) => o > valueAt);
			int num5 = Math.Max(1, (num4 - valueAt) / 4 / num2);
			array[j] = new float[num2];
			array2[j] = new float[num2];
			for (int num6 = 0; num6 < num2; num6++)
			{
				array[j][num6] = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(num3 + 4 * num6));
				int num7 = valueAt + 4 * num6 * num5;
				array2[j][num6] = ((num7 + 4 <= data.Length) ? BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(num7)) : 0f);
			}
		}
		return new FxValue
		{
			Kind = FxValue.Mode.Curve,
			Times = array,
			Values = array2
		};
	}

	private static FxMaterial Material(CParticleEmitter e, FxDrawer drawer, Func<string, CMaterialInstance?>? instances)
	{
		List<CMaterialInstance> list = new List<CMaterialInstance>();
		string text = e.Material.DepotPath.GetResolvedText() ?? "";
		if (e.LocalMaterialInstance?.Chunk is CMaterialInstance cMaterialInstance)
		{
			list.Add(cMaterialInstance);
			text = cMaterialInstance.BaseMaterial.DepotPath.GetResolvedText() ?? text;
		}
		for (int i = 0; i < 6; i++)
		{
			if (!text.EndsWith(".mi", StringComparison.OrdinalIgnoreCase))
			{
				break;
			}
			CMaterialInstance cMaterialInstance2 = instances?.Invoke(text);
			if (cMaterialInstance2 == null)
			{
				break;
			}
			list.Add(cMaterialInstance2);
			text = cMaterialInstance2.BaseMaterial.DepotPath.GetResolvedText() ?? "";
		}
		string text2 = Path.GetFileNameWithoutExtension(text).ToLowerInvariant();
		FxShader fxShader;
		if (drawer == FxDrawer.Mesh)
		{
			fxShader = (text2.StartsWith("metal_base", StringComparison.Ordinal) ? FxShader.Mesh : FxShader.Unsupported);
		}
		else
		{
			FxShader fxShader2;
			switch (text2)
			{
			case "blackbodyradiation_distant":
			case "blackbodyradiation":
			case "blackbodyradiation_notxaa":
			case "balckbodyradiation_v2":
			case "blackbody_lit":
			case "blackbody_simple":
				fxShader2 = FxShader.Blackbody;
				break;
			case "particles_generic_expanded":
			case "particles_generic":
				fxShader2 = FxShader.Generic;
				break;
			default:
				fxShader2 = FxShader.Unsupported;
				break;
			}
			fxShader = fxShader2;
		}
		FxShader shader = fxShader;
		FxMaterial fxMaterial = new FxMaterial
		{
			Shader = shader,
			Template = text
		};
		for (int num = list.Count - 1; num >= 0; num--)
		{
			foreach (CKeyValuePair value2 in list[num].Values)
			{
				string key = value2.Key.ToString() ?? "";
				IRedType value = value2.Value;
				if (!(value is CFloat cFloat))
				{
					if (!(value is CColor c))
					{
						if (!(value is WolvenKit.RED4.Types.Vector4 v))
						{
							if (value is IRedResourceReference { DepotPath: var depotPath })
							{
								string resolvedText = depotPath.GetResolvedText();
								if (resolvedText != null && resolvedText.Length > 0)
								{
									fxMaterial.Textures[key] = resolvedText;
								}
							}
						}
						else
						{
							fxMaterial.Vectors[key] = V(v);
						}
					}
					else
					{
						fxMaterial.Vectors[key] = C(c);
					}
				}
				else
				{
					fxMaterial.Scalars[key] = cFloat;
				}
			}
		}
		return fxMaterial;
	}

	public static FxEffect ReadEffect(worldEffect effect, string path)
	{
		List<FxEffectParticles> list = new List<FxEffectParticles>();
		List<FxEffectSound> list2 = new List<FxEffectSound>();
		List<FxEffectLight> list3 = new List<FxEffectLight>();
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.Ordinal);
		List<effectTrackItem> items = new List<effectTrackItem>();
		Walk(effect.TrackRoot?.Chunk);
		if (items.Count == 0)
		{
			foreach (CHandle<effectTrackItem> @event in effect.Events)
			{
				effectTrackItem chunk = @event.Chunk;
				if (chunk != null)
				{
					items.Add(chunk);
				}
			}
		}
		foreach (effectTrackItem item in items)
		{
			effectTrackItem effectTrackItem2 = item;
			if (!(effectTrackItem2 is effectTrackItemParticles { ParticleSystem: { DepotPath: var depotPath } } effectTrackItemParticles2))
			{
				if (!(effectTrackItem2 is effectTrackItemSound { EventName: var eventName } effectTrackItemSound2))
				{
					if (effectTrackItem2 is effectTrackItemPointLight effectTrackItemPointLight2)
					{
						list3.Add(new FxEffectLight
						{
							Begin = Math.Max(0f, effectTrackItemPointLight2.TimeBegin),
							Duration = Math.Max(0f, effectTrackItemPointLight2.TimeDuration),
							Offset = new System.Numerics.Vector3(effectTrackItemPointLight2.Offset.X, effectTrackItemPointLight2.Offset.Y, effectTrackItemPointLight2.Offset.Z),
							Color = new System.Numerics.Vector3((float)(int)(byte)effectTrackItemPointLight2.Color.Red / 255f, (float)(int)(byte)effectTrackItemPointLight2.Color.Green / 255f, (float)(int)(byte)effectTrackItemPointLight2.Color.Blue / 255f),
							Radius = Float(effectTrackItemPointLight2.Radius.Evaluator?.Chunk, 1f),
							Intensity = Float(effectTrackItemPointLight2.Intensity.Evaluator?.Chunk, 1f),
							Ev = effectTrackItemPointLight2.EV
						});
						continue;
					}
					if (effectTrackItem2 is effectTrackItemLoopMarker)
					{
						continue;
					}
				}
				else
				{
					string text = eventName.ToString();
					if (text != null && text.Length > 0 && text != "None")
					{
						list2.Add(new FxEffectSound
						{
							Event = text,
							Begin = Math.Max(0f, effectTrackItemSound2.TimeBegin)
						});
						continue;
					}
				}
			}
			else
			{
				string resolvedText = depotPath.GetResolvedText();
				if (resolvedText != null && resolvedText.Length > 0)
				{
					list.Add(new FxEffectParticles
					{
						System = resolvedText,
						Begin = Math.Max(0f, effectTrackItemParticles2.TimeBegin),
						Duration = Math.Max(0f, effectTrackItemParticles2.TimeDuration),
						EmissionScale = Float(effectTrackItemParticles2.EmissionScale.Evaluator?.Chunk, 1f),
						Alpha = Float(effectTrackItemParticles2.Alpha.Evaluator?.Chunk, 1f),
						Size = Float(effectTrackItemParticles2.Size.Evaluator?.Chunk, 1f),
						Velocity = Float(effectTrackItemParticles2.Velocity.Evaluator?.Chunk, 1f)
					});
					continue;
				}
			}
			sortedSet.Add(item.GetType().Name.Replace("effectTrackItem", ""));
		}
		(float, float)? loop = ((effect.EffectLoops.Count > 0 && (float)effect.EffectLoops[0].EndTime > (float)effect.EffectLoops[0].StartTime) ? new (float, float)?((Math.Max(0f, effect.EffectLoops[0].StartTime), effect.EffectLoops[0].EndTime)) : (((float, float)?)null));
		return new FxEffect
		{
			Path = path,
			Length = Math.Max(effect.Length, 0.01f),
			Loop = loop,
			Particles = list.ToArray(),
			Sounds = list2.ToArray(),
			Lights = list3.ToArray(),
			Skipped = sortedSet.ToArray()
		};
		void Walk(effectTrackBase? track)
		{
			if (track is effectTrackGroup effectTrackGroup2)
			{
				{
					foreach (CHandle<effectTrackBase> track in effectTrackGroup2.Tracks)
					{
						Walk(track.Chunk);
					}
					return;
				}
			}
			if (!(track is effectTrack effectTrack2))
			{
				return;
			}
			foreach (CHandle<effectTrackItem> item2 in effectTrack2.Items)
			{
				effectTrackItem chunk2 = item2.Chunk;
				if (chunk2 != null)
				{
					items.Add(chunk2);
				}
			}
		}
	}

	private static FxValue Float(IEvaluatorFloat? evaluator, float fallback)
	{
		if (evaluator != null)
		{
			return Float(evaluator);
		}
		return FxValue.Constant(fallback);
	}
}
