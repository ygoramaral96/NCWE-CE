// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Fx;

public sealed class FxEmitterInstance
{
	private const float Turn = (float)Math.PI * 2f;

	private readonly FxModule[] _initializers;

	private readonly FxModule[] _modificators;

	private readonly bool _local;

	private uint _random;

	private uint _born;

	private float _time;

	private float _delay;

	private float _duration;

	private float _debt;

	private int _loop;

	private bool _ended;

	private bool _started;

	private readonly float[] _burstNext;

	private Vector3 _previousOrigin;

	private bool _moved;

	private Matrix4x4 _toLocal = Matrix4x4.Identity;

	public FxEmitter Emitter { get; }

	public FxParticle[] Particles { get; }

	public int Count { get; private set; }

	public bool Finished
	{
		get
		{
			if (_ended)
			{
				return Count == 0;
			}
			return false;
		}
	}

	public bool Emitting => !_ended;

	public FxEmitterInstance(FxEmitter emitter, uint seed)
	{
		Emitter = emitter;
		Particles = new FxParticle[Math.Clamp(emitter.MaxParticles, 1, 4096)];
		_initializers = emitter.Modules.Where((FxModule m) => m.Kind < FxModuleKind.Acceleration).ToArray();
		_modificators = emitter.Modules.Where((FxModule m) => m.Kind >= FxModuleKind.Acceleration).ToArray();
		_local = emitter.Local;
		_random = ((seed == 0) ? 2654435769u : seed);
		_burstNext = new float[emitter.Bursts.Length];
		BeginLoop();
	}

	private void BeginLoop()
	{
		_time = 0f;
		_duration = MathF.Max(0.001f, (Emitter.DurationLow >= 0f) ? (Emitter.DurationLow + (Emitter.Duration - Emitter.DurationLow) * NextFloat()) : Emitter.Duration);
		bool flag = !Emitter.DelayOnce || _loop == 0;
		_delay = ((!flag) ? 0f : MathF.Max(0f, (Emitter.DelayLow >= 0f) ? (Emitter.DelayLow + (Emitter.Delay - Emitter.DelayLow) * NextFloat()) : Emitter.Delay));
		for (int i = 0; i < _burstNext.Length; i++)
		{
			_burstNext[i] = Emitter.Bursts[i].Time + Emitter.Bursts[i].TimeRange * NextFloat();
		}
	}

	public void Stop()
	{
		_ended = true;
	}

	public void Step(float dt, in FxContext context)
	{
		if (dt <= 0f)
		{
			return;
		}
		if (_local && !Matrix4x4.Invert(context.ToWorld, out _toLocal))
		{
			_toLocal = Matrix4x4.Identity;
		}
		if (!_started)
		{
			_started = true;
			for (int i = 0; i < Emitter.InitialParticles; i++)
			{
				if (!context.Emit)
				{
					break;
				}
				Spawn(in context, 0f);
			}
		}
		Advance(dt, in context);
		if (!_ended && context.Emit)
		{
			Emit(dt, in context);
		}
		else if (!context.Emit && !_ended)
		{
			Idle(dt);
		}
		_previousOrigin = context.ToWorld.Translation;
		_moved = true;
	}

	private Vector3 Back(float fraction, float dt, in FxContext context)
	{
		if (!Emitter.SubFrameEmission || _local || !_moved || dt <= 0f)
		{
			return Vector3.Zero;
		}
		Vector3 translation = context.ToWorld.Translation;
		return (_previousOrigin - translation) * (1f - Math.Clamp(fraction / dt, 0f, 1f));
	}

	private void Idle(float dt)
	{
		_time += dt;
	}

