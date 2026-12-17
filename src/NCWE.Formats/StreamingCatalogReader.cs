// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class StreamingCatalogReader
{
	public static StreamingWorldSnapshot ConvertWorld(worldStreamingWorld world, ResourceIdentity identity, ResourceProvenance provenance, Func<ulong, string?, ResourceProvenance> resolve)
	{
		return new StreamingWorldSnapshot(identity, provenance, world.Version, Bounds(world.WorldBoundingBox), world.BlockRefs.Select((CResourceReference<worldStreamingBlock> r) => resolve(r.DepotPath.GetRedHash(), r.DepotPath.GetResolvedText())).ToImmutableArray());
	}

	public static StreamingBlockSnapshot ConvertBlock(worldStreamingBlock block, ResourceIdentity identity, ResourceProvenance provenance, Func<ulong, string?, ResourceProvenance> resolve, CancellationToken cancellation = default(CancellationToken))
	{
		ImmutableArray<StreamingDescriptor>.Builder builder = ImmutableArray.CreateBuilder<StreamingDescriptor>();
		ImmutableArray<string>.Builder builder2 = ImmutableArray.CreateBuilder<string>();
		for (int i = 0; i < block.Descriptors.Count; i++)
		{
			cancellation.ThrowIfCancellationRequested();
			worldStreamingSectorDescriptor worldStreamingSectorDescriptor2 = block.Descriptors[i];
			ResourceProvenance resourceProvenance = resolve(worldStreamingSectorDescriptor2.Data.DepotPath.GetRedHash(), worldStreamingSectorDescriptor2.Data.DepotPath.GetResolvedText());
			Bounds3 bounds = Bounds(worldStreamingSectorDescriptor2.StreamingBox);
			if (!SpatialBounds.IsValid(bounds))
			{
				builder2.Add($"Descriptor {i} has invalid streaming bounds: {resourceProvenance.Path}");
			}
			if (!resourceProvenance.Resolved)
			{
				builder2.Add($"Descriptor {i} sector missing from archive profile: {resourceProvenance.Path}");
			}
			ImmutableArray<StreamingVariant> variants = worldStreamingSectorDescriptor2.Variants.Select((worldStreamingSectorVariant v) => new StreamingVariant(v.NodeRef, v.VariantId, v.ParentVariantID, v.Name.ToString() ?? "", v.RangeIndex, v.EnabledByDefault)).ToImmutableArray();
			builder.Add(new StreamingDescriptor(identity.Hash, i, resourceProvenance, bounds, worldStreamingSectorDescriptor2.Level, worldStreamingSectorDescriptor2.Category.ToString(), Index(worldStreamingSectorDescriptor2.BlockIndex), worldStreamingSectorDescriptor2.QuestPrefabNodeRef, worldStreamingSectorDescriptor2.NumNodeRanges, variants));
		}
		return new StreamingBlockSnapshot(identity, provenance, Index(block.Index), builder.ToImmutable(), builder2.ToImmutable());
	}

	private static Bounds3 Bounds(Box box)
	{
		return new Bounds3(new System.Numerics.Vector3(box.Min.X, box.Min.Y, box.Min.Z), new System.Numerics.Vector3(box.Max.X, box.Max.Y, box.Max.Z));
	}

	private static StreamingBlockIndex Index(worldStreamingBlockIndex index)
	{
		return new StreamingBlockIndex(index.RldGridCell, index.Oup.ToString());
	}
}
