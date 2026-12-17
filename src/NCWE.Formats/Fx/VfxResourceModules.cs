// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using NCWE.Core.Fx;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Fx;

public static class VfxResourceModules
{
	public static IEvaluatorFloat Float(FxValue v)
	{
		switch (v.Kind)
		{
		case FxValue.Mode.Random:
			return new CEvaluatorFloatRandomUniform
			{
				Min = v.A.X,
				Max = v.B.X
			};
		case FxValue.Mode.StartEnd:
			return new CEvaluatorFloatStartEnd
			{
				Start = v.A.X,
				End = v.B.X
			};
		case FxValue.Mode.Curve:
		{
			List<(float, System.Numerics.Vector4)> list = Keys(v, 1);
			if (list.Count == 0)
			{
				return new CEvaluatorFloatConst
				{
					Value = 0f
				};
			}
			CLegacySingleChannelCurve<CFloat> cLegacySingleChannelCurve = new CLegacySingleChannelCurve<CFloat>
			{
				InterpolationType = Enums.EInterpolationType.Linear,
				LinkType = Enums.ESegmentsLinkType.ESLT_Normal
			};
			foreach (var (num, vector) in list)
			{
				cLegacySingleChannelCurve.Add(num, vector.X);
			}
			return new CEvaluatorFloatCurve
			{
				Curves = cLegacySingleChannelCurve,
				NumberOfCurveSamples = Samples(list)
			};
		}
		default:
			return new CEvaluatorFloatConst
			{
				Value = v.A.X
			};
		}
	}

	public static IEvaluatorVector Vector(FxValue v)
	{
		IEvaluatorVector evaluatorVector;
		switch (v.Kind)
		{
		case FxValue.Mode.Random:
		{
			bool flag = !v.PerChannel;
			evaluatorVector = new CEvaluatorVectorRandomUniform
			{
				Min = V(v.A),
				Max = V(v.B),
				LockX = (flag || v.LockX),
				LockY = (flag || v.LockY),
				LockZ = (flag || v.LockZ),
				LockW = (flag || v.LockW)
			};
			break;
		}
		case FxValue.Mode.StartEnd:
			evaluatorVector = new CEvaluatorVectorStartEnd
			{
				Start = V(v.A),
				End = V(v.B)
			};
			break;
		case FxValue.Mode.Curve:
		{
			List<(float, System.Numerics.Vector4)> list = Keys(v, 4);
			if (list.Count == 0)
			{
				evaluatorVector = new CEvaluatorVectorConst
				{
					Value = V(System.Numerics.Vector4.Zero)
				};
				break;
			}
			CLegacySingleChannelCurve<WolvenKit.RED4.Types.Vector4> cLegacySingleChannelCurve = new CLegacySingleChannelCurve<WolvenKit.RED4.Types.Vector4>
			{
				InterpolationType = Enums.EInterpolationType.Linear,
				LinkType = Enums.ESegmentsLinkType.ESLT_Normal
			};
			foreach (var (num, v2) in list)
			{
				cLegacySingleChannelCurve.Add(num, V(v2));
			}
			evaluatorVector = new CEvaluatorVectorCurve
			{
				Curves = cLegacySingleChannelCurve,
				NumberOfCurveSamples = Samples(list)
			};
			break;
		}
		default:
			evaluatorVector = new CEvaluatorVectorConst
			{
				Value = V(v.A)
			};
			break;
		}
		IEvaluatorVector evaluatorVector2 = evaluatorVector;
		evaluatorVector2.FreeAxes = Math.Clamp(v.FreeAxes, 1, 4) switch
		{
			1 => Enums.EFreeVectorAxes.FVA_One, 
			2 => Enums.EFreeVectorAxes.FVA_Two, 
			3 => Enums.EFreeVectorAxes.FVA_Three, 
			_ => Enums.EFreeVectorAxes.FVA_Four, 
		};
		evaluatorVector.Spill = v.Spill;
		return evaluatorVector;
	}

