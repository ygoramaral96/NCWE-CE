// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record CustomDecalInfo(string Id, string Name)
{
	public int Version { get; init; } = 1;

	public string File { get; init; } = "image.png";

	public string SourceFile { get; init; } = "";

	public DateTimeOffset Created { get; init; } = DateTimeOffset.UtcNow;

	public DateTimeOffset Modified { get; init; } = DateTimeOffset.UtcNow;

	public int Width { get; init; }

	public int Height { get; init; }

	public bool HasAlpha { get; init; }

	public float Size { get; init; } = 1f;

	public bool Emissive { get; init; }

	public float EmissiveEV { get; init; } = 2f;

	public string Credits { get; init; } = "";

	public ImmutableArray<string> Warnings { get; init; } = ImmutableArray<string>.Empty;

	[JsonIgnore]
	public string MaterialPath => CustomDecalPaths.Material(Id);

	[JsonIgnore]
	public string TexturePath => CustomDecalPaths.Texture(Id);

	[JsonIgnore]
	public ulong Hash => CustomMeshInfo.Fnv1a64(MaterialPath);

	[JsonIgnore]
	public ulong TextureHash => CustomMeshInfo.Fnv1a64(TexturePath);

	[JsonIgnore]
	public ulong PreviewTextureHash => CustomMeshInfo.Fnv1a64(CustomDecalPaths.PreviewTexture(Id, Version));

	[JsonIgnore]
	public float Proportions
	{
		get
		{
			if (Width <= 0 || Height <= 0)
			{
				return 1f;
			}
			return (float)Height / (float)Width;
		}
	}

	[JsonIgnore]
	public Vector3 PlacedScale => new Vector3(Size, Size * Proportions, 0.3f);

	[JsonIgnore]
	public string SizeText => $"{Width} × {Height}";

	public const int MaxImageSide = 4096;

	public const int MaxTextureSide = 2048;

	public const float MinSize = 0.02f;

	public const float MaxSize = 200f;

	public const float DefaultDepth = 0.3f;

	public const float MinEmissiveEV = -4f;

	public const float MaxEmissiveEV = 12f;

	public CustomDecalInfo Validated()
	{
		if (!CustomMeshPaths.IsValidId(Id))
		{
			throw new InvalidDataException("A custom decal needs a valid id.");
		}
		if (string.IsNullOrWhiteSpace(Name))
		{
			throw new InvalidDataException("A decal needs a name.");
		}
		if (Width <= 0 || Height <= 0 || Width > 4096 || Height > 4096)
		{
			throw new InvalidDataException($"A decal's picture is 1 to {4096} pixels a side.");
		}
		if (!float.IsFinite(Size) || Size < 0.02f || Size > 200f)
		{
			throw new InvalidDataException($"A decal is {0.02f} to {200f} m wide.");
		}
		if (!float.IsFinite(EmissiveEV) || EmissiveEV < -4f || EmissiveEV > 12f)
		{
			throw new InvalidDataException($"A glowing decal's exposure is {-4f} to {12f} EV.");
		}
		return this with
		{
			Name = Name.Trim(),
			Warnings = (Warnings.IsDefault ? ImmutableArray<string>.Empty : Warnings)
		};
	}
}
