// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core.MeshEditing;

public readonly record struct UvFaceCorners(int Part, [property: JsonConverter(typeof(CompactInts))] ImmutableArray<int> Faces, [property: JsonConverter(typeof(CompactUvs))] ImmutableArray<Vector2> Uvs);
