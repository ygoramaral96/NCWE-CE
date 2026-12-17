// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;

namespace NCWE.Core;

public sealed record AuthoredCollision(string Id, string Name, PlacementTransform Transform, ImmutableArray<CollisionShape> Shapes)
{
	public ImmutableArray<string> Replaces { get; init; } = ImmutableArray<string>.Empty;

	public string? AttachedTo { get; init; }

	public ulong CookedSector { get; init; }

	public static string NewId()
	{
		return "c:" + Guid.NewGuid().ToString("N");
	}

	public AuthoredCollision Validated()
	{
		if (!Id.StartsWith("c:", StringComparison.Ordinal) || Id.Length < 4)
		{
			throw new InvalidDataException("A collision needs a c: identity.");
		}
		if (string.IsNullOrWhiteSpace(Name))
		{
			throw new InvalidDataException("A collision needs a name.");
		}
		if (Shapes.IsDefaultOrEmpty)
		{
			throw new InvalidDataException("A collision needs at least one shape.");
		}
		if (Shapes.Length > 64)
		{
			throw new InvalidDataException("A collision is limited to 64 shapes.");
		}
		ImmutableArray<CollisionShape> immutableArray = Shapes.Select((CollisionShape s) => s.Validated()).ToImmutableArray();
		if (immutableArray.Any((CollisionShape s) => s.IsMesh) && CookedSector == 0L)
		{
			throw new InvalidDataException("Copied mesh shapes need their geometry cache group.");
		}
		return this with
		{
			Shapes = immutableArray,
			Transform = Transform.Validated(),
			Replaces = (Replaces.IsDefault ? ImmutableArray<string>.Empty : Replaces)
		};
	}
}
