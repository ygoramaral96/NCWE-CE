using System.Collections.Immutable;

namespace NCWE.Core.MeshEditing;

public readonly record struct PartIndices(int Part, ImmutableArray<int> Indices);