	public static IEvaluatorColor Color(FxValue v, Action<string>? note = null, string where = "")
	{
		System.Numerics.Vector4 vector = Spilled(v.A, v);
		System.Numerics.Vector4 vector2 = Spilled(v.B, v);
		switch (v.Kind)
		{
		case FxValue.Mode.Random:
		{
			if (!InRange(vector) || !InRange(vector2))
			{
				note?.Invoke(where + ": a random colour beyond 0..1 (HDR) is clamped to 0..1 (CEvaluatorColorRandom holds bytes).");
			}
			bool flag = v.PerChannel && (!v.LockX || !v.LockY || !v.LockZ) && (!v.Spill || v.FreeAxes > 1);
			if (flag && (v.LockX || v.LockY || v.LockZ))
			{
				note?.Invoke(where + ": a random colour with some channels locked together is drawn per channel (the game's colours lock all or none).");
			}
			return new CEvaluatorColorRandom
			{
				Min = Byte(vector),
				Max = Byte(vector2),
				RandomPerChannel = flag
			};
		}
		case FxValue.Mode.StartEnd:
		{
			if (InRange(vector) && InRange(vector2))
			{
				return new CEvaluatorColorStartEnd
				{
					Start = Byte(vector),
					End = Byte(vector2)
				};
			}
			int num = 2;
			List<(float, System.Numerics.Vector4)> list2 = new List<(float, System.Numerics.Vector4)>(num);
			CollectionsMarshal.SetCount(list2, num);
			Span<(float, System.Numerics.Vector4)> span = CollectionsMarshal.AsSpan(list2);
			span[0] = (0f, vector);
			span[1] = (1f, vector2);
			return ColorCurve(list2);
		}
		case FxValue.Mode.Curve:
		{
			List<(float, System.Numerics.Vector4)> list3 = (from k in Keys(v, 4)
				select (Time: k.Time, Spilled(k.Value, v))).ToList();
			if (list3.Count != 0)
			{
				return ColorCurve(list3);
			}
			return new CEvaluatorColorConst
			{
				Value = Byte(System.Numerics.Vector4.One)
			};
		}
		default:
			if (!InRange(vector))
			{
				int num = 1;
				List<(float, System.Numerics.Vector4)> list = new List<(float, System.Numerics.Vector4)>(num);
				CollectionsMarshal.SetCount(list, num);
				CollectionsMarshal.AsSpan(list)[0] = (0f, vector);
				return ColorCurve(list);
			}
			return new CEvaluatorColorConst
			{
				Value = Byte(vector)
			};
		}
	}

	private static System.Numerics.Vector4 Spilled(System.Numerics.Vector4 c, FxValue v)
	{
		if (!v.Spill || v.FreeAxes >= 4)
		{
			return c;
		}
		float num;
		if (v.FreeAxes <= 1)
		{
			num = c.X;
		}
		else
		{
			num = ((v.FreeAxes == 2) ? c.Y : c.Z);
		}
		if (v.FreeAxes <= 1)
		{
			c.Y = num;
		}
		if (v.FreeAxes <= 2)
		{
			c.Z = num;
		}
		c.W = num;
		return c;
	}

	private static CEvaluatorColorCurve ColorCurve(List<(float Time, System.Numerics.Vector4 Value)> keys)
	{
		CLegacySingleChannelCurve<WolvenKit.RED4.Types.Vector4> cLegacySingleChannelCurve = new CLegacySingleChannelCurve<WolvenKit.RED4.Types.Vector4>
		{
			InterpolationType = Enums.EInterpolationType.Linear,
			LinkType = Enums.ESegmentsLinkType.ESLT_Normal
		};
		foreach (var (num, vector) in keys)
		{
			cLegacySingleChannelCurve.Add(num, new WolvenKit.RED4.Types.Vector4
			{
				X = vector.X,
				Y = vector.Y,
				Z = vector.Z,
				W = 1f
			});
		}
		return new CEvaluatorColorCurve
		{
			Curves = cLegacySingleChannelCurve,
			NumberOfCurveSamples = Samples(keys)
		};
	}

	private static bool InRange(System.Numerics.Vector4 c)
	{
		float x = c.X;
		if (x >= 0f && x <= 1f)
		{
			x = c.Y;
			if (x >= 0f && x <= 1f)
			{
				x = c.Z;
				if (x >= 0f)
				{
					return x <= 1f;
				}
				return false;
			}
		}
		return false;
	}

	public static CColor Byte(System.Numerics.Vector4 c)
	{
		return new CColor
		{
			Red = B(c.X),
			Green = B(c.Y),
			Blue = B(c.Z),
			Alpha = byte.MaxValue
		};
	}

