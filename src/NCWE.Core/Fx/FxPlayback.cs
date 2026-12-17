// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Fx;

public sealed class FxPlayback
{
	private readonly FxEffect? _effect;

	private readonly Func<string, FxSystem?> _systems;

	private readonly FxSystemInstance?[] _instances;

	private readonly bool[] _soundPlayed;

	private readonly uint _seed;

	private float _pause;

	private int _plays;

	private readonly FxSystem? _bare;

	private readonly List<FxSystemInstance> _retired = new List<FxSystemInstance>();

	public float Time { get; private set; }

	public string Path { get; }

	public float ReplayPause { get; set; } = 1.5f;

	public bool Replay { get; set; } = true;

	public List<FxLightState> Lights { get; } = new List<FxLightState>();

	public IEnumerable<FxSystemInstance> Systems
	{
		get
		{
			FxSystemInstance?[] instances = _instances;
			foreach (FxSystemInstance fxSystemInstance in instances)
			{
				if (fxSystemInstance != null)
				{
					yield return fxSystemInstance;
				}
			}
			foreach (FxSystemInstance item in _retired)
			{
				yield return item;
			}
		}
	}

	public int ParticleCount
	{
		get
		{
			int num = 0;
			foreach (FxSystemInstance system in Systems)
			{
				num += system.ParticleCount;
			}
			return num;
		}
	}

	public bool Idle => _pause > 0f;

	public bool Finished
	{
		get
		{
			if (_effect != null)
			{
				if (!_effect.Loop.HasValue && Time >= _effect.Length)
				{
					return _instances.All((FxSystemInstance i) => i?.Finished ?? true);
				}
				return false;
			}
			return _instances[0].Finished;
		}
	}

	public FxPlayback(FxSystem system, uint seed = 1u)
	{
		Path = system.Path;
		_seed = seed;
		_systems = (string _) => system;
		_instances = new FxSystemInstance[1]
		{
			new FxSystemInstance(system, seed)
		};
		_soundPlayed = Array.Empty<bool>();
		_bare = system;
	}

	public FxPlayback(FxEffect effect, Func<string, FxSystem?> systems, uint seed = 1u)
	{
		Path = effect.Path;
		_effect = effect;
		_systems = systems;
		_seed = seed;
		_instances = new FxSystemInstance[effect.Particles.Length];
		_soundPlayed = new bool[effect.Sounds.Length];
	}

