using NCWE.Studio.Session;

namespace NCWE.Studio;

public sealed class BookmarkItem(CameraBookmark bookmark)
{
	public CameraBookmark Bookmark { get; } = bookmark;

	public string Name => Bookmark.Name;

	public string Coordinates => $"{Bookmark.X:F0}, {Bookmark.Y:F0}, {Bookmark.Z:F0}";
}
