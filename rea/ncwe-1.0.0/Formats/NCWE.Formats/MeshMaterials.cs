namespace NCWE.Formats;

public sealed record MeshMaterials(string Path, MeshAppearanceInfo[] Appearances, MaterialSlot[] Slots);
