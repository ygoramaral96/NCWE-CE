// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core;

public sealed record SurfaceMaterial(string Key, SurfaceKind Kind)
{
	public ulong BaseColor { get; init; }

	public ulong Normal { get; init; }

	public ulong Roughness { get; init; }

	public ulong Metalness { get; init; }

	public ulong Emissive { get; init; }

	public Vector4 BaseColorScale { get; init; } = Vector4.One;

	public Vector4 UvTransform { get; init; } = new Vector4(1f, 1f, 0f, 0f);

	public float RoughnessScale { get; init; } = 1f;

	public float RoughnessBias { get; init; }

	public float MetalnessScale { get; init; } = 1f;

	public float MetalnessBias { get; init; }

	public float NormalStrength { get; init; } = 1f;

	public float AlphaThreshold { get; init; }

	public Vector3 EmissiveColor { get; init; }

	public float EmissiveIntensity { get; init; }

	public float Opacity { get; init; } = 1f;

	public Vector3 Tint { get; init; } = Vector3.One;

	public ulong Mask { get; init; }

	public ImmutableArray<MaterialLayer> Layers { get; init; } = ImmutableArray<MaterialLayer>.Empty;

	public ulong GlobalNormal { get; init; }

	public Vector4 GlobalNormalTransform { get; init; } = new Vector4(1f, 1f, 0f, 0f);

	public Vector4 Screen { get; init; }

	public Vector4 GeneratedUv { get; init; }

	public float DetailSize { get; init; }

	public Vector3 DetailBase { get; init; }

	public LightGradient? Gradient { get; init; }

	public bool Backdrop { get; init; }

	public ulong Clouds { get; init; }

	public bool Transparent
	{
		get
		{
			SurfaceKind kind = Kind;
			if (kind - 2 <= SurfaceKind.Multilayer || kind == SurfaceKind.Water)
			{
				return true;
			}
			return false;
		}
	}
}
