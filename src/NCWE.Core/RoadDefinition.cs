// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record RoadDefinition(string Id, string Name, MeshReference Template, ImmutableArray<Vector3> Points)
{
	public float Banking { get; init; }

	public string Surface { get; init; } = "";

	public ImmutableArray<string> Replaces { get; init; } = ImmutableArray<string>.Empty;

	public RoadGround? Ground { get; init; }

	public bool Overpass { get; init; }

	[JsonIgnore]
	public bool IsCable => CableBending.IsCable(Template.Path);

	[JsonIgnore]
	public bool Joins
	{
		get
		{
			if (!Overpass)
			{
				return !IsCable;
			}
			return false;
		}
	}

	public RoadDefinition Validated()
	{
		if (string.IsNullOrWhiteSpace(Id) || !Id.StartsWith("r:", StringComparison.Ordinal))
		{
			throw new InvalidDataException("A road needs an r: identity.");
		}
		if (Template.Hash == 0L || string.IsNullOrWhiteSpace(Template.Path))
		{
			throw new InvalidDataException("A road needs a template mesh.");
		}
		if (Points.IsDefault || Points.Length < 2)
		{
			throw new InvalidDataException("A road needs at least two points.");
		}
		foreach (Vector3 point in Points)
		{
			if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z) || point.Length() > 100000f)
			{
				throw new InvalidDataException("Road points must be finite world positions.");
			}
		}
		if (!float.IsFinite(Banking) || Math.Abs(Banking) > 60f)
		{
			throw new InvalidDataException("Road banking must be within ±60°.");
		}
		if (RoadSpline.Length(RoadSpline.Sample(Points)) < 0.5f)
		{
			throw new InvalidDataException("A road must be at least 0.5 m long.");
		}
		return this with
		{
			Replaces = (Replaces.IsDefault ? ImmutableArray<string>.Empty : Replaces),
			Ground = Ground?.Validated()
		};
	}
}
