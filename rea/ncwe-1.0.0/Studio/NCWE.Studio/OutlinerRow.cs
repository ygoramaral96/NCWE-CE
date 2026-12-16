using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using NCWE.Studio.Session;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.Data.INotifyPropertyChanged")]
[WinRTExposedType(typeof(NCWE_Studio_LibrarySoundItemWinRTTypeDetails))]
public sealed class OutlinerRow : INotifyPropertyChanged
{
	public const string GameGroupId = "group:game";

	private int _depth;

	private string _name = "";

	private string _detail = "";

	private string _trailing = "";

	private string _glyph = "";

	private Brush _iconBrush = Transparent;

	private Brush _tagBrush = Transparent;

	private double _tagOpacity = 1.0;

	private bool _expanded;

	private bool _hasChildren;

	private double _textOpacity = 1.0;

	private bool _hidden;

	private bool _hiddenAbove;

	private bool _locked;

	private bool _lockedAbove;

	private static readonly SolidColorBrush FlagBrush = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 232, 147, 74));

	private static readonly SolidColorBrush NeutralBrush = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 201, 204, 210));

	private bool _selected;

	private bool _active;

	private bool _dropTarget;

	private bool _primary;

	private bool _editing;

	internal static readonly SolidColorBrush Transparent = new SolidColorBrush(Colors.Transparent);

	private static readonly SolidColorBrush SelectedBrush = new SolidColorBrush(ColorHelper.FromArgb(85, 61, 125, 202));

	private static readonly SolidColorBrush PrimaryBrush = new SolidColorBrush(ColorHelper.FromArgb(128, 61, 125, 202));

	private static readonly SolidColorBrush ActiveBrush = new SolidColorBrush(ColorHelper.FromArgb(28, byte.MaxValue, byte.MaxValue, byte.MaxValue));

	private static readonly SolidColorBrush DropBrush = new SolidColorBrush(ColorHelper.FromArgb(102, 127, 176, 105));

	public string Key { get; }

	public string Id => Key;

	public bool IsFolder { get; set; }

	public bool IsGroup { get; set; }

	public bool IsObject
	{
		get
		{
			if (!IsFolder)
			{
				return !IsGroup;
			}
			return false;
		}
	}

	internal StudioSession.OutlinerKind Kind { get; set; }

	public string? Folder { get; set; }

	public int Depth
	{
		get
		{
			return _depth;
		}
		set
		{
			if (Set(ref _depth, value, "Depth"))
			{
				Changed("Indent");
			}
		}
	}

	public Thickness Indent => new Thickness(6 + _depth * 16, 0.0, 6.0, 0.0);

	public string Name
	{
		get
		{
			return _name;
		}
		set
		{
			Set(ref _name, value, "Name");
		}
	}

	public string Detail
	{
		get
		{
			return _detail;
		}
		set
		{
			Set(ref _detail, value, "Detail");
		}
	}

	public string Trailing
	{
		get
		{
			return _trailing;
		}
		set
		{
			Set(ref _trailing, value, "Trailing");
		}
	}

	public string Glyph
	{
		get
		{
			return _glyph;
		}
		set
		{
			Set(ref _glyph, value, "Glyph");
		}
	}

	public Brush IconBrush
	{
		get
		{
			return _iconBrush;
		}
		set
		{
			Set(ref _iconBrush, value, "IconBrush");
		}
	}

	public Brush TagBrush
	{
		get
		{
			return _tagBrush;
		}
		set
		{
			Set(ref _tagBrush, value, "TagBrush");
		}
	}

	public double TagOpacity
	{
		get
		{
			return _tagOpacity;
		}
		set
		{
			Set(ref _tagOpacity, value, "TagOpacity");
		}
	}

	public bool Expanded
	{
		get
		{
			return _expanded;
		}
		set
		{
			if (Set(ref _expanded, value, "Expanded"))
			{
				Changed("ChevronGlyph");
			}
		}
	}

	public bool HasChildren
	{
		get
		{
			return _hasChildren;
		}
		set
		{
			if (Set(ref _hasChildren, value, "HasChildren"))
			{
				Changed("ChevronVisibility");
			}
		}
	}

	public string ChevronGlyph
	{
		get
		{
			if (!_expanded)
			{
				return "\ue76c";
			}
			return "\ue70d";
		}
	}

	public Visibility ChevronVisibility
	{
		get
		{
			if (!_hasChildren)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public double TextOpacity
	{
		get
		{
			return _textOpacity;
		}
		set
		{
			Set(ref _textOpacity, value, "TextOpacity");
		}
	}

	public bool Hidden
	{
		get
		{
			return _hidden;
		}
		set
		{
			if (Set(ref _hidden, value, "Hidden"))
			{
				EyeChanged();
			}
		}
	}

	public bool HiddenAbove
	{
		get
		{
			return _hiddenAbove;
		}
		set
		{
			if (Set(ref _hiddenAbove, value, "HiddenAbove"))
			{
				EyeChanged();
			}
		}
	}

	public bool Locked
	{
		get
		{
			return _locked;
		}
		set
		{
			if (Set(ref _locked, value, "Locked"))
			{
				LockChanged();
			}
		}
	}

	public bool LockedAbove
	{
		get
		{
			return _lockedAbove;
		}
		set
		{
			if (Set(ref _lockedAbove, value, "LockedAbove"))
			{
				LockChanged();
			}
		}
	}

	public string EyeGlyph
	{
		get
		{
			if (!_hidden && !_hiddenAbove)
			{
				return "\ue890";
			}
			return "\ued1a";
		}
	}

	public double EyeOpacity
	{
		get
		{
			if (!_hidden)
			{
				if (!_hiddenAbove)
				{
					return 0.22;
				}
				return 0.5;
			}
			return 1.0;
		}
	}

	public string LockGlyph
	{
		get
		{
			if (!_locked && !_lockedAbove)
			{
				return "\ue785";
			}
			return "\ue72e";
		}
	}

	public double LockOpacity
	{
		get
		{
			if (!_locked)
			{
				if (!_lockedAbove)
				{
					return 0.22;
				}
				return 0.5;
			}
			return 1.0;
		}
	}

	public Brush EyeBrush
	{
		get
		{
			if (!_hidden)
			{
				return NeutralBrush;
			}
			return FlagBrush;
		}
	}

	public Brush LockBrush
	{
		get
		{
			if (!_locked)
			{
				return NeutralBrush;
			}
			return FlagBrush;
		}
	}

	public Visibility FlagsVisibility
	{
		get
		{
			if (!IsGroup)
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public string EyeTip
	{
		get
		{
			if (!_hidden)
			{
				if (!_hiddenAbove)
				{
					return Loc.T("Hide (H)");
				}
				return Loc.T("Hidden by a folder above");
			}
			return Loc.T("Hidden: click to show (Alt+H shows everything)");
		}
	}

	public string LockTip
	{
		get
		{
			if (!_locked)
			{
				if (!_lockedAbove)
				{
					return Loc.T("Lock: clicks go through it and edits skip it (L)");
				}
				return Loc.T("Locked by a folder above");
			}
			return Loc.T("Locked: click to unlock");
		}
	}

	public bool Selected
	{
		get
		{
			return _selected;
		}
		set
		{
			if (Set(ref _selected, value, "Selected"))
			{
				Changed("Background");
			}
		}
	}

	public bool Primary
	{
		get
		{
			return _primary;
		}
		set
		{
			if (Set(ref _primary, value, "Primary"))
			{
				Changed("Background");
			}
		}
	}

	public bool Active
	{
		get
		{
			return _active;
		}
		set
		{
			if (Set(ref _active, value, "Active"))
			{
				Changed("Background");
				Changed("ActiveVisibility");
			}
		}
	}

	public bool DropTarget
	{
		get
		{
			return _dropTarget;
		}
		set
		{
			if (Set(ref _dropTarget, value, "DropTarget"))
			{
				Changed("Background");
			}
		}
	}

	public Visibility ActiveVisibility
	{
		get
		{
			if (!_active)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public Brush Background
	{
		get
		{
			if (!_dropTarget)
			{
				if (!_primary)
				{
					if (!_selected)
					{
						if (!_active)
						{
							return Transparent;
						}
						return ActiveBrush;
					}
					return SelectedBrush;
				}
				return PrimaryBrush;
			}
			return DropBrush;
		}
	}

	public bool Editing
	{
		get
		{
			return _editing;
		}
		set
		{
			if (Set(ref _editing, value, "Editing"))
			{
				Changed("NameVisibility");
				Changed("EditVisibility");
			}
		}
	}

	public Visibility NameVisibility
	{
		get
		{
			if (!_editing)
			{
				return Visibility.Visible;
			}
			return Visibility.Collapsed;
		}
	}

	public Visibility EditVisibility
	{
		get
		{
			if (!_editing)
			{
				return Visibility.Collapsed;
			}
			return Visibility.Visible;
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	public OutlinerRow(string key)
	{
		Key = key;
	}

	private void EyeChanged()
	{
		Changed("EyeGlyph");
		Changed("EyeOpacity");
		Changed("EyeBrush");
		Changed("EyeTip");
	}

	private void LockChanged()
	{
		Changed("LockGlyph");
		Changed("LockOpacity");
		Changed("LockBrush");
		Changed("LockTip");
	}

	private void Changed(string name)
	{
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}

	private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
	{
		if (EqualityComparer<T>.Default.Equals(field, value))
		{
			return false;
		}
		field = value;
		Changed(name);
		return true;
	}
}
