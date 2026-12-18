using NCWE.Core;

namespace NCWE.Studio;

public sealed class ElementResourceItem(string name, string detail, string path, ElementKind kind, SourcePlacement? template = null)
{
	public string Name { get; } = name;

	public string Detail { get; } = detail;

	public string Path { get; } = path;

	public ElementKind Kind { get; } = kind;

	public SourcePlacement? Template { get; } = template;

	public string Glyph => Kind switch
	{
		ElementKind.CustomSound => "\ue8d6", 
		ElementKind.Sound => "\ue767", 
		ElementKind.Decal => "\ue790", 
		ElementKind.Door => "\ue8a1", 
		ElementKind.Effect => "\ue945", 
		_ => "\ue734", 
	};
}