	public void Step(float dt, Matrix4x4 toWorld, Vector3 camera, Action<string>? sound = null)
	{
		dt = Math.Clamp(dt, 0f, 0.25f);
		if (_pause > 0f)
		{
			_pause -= dt;
			if (_pause > 0f)
			{
				return;
			}
			Restart();
		}
		Lights.Clear();
		if (_effect == null)
		{
			FxSystemInstance fxSystemInstance = _instances[0];
			if (_plays == 0 && Time == 0f && _bare.Prewarm > 0f)
			{
				fxSystemInstance.Prewarm(_bare.Prewarm, FxContext.At(toWorld, camera));
			}
			fxSystemInstance.Step(dt, FxContext.At(toWorld, camera));
			Time += dt;
			if (fxSystemInstance.Finished && Replay)
			{
				_pause = ReplayPause;
			}
			return;
		}
		float num = Time;
		Time += dt;
		(float, float)? loop = _effect.Loop;
		if (loop.HasValue)
		{
			(float, float) valueOrDefault = loop.GetValueOrDefault();
			if (Time >= valueOrDefault.Item2)
			{
				float num2 = MathF.Max(valueOrDefault.Item2 - valueOrDefault.Item1, 0.001f);
				Time = valueOrDefault.Item1 + (Time - valueOrDefault.Item2) % num2;
				num = valueOrDefault.Item1 - 0.0001f;
				for (int i = 0; i < _effect.Sounds.Length; i++)
				{
					if (_effect.Sounds[i].Begin >= valueOrDefault.Item1)
					{
						_soundPlayed[i] = false;
					}
				}
				for (int j = 0; j < _instances.Length; j++)
				{
					FxSystemInstance fxSystemInstance2 = _instances[j];
					if (fxSystemInstance2 != null && !fxSystemInstance2.Emitters.Any((FxEmitterInstance e) => e.Emitting))
					{
						if (!fxSystemInstance2.Finished && _retired.Count < 16)
						{
							_retired.Add(fxSystemInstance2);
						}
						_instances[j] = null;
					}
				}
			}
		}
		for (int num3 = 0; num3 < _effect.Sounds.Length; num3++)
		{
			if (!_soundPlayed[num3] && _effect.Sounds[num3].Begin <= Time && (_effect.Sounds[num3].Begin > num || num <= 0f))
			{
				_soundPlayed[num3] = true;
				sound?.Invoke(_effect.Sounds[num3].Event);
			}
		}
		bool flag = false;
		for (int num4 = 0; num4 < _instances.Length; num4++)
		{
			FxEffectParticles fxEffectParticles = _effect.Particles[num4];
			float num5 = fxEffectParticles.Begin + fxEffectParticles.Duration;
			bool flag2 = Time >= fxEffectParticles.Begin && (Time < num5 || (fxEffectParticles.Duration <= 0f && Time < _effect.Length));
			if (flag2 && _instances[num4] == null)
			{
				FxSystem fxSystem = _systems(fxEffectParticles.System);
				if (fxSystem != null)
				{
					FxSystemInstance fxSystemInstance3 = new FxSystemInstance(fxSystem, (uint)((int)_seed + num4 * 7919 + _plays * 104729));
					if (fxSystem.Prewarm > 0f)
					{
						fxSystemInstance3.Prewarm(fxSystem.Prewarm, FxContext.At(toWorld, camera));
					}
					_instances[num4] = fxSystemInstance3;
				}
			}
			FxSystemInstance fxSystemInstance4 = _instances[num4];
			if (fxSystemInstance4 == null)
			{
				flag |= Time < fxEffectParticles.Begin;
				continue;
			}
			float t = ((fxEffectParticles.Duration > 0.0001f) ? Math.Clamp((Time - fxEffectParticles.Begin) / fxEffectParticles.Duration, 0f, 1f) : 0f);
			FxContext context = new FxContext
			{
				ToWorld = toWorld,
				Camera = camera,
				Emit = flag2,
				Emission = MathF.Max(0f, fxEffectParticles.EmissionScale.Float(t, 0.5f)),
				Alpha = MathF.Max(0f, fxEffectParticles.Alpha.Float(t, 0.5f)),
				Size = MathF.Max(0f, fxEffectParticles.Size.Float(t, 0.5f)),
				Velocity = fxEffectParticles.Velocity.Float(t, 0.5f)
			};
			if (!flag2 && fxSystemInstance4.Emitters.Any((FxEmitterInstance e) => e.Emitting))
			{
				fxSystemInstance4.Stop();
			}
			fxSystemInstance4.Step(dt, in context);
			flag |= flag2 || !fxSystemInstance4.Finished;
		}
		for (int num6 = _retired.Count - 1; num6 >= 0; num6--)
		{
			FxSystemInstance fxSystemInstance5 = _retired[num6];
			float dt2 = dt;
			FxContext context2 = FxContext.At(toWorld, camera);
			context2.Emit = false;
			fxSystemInstance5.Step(dt2, in context2);
			if (_retired[num6].Finished)
			{
				_retired.RemoveAt(num6);
			}
			else
			{
				flag = true;
			}
		}
		FxEffectLight[] lights = _effect.Lights;
		foreach (FxEffectLight fxEffectLight in lights)
		{
			if (!(Time < fxEffectLight.Begin) && !(Time >= fxEffectLight.Begin + fxEffectLight.Duration))
			{
				float t2 = ((fxEffectLight.Duration > 0.0001f) ? ((Time - fxEffectLight.Begin) / fxEffectLight.Duration) : 0f);
				float num8 = fxEffectLight.Radius.Float(t2, 0.5f);
				float num9 = fxEffectLight.Intensity.Float(t2, 0.5f);
				if (num8 > 0f && num9 > 0f)
				{
					Lights.Add(new FxLightState(fxEffectLight.Offset, fxEffectLight.Color, num8, num9 * MathF.Pow(2f, fxEffectLight.Ev)));
				}
			}
		}
		if (!_effect.Loop.HasValue && !flag && Time >= _effect.Length && Replay)
		{
			_pause = ReplayPause;
		}
	}

	public void Restart()
	{
		_plays++;
		Time = 0f;
		_pause = 0f;
		Array.Clear(_soundPlayed);
		if (_effect == null)
		{
			_instances[0] = new FxSystemInstance(_bare, _seed + (uint)(_plays * 104729));
			return;
		}
		Array.Clear(_instances);
		_retired.Clear();
	}
}
