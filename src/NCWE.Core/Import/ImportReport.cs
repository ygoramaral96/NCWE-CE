// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core.Import;

public sealed record ImportReport(string Format, string Name)
{
	public int Meshes { get; init; }

	public int Entities { get; init; }

	public int Lights { get; init; }

	public int Decals { get; init; }

	public int Effects { get; init; }

	public int Collisions { get; init; }

	public int Occluders { get; init; }

	public int Deleted { get; init; }

	public int Moved { get; init; }

	public int EditsLeftOut { get; init; }

	public ImmutableSortedDictionary<string, int> MissingResources { get; init; } = ImmutableSortedDictionary<string, int>.Empty;

	public ImmutableSortedDictionary<string, int> Skipped { get; init; } = ImmutableSortedDictionary<string, int>.Empty;

	public ImmutableArray<string> Notes { get; init; } = ImmutableArray<string>.Empty;

	public ImmutableArray<string> Created { get; init; } = ImmutableArray<string>.Empty;

	public Vector3? Centre { get; init; }

	public int Added => Meshes + Entities + Lights + Decals + Effects + Collisions + Occluders;

	public int LeftOut => MissingResources.Values.Sum();

	public bool Empty
	{
		get
		{
			if (Added == 0 && Deleted == 0)
			{
				return Moved == 0;
			}
			return false;
		}
	}
}