	private void Emit(float dt, in FxContext context)
	{
		float num = dt;
		for (int i = 0; i < 64; i++)
		{
			if (!(num > 0f))
			{
				break;
			}
			if (_ended)
			{
				break;
			}
			if (_delay > 0f)
			{
				float num2 = MathF.Min(_delay, num);
				_delay -= num2;
				num -= num2;
				continue;
			}
			float num3 = MathF.Min(num, _duration - _time);
			float num4 = _time / _duration;
			float num5 = MathF.Max(0f, Emitter.BirthRate.Float(num4, NextFloat())) * context.Emission;
			float num6 = dt - num;
			_debt += num5 * num3;
			int val = (int)_debt;
			int num7 = 0;
			while (_debt >= 1f)
			{
				_debt--;
				Spawn(in context, num4, Back(num6 + num3 * (float)(++num7) / (float)Math.Max(val, 1), dt, in context));
			}
			for (int j = 0; j < _burstNext.Length; j++)
			{
				FxBurst fxBurst = Emitter.Bursts[j];
				while (_burstNext[j] >= 0f && _burstNext[j] <= _time + num3 && _burstNext[j] < _duration + 0.0001f)
				{
					int num8 = (int)MathF.Round((float)fxBurst.Count * context.Emission);
					Vector3 back = Back(num6 + MathF.Max(0f, _burstNext[j] - _time), dt, in context);
					for (int k = 0; k < num8; k++)
					{
						Spawn(in context, num4, back);
					}
					_burstNext[j] = ((fxBurst.Repeat > 0.001f) ? (_burstNext[j] + fxBurst.Repeat) : (-1f));
				}
			}
			_time += num3;
			num -= num3;
			if (_time >= _duration - 1E-06f)
			{
				_loop++;
				if (Emitter.Loops > 0 && _loop >= Emitter.Loops)
				{
					_ended = true;
					break;
				}
				BeginLoop();
			}
		}
	}

