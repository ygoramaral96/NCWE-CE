// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Core.Fx;

public sealed class VfxEmitter
{
	public string Name { get; set; } = "Emitter";

	public bool Enabled { get; set; } = true;

	public bool Solo { get; set; }

	public int MaxParticles { get; set; } = 100;

	public int Loops { get; set; }

	public float Duration { get; set; } = 1f;

	public float DurationLow { get; set; } = -1f;

	public float Delay { get; set; }

	public float DelayLow { get; set; } = -1f;

	public bool DelayOnce { get; set; }

	public VfxValue SpawnRate { get; set; } = VfxValue.Of(10f);

	public List<VfxBurst> Bursts { get; set; } = new List<VfxBurst>();

	public int InitialParticles { get; set; }

	public bool Local { get; set; }

	public bool SubFrameEmission { get; set; }

	public bool Sorted { get; set; }

	public List<VfxModule> Modules { get; set; } = new List<VfxModule>();

	public VfxRenderer Renderer { get; set; } = new VfxRenderer();

	public (float Start, float End) Activity => (Start: Delay, End: (Loops <= 0) ? float.PositiveInfinity : (Delay + Duration * (float)Loops));

	public VfxEmitter Clone()
	{
		return new VfxEmitter
		{
			Name = Name,
			Enabled = Enabled,
			Solo = false,
			MaxParticles = MaxParticles,
			Loops = Loops,
			Duration = Duration,
			DurationLow = DurationLow,
			Delay = Delay,
			DelayLow = DelayLow,
			DelayOnce = DelayOnce,
			SpawnRate = SpawnRate.Clone(),
			Bursts = Bursts.Select((VfxBurst b) => b.Clone()).ToList(),
			InitialParticles = InitialParticles,
			Local = Local,
			SubFrameEmission = SubFrameEmission,
			Sorted = Sorted,
			Modules = Modules.Select((VfxModule m) => m.Clone()).ToList(),
			Renderer = Renderer.Clone()
		};
	}

	public VfxModule? Find(FxModuleKind kind)
	{
		return Modules.FirstOrDefault((VfxModule m) => m.Kind == kind);
	}

	internal void Validate()
	{
		Name = (string.IsNullOrWhiteSpace(Name) ? "Emitter" : Name.Trim());
		if (Name.Length > 80)
		{
			Name = Name.Substring(0, 80);
		}
		MaxParticles = Math.Clamp(MaxParticles, 1, 4096);
		Loops = Math.Clamp(Loops, 0, 1000);
		Duration = VfxAsset.Clamp(Duration, 0.01f, 600f, 1f);
		DurationLow = ((DurationLow < 0f || !float.IsFinite(DurationLow)) ? (-1f) : Math.Clamp(DurationLow, 0.01f, Duration));
		Delay = VfxAsset.Clamp(Delay, 0f, 600f, 0f);
		DelayLow = ((DelayLow < 0f || !float.IsFinite(DelayLow)) ? (-1f) : Math.Clamp(DelayLow, 0f, Delay));
		if (SpawnRate == null)
		{
			VfxValue vfxValue = (SpawnRate = VfxValue.Of(0f));
		}
		SpawnRate.Validate();
		if (Bursts == null)
		{
			List<VfxBurst> list = (Bursts = new List<VfxBurst>());
		}
		Bursts.RemoveAll((VfxBurst b) => b == null);
		if (Bursts.Count > 16)
		{
			Bursts.RemoveRange(16, Bursts.Count - 16);
		}
		foreach (VfxBurst burst in Bursts)
		{
			burst.Time = VfxAsset.Clamp(burst.Time, 0f, 600f, 0f);
			burst.Count = Math.Clamp(burst.Count, 0, 4096);
			burst.TimeRange = VfxAsset.Clamp(burst.TimeRange, 0f, 60f, 0f);
			burst.Repeat = VfxAsset.Clamp(burst.Repeat, 0f, 600f, 0f);
		}
		InitialParticles = Math.Clamp(InitialParticles, 0, 4096);
		if (Modules == null)
		{
			List<VfxModule> list3 = (Modules = new List<VfxModule>());
		}
		Modules.RemoveAll((VfxModule m) => m == null || !Enum.IsDefined(m.Kind) || !VfxCatalog.Has(m.Kind));
		if (Modules.Count > 48)
		{
			Modules.RemoveRange(48, Modules.Count - 48);
		}
		foreach (VfxModule module in Modules)
		{
			module.Validate();
		}
		if (Renderer == null)
		{
			VfxRenderer vfxRenderer = (Renderer = new VfxRenderer());
		}
		Renderer.Validate();
	}
}
