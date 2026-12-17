// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Numerics;

namespace NCWE.Core.Fx;

public sealed class FxMaterial
{
	public FxShader Shader { get; init; }

	public string Template { get; init; } = "";

	public Dictionary<string, float> Scalars { get; } = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, Vector4> Vectors { get; } = new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> Textures { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public float Scalar(string name, float fallback)
	{
		if (!Scalars.TryGetValue(name, out var value))
		{
			return fallback;
		}
		return value;
	}

	public Vector4 Vector(string name, Vector4 fallback)
	{
		if (!Vectors.TryGetValue(name, out var value))
		{
			return fallback;
		}
		return value;
	}

	public string Texture(string name)
	{
		return Textures.GetValueOrDefault(name, "");
	}
}
