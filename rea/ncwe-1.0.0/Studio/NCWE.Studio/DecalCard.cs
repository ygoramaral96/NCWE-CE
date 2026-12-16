using System;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using NCWE.Core;

namespace NCWE.Studio;

public sealed class DecalCard
{
	internal CustomDecalInfo Info { get; }

	internal int Uses { get; }

	public string Name => Info.Name;

	public string Detail
	{
		get
		{
			if (!Info.Emissive)
			{
				return SizeText;
			}
			return Loc.F("{0} · glows", SizeText);
		}
	}

	public string Tip => Loc.F("{0}\n{1} px · {2} in the world\nClick it, then click in the world. Right-click for more.", Info.Name, Info.SizeText, SizeText) + ((Uses > 0) ? Loc.F("\nUsed {0}× in this project", Uses) : "");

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

	private string SizeText => Loc.F("{0:0.##} × {1:0.##} m", Info.Size, Info.Size * Info.Proportions);

	internal DecalCard(CustomDecalInfo info, string thumbnail, int uses)
	{
		Info = info;
		Uses = uses;
		if (File.Exists(thumbnail))
		{
			Thumbnail = new BitmapImage
			{
				UriSource = new Uri(thumbnail),
				CreateOptions = BitmapCreateOptions.IgnoreImageCache,
				DecodePixelWidth = 184
			};
		}
	}
}
