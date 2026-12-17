// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

internal static class ParticleBlobModules
{
	public static readonly int[] ModifierOrder = new int[34]
	{
		0, 1, 2, 3, 4, 5, 6, 7, 8, 9,
		10, 11, 14, 15, 16, 12, 13, 18, 19, 20,
		21, 23, 22, 24, 25, 26, 27, 28, 29, 30,
		31, 32, 33, 34
	};

	private static IEvaluator Ev(IRedBaseHandle? handle, string module, string property)
	{
		return (handle?.GetValue() as IEvaluator) ?? throw new ParticleBlobRefusal(module + "." + property + ": no evaluator");
	}

	private static byte[] Concat(params byte[][] parts)
	{
		return parts.SelectMany((byte[] p) => p).ToArray();
	}

	private static byte[] U8(bool value)
	{
		return new byte[1] { value ? ((byte)1) : ((byte)0) };
	}

	private static byte[] F32(params float[] values)
	{
		ParticleBlobBytes particleBlobBytes = new ParticleBlobBytes();
		foreach (float value in values)
		{
			particleBlobBytes.F32(value);
		}
		return particleBlobBytes.ToArray();
	}

	public static (int Bit, byte[] Data)[]? Initializer(IParticleModule m, int particleType)
	{
		bool flag = particleType == 4;
		int num;
		if (!(m is CParticleInitializerRotation))
		{
			if (!(m is CParticleInitializerRotationRate))
			{
				if (!(m is CParticleInitializerRotation3D))
				{
					if (!(m is CParticleInitializerRotationRate3D))
					{
						if (!(m is CParticleInitializerAlpha cParticleInitializerAlpha))
						{
							if (!(m is CParticleInitializerColor cParticleInitializerColor))
							{
								if (!(m is CParticleInitializerLifeTime cParticleInitializerLifeTime))
								{
									if (!(m is CParticleInitializerPosition cParticleInitializerPosition))
									{
										if (!(m is CParticleInitializerSize cParticleInitializerSize))
										{
											if (!(m is CParticleInitializerSpawnBox cParticleInitializerSpawnBox))
											{
												if (!(m is CParticleInitializerSpawnCircle { SpawnToLocal: var spawnToLocal } cParticleInitializerSpawnCircle))
												{
													if (!(m is CParticleInitializerSpawnSphere cParticleInitializerSpawnSphere))
													{
														if (!(m is CParticleInitializerVelocity cParticleInitializerVelocity))
														{
															if (!(m is CParticleInitializerVelocityInherit cParticleInitializerVelocityInherit))
															{
																if (!(m is CParticleInitializerVelocitySpread cParticleInitializerVelocitySpread))
																{
																	if (!(m is CParticleModificatorTextureAnimation cParticleModificatorTextureAnimation))
																	{
																		if (!(m is CParticleModificatorCollision))
																		{
																			if (m is IParticleModificator)
																			{
																				return Array.Empty<(int, byte[])>();
																			}
																			return null;
																		}
																		return new (int, byte[])[1] { (30, Array.Empty<byte>()) };
																	}
																	return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(cParticleModificatorTextureAnimation.InitialFrame?.GetValue() as IEvaluator) ? 29 : 28, Array.Empty<byte>()) };
																}
																return new (int, byte[])[1] { (27, Concat(ParticleBlobEvaluators.Block(Ev(cParticleInitializerVelocitySpread.Scale, "VelocitySpread", "scale"), 1), U8(cParticleInitializerVelocitySpread.ConserveMomentum))) };
															}
															IEvaluator evaluator = Ev(cParticleInitializerVelocityInherit.Scale, "VelocityInherit", "scale");
															return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator) ? 26 : 25, ParticleBlobEvaluators.Block(evaluator, 1)) };
														}
														IEvaluator evaluator2 = Ev(cParticleInitializerVelocity.Velocity, "Velocity", "velocity");
														return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator2) ? 24 : 23, Concat(ParticleBlobEvaluators.Block(evaluator2, 3, cParticleInitializerVelocity.Scale), U8(cParticleInitializerVelocity.WorldSpace))) };
													}
													return new (int, byte[])[1] { (22, Concat(U8(cParticleInitializerSpawnSphere.SpawnPositiveX), U8(cParticleInitializerSpawnSphere.SpawnNegativeX), U8(cParticleInitializerSpawnSphere.SpawnPositiveY), U8(cParticleInitializerSpawnSphere.SpawnNegativeY), U8(cParticleInitializerSpawnSphere.SpawnPositiveZ), U8(cParticleInitializerSpawnSphere.SpawnNegativeZ), U8(cParticleInitializerSpawnSphere.WorldSpace), ParticleBlobEvaluators.Block(Ev(cParticleInitializerSpawnSphere.OuterRadius, "SpawnSphere", "outerRadius"), 1), ParticleBlobEvaluators.Block(Ev(cParticleInitializerSpawnSphere.InnerRadius, "SpawnSphere", "innerRadius"), 1), ParticleBlobEvaluators.Block(Ev(cParticleInitializerSpawnSphere.ForceScale, "SpawnSphere", "forceScale"), 1), U8(cParticleInitializerSpawnSphere.SurfaceOnly), U8(cParticleInitializerSpawnSphere.Velocity))) };
												}
												Vector4 vector = spawnToLocal?.W;
												return new (int, byte[])[1] { (21, Concat(ParticleBlobEvaluators.Block(Ev(cParticleInitializerSpawnCircle.OuterRadius, "SpawnCircle", "outerRadius"), 1), ParticleBlobEvaluators.Block(Ev(cParticleInitializerSpawnCircle.InnerRadius, "SpawnCircle", "innerRadius"), 1), U8(cParticleInitializerSpawnCircle.SurfaceOnly), (vector == null) ? F32(new float[3]) : F32(vector.X, vector.Y, vector.Z), U8(cParticleInitializerSpawnCircle.WorldSpace))) };
											}
											return new (int, byte[])[1] { (20, Concat(ParticleBlobEvaluators.Block(Ev(cParticleInitializerSpawnBox.Extents, "SpawnBox", "extents"), 3), U8(cParticleInitializerSpawnBox.WorldSpace), U8(cParticleInitializerSpawnBox.SurfaceOnly))) };
										}
										IEvaluator evaluator3 = Ev(cParticleInitializerSize.Size, "Size", "size");
										bool flag2 = ParticleBlobEvaluators.IsRandom(evaluator3);
										byte[] array = ParticleBlobEvaluators.Block(evaluator3, flag ? 3 : 2, cParticleInitializerSize.Scale);
										if (flag2)
										{
											array = Concat(array, new byte[1] { (byte)ParticleBlobEvaluators.LockByte(evaluator3) });
										}
										return new (int, byte[])[1] { ((!flag) ? (flag2 ? 17 : 16) : (flag2 ? 19 : 18), array) };
									}
									IEvaluator evaluator4 = Ev(cParticleInitializerPosition.Position, "Position", "position");
									return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator4) ? 7 : 6, Concat(ParticleBlobEvaluators.Block(evaluator4, 3), F32(cParticleInitializerPosition.Offset))) };
								}
								IEvaluator evaluator5 = Ev(cParticleInitializerLifeTime.LifeTime, "LifeTime", "lifeTime");
								return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator5) ? 5 : 4, ParticleBlobEvaluators.Block(evaluator5, 1)) };
							}
							IEvaluator evaluator6 = Ev(cParticleInitializerColor.Color, "Color", "color");
							return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator6) ? 3 : 2, ParticleBlobEvaluators.Block(evaluator6, 3)) };
						}
						IEvaluator evaluator7 = Ev(cParticleInitializerAlpha.Alpha, "Alpha", "alpha");
						return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator7) ? 1 : 0, ParticleBlobEvaluators.Block(evaluator7, 1)) };
					}
					num = 3;
				}
				else
				{
					num = 2;
				}
				if (flag)
				{
					switch (num)
					{
					case 2:
					{
						CParticleInitializerRotation3D cParticleInitializerRotation3D = (CParticleInitializerRotation3D)m;
						IEvaluator evaluator9 = Ev(cParticleInitializerRotation3D.Rotation, "Rotation3D", "rotation");
						return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator9) ? 11 : 10, ParticleBlobEvaluators.Block(evaluator9, 3)) };
					}
					case 3:
					{
						CParticleInitializerRotationRate3D cParticleInitializerRotationRate3D = (CParticleInitializerRotationRate3D)m;
						IEvaluator evaluator8 = Ev(cParticleInitializerRotationRate3D.RotationRate, "RotationRate3D", "rotationRate");
						return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator8) ? 15 : 14, ParticleBlobEvaluators.Block(evaluator8, 3)) };
					}
					}
				}
				return Array.Empty<(int, byte[])>();
			}
			num = 1;
		}
		else
		{
			num = 0;
		}
		if (particleType == 0)
		{
			switch (num)
			{
			case 0:
			{
				CParticleInitializerRotation cParticleInitializerRotation = (CParticleInitializerRotation)m;
				IEvaluator evaluator11 = Ev(cParticleInitializerRotation.Rotation, "Rotation", "rotation");
				return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator11) ? 9 : 8, ParticleBlobEvaluators.Block(evaluator11, 1)) };
			}
			case 1:
			{
				CParticleInitializerRotationRate cParticleInitializerRotationRate = (CParticleInitializerRotationRate)m;
				IEvaluator evaluator10 = Ev(cParticleInitializerRotationRate.RotationRate, "RotationRate", "rotationRate");
				return new (int, byte[])[1] { (ParticleBlobEvaluators.IsRandom(evaluator10) ? 13 : 12, ParticleBlobEvaluators.Block(evaluator10, 1)) };
			}
			}
		}
		return Array.Empty<(int, byte[])>();
	}

	public static (int Bit, byte[] Data)[]? Modifier(IParticleModule m, int particleType)
	{
		bool flag = particleType == 4;
		if (!(m is IParticleInitializer))
		{
			goto IL_0aba;
		}
		if (m is IParticleModificator)
		{
			int num2;
			if (!(m is CParticleModificatorVelocityTurbulize))
			{
				if (!(m is CParticleModificatorOrbit))
				{
					if (!(m is CParticleModificatorRotationOverLife))
					{
						if (!(m is CParticleModificatorRotationRateOverLife))
						{
							if (!(m is CParticleModificatorRotation3DOverLife))
							{
								if (!(m is CParticleModificatorRotationRate3DOverLife))
								{
									if (!(m is CParticleModificatorVelocityOverLife cParticleModificatorVelocityOverLife))
									{
										if (!(m is CParticleModificatorAcceleration cParticleModificatorAcceleration))
										{
											if (!(m is CParticleModificatorAlphaOverLife cParticleModificatorAlphaOverLife))
											{
												if (!(m is CParticleModificatorColorOverLife cParticleModificatorColorOverLife))
												{
													if (!(m is CParticleModificatorSizeOverLife cParticleModificatorSizeOverLife))
													{
														if (!(m is CParticleModificatorTextureAnimation cParticleModificatorTextureAnimation))
														{
															if (!(m is CParticleModificatorTarget cParticleModificatorTarget))
															{
																if (!(m is CParticleModificatorAlphaOverEffect))
																{
																	if (!(m is CParticleModificatorCollision))
																	{
																		if (!(m is CParticleModificatorAlphaByDistance { NearBlendDistance: var nearBlendDistance, FarBlendDistance: var farBlendDistance }))
																		{
																			if (!(m is CParticleModificatorNoise { ChangeRate: var changeRate } cParticleModificatorNoise))
																			{
																				if (!(m is CParticleModificatorForce { Pivot: var pivot } cParticleModificatorForce))
																				{
																					if (!(m is CParticleModificatorDrag cParticleModificatorDrag))
																					{
																						if (!(m is CParticleModificatorSizeByDistance cParticleModificatorSizeByDistance))
																						{
																							if (!(m is IParticleModificator))
																							{
																								goto IL_0aba;
																							}
																							return null;
																						}
																						return new (int, byte[])[1] { (flag ? 34 : 33, Concat(ParticleBlobEvaluators.Block(Ev(cParticleModificatorSizeByDistance.NearDistanceRangeStart, "SizeByDistance", "nearDistanceRangeStart"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorSizeByDistance.NearDistanceRangeEnd, "SizeByDistance", "nearDistanceRangeEnd"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorSizeByDistance.NearDistanceSizeMultiplier, "SizeByDistance", "nearDistanceSizeMultiplier"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorSizeByDistance.FarDistanceRangeStart, "SizeByDistance", "farDistanceRangeStart"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorSizeByDistance.FarDistanceRangeEnd, "SizeByDistance", "farDistanceRangeEnd"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorSizeByDistance.FarDistanceSizeMultiplier, "SizeByDistance", "farDistanceSizeMultiplier"), 1))) };
																					}
																					return new (int, byte[])[1] { (32, Concat(F32(cParticleModificatorDrag.Scale), ParticleBlobEvaluators.Block(Ev(cParticleModificatorDrag.DragCoefficient, "Drag", "dragCoefficient"), 1))) };
																				}
																				float num = cParticleModificatorForce.Radius;
																				return new (int, byte[])[1] { (30, Concat((pivot == null) ? F32(new float[3]) : F32(pivot.X, pivot.Y, pivot.Z), F32(num * num), ParticleBlobEvaluators.Block(Ev(cParticleModificatorForce.Scale, "Force", "scale"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorForce.Damp, "Force", "damp"), 3))) };
																			}
																			return new (int, byte[])[1] { (28, Concat(ParticleBlobEvaluators.Block(Ev(cParticleModificatorNoise.Amplitude, "Noise", "amplitude"), 3), ParticleBlobEvaluators.Block(Ev(cParticleModificatorNoise.Offset, "Noise", "offset"), 3), ParticleBlobEvaluators.Block(Ev(cParticleModificatorNoise.Frequency, "Noise", "frequency"), 3), (changeRate == null) ? F32(new float[3]) : F32(changeRate.X, changeRate.Y, changeRate.Z), U8(cParticleModificatorNoise.ApplyToPosition), U8(cParticleModificatorNoise.WorldSpaceOffset))) };
																		}
																		return new (int, byte[])[1] { (27, F32(nearBlendDistance?.X ?? ((CFloat)0f), nearBlendDistance?.Y ?? ((CFloat)0f), farBlendDistance?.X ?? ((CFloat)0f), farBlendDistance?.Y ?? ((CFloat)0f))) };
																	}
																	return new (int, byte[])[1] { (26, Array.Empty<byte>()) };
																}
																return new (int, byte[])[1] { (25, Array.Empty<byte>()) };
															}
															return new (int, byte[])[1] { (22, Concat(ParticleBlobEvaluators.Block(Ev(cParticleModificatorTarget.Position, "Target", "position"), 3), ParticleBlobEvaluators.Block(Ev(cParticleModificatorTarget.ForceScale, "Target", "forceScale"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorTarget.KillRadius, "Target", "killRadius"), 1), F32(cParticleModificatorTarget.MaxForce))) };
														}
														IEvaluator evaluator = Ev(cParticleModificatorTextureAnimation.AnimationSpeed, "TextureAnimation", "animationSpeed");
														bool flag2 = (Enums.ETextureAnimationMode)cParticleModificatorTextureAnimation.AnimationMode == Enums.ETextureAnimationMode.TAM_LifeTime;
														return new (int, byte[])[1] { (flag2 ? 21 : 20, Concat(ParticleBlobEvaluators.Block(evaluator, 1), U8(flag2 && evaluator is CEvaluatorFloatCurve))) };
													}
													return new (int, byte[])[1] { ((!flag) ? (cParticleModificatorSizeOverLife.Modulate ? 13 : 12) : (cParticleModificatorSizeOverLife.Modulate ? 19 : 18), ParticleBlobEvaluators.Block(Ev(cParticleModificatorSizeOverLife.Size, "SizeOverLife", "size"), flag ? 3 : 2, cParticleModificatorSizeOverLife.Scale)) };
												}
												return new (int, byte[])[1] { (cParticleModificatorColorOverLife.Modulate ? 7 : 6, ParticleBlobEvaluators.Block(Ev(cParticleModificatorColorOverLife.Color, "ColorOverLife", "color"), 3)) };
											}
											return new (int, byte[])[1] { (cParticleModificatorAlphaOverLife.Modulate ? 5 : 4, ParticleBlobEvaluators.Block(Ev(cParticleModificatorAlphaOverLife.Alpha, "AlphaOverLife", "alpha"), 1)) };
										}
										return new (int, byte[])[1] { (cParticleModificatorAcceleration.WorldSpace ? 3 : 2, Concat(ParticleBlobEvaluators.Block(Ev(cParticleModificatorAcceleration.Direction, "Acceleration", "direction"), 3), ParticleBlobEvaluators.Block(Ev(cParticleModificatorAcceleration.Scale, "Acceleration", "scale"), 1))) };
									}
									return new (int, byte[])[1] { (((bool)cParticleModificatorVelocityOverLife.Modulate) ? 1 : 0, ParticleBlobEvaluators.Block(Ev(cParticleModificatorVelocityOverLife.Velocity, "VelocityOverLife", "velocity"), 3, cParticleModificatorVelocityOverLife.Scale)) };
								}
								num2 = 6;
							}
							else
							{
								num2 = 5;
							}
							if (flag)
							{
								switch (num2)
								{
								case 5:
								{
									CParticleModificatorRotation3DOverLife cParticleModificatorRotation3DOverLife = (CParticleModificatorRotation3DOverLife)m;
									return new (int, byte[])[1] { (cParticleModificatorRotation3DOverLife.Modulate ? 15 : 14, ParticleBlobEvaluators.Block(Ev(cParticleModificatorRotation3DOverLife.Rotation, "Rotation3DOverLife", "rotation"), 3)) };
								}
								case 6:
								{
									CParticleModificatorRotationRate3DOverLife cParticleModificatorRotationRate3DOverLife = (CParticleModificatorRotationRate3DOverLife)m;
									return new (int, byte[])[1] { (16, ParticleBlobEvaluators.Block(Ev(cParticleModificatorRotationRate3DOverLife.RotationRate, "RotationRate3DOverLife", "rotationRate"), 3)) };
								}
								}
							}
							return Array.Empty<(int, byte[])>();
						}
						num2 = 4;
					}
					else
					{
						num2 = 3;
					}
					if (particleType == 0)
					{
						switch (num2)
						{
						case 3:
						{
							CParticleModificatorRotationOverLife cParticleModificatorRotationOverLife = (CParticleModificatorRotationOverLife)m;
							return new (int, byte[])[1] { (cParticleModificatorRotationOverLife.Modulate ? 9 : 8, ParticleBlobEvaluators.Block(Ev(cParticleModificatorRotationOverLife.Rotation, "RotationOverLife", "rotation"), 1)) };
						}
						case 4:
						{
							CParticleModificatorRotationRateOverLife cParticleModificatorRotationRateOverLife = (CParticleModificatorRotationRateOverLife)m;
							return new (int, byte[])[1] { (cParticleModificatorRotationRateOverLife.Modulate ? 11 : 10, ParticleBlobEvaluators.Block(Ev(cParticleModificatorRotationRateOverLife.RotationRate, "RotationRateOverLife", "rotationRate"), 1)) };
						}
						}
					}
					return Array.Empty<(int, byte[])>();
				}
				num2 = 2;
			}
			else
			{
				num2 = 1;
			}
			if (!flag)
			{
				switch (num2)
				{
				case 1:
				{
					CParticleModificatorVelocityTurbulize cParticleModificatorVelocityTurbulize = (CParticleModificatorVelocityTurbulize)m;
					return new (int, byte[])[1] { (24, Concat(ParticleBlobEvaluators.Block(Ev(cParticleModificatorVelocityTurbulize.TimelifeLimit, "VelocityTurbulize", "timelifeLimit"), 1), ParticleBlobEvaluators.Block(Ev(cParticleModificatorVelocityTurbulize.Scale, "VelocityTurbulize", "scale"), 3), U8(cParticleModificatorVelocityTurbulize.WorldSpace))) };
				}
				case 2:
				{
					CParticleModificatorOrbit o = (CParticleModificatorOrbit)m;
					return new (int, byte[])[1] { (31, Orbit(o)) };
				}
				}
			}
			return Array.Empty<(int, byte[])>();
		}
		return Array.Empty<(int, byte[])>();
		IL_0aba:
		return Array.Empty<(int, byte[])>();
	}

	private static byte[] Orbit(CParticleModificatorOrbit o)
	{
		float num = (float)Math.PI * 2f;
		float num2 = (float)Math.PI / 2f;
		float[] ks = new float[3]
		{
			num,
			num,
			0f - num
		};
		float[][] array = LoHi(o.Offset, "offset");
		float[][] array2 = LoHi(o.Frequency, "frequency");
		float[][] array3 = LoHi(o.Phase, "phase");
		float[] array4 = BaseRange(array[0], array[1], new float[3] { 0.5f, 0.5f, 0.5f }, null);
		float[] array5 = BaseRange(array2[0], array2[1], ks, null);
		bool flag = array2[0][0] != 0f || array2[1][0] != 0f;
		float[] array6 = BaseRange(array3[0], array3[1], ks, new float[3]
		{
			flag ? num2 : 0f,
			0f,
			num2
		});
		ParticleBlobBytes particleBlobBytes = new ParticleBlobBytes();
		float[][] array7 = new float[3][] { array4, array5, array6 };
		foreach (float[] obj in array7)
		{
			particleBlobBytes.U16(2).U16(28);
			float[] array8 = obj;
			foreach (float value in array8)
			{
				particleBlobBytes.F32(value);
			}
		}
		return particleBlobBytes.U8(o.OverridePosition).ToArray();
		static float[] BaseRange(float[] lo, float[] hi, float[] array10, float[]? add)
		{
			float[] array9 = new float[6];
			for (int k = 0; k < 3; k++)
			{
				float num3 = lo[k] * array10[k];
				float num4 = hi[k] * array10[k];
				if (add != null)
				{
					num3 += add[k];
					num4 += add[k];
				}
				array9[k] = num3;
				array9[3 + k] = num4 - num3;
			}
			return array9;
		}
		static float[][] LoHi(IRedBaseHandle? handle, string property)
		{
			IEvaluator evaluator = Ev(handle, "Orbit", property);
			if (ParticleBlobEvaluators.IsCurve(evaluator))
			{
				throw new ParticleBlobRefusal("Orbit with a curve (not decoded)");
			}
			float[][] array9 = ParticleBlobEvaluators.Rows(evaluator, 3);
			if (array9.Length != 2)
			{
				throw new ParticleBlobRefusal("Orbit with a curve (not decoded)");
			}
			return array9;
		}
	}
}
