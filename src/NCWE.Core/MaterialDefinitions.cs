// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace NCWE.Core;

public static class MaterialDefinitions
{
	public static CustomMaterial Validated(CustomMaterial m)
	{
		if (!Enum.IsDefined(m.Kind))
		{
			throw new InvalidDataException("Unknown material kind.");
		}
		switch (m.Kind)
		{
		case CustomMaterialKind.Game:
			if (!Path(m.GameMaterial))
			{
				throw new InvalidDataException("Material " + m.Name + ": a game material needs its .mi or .mt path.");
			}
			break;
		case CustomMaterialKind.Multilayer:
			if (!Path(m.MultilayerSetup) || !Path(m.MultilayerMask))
			{
				throw new InvalidDataException("Material " + m.Name + ": a multilayered material needs its setup (.mlsetup) and mask (.mlmask).");
			}
			break;
		case CustomMaterialKind.Instance:
			if (!Path(m.BaseMaterial))
			{
				throw new InvalidDataException("Material " + m.Name + ": a material instance needs its base material (.mt, .remt or .mi).");
			}
			break;
		}
		ImmutableArray<MaterialParameter> immutableArray = (m.Parameters.IsDefault ? ImmutableArray<MaterialParameter>.Empty : m.Parameters.Select((MaterialParameter p) => p.Validated()).ToImmutableArray());
		if (immutableArray.Select((MaterialParameter p) => p.Name).Distinct(StringComparer.Ordinal).Count() != immutableArray.Length)
		{
			throw new InvalidDataException("Material " + m.Name + ": a parameter is set twice.");
		}
		if (immutableArray.Length > 256)
		{
			throw new InvalidDataException("Material " + m.Name + ": 256 parameters at most.");
		}
		return m with
		{
			Name = (string.IsNullOrWhiteSpace(m.Name) ? "material" : ((m.Name.Length > 200) ? m.Name.Substring(0, 200) : m.Name)),
			Roughness = Clamp(m.Roughness, 0f, 1f, 0.6f),
			Metalness = Clamp(m.Metalness, 0f, 1f, 0f),
			NormalStrength = Clamp(m.NormalStrength, 0f, 10f, 1f),
			EmissiveEV = Clamp(m.EmissiveEV, 0f, 30f, 0f),
			AlphaThreshold = Clamp(m.AlphaThreshold, 0f, 1f, 0.5f),
			GlassOpacity = Clamp(m.GlassOpacity, 0f, 1f, 0.25f),
			RoughnessChannel = Math.Clamp(m.RoughnessChannel, 0, 3),
			MetalnessChannel = Math.Clamp(m.MetalnessChannel, 0, 3),
			Parameters = immutableArray
		};
		static float Clamp(float v, float lo, float hi, float fallback)
		{
			if (!float.IsFinite(v))
			{
				return fallback;
			}
			return Math.Clamp(v, lo, hi);
		}
		static bool Path(string? p)
		{
			if (!string.IsNullOrWhiteSpace(p))
			{
				return p.Length <= 512;
			}
			return false;
		}
	}

	public static string Fingerprint(CustomMaterial m)
	{
		return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(m, ProjectStorage.JsonOptions))).Substring(0, 16).ToLowerInvariant();
	}
}