	private void Spawn(in FxContext context, float normalized, Vector3 back = default(Vector3))
	{
		if (Count >= Particles.Length)
		{
			return;
		}
		ref FxParticle reference = ref Particles[Count];
		reference = default;
		reference.Seed = NextSeed();
		reference.Order = _born++;
		reference.Life = 1f;
		reference.BaseSize = Vector3.One;
		reference.BaseColor = Vector3.One;
		reference.BaseAlpha = 1f;
		Vector3 zero = Vector3.Zero;
		Vector3 zero2 = Vector3.Zero;
		for (int i = 0; i < _initializers.Length; i++)
		{
			FxModule fxModule = _initializers[i];
			Vector4 random = Random4(reference.Seed, (uint)(i * 7) + fxModule.Seed);
			switch (fxModule.Kind)
			{
			case FxModuleKind.LifeTime:
				reference.Life = MathF.Max(0.001f, fxModule.A.Float(normalized, random.X));
				break;
			case FxModuleKind.Position:
				zero += Orient(Xyz(fxModule.A.Evaluate(normalized, random)), fxModule.WorldSpace, in context);
				break;
			case FxModuleKind.SpawnBox:
			{
				Vector3 vector3 = Xyz(fxModule.A.Evaluate(normalized, Random4(reference.Seed, (uint)(i * 7 + 3))));
				Vector3 vector4 = new Vector3(random.X, random.Y, random.Z) * 2f - Vector3.One;
				if (fxModule.SurfaceOnly)
				{
					int num12 = (int)(random.W * 3f) % 3;
					float num13 = ((Hash(reference.Seed + (uint)(i * 31)) > 0.5f) ? 1 : (-1));
					switch (num12)
					{
					case 0:
						vector4.X = num13;
						break;
					case 1:
						vector4.Y = num13;
						break;
					default:
						vector4.Z = num13;
						break;
					}
				}
				zero += Orient(vector4 * vector3, fxModule.WorldSpace, in context);
				break;
			}
			case FxModuleKind.SpawnSphere:
			{
				float num4 = MathF.Max(0f, fxModule.A.Float(normalized, random.W));
				float num5 = MathF.Max(num4, fxModule.B.Float(normalized, random.W));
				float num6 = random.X * 2f - 1f;
				float x = random.Y * ((float)Math.PI * 2f);
				float num7 = MathF.Sqrt(MathF.Max(0f, 1f - num6 * num6));
				Vector3 vector2 = new Vector3(num7 * MathF.Cos(x), num7 * MathF.Sin(x), num6);
				if ((vector2.X > 0f) ? ((fxModule.Sides & 1) == 0) : ((fxModule.Sides & 2) == 0))
				{
					vector2.X = (((fxModule.Sides & 3) == 0) ? 0f : (0f - vector2.X));
				}
				if ((vector2.Y > 0f) ? ((fxModule.Sides & 4) == 0) : ((fxModule.Sides & 8) == 0))
				{
					vector2.Y = (((fxModule.Sides & 0xC) == 0) ? 0f : (0f - vector2.Y));
				}
				if ((vector2.Z > 0f) ? ((fxModule.Sides & 0x10) == 0) : ((fxModule.Sides & 0x20) == 0))
				{
					vector2.Z = (((fxModule.Sides & 0x30) == 0) ? 0f : (0f - vector2.Z));
				}
				if (vector2.LengthSquared() > 1E-08f)
				{
					vector2 = Vector3.Normalize(vector2);
				}
				float num8 = (fxModule.SurfaceOnly ? num5 : MathF.Cbrt(num4 * num4 * num4 + (num5 * num5 * num5 - num4 * num4 * num4) * random.Z));
				zero += Orient(vector2 * num8, fxModule.WorldSpace, in context);
				if (fxModule.Outward)
				{
					zero2 += Orient(vector2, fxModule.WorldSpace, in context) * fxModule.C.Float(normalized, Hash(reference.Seed + (uint)(i * 131)));
				}
				break;
			}
			case FxModuleKind.SpawnCircle:
			{
				float num9 = MathF.Max(0f, fxModule.A.Float(normalized, random.W));
				float num10 = MathF.Max(num9, fxModule.B.Float(normalized, random.W));
				float num11 = (fxModule.SurfaceOnly ? num10 : MathF.Sqrt(num9 * num9 + (num10 * num10 - num9 * num9) * random.Z));
				float x2 = random.X * ((float)Math.PI * 2f);
				Vector3 v = Vector3.TransformNormal(new Vector3(MathF.Cos(x2) * num11, MathF.Sin(x2) * num11, 0f), fxModule.Frame);
				zero += Orient(v, fxModule.WorldSpace, in context);
				break;
			}
			case FxModuleKind.Velocity:
				zero2 += Orient(Xyz(fxModule.A.Evaluate(normalized, random)) * fxModule.Scale, fxModule.WorldSpace, in context);
				break;
			case FxModuleKind.VelocitySpread:
			{
				float num = zero2.Length();
				if (!(num < 1E-06f))
				{
					float num2 = fxModule.A.Float(normalized, random.W);
					Vector3 vector = new Vector3(random.X * 2f - 1f, random.Y * 2f - 1f, random.Z * 2f - 1f) * num * num2;
					zero2 += vector;
					float num3 = zero2.Length();
					if (num3 > 1E-06f)
					{
						zero2 *= num / num3;
					}
				}
				break;
			}
			case FxModuleKind.Size:
				reference.BaseSize = Xyz(fxModule.A.Evaluate(normalized, random)) * fxModule.Scale;
				break;
			case FxModuleKind.Rotation:
				reference.BaseRotation = fxModule.A.Float(normalized, random.X) * ((float)Math.PI * 2f);
				break;
			case FxModuleKind.RotationRate:
				reference.BaseRotationRate = fxModule.A.Float(normalized, random.X) * ((float)Math.PI * 2f);
				break;
			case FxModuleKind.Rotation3D:
				reference.BaseRotation3D = Xyz(fxModule.A.Evaluate(normalized, random)) * ((float)Math.PI * 2f);
				break;
			case FxModuleKind.RotationRate3D:
				reference.RotationRate3D = Xyz(fxModule.A.Evaluate(normalized, random)) * ((float)Math.PI * 2f);
				break;
			case FxModuleKind.Alpha:
				reference.BaseAlpha = fxModule.A.Float(normalized, random.X);
				break;
			case FxModuleKind.Color:
				reference.BaseColor = Xyz(fxModule.A.Evaluate(normalized, random));
				break;
			}
		}
		for (int j = 0; j < _modificators.Length; j++)
		{
			if (_modificators[j].Kind == FxModuleKind.TextureAnimation)
			{
				reference.InitialFrame = _modificators[j].A.Float(normalized, Hash(reference.Seed + 977 + (uint)j));
			}
		}
		if (Emitter.Meshes.Length > 1)
		{
			reference.Mesh = (int)(Hash(reference.Seed + 4441) * (float)Emitter.Meshes.Length) % Emitter.Meshes.Length;
		}
		reference.Position = (_local ? zero : (zero + context.ToWorld.Translation + back));
		reference.BaseVelocity = zero2;
		reference.Velocity = zero2;
		reference.Size = reference.BaseSize * context.Size;
		reference.Rotation = reference.BaseRotation;
		reference.RotationRate = reference.BaseRotationRate;
		reference.Rotation3D = reference.BaseRotation3D;
		reference.Color = reference.BaseColor;
		reference.Alpha = reference.BaseAlpha * context.Alpha;
		reference.Frame = reference.InitialFrame;
		Count++;
	}