	public static CColor ByteWithAlpha(System.Numerics.Vector4 c)
	{
		return new CColor
		{
			Red = B(c.X),
			Green = B(c.Y),
			Blue = B(c.Z),
			Alpha = B(c.W)
		};
	}

	private static byte B(float v)
	{
		return (byte)Math.Clamp(MathF.Round((float.IsFinite(v) ? v : 0f) * 255f), 0f, 255f);
	}

	public static WolvenKit.RED4.Types.Vector4 V(System.Numerics.Vector4 v)
	{
		return new WolvenKit.RED4.Types.Vector4
		{
			X = v.X,
			Y = v.Y,
			Z = v.Z,
			W = v.W
		};
	}

	internal static List<(float Time, System.Numerics.Vector4 Value)> Keys(FxValue v, int channels)
	{
		List<(float, System.Numerics.Vector4)> list = new List<(float, System.Numerics.Vector4)>();
		if (v.Times.Length == 0 || v.Values.Length == 0)
		{
			return list;
		}
		int num = Math.Min(channels, v.Times.Length);
		SortedSet<float> sortedSet = new SortedSet<float>();
		for (int i = 0; i < num; i++)
		{
			float[] array = v.Times[i];
			foreach (float num2 in array)
			{
				if (float.IsFinite(num2))
				{
					sortedSet.Add(num2);
				}
			}
		}
		if (sortedSet.Count > 4096)
		{
			return list;
		}
		FxValue fxValue = new FxValue
		{
			Kind = FxValue.Mode.Curve,
			Times = v.Times,
			Values = v.Values,
			Spill = false
		};
		foreach (float item in sortedSet)
		{
			list.Add((item, fxValue.Evaluate(item, default)));
		}
		return list;
	}

	private static uint Samples(List<(float Time, System.Numerics.Vector4 Value)> keys)
	{
		float num = 1f;
		for (int i = 1; i < keys.Count; i++)
		{
			if (keys[i].Time - keys[i - 1].Time > 1E-06f)
			{
				num = MathF.Min(num, keys[i].Time - keys[i - 1].Time);
			}
		}
		uint[] array = new uint[4] { 16u, 32u, 64u, 128u };
		foreach (uint num2 in array)
		{
			if (1f / (float)(num2 - 1) <= num + 1E-06f)
			{
				return num2;
			}
		}
		return 128u;
	}

	private static CHandle<IEvaluatorFloat> HF(FxValue v)
	{
		return new CHandle<IEvaluatorFloat>(Float(v));
	}

	private static CHandle<IEvaluatorFloat> HF(float v)
	{
		return new CHandle<IEvaluatorFloat>(new CEvaluatorFloatConst
		{
			Value = v
		});
	}

	private static CHandle<IEvaluatorVector> HV(FxValue v)
	{
		return new CHandle<IEvaluatorVector>(Vector(v));
	}

