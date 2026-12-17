// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record StreamingBlockSnapshot(ResourceIdentity Resource, ResourceProvenance Provenance, StreamingBlockIndex Index, ImmutableArray<StreamingDescriptor> Descriptors, ImmutableArray<string> Diagnostics);
