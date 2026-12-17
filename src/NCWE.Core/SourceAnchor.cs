// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record SourceAnchor(ResourceIdentity Sector, int NodeIndex, int PlacementIndex, int InstanceIndex, ulong PlacementId, string NodeType, int ExpectedNodes, int ExpectedInstances)
{
	private sealed class IdCache(ulong hash, int node, int placement, int instance, string? id)
	{
		public static readonly IdCache None = new IdCache(0uL, 0, 0, 0, null);

		public ulong Hash { get; } = hash;

		public int Node { get; } = node;

		public int Placement { get; } = placement;

		public int Instance { get; } = instance;

		public string? Id { get; } = id;

		public override bool Equals(object? obj)
		{
			return obj is IdCache;
		}

		public override int GetHashCode()
		{
			return 0;
		}
	}

	private IdCache _id = IdCache.None;

	[JsonIgnore]
	public string ObjectId
	{
		get
		{
			IdCache idCache = _id;
			if (idCache.Id == null || idCache.Hash != Sector.Hash || idCache.Node != NodeIndex || idCache.Placement != PlacementIndex || idCache.Instance != InstanceIndex)
			{
				idCache = (_id = new IdCache(Sector.Hash, NodeIndex, PlacementIndex, InstanceIndex, $"s:{Sector.Hash:x16}:{NodeIndex}:{PlacementIndex}:{InstanceIndex}"));
			}
			return idCache.Id;
		}
	}
}
