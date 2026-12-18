using NCWE.Core;

namespace NCWE.Formats;

public sealed record MeshMaterialInfo(string Slot, SurfaceMaterial? Material, string Template, int Parts);
