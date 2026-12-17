// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record CollisionActorRecord(int NodeIndex, int PlacementIndex, ulong PlacementId, int ActorIndex, int ActorCount, string Node, PlacementTransform Transform, ImmutableArray<CollisionShape> Shapes, ulong CookedSector, string NodeType = "worldCollisionNode");