	private Vector3 Orient(Vector3 v, bool worldSpace, in FxContext context)
	{
		if (worldSpace == !_local)
		{
			return v;
		}
		return Vector3.TransformNormal(v, _local ? _toLocal : context.ToWorld);
	}

	private void Advance(float dt, in FxContext context)
	{
		for (int i = 0; i < Count; i++)
		{
			ref FxParticle reference = ref Particles[i];
			reference.Age += dt;
			float num = reference.Age / reference.Life;
			if (num >= 1f)
			{
				Particles[i] = Particles[--Count];
				i--;
				continue;
			}
			Vector3 vector = reference.BaseVelocity;
			Vector3 zero = Vector3.Zero;
			Vector3 vector2 = reference.BaseSize;
			float num2 = reference.BaseAlpha;
			Vector3 vector3 = reference.BaseColor;
			float num3 = reference.BaseRotationRate;
			float num4 = float.NaN;
			Vector3 vector4 = new Vector3(float.NaN);
			Vector3 vector5 = reference.RotationRate3D;
			float num5 = 1f;
			float num6 = 1f;
			for (int j = 0; j < _modificators.Length; j++)
			{
				FxModule fxModule = _modificators[j];
				switch (fxModule.Kind)
				{
				case FxModuleKind.Acceleration:
					reference.BaseVelocity += Orient(Xyz(fxModule.A.Evaluate(num, Random4(reference.Seed, (uint)(40 + j)))), fxModule.WorldSpace, in context) * (fxModule.B.Float(num, Hash(reference.Seed + 41 + (uint)j)) * dt);
					vector = reference.BaseVelocity;
					break;
				case FxModuleKind.Drag:
					reference.BaseVelocity *= MathF.Exp((0f - MathF.Max(0f, fxModule.A.Float(num, Hash(reference.Seed + 43 + (uint)j)) * fxModule.Scale)) * dt);
					vector = reference.BaseVelocity;
					break;
				case FxModuleKind.VelocityTurbulize:
					if (!(num > fxModule.B.Float(num, Hash(reference.Seed + 47 + (uint)j))))
					{
						reference.TurbulenceLeft -= dt;
						if (reference.TurbulenceLeft <= 0f)
						{
							uint num13 = (uint)((int)reference.Seed + (int)(uint)(reference.Age * 1000f) * -1640531535 + j);
							Vector3 vector15 = Xyz(fxModule.A.Evaluate(num, Random4(num13, 5u)));
							Vector3 vector16 = new Vector3((!(Hash(num13 + 1) < 0.5f)) ? 1 : (-1), (!(Hash(num13 + 2) < 0.5f)) ? 1 : (-1), (!(Hash(num13 + 3) < 0.5f)) ? 1 : (-1));
							reference.Turbulence = Orient(vector15 * vector16, fxModule.WorldSpace, in context);
							reference.TurbulenceLeft = MathF.Max(fxModule.Interval, 0.01f);
						}
						reference.BaseVelocity += reference.Turbulence * (dt / MathF.Max(fxModule.Duration, 0.01f));
						vector = reference.BaseVelocity;
					}
					break;
				case FxModuleKind.Noise:
				{
					Vector3 vector6 = Xyz(fxModule.A.Evaluate(num, Random4(reference.Seed, (uint)(50 + j))));
					Vector3 vector7 = Xyz(fxModule.B.Evaluate(num, Random4(reference.Seed, (uint)(51 + j))));
					Vector3 vector8 = Xyz(fxModule.C.Evaluate(num, Random4(reference.Seed, (uint)(52 + j))));
					Vector3 vector9 = reference.Position * vector7 + vector8 + new Vector3(reference.Age * fxModule.Interval);
					Vector3 vector10 = new Vector3(Noise(vector9, reference.Seed), Noise(vector9 + new Vector3(19.1f, 7.3f, 3.7f), reference.Seed + 1), Noise(vector9 + new Vector3(5.9f, 31.7f, 11.3f), reference.Seed + 2)) * vector6;
					if (fxModule.ToPosition)
					{
						zero += vector10;
					}
					else
					{
						vector += vector10;
					}
					break;
				}
				case FxModuleKind.VelocityOverLife:
				{
					Vector3 vector14 = Xyz(fxModule.A.Evaluate(num, Random4(reference.Seed, (uint)(53 + j)))) * fxModule.Scale;
					if (fxModule.Absolute)
					{
						vector = Orient(vector14, worldSpace: false, in context);
					}
					else
					{
						vector = (fxModule.Modulate ? (vector * vector14) : (vector + Orient(vector14, worldSpace: false, in context)));
					}
					break;
				}
				case FxModuleKind.SizeOverLife:
				{
					Vector3 vector11 = Xyz(fxModule.A.Evaluate(num, Random4(reference.Seed, (uint)(54 + j)))) * fxModule.Scale;
					vector2 = (fxModule.Modulate ? (vector2 * vector11) : vector11);
					break;
				}
				case FxModuleKind.AlphaOverLife:
				{
					float num14 = fxModule.A.Float(num, Hash(reference.Seed + 55 + (uint)j));
					num2 = (fxModule.Modulate ? (num2 * num14) : num14);
					break;
				}
				case FxModuleKind.ColorOverLife:
				{
					Vector3 vector13 = Xyz(fxModule.A.Evaluate(num, Random4(reference.Seed, (uint)(56 + j))));
					vector3 = (fxModule.Modulate ? (vector3 * vector13) : vector13);
					break;
				}
				case FxModuleKind.RotationOverLife:
				{
					float num11 = fxModule.A.Float(num, Hash(reference.Seed + 57 + (uint)j)) * ((float)Math.PI * 2f);
					num4 = (fxModule.Modulate ? (reference.BaseRotation + num11) : num11);
					break;
				}
				case FxModuleKind.RotationRateOverLife:
				{
					float num12 = fxModule.A.Float(num, Hash(reference.Seed + 58 + (uint)j));
					num3 = (fxModule.Modulate ? (num3 * num12) : (num12 * ((float)Math.PI * 2f)));
					break;
				}
				case FxModuleKind.Rotation3DOverLife:
				{
					Vector3 vector12 = Xyz(fxModule.A.Evaluate(num, Random4(reference.Seed, (uint)(59 + j)))) * ((float)Math.PI * 2f);
					vector4 = (fxModule.Modulate ? (reference.BaseRotation3D + vector12) : vector12);
					break;
				}
				case FxModuleKind.RotationRate3DOverLife:
					vector5 = reference.RotationRate3D * Xyz(fxModule.A.Evaluate(num, Random4(reference.Seed, (uint)(60 + j))));
					break;
				case FxModuleKind.TextureAnimation:
				{
					float num10 = fxModule.B.Float(num, Hash(reference.Seed + 61 + (uint)j));
					reference.Frame = reference.InitialFrame + (fxModule.BySpeed ? (num10 * reference.Age) : (num10 * num));
					break;
				}
				case FxModuleKind.AlphaByDistance:
				case FxModuleKind.SizeByDistance:
				{
					float num7 = Vector3.Distance(_local ? Vector3.Transform(reference.Position, context.ToWorld) : reference.Position, context.Camera);
					Vector4 distances = fxModule.Distances;
					if (fxModule.Kind == FxModuleKind.AlphaByDistance)
					{
						if (distances.Y > distances.X)
						{
							num5 *= Math.Clamp((num7 - distances.X) / (distances.Y - distances.X), 0f, 1f);
						}
						if (distances.W > distances.Z)
						{
							num5 *= 1f - Math.Clamp((num7 - distances.Z) / (distances.W - distances.Z), 0f, 1f);
						}
					}
					else
					{
						float num8 = ((distances.Y > distances.X) ? Math.Clamp((num7 - distances.X) / (distances.Y - distances.X), 0f, 1f) : 1f);
						float num9 = ((distances.W > distances.Z) ? Math.Clamp((num7 - distances.Z) / (distances.W - distances.Z), 0f, 1f) : 0f);
						num6 *= (fxModule.Multipliers.X + (1f - fxModule.Multipliers.X) * num8) * (1f + (fxModule.Multipliers.Y - 1f) * num9);
					}
					break;
				}
				}
			}
			reference.Velocity = vector * context.Velocity;
			reference.Position += reference.Velocity * dt;
			reference.Offset = zero;
			reference.Size = vector2 * (context.Size * num6);
			reference.Alpha = MathF.Max(0f, num2 * num5 * context.Alpha);
			reference.Color = vector3;
			reference.Spin += num3 * dt;
			reference.RotationRate = num3;
			reference.Rotation = (float.IsNaN(num4) ? (reference.BaseRotation + reference.Spin) : (num4 + reference.Spin));
			reference.Spin3D += vector5 * dt;
			reference.Rotation3D = (float.IsNaN(vector4.X) ? (reference.BaseRotation3D + reference.Spin3D) : (vector4 + reference.Spin3D));
		}
	}

