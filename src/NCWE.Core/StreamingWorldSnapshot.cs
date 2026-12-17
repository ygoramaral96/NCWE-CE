// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record StreamingWorldSnapshot(ResourceIdentity Resource, ResourceProvenance Provenance, uint Version, Bounds3 GameBounds, ImmutableArray<ResourceProvenance> BlockReferences);
