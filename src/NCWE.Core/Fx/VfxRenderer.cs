// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Core.Fx;

public sealed class VfxRenderer
{
	public FxDrawer Drawer { get; set; }

	public FxShader Shader { get; set; } = FxShader.Generic;

	public string Template { get; set; } = "";

	public Dictionary<string, float> Scalars { get; set; } = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, float[]> Vectors { get; set; } = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> Textures { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public float PivotOffset { get; set; }

	public float StretchPerVelocity { get; set; } = 0.1f;

	public float[] Orientation { get; set; } = new float[3];

	public List<string> Meshes { get; set; } = new List<string>();

	public FxMeshOrientation MeshOrientation { get; set; }

	public float TexturesPerUnit { get; set; } = 1f;

	public string TemplatePath
	{
		get
		{
			if (Template.Length <= 0)
			{
				return VfxCatalog.DefaultTemplate(Shader, Drawer);
			}
			return Template;
		}
	}

	public VfxRenderer Clone()
	{
		return new VfxRenderer
		{
			Drawer = Drawer,
			Shader = Shader,
			Template = Template,
			Scalars = new Dictionary<string, float>(Scalars, StringComparer.OrdinalIgnoreCase),
			Vectors = Vectors.ToDictionary((KeyValuePair<string, float[]> p) => p.Key, (KeyValuePair<string, float[]> p) => (float[])p.Value.Clone(), StringComparer.OrdinalIgnoreCase),
			Textures = new Dictionary<string, string>(Textures, StringComparer.OrdinalIgnoreCase),
			PivotOffset = PivotOffset,
			StretchPerVelocity = StretchPerVelocity,
			Orientation = (float[])Orientation.Clone(),
			Meshes = Meshes.ToList(),
			MeshOrientation = MeshOrientation,
			TexturesPerUnit = TexturesPerUnit
		};
	}

	internal void Validate()
	{
		Scalars = new Dictionary<string, float>(Scalars ?? new Dictionary<string, float>(), StringComparer.OrdinalIgnoreCase);
		Textures = new Dictionary<string, string>(Textures ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
		Vectors = new Dictionary<string, float[]>((Vectors ?? new Dictionary<string, float[]>()).Where((KeyValuePair<string, float[]> p) => p.Value != null).ToDictionary((KeyValuePair<string, float[]> p) => p.Key, (KeyValuePair<string, float[]> p) => Pad(p.Value)), StringComparer.OrdinalIgnoreCase);
		foreach (string item in Scalars.Keys.ToList())
		{
			Scalars[item] = VfxAsset.Clamp(Scalars[item], -100000f, 100000f, 0f);
		}
		foreach (string item2 in Textures.Keys.ToList())
		{
			Textures[item2] = (Textures[item2] ?? "").Trim().Replace('/', '\\');
			if (Textures[item2].Length == 0)
			{
				Textures.Remove(item2);
			}
		}
		Template = (Template ?? "").Trim().Replace('/', '\\');
		if (Drawer == FxDrawer.Mesh)
		{
			Shader = FxShader.Mesh;
		}
		else if (Shader == FxShader.Mesh)
		{
			Shader = FxShader.Generic;
		}
		PivotOffset = VfxAsset.Clamp(PivotOffset, -10f, 10f, 0f);
		StretchPerVelocity = VfxAsset.Clamp(StretchPerVelocity, 0f, 10f, 0.1f);
		float[] orientation = Orientation;
		Orientation = ((orientation != null && orientation.Length == 3) ? orientation.Select((float v) => VfxAsset.Clamp(v, -360f, 360f, 0f)).ToArray() : new float[3]);
		Meshes = (from m in Meshes ?? new List<string>()
			where !string.IsNullOrWhiteSpace(m)
			select m.Trim().Replace('/', '\\')).Take(8).ToList();
		TexturesPerUnit = VfxAsset.Clamp(TexturesPerUnit, 0.0001f, 100f, 1f);
	}

	private static float[] Pad(float[] v)
	{
		return (from i in Enumerable.Range(0, 4)
			select (i >= v.Length || !float.IsFinite(v[i])) ? ((float)((i == 3) ? 1 : 0)) : v[i]).ToArray();
	}
}
