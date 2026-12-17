// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record StreamingDescriptor(ulong BlockHash, int DescriptorIndex, ResourceProvenance Sector, Bounds3 GameBounds, byte Level, string Category, StreamingBlockIndex BlockIndex, ulong QuestPrefabNodeRef, uint NodeRangeCount, ImmutableArray<StreamingVariant> Variants)
{
	[JsonIgnore]
	public bool HasValidBounds => SpatialBounds.IsValid(GameBounds);

	[JsonIgnore]
	public bool IsQuestDependent => QuestPrefabNodeRef != 0;
}