	public static IParticleModule? Module(FxModule m, Action<string>? note = null, string where = "")
	{
		IParticleModule particleModule = m.Kind switch
		{
			FxModuleKind.LifeTime => (IParticleModule)new CParticleInitializerLifeTime
			{
				LifeTime = HF(m.A)
			}, 
			FxModuleKind.Position => new CParticleInitializerPosition
			{
				Position = HV(m.A),
				WorldSpace = m.WorldSpace
			}, 
			FxModuleKind.SpawnBox => new CParticleInitializerSpawnBox
			{
				Extents = HV(m.A),
				SurfaceOnly = m.SurfaceOnly,
				WorldSpace = m.WorldSpace
			}, 
			FxModuleKind.SpawnSphere => new CParticleInitializerSpawnSphere
			{
				InnerRadius = HF(m.A),
				OuterRadius = HF(m.B),
				ForceScale = HF(m.C),
				SurfaceOnly = m.SurfaceOnly,
				WorldSpace = m.WorldSpace,
				Velocity = m.Outward,
				SpawnPositiveX = ((m.Sides & 1) != 0),
				SpawnNegativeX = ((m.Sides & 2) != 0),
				SpawnPositiveY = ((m.Sides & 4) != 0),
				SpawnNegativeY = ((m.Sides & 8) != 0),
				SpawnPositiveZ = ((m.Sides & 0x10) != 0),
				SpawnNegativeZ = ((m.Sides & 0x20) != 0)
			}, 
			FxModuleKind.SpawnCircle => new CParticleInitializerSpawnCircle
			{
				InnerRadius = HF(m.A),
				OuterRadius = HF(m.B),
				SurfaceOnly = m.SurfaceOnly,
				WorldSpace = m.WorldSpace,
				SpawnToLocal = new CMatrix
				{
					X = new WolvenKit.RED4.Types.Vector4
					{
						X = m.Frame.M11,
						Y = m.Frame.M12,
						Z = m.Frame.M13,
						W = 0f
					},
					Y = new WolvenKit.RED4.Types.Vector4
					{
						X = m.Frame.M21,
						Y = m.Frame.M22,
						Z = m.Frame.M23,
						W = 0f
					},
					Z = new WolvenKit.RED4.Types.Vector4
					{
						X = m.Frame.M31,
						Y = m.Frame.M32,
						Z = m.Frame.M33,
						W = 0f
					},
					W = new WolvenKit.RED4.Types.Vector4
					{
						X = 0f,
						Y = 0f,
						Z = 0f,
						W = 1f
					}
				}
			}, 
			FxModuleKind.Velocity => new CParticleInitializerVelocity
			{
				Velocity = HV(m.A),
				Scale = m.Scale,
				WorldSpace = m.WorldSpace
			}, 
			FxModuleKind.VelocitySpread => new CParticleInitializerVelocitySpread
			{
				Scale = HF(m.A),
				ConserveMomentum = true
			}, 
			FxModuleKind.Size => new CParticleInitializerSize
			{
				Size = HV(m.A),
				Scale = m.Scale
			}, 
			FxModuleKind.Rotation => new CParticleInitializerRotation
			{
				Rotation = HF(m.A)
			}, 
			FxModuleKind.RotationRate => new CParticleInitializerRotationRate
			{
				RotationRate = HF(m.A)
			}, 
			FxModuleKind.Rotation3D => new CParticleInitializerRotation3D
			{
				Rotation = HV(m.A)
			}, 
			FxModuleKind.RotationRate3D => new CParticleInitializerRotationRate3D
			{
				RotationRate = HV(m.A)
			}, 
			FxModuleKind.Alpha => new CParticleInitializerAlpha
			{
				Alpha = HF(m.A)
			}, 
			FxModuleKind.Color => new CParticleInitializerColor
			{
				Color = new CHandle<IEvaluatorColor>(Color(m.A, note, where))
			}, 
			FxModuleKind.Acceleration => new CParticleModificatorAcceleration
			{
				Direction = HV(m.A),
				Scale = HF(m.B),
				WorldSpace = m.WorldSpace
			}, 
			FxModuleKind.Drag => new CParticleModificatorDrag
			{
				DragCoefficient = HF(m.A),
				Scale = m.Scale
			}, 
			FxModuleKind.VelocityOverLife => new CParticleModificatorVelocityOverLife
			{
				Velocity = HV(m.A),
				Scale = m.Scale,
				Modulate = m.Modulate,
				Absolute = m.Absolute
			}, 
			FxModuleKind.SizeOverLife => new CParticleModificatorSizeOverLife
			{
				Size = HV(m.A),
				Scale = m.Scale,
				Modulate = m.Modulate
			}, 
			FxModuleKind.AlphaOverLife => new CParticleModificatorAlphaOverLife
			{
				Alpha = HF(m.A),
				Modulate = m.Modulate
			}, 
			FxModuleKind.ColorOverLife => new CParticleModificatorColorOverLife
			{
				Color = new CHandle<IEvaluatorColor>(Color(m.A, note, where)),
				Modulate = m.Modulate
			}, 
			FxModuleKind.RotationOverLife => new CParticleModificatorRotationOverLife
			{
				Rotation = HF(m.A),
				Modulate = m.Modulate
			}, 
			FxModuleKind.RotationRateOverLife => new CParticleModificatorRotationRateOverLife
			{
				RotationRate = HF(m.A),
				Modulate = m.Modulate
			}, 
			FxModuleKind.Rotation3DOverLife => new CParticleModificatorRotation3DOverLife
			{
				Rotation = HV(m.A),
				Modulate = m.Modulate
			}, 
			FxModuleKind.RotationRate3DOverLife => new CParticleModificatorRotationRate3DOverLife
			{
				RotationRate = HV(m.A)
			}, 
			FxModuleKind.TextureAnimation => new CParticleModificatorTextureAnimation
			{
				InitialFrame = HF(m.A),
				AnimationSpeed = HF(m.B),
				AnimationMode = ((!m.BySpeed) ? Enums.ETextureAnimationMode.TAM_LifeTime : Enums.ETextureAnimationMode.TAM_Speed)
			}, 
			FxModuleKind.AlphaByDistance => new CParticleModificatorAlphaByDistance
			{
				NearBlendDistance = new WolvenKit.RED4.Types.Vector2
				{
					X = m.Distances.X,
					Y = m.Distances.Y
				},
				FarBlendDistance = new WolvenKit.RED4.Types.Vector2
				{
					X = m.Distances.Z,
					Y = m.Distances.W
				}
			}, 
			FxModuleKind.SizeByDistance => new CParticleModificatorSizeByDistance
			{
				NearDistanceRangeStart = HF(m.Distances.X),
				NearDistanceRangeEnd = HF(m.Distances.Y),
				FarDistanceRangeStart = HF(m.Distances.Z),
				FarDistanceRangeEnd = HF(m.Distances.W),
				NearDistanceSizeMultiplier = HF(m.Multipliers.X),
				FarDistanceSizeMultiplier = HF(m.Multipliers.Y)
			}, 
			FxModuleKind.AlphaOverEffect => new CParticleModificatorAlphaOverEffect(), 
			FxModuleKind.VelocityTurbulize => new CParticleModificatorVelocityTurbulize
			{
				Scale = HV(m.A),
				TimelifeLimit = HF(m.B),
				NoiseInterval = m.Interval,
				Duration = m.Duration,
				WorldSpace = m.WorldSpace
			}, 
			FxModuleKind.Noise => new CParticleModificatorNoise
			{
				Amplitude = HV(m.A),
				Frequency = HV(m.B),
				Offset = HV(m.C),
				ApplyToPosition = m.ToPosition,
				ChangeRate = new WolvenKit.RED4.Types.Vector3
				{
					X = m.Interval,
					Y = m.Interval,
					Z = m.Interval
				}
			}, 
			_ => null, 
		};
		if (particleModule == null)
		{
			note?.Invoke($"{where}: the {m.Kind} module is not written (no game form from the editor).");
			return null;
		}
		(string Name, string Group) tuple = Label(m.Kind);
		string item = tuple.Name;
		string item2 = tuple.Group;
		particleModule.EditorName = item;
		particleModule.EditorGroup = item2;
		particleModule.IsEnabled = true;
		if (particleModule is IParticleInitializer particleInitializer && !(particleInitializer is IParticleModificator))
		{
			particleInitializer.Seed = m.Seed;
		}
		return particleModule;
	}

