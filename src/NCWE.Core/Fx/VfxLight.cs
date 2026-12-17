// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;

namespace NCWE.Core.Fx;

public sealed class VfxLight
{
	public string Name { get; set; } = "Light";

	public bool Enabled { get; set; } = true;

	public float Begin { get; set; }

	public float Duration { get; set; }

	public float[] Offset { get; set; } = new float[3] { 0f, 0f, 0.5f };

	public float[] Color { get; set; } = new float[3] { 1f, 0.55f, 0.25f };

	public VfxValue Radius { get; set; } = VfxValue.Of(4f);

	public VfxValue Intensity { get; set; } = VfxValue.Of(1f);

	public float Ev { get; set; } = 2f;

	public VfxLight Clone()
	{
		return new VfxLight
		{
			Name = Name,
			Enabled = Enabled,
			Begin = Begin,
			Duration = Duration,
			Offset = (float[])Offset.Clone(),
			Color = (float[])Color.Clone(),
			Radius = Radius.Clone(),
			Intensity = Intensity.Clone(),
			Ev = Ev
		};
	}

	internal void Validate(float length)
	{
		Name = (string.IsNullOrWhiteSpace(Name) ? "Light" : Name.Trim());
		Begin = VfxAsset.Clamp(Begin, 0f, length, 0f);
		Duration = VfxAsset.Clamp(Duration, 0f, 600f, 0f);
		float[] offset = Offset;
		Offset = ((offset != null && offset.Length == 3) ? offset.Select((float v) => VfxAsset.Clamp(v, -100f, 100f, 0f)).ToArray() : new float[3] { 0f, 0f, 0.5f });
		float[] color = Color;
		Color = ((color != null && color.Length >= 3) ? (from v in color.Take(3)
			select VfxAsset.Clamp(v, 0f, 1f, 1f)).ToArray() : new float[3] { 1f, 1f, 1f });
		if (Radius == null)
		{
			VfxValue vfxValue = (Radius = VfxValue.Of(4f));
		}
		Radius.Validate();
		if (Intensity == null)
		{
			VfxValue vfxValue = (Intensity = VfxValue.Of(1f));
		}
		Intensity.Validate();
		Ev = VfxAsset.Clamp(Ev, -10f, 20f, 2f);
	}
}