	public Vector3 WorldPosition(in FxParticle p, in Matrix4x4 toWorld)
	{
		if (!_local)
		{
			return p.Position + p.Offset;
		}
		return Vector3.Transform(p.Position + p.Offset, toWorld);
	}

	public Vector3 WorldDirection(Vector3 v, in Matrix4x4 toWorld)
	{
		if (!_local)
		{
			return v;
		}
		return Vector3.TransformNormal(v, toWorld);
	}

	private static Vector3 Xyz(Vector4 v)
	{
		return new Vector3(v.X, v.Y, v.Z);
	}

	private uint NextSeed()
	{
		_random ^= _random << 13;
		_random ^= _random >> 17;
		_random ^= _random << 5;
		return _random;
	}

	private float NextFloat()
	{
		return (float)(NextSeed() >> 8) * 5.9604645E-08f;
	}

	private static uint Mix(uint x)
	{
		x ^= x >> 16;
		x *= 2146121005;
		x ^= x >> 15;
		x *= 2221713035u;
		x ^= x >> 16;
		return x;
	}

	private static float Hash(uint x)
	{
		return (float)(Mix(x) >> 8) * 5.9604645E-08f;
	}

	private static Vector4 Random4(uint seed, uint salt)
	{
		uint num = Mix(seed + (uint)((int)salt * -1640531535));
		return new Vector4(Hash(num), Hash(num + 1759714724), Hash(num + 3039394381u), Hash(num + 458671337));
	}

