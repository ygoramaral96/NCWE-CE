using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using NCWE.Formats;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.UI;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.Data.INotifyPropertyChanged")]
[WinRTExposedType(typeof(NCWE_Studio_LibrarySoundItemWinRTTypeDetails))]
public sealed class LibraryItem : INotifyPropertyChanged
{
	private ImageSource? _thumbnail;

	private bool _noPreview;

	private static Brush? s_propBrush;

	private static Brush? s_entityBrush;

	private bool _favorite;

	internal bool IsGenerated { get; }

	public ArchiveResource Resource { get; }

	public bool IsEntity { get; }

	public string Category { get; }

	public string Name { get; init; }

	public Visibility BadgeVisibility { get; init; }

	public string Folder { get; }

	internal string SearchName { get; }

	internal string SearchFolder { get; }

	public string Key => Resource.Path;

	public string KindLabel
	{
		get
		{
			if (!IsEntity)
			{
				return Loc.T("PROP");
			}
			return Loc.T("ENTITY");
		}
	}

	public string CategoryLabel => Loc.T(Category);

	public string Detail => CategoryLabel + " · " + Folder;

	public ImageSource? Thumbnail
	{
		get
		{
			return _thumbnail;
		}
		set
		{
			if ((object)_thumbnail != value)
			{
				_thumbnail = value;
				Changed("Thumbnail");
				Changed("PlaceholderVisibility");
			}
		}
	}

	public Visibility PlaceholderVisibility
	{
		get
		{
			if ((object)_thumbnail != null)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public bool NoPreview
	{
		get
		{
			return _noPreview;
		}
		set
		{
			if (_noPreview != value)
			{
				_noPreview = value;
				Changed("NoPreview");
				Changed("PlaceholderGlyph");
				Changed("PlaceholderText");
			}
		}
	}

	public string PlaceholderGlyph
	{
		get
		{
			if (!_noPreview)
			{
				if (!IsEntity)
				{
					return "\uf158";
				}
				return "\uec26";
			}
			return "\ue7ba";
		}
	}

	public string PlaceholderText
	{
		get
		{
			if (!_noPreview)
			{
				return "";
			}
			return Loc.T("No visual");
		}
	}

	public Brush KindBrush
	{
		get
		{
			object obj;
			if (!IsEntity)
			{
				obj = s_propBrush;
				if (obj == null)
				{
					return s_propBrush = new SolidColorBrush(Color.FromArgb(230, 43, 95, 158));
				}
			}
			else
			{
				obj = s_entityBrush ?? (s_entityBrush = new SolidColorBrush(Color.FromArgb(230, 107, 79, 163)));
			}
			return (Brush)obj;
		}
	}

	public bool IsFavorite
	{
		get
		{
			return _favorite;
		}
		set
		{
			if (_favorite != value)
			{
				_favorite = value;
				Changed("IsFavorite");
				Changed("StarGlyph");
				Changed("StarBrush");
			}
		}
	}

	public string StarGlyph
	{
		get
		{
			if (!_favorite)
			{
				return "\ue734";
			}
			return "\ue735";
		}
	}

	public Brush StarBrush => (Brush)Application.Current.Resources[_favorite ? "AccentBrush" : "TextTertiaryBrush"];

	public event PropertyChangedEventHandler? PropertyChanged;

	public LibraryItem(ArchiveResource resource, bool entity, string category)
	{
		Resource = resource;
		IsEntity = entity;
		Category = category;
		Name = Path.GetFileNameWithoutExtension(resource.Path);
		string text = Path.GetDirectoryName(resource.Path) ?? "";
		Folder = (text.StartsWith("base\\", StringComparison.OrdinalIgnoreCase) ? text.Substring(5) : text);
		SearchName = Name.ToLowerInvariant();
		SearchFolder = Folder.ToLowerInvariant();
		IsGenerated = GeneratedName().IsMatch(Name);
	}

	[GeneratedRegex("\\d{7,}")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex GeneratedName()
	{
		return _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__GeneratedName_2.Instance;
	}

	private void Changed([CallerMemberName] string? name = null)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}
}
