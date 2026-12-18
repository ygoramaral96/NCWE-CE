using System.ComponentModel;

namespace NCWE.Studio;

public sealed class LibraryNavItem(string kind, string title, string glyph, string? value = null) : INotifyPropertyChanged
{
	private int _count;

	public string Kind { get; } = kind;

	public string Title { get; } = title;

	public string Glyph { get; } = glyph;

	public string? Value { get; } = value;

	public int Count
	{
		get
		{
			return _count;
		}
		set
		{
			_count = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("CountText"));
		}
	}

	public string CountText
	{
		get
		{
			if (_count <= 0)
			{
				return "";
			}
			return _count.ToString("N0");
		}
	}

	public bool CanDrop
	{
		get
		{
			string kind = Kind;
			if (kind == "Folder" || kind == "AllFavorites")
			{
				return true;
			}
			return false;
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;
}