	private static float Noise(Vector3 p, uint seed)
	{
		Vector3 cell = new Vector3(MathF.Floor(p.X), MathF.Floor(p.Y), MathF.Floor(p.Z));
		Vector3 vector = p - cell;
		vector = vector * vector * (new Vector3(3f) - 2f * vector);
		float num = Corner(0, 0, 0) + (Corner(1, 0, 0) - Corner(0, 0, 0)) * vector.X;
		float num2 = Corner(0, 1, 0) + (Corner(1, 1, 0) - Corner(0, 1, 0)) * vector.X;
		float num3 = Corner(0, 0, 1) + (Corner(1, 0, 1) - Corner(0, 0, 1)) * vector.X;
		float num4 = Corner(0, 1, 1) + (Corner(1, 1, 1) - Corner(0, 1, 1)) * vector.X;
		float num5 = num + (num2 - num) * vector.Y;
		float num6 = num3 + (num4 - num3) * vector.Y;
		return num5 + (num6 - num5) * vector.Z;
		float Corner(int x, int y, int z)
		{
			return Hash((uint)(((int)seed + ((int)cell.X + x) * 73856093) ^ (((int)cell.Y + y) * 19349663) ^ (((int)cell.Z + z) * 83492791))) * 2f - 1f;
		}
	}
}
