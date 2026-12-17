// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core.MeshEditing;

public readonly record struct PartIndices(int Part, ImmutableArray<int> Indices);
