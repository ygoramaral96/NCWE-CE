using System;
using System.IO;

namespace NCWE.Studio;

public sealed class LibraryEffectItem(string path)
{
	public string Path { get; } = path;

	public bool IsEffect { get; } = path.EndsWith(".effect", StringComparison.OrdinalIgnoreCase);

	public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(path);

	public string Folder { get; } = System.IO.Path.GetDirectoryName(path) ?? "";

	public string Glyph
	{
		get
		{
			if (!IsEffect)
			{
				return "\ue9ca";
			}
			return "\ue945";
		}
	}
}
