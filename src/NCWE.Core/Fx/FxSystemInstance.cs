// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;

namespace NCWE.Core.Fx;

public sealed class FxSystemInstance
{
	public const float MaxStep = 1f / 30f;

	public FxSystem System { get; }

	public FxEmitterInstance[] Emitters { get; }

	public float Time { get; private set; }

	public bool Finished => Emitters.All((FxEmitterInstance e) => e.Finished);

	public int ParticleCount
	{
		get
		{
			int num = 0;
			FxEmitterInstance[] emitters = Emitters;
			foreach (FxEmitterInstance fxEmitterInstance in emitters)
			{
				num += fxEmitterInstance.Count;
			}
			return num;
		}
	}

	public FxSystemInstance(FxSystem system, uint seed = 1u)
	{
		System = system;
		Emitters = system.Emitters.Select((FxEmitter e, int i) => new FxEmitterInstance(e, (uint)((int)seed * -1640531535 + i * 40503 + 1))).ToArray();
	}

	public void Step(float dt, in FxContext context)
	{
		dt = Math.Clamp(dt, 0f, 0.25f);
		while (dt > 1E-06f)
		{
			float num = MathF.Min(dt, 1f / 30f);
			FxEmitterInstance[] emitters = Emitters;
			for (int i = 0; i < emitters.Length; i++)
			{
				emitters[i].Step(num, in context);
			}
			Time += num;
			dt -= num;
		}
	}

	public void Prewarm(float seconds, in FxContext context)
	{
		for (float num = 0f; num < seconds; num += 1f / 30f)
		{
			FxEmitterInstance[] emitters = Emitters;
			for (int i = 0; i < emitters.Length; i++)
			{
				emitters[i].Step(1f / 30f, in context);
			}
			Time += 1f / 30f;
		}
	}

	public void Stop()
	{
		FxEmitterInstance[] emitters = Emitters;
		for (int i = 0; i < emitters.Length; i++)
		{
			emitters[i].Stop();
		}
	}
}
