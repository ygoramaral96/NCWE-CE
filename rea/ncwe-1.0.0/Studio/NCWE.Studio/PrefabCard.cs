using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NCWE.Studio.Session;

namespace NCWE.Studio;

public sealed class PrefabCard
{
	internal PrefabLibrary.Entry Entry { get; }

	public string Name => Entry.Name;

	public string Detail
	{
		get
		{
			if (Entry.Items != 1)
			{
				return Loc.F("{0} objects", Entry.Items);
			}
			return Loc.T("1 object");
		}
	}

	public string Tip => Entry.Name + "\n" + Entry.Contents + ((Entry.Description.Length > 0) ? ("\n" + Entry.Description) : "") + ((Entry.Saved != default(DateTimeOffset)) ? Loc.F("\nSaved {0:yyyy-MM-dd HH:mm}", Entry.Saved.LocalDateTime) : "");

	public ImageSource? Thumbnail { get; }

	public Visibility GlyphVisibility
	{
		get
		{
			if ((object)Thumbnail != null)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	internal PrefabCard(PrefabLibrary.Entry entry)
	{
		Entry = entry;
		string thumbnail = entry.Thumbnail;
		if (thumbnail != null)
		{
			Thumbnail = new BitmapImage
			{
				UriSource = new Uri(thumbnail),
				CreateOptions = BitmapCreateOptions.IgnoreImageCache,
				DecodePixelWidth = 232
			};
		}
	}
}
