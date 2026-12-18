using System;

namespace NCWE.Studio;

public sealed record LibraryFavorite(string Path, string Folder, DateTime Added)
{
	public string Appearance { get; init; } = "";
}
