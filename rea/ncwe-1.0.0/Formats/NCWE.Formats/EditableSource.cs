using System.Collections.Generic;
using NCWE.Core.MeshEditing;

namespace NCWE.Formats;

public sealed record EditableSource(EditableMesh Mesh, string Path, string Fingerprint, int ChunkCount, IReadOnlyList<string> Appearances, int[] SurfaceParts);