	private static (string Name, string Group) Label(FxModuleKind kind)
	{
		return kind switch
		{
			FxModuleKind.LifeTime => (Name: "Life time", Group: "Default"), 
			FxModuleKind.Position => (Name: "Initial position", Group: "Location"), 
			FxModuleKind.SpawnBox => (Name: "Spawn box", Group: "Location"), 
			FxModuleKind.SpawnSphere => (Name: "Spawn sphere", Group: "Location"), 
			FxModuleKind.SpawnCircle => (Name: "Spawn circle", Group: "Deprecated"), 
			FxModuleKind.Velocity => (Name: "Initial velocity", Group: "Velocity"), 
			FxModuleKind.VelocitySpread => (Name: "Velocity spread", Group: "Velocity"), 
			FxModuleKind.Size => (Name: "Initial size", Group: "Size"), 
			FxModuleKind.Rotation => (Name: "Inital rotation", Group: "Rotation"), 
			FxModuleKind.RotationRate => (Name: "Inital rotation rate", Group: "Rotation"), 
			FxModuleKind.Rotation3D => (Name: "Initial rotation 3D", Group: "Rotation"), 
			FxModuleKind.RotationRate3D => (Name: "Initial rotation rate 3D", Group: "Rotation"), 
			FxModuleKind.Alpha => (Name: "Initial alpha", Group: "Material"), 
			FxModuleKind.Color => (Name: "Initial color", Group: "Material"), 
			FxModuleKind.Acceleration => (Name: "Acceleration", Group: "Velocity"), 
			FxModuleKind.Drag => (Name: "Drag", Group: ""), 
			FxModuleKind.VelocityOverLife => (Name: "Velocity over life", Group: "Velocity"), 
			FxModuleKind.SizeOverLife => (Name: "Size over life", Group: "Size"), 
			FxModuleKind.AlphaOverLife => (Name: "Alpha over life", Group: "Material"), 
			FxModuleKind.ColorOverLife => (Name: "Color over life", Group: "Material"), 
			FxModuleKind.RotationOverLife => (Name: "Rotation over life", Group: "Rotation"), 
			FxModuleKind.RotationRateOverLife => (Name: "Rotation rate over life", Group: "Rotation"), 
			FxModuleKind.Rotation3DOverLife => (Name: "Rotation 3D over life", Group: "Rotation"), 
			FxModuleKind.RotationRate3DOverLife => (Name: "Rotation rate 3D over life", Group: "Rotation"), 
			FxModuleKind.TextureAnimation => (Name: "Texture animation", Group: "Material"), 
			FxModuleKind.AlphaByDistance => (Name: "Alpha by distance", Group: "Material"), 
			FxModuleKind.SizeByDistance => (Name: "Size by distance", Group: "Size"), 
			FxModuleKind.AlphaOverEffect => (Name: "Effect alpha", Group: "Material"), 
			FxModuleKind.VelocityTurbulize => (Name: "Turbulence", Group: "Velocity"), 
			FxModuleKind.Noise => (Name: "Noise", Group: "Position"), 
			_ => (Name: kind.ToString(), Group: ""), 
		};
	}

