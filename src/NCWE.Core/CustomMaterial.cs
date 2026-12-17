// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public sealed record CustomMaterial(string Name)
{
	public CustomMaterialKind Kind { get; init; }

	public string? GameMaterial { get; init; }

	public string? MultilayerSetup { get; init; }

	public string? MultilayerMask { get; init; }

	public Vector4 BaseColor { get; init; } = Vector4.One;

	public string? BaseColorTexture { get; init; }

	public float Roughness { get; init; } = 0.6f;

	public string? RoughnessTexture { get; init; }

	public int RoughnessChannel { get; init; }

	public bool InvertRoughness { get; init; }

	public float Metalness { get; init; }

	public string? MetalnessTexture { get; init; }

	public int MetalnessChannel { get; init; }

	public string? NormalTexture { get; init; }

	public float NormalStrength { get; init; } = 1f;

	public bool FlipNormalGreen { get; init; }

	public Vector3 EmissiveColor { get; init; } = Vector3.Zero;

	public float EmissiveEV { get; init; }

	public string? EmissiveTexture { get; init; }

	public bool AlphaCutout { get; init; }

	public float AlphaThreshold { get; init; } = 0.5f;

	public bool DoubleSided { get; init; }

	public float GlassOpacity { get; init; } = 0.25f;

	public string? BaseMaterial { get; init; }

	public ImmutableArray<MaterialParameter> Parameters { get; init; } = ImmutableArray<MaterialParameter>.Empty;

	public IEnumerable<string> TextureFiles()
	{
		IEnumerable<string> first = new string[5] { BaseColorTexture, RoughnessTexture, MetalnessTexture, NormalTexture, EmissiveTexture }.OfType<string>();
		IEnumerable<string> second;
		if (Kind != CustomMaterialKind.Instance || Parameters.IsDefault)
		{
			IEnumerable<string> enumerable = Array.Empty<string>();
			second = enumerable;
		}
		else
		{
			second = Parameters.Select((MaterialParameter p) => p.File).OfType<string>();
		}
		return first.Concat(second);
	}
}