	public static IParticleDrawer Drawer(FxEmitter e)
	{
		IParticleDrawer particleDrawer = e.Drawer switch
		{
			FxDrawer.MotionBlur => (IParticleDrawer)new CParticleDrawerMotionBlur
			{
				StretchPerVelocity = e.StretchPerVelocity
			}, 
			FxDrawer.EmitterOrientation => new CParticleDrawerEmitterOrientation
			{
				CoordinateSystem = new EulerAngles
				{
					Pitch = e.Orientation.X,
					Yaw = e.Orientation.Y,
					Roll = e.Orientation.Z
				}
			}, 
			FxDrawer.Mesh => Mesh(e), 
			FxDrawer.Screen => new CParticleDrawerScreen(), 
			FxDrawer.SphereAligned => new CParticleDrawerSphereAligned(), 
			FxDrawer.Trail => new CParticleDrawerTrail
			{
				TexturesPerUnit = e.TexturesPerUnit,
				MinSegmentsPer360Degrees = 40,
				RibbonTesselationDelta = 10f
			}, 
			FxDrawer.FacingTrail => new CParticleDrawerFacingTrail
			{
				TexturesPerUnit = e.TexturesPerUnit,
				MinSegmentsPer360Degrees = 40,
				RibbonTesselationDelta = 10f
			}, 
			FxDrawer.Beam => new CParticleDrawerBeam
			{
				TexturesPerUnit = e.TexturesPerUnit,
				NumSegments = 10u
			}, 
			FxDrawer.FacingBeam => new CParticleDrawerFacingBeam
			{
				TexturesPerUnit = e.TexturesPerUnit,
				NumSegments = 10u
			}, 
			_ => new CParticleDrawerBillboard(), 
		};
		particleDrawer.PivotOffset = e.PivotOffset;
		return particleDrawer;
	}

	private static CParticleDrawerMesh Mesh(FxEmitter e)
	{
		CParticleDrawerMesh cParticleDrawerMesh = new CParticleDrawerMesh();
		CParticleDrawerMesh cParticleDrawerMesh2 = cParticleDrawerMesh;
		cParticleDrawerMesh2.OrientationMode = e.MeshOrientation switch
		{
			FxMeshOrientation.MovementDirection => Enums.EMeshParticleOrientationMode.MPOM_MovementDirection, 
			FxMeshOrientation.NoRotation => Enums.EMeshParticleOrientationMode.MPOM_NoRotation, 
			_ => Enums.EMeshParticleOrientationMode.MPOM_Normal, 
		};
		CParticleDrawerMesh cParticleDrawerMesh3 = cParticleDrawerMesh;
		string[] meshes = e.Meshes;
		foreach (string text in meshes)
		{
			cParticleDrawerMesh3.Meshes.Add(new CResourceReference<CMesh>(text));
		}
		return cParticleDrawerMesh3;
	}
}
