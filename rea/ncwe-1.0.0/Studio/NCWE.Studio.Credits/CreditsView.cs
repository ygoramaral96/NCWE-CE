using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.ApplicationModel.DataTransfer;

namespace NCWE.Studio.Credits;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_Vfx_VfxWorkspaceWinRTTypeDetails))]
public sealed class CreditsView : UserControl, IComponentConnector
{
	private readonly IReadOnlyList<CreditsCatalog.Component> _components = CreditsCatalog.Components();

	private string _page = "about";

	private string _filter = "";

	private CreditsCatalog.Component? _selected;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer AboutPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer ThanksPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer LicensePage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid LibrariesPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel LibraryDetail;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox LibrarySearch;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView LibraryList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock LibrariesSummary;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock NcweLicenseText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button CopyLicenseButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid ThanksGrid;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock AboutBuild;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavAbout;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavThanks;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavLicense;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton NavLibraries;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock NavLibrariesCount;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock NavBuild;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	public string Page => _page;

	[GeneratedRegex("^\\s*(\\d+[.)]|[a-z][.)]|\\([a-z0-9]+\\)|[-*•])\\s")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex ListStart()
	{
		return _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__ListStart_1.Instance;
	}

	public CreditsView(string page)
	{
		InitializeComponent();
		Loc.Translate(this);
		Language = Loc.Languages.First((Loc.Language l) => l.Code == Loc.Code).Culture;
		NavBuild.Text = (AboutBuild.Text = Brand.BuildLabel);
		NcweLicenseText.Text = Reflow(CreditsCatalog.NcweLicense());
		NavLibrariesCount.Text = _components.Count.ToString(Loc.Culture);
		LibrariesSummary.Text = Loc.F("{0} components NCWE Studio is built with or runs on. Each keeps its own license: pick one to read it.", _components.Count);
		FillThanks();
		FillLibraries();
		ShowPage(page);
	}

	public void ShowPage(string page)
	{
		bool flag;
		switch (page)
		{
		case "about":
		case "thanks":
		case "license":
		case "libraries":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		_page = (flag ? page : "about");
		(string, FrameworkElement, ToggleButton)[] array = new (string, FrameworkElement, ToggleButton)[4]
		{
			("about", AboutPage, NavAbout),
			("thanks", ThanksPage, NavThanks),
			("license", LicensePage, NavLicense),
			("libraries", LibrariesPage, NavLibraries)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, FrameworkElement, ToggleButton) tuple = array[i];
			string item = tuple.Item1;
			FrameworkElement item2 = tuple.Item2;
			ToggleButton item3 = tuple.Item3;
			item2.Visibility = ((!(item == _page)) ? Visibility.Collapsed : Visibility.Visible);
			item3.IsChecked = item == _page;
		}
		if (_page == "libraries" && (object)_selected == null)
		{
			SelectFirst();
		}
	}

	private void OnNav(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: string tag })
		{
			ShowPage(tag);
		}
	}

	private void OnOpen77(object sender, RoutedEventArgs e)
	{
		Brand.OpenOpen77Site();
	}

	private void OnGnu(object sender, RoutedEventArgs e)
	{
		Brand.OpenUrl("https://www.gnu.org/licenses/gpl-3.0.html");
	}

	private void OnCopyNcweLicense(object sender, RoutedEventArgs e)
	{
		Copy(CreditsCatalog.NcweLicense(), (Button)sender);
	}

	private void FillThanks()
	{
		List<Border> list = (from p in CreditsCatalog.Thanks()
			select Card(p.Glyph, p.Name, p.By, p.What, p.Url)).ToList();
		list.Add(Card("\ue716", Loc.T("The Cyberpunk 2077 modding community"), Loc.T("modders, researchers, wiki writers"), Loc.T("Years of shared research on the game's formats, sectors and streaming: wikis, answers on Discord, open tools. Tools like this one stand on it."), "https://wiki.redmodding.org"));
		list.Add(Card("\ue7fc", "CD PROJEKT RED", Loc.T("the creators of Cyberpunk 2077"), Loc.T("For Cyberpunk 2077 and Night City. NCWE is an independent community project, unaffiliated with CD PROJEKT RED."), "https://www.cdprojektred.com"));
		for (int num = 0; num < list.Count; num++)
		{
			ThanksGrid.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			Grid.SetRow(list[num], num / 2);
			Grid.SetColumn(list[num], num % 2);
			ThanksGrid.Children.Add(list[num]);
		}
	}

	private Border Card(string glyph, string title, string by, string what, string url)
	{
		Grid grid = new Grid
		{
			RowSpacing = 10.0
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Grid grid2 = new Grid
		{
			ColumnSpacing = 12.0
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.Children.Add(new Border
		{
			Width = 38.0,
			Height = 38.0,
			CornerRadius = new CornerRadius(19.0),
			Background = Brush("AccentSoftBrush"),
			Child = new FontIcon
			{
				Glyph = glyph,
				FontSize = 16.0,
				Foreground = Brush("AccentBrush")
			}
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Spacing = 1.0
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = 15.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = by,
			FontSize = 11.5,
			Foreground = Brush("TextTertiaryBrush"),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		Grid.SetColumn(stackPanel, 1);
		grid2.Children.Add(stackPanel);
		grid.Children.Add(grid2);
		TextBlock textBlock = new TextBlock
		{
			Text = what,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			LineHeight = 19.0,
			Foreground = Brush("TextSecondaryBrush")
		};
		Grid.SetRow(textBlock, 1);
		grid.Children.Add(textBlock);
		HyperlinkButton hyperlinkButton = LinkButton(new Uri(url).Host + new Uri(url).AbsolutePath.TrimEnd('/'), url);
		Grid.SetRow(hyperlinkButton, 2);
		grid.Children.Add(hyperlinkButton);
		return new Border
		{
			Style = (Style)Resources["PanelStyle"],
			Child = grid
		};
	}

	private void OnLibrarySearch(object sender, TextChangedEventArgs e)
	{
		_filter = LibrarySearch.Text.Trim();
		FillLibraries();
	}

	private void FillLibraries()
	{
		LibraryList.Items.Clear();
		(CreditsCatalog.Section, string)[] array = new (CreditsCatalog.Section, string)[3]
		{
			(CreditsCatalog.Section.Main, Loc.T("Main components")),
			(CreditsCatalog.Section.Other, Loc.T("Dependencies")),
			(CreditsCatalog.Section.System, Loc.T("Supplied by Windows or the game"))
		};
		for (int i = 0; i < array.Length; i++)
		{
			(CreditsCatalog.Section, string) tuple = array[i];
			CreditsCatalog.Section section = tuple.Item1;
			string item = tuple.Item2;
			List<CreditsCatalog.Component> list = _components.Where((CreditsCatalog.Component c) => c.Section == section && Matches(c)).OrderBy((CreditsCatalog.Component c) => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			LibraryList.Items.Add(new ListViewItem
			{
				Content = new TextBlock
				{
					Text = item.ToUpper(Loc.Culture),
					FontSize = 10.5,
					FontWeight = FontWeights.SemiBold,
					CharacterSpacing = 80,
					Foreground = Brush("TextTertiaryBrush")
				},
				IsHitTestVisible = false,
				IsTabStop = false,
				MinHeight = 0.0,
				Padding = new Thickness(14.0, (LibraryList.Items.Count == 0) ? 6 : 14, 12.0, 4.0)
			});
			foreach (CreditsCatalog.Component item2 in list)
			{
				LibraryList.Items.Add(Item(item2));
			}
		}
		if (LibraryList.Items.Count == 0)
		{
			LibraryList.Items.Add(new ListViewItem
			{
				Content = new TextBlock
				{
					Text = Loc.T("Nothing matches this filter."),
					Style = (Style)Application.Current.Resources["CaptionStyle"]
				},
				IsHitTestVisible = false,
				IsTabStop = false
			});
		}
		ListViewItem listViewItem = LibraryList.Items.OfType<ListViewItem>().FirstOrDefault((ListViewItem listViewItem2) => listViewItem2.Tag is CreditsCatalog.Component component && component == _selected);
		if ((object)listViewItem != null)
		{
			LibraryList.SelectedItem = listViewItem;
		}
	}

	private bool Matches(CreditsCatalog.Component c)
	{
		if (_filter.Length != 0 && !c.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase) && !c.License.Contains(_filter, StringComparison.OrdinalIgnoreCase) && !c.Purpose.Contains(_filter, StringComparison.OrdinalIgnoreCase))
		{
			return c.Detail.Contains(_filter, StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private ListViewItem Item(CreditsCatalog.Component c)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 1.0,
			Margin = new Thickness(0.0, 5.0, 0.0, 5.0)
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = c.Name,
			FontSize = 13.0,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = ((c.Version.Length > 0) ? (c.Version + " · " + c.License) : c.License),
			FontSize = 11.5,
			Foreground = Brush("TextTertiaryBrush"),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		return new ListViewItem
		{
			Content = stackPanel,
			Tag = c,
			Padding = new Thickness(14.0, 0.0, 12.0, 0.0)
		};
	}

	private void SelectFirst()
	{
		ListViewItem listViewItem = LibraryList.Items.OfType<ListViewItem>().FirstOrDefault((ListViewItem i) => i.Tag is CreditsCatalog.Component);
		if ((object)listViewItem != null)
		{
			LibraryList.SelectedItem = listViewItem;
		}
	}

	private void OnLibrarySelected(object sender, SelectionChangedEventArgs e)
	{
		if (LibraryList.SelectedItem is ListViewItem { Tag: CreditsCatalog.Component tag })
		{
			ShowComponent(tag);
		}
	}

	private void ShowComponent(CreditsCatalog.Component c)
	{
		_selected = c;
		LibraryDetail.Children.Clear();
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 4.0
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = c.Name,
			FontSize = 20.0,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			IsTextSelectionEnabled = true
		});
		List<string> list = new List<string>();
		if (c.Version.Length > 0)
		{
			list.Add(Loc.F("Version {0}", c.Version));
		}
		if (c.Detail.Length > 0)
		{
			list.Add(c.Detail);
		}
		if (list.Count > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = string.Join(" · ", list),
				FontSize = 12.0,
				Foreground = Brush("TextTertiaryBrush"),
				TextWrapping = TextWrapping.Wrap
			});
		}
		LibraryDetail.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0
		};
		stackPanel2.Children.Add(Chip(c.License));
		LibraryDetail.Children.Add(stackPanel2);
		if (c.Purpose.Length > 0)
		{
			LibraryDetail.Children.Add(new TextBlock
			{
				Text = c.Purpose,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0
			});
		}
		if (c.Copyright.Length > 0)
		{
			LibraryDetail.Children.Add(new TextBlock
			{
				Text = c.Copyright,
				Style = (Style)Application.Current.Resources["CaptionStyle"],
				IsTextSelectionEnabled = true
			});
		}
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 12.0
		};
		stackPanel3.Children.Add(LinkButton(Loc.T("Project page"), c.Url));
		Button copy = new Button
		{
			Padding = new Thickness(10.0, 4.0, 10.0, 4.0),
			Content = IconText("\ue8c8", Loc.T("Copy the text"))
		};
		copy.Click += (object _, RoutedEventArgs _) =>
		{
			Copy(c.Text(), copy);
		};
		stackPanel3.Children.Add(copy);
		LibraryDetail.Children.Add(stackPanel3);
		if (c.Note.Length > 0)
		{
			LibraryDetail.Children.Add(new TextBlock
			{
				Text = c.Note,
				Style = (Style)Application.Current.Resources["CaptionStyle"],
				Foreground = Brush("TextTertiaryBrush")
			});
		}
		LibraryDetail.Children.Add(new Border
		{
			Style = (Style)Resources["PanelStyle"],
			Child = ((c.Section == CreditsCatalog.Section.System) ? new TextBlock
			{
				Text = c.Text(),
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0,
				LineHeight = 20.0,
				Foreground = Brush("TextSecondaryBrush"),
				IsTextSelectionEnabled = true
			} : new TextBlock
			{
				Text = Reflow(c.Text()),
				Style = (Style)Resources["LicenseTextStyle"]
			})
		});
	}

	private Border Chip(string text)
	{
		return new Border
		{
			Background = Brush("AccentSoftBrush"),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
			Child = new TextBlock
			{
				Text = text,
				FontSize = 12.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = Brush("TextPrimaryBrush")
			}
		};
	}

	private static HyperlinkButton LinkButton(string text, string url)
	{
		HyperlinkButton hyperlinkButton = new HyperlinkButton
		{
			Padding = new Thickness(0.0),
			Content = IconText("\ue8a7", text, iconAfter: true),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		ToolTipService.SetToolTip(hyperlinkButton, url);
		hyperlinkButton.Click += (object _, RoutedEventArgs _) =>
		{
			Brand.OpenUrl(url);
		};
		return hyperlinkButton;
	}

	private static StackPanel IconText(string glyph, string text, bool iconAfter = false)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0
		};
		FontIcon item = new FontIcon
		{
			Glyph = glyph,
			FontSize = (iconAfter ? 11 : 12)
		};
		if (!iconAfter)
		{
			stackPanel.Children.Add(item);
		}
		stackPanel.Children.Add(new TextBlock
		{
			Text = text,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		if (iconAfter)
		{
			stackPanel.Children.Add(item);
		}
		return stackPanel;
	}

	private static void Copy(string text, Button button)
	{
		DataPackage dataPackage = new DataPackage();
		dataPackage.SetText(text);
		Clipboard.SetContent(dataPackage);
		ToolTipService.SetToolTip(button, Loc.T("Copied."));
	}

	private static string Reflow(string text)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text2 = "";
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text3 = array[i].TrimEnd();
			bool flag = text2.Trim().Length >= 50 && text3.Trim().Length > 0 && !IsRule(text2) && !IsRule(text3) && !ListStart().IsMatch(text3);
			if (stringBuilder.Length > 0)
			{
				stringBuilder.Append(flag ? ' ' : '\n');
			}
			stringBuilder.Append(flag ? text3.TrimStart() : text3);
			text2 = text3;
		}
		return stringBuilder.ToString();
	}

	private static bool IsRule(string line)
	{
		string trimmed = line.Trim();
		if (trimmed.Length >= 3 && "=-_*#~".Contains(trimmed[0]))
		{
			return trimmed.All((char ch) => ch == trimmed[0]);
		}
		return false;
	}

	private static Brush Brush(string key)
	{
		return (Brush)Application.Current.Resources[key];
	}

	public void Filter(string text)
	{
		LibrarySearch.Text = text;
	}

	public bool Select(string name)
	{
		ListViewItem listViewItem = LibraryList.Items.OfType<ListViewItem>().FirstOrDefault((ListViewItem i) => i.Tag is CreditsCatalog.Component component && component.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		if ((object)listViewItem == null)
		{
			return false;
		}
		ShowPage("libraries");
		LibraryList.SelectedItem = listViewItem;
		LibraryList.ScrollIntoView(listViewItem);
		return true;
	}

	public object State()
	{
		return new
		{
			ok = true,
			page = _page,
			components = _components.Count,
			groups = (from c in _components
				group c by c.Section).ToDictionary((IGrouping<CreditsCatalog.Section, CreditsCatalog.Component> g) => g.Key.ToString(), (IGrouping<CreditsCatalog.Section, CreditsCatalog.Component> g) => g.Count()),
			shown = LibraryList.Items.OfType<ListViewItem>().Count((ListViewItem i) => i.Tag is CreditsCatalog.Component),
			filter = _filter,
			selected = _selected?.Name,
			license = _selected?.License,
			licenseChars = (_selected?.Text().Length ?? 0),
			ncweLicenseChars = NcweLicenseText.Text.Length,
			thanks = ThanksGrid.Children.Count,
			unlicensed = (from c in _components
				where c.Text().Length < 40
				select c.Name).ToArray()
		};
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///Credits/CreditsView.xaml");
			Application.LoadComponent(this, resourceLocator, ComponentResourceLocation.Application);
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void Connect(int connectionId, object target)
	{
		switch (connectionId)
		{
		case 2:
			AboutPage = target.As<ScrollViewer>();
			break;
		case 3:
			ThanksPage = target.As<ScrollViewer>();
			break;
		case 4:
			LicensePage = target.As<ScrollViewer>();
			break;
		case 5:
			LibrariesPage = target.As<Grid>();
			break;
		case 6:
			LibraryDetail = target.As<StackPanel>();
			break;
		case 7:
			LibrarySearch = target.As<TextBox>();
			LibrarySearch.TextChanged += OnLibrarySearch;
			break;
		case 8:
			LibraryList = target.As<ListView>();
			LibraryList.SelectionChanged += OnLibrarySelected;
			break;
		case 9:
			LibrariesSummary = target.As<TextBlock>();
			break;
		case 10:
			NcweLicenseText = target.As<TextBlock>();
			break;
		case 11:
			target.As<HyperlinkButton>().Click += OnGnu;
			break;
		case 12:
			CopyLicenseButton = target.As<Button>();
			CopyLicenseButton.Click += OnCopyNcweLicense;
			break;
		case 13:
			ThanksGrid = target.As<Grid>();
			break;
		case 14:
			target.As<HyperlinkButton>().Click += OnNav;
			break;
		case 15:
			target.As<HyperlinkButton>().Click += OnNav;
			break;
		case 16:
			target.As<HyperlinkButton>().Click += OnNav;
			break;
		case 17:
			target.As<Button>().Click += OnNav;
			break;
		case 18:
			target.As<Button>().Click += OnNav;
			break;
		case 19:
			target.As<HyperlinkButton>().Click += OnOpen77;
			break;
		case 20:
			AboutBuild = target.As<TextBlock>();
			break;
		case 21:
			target.As<HyperlinkButton>().Click += OnOpen77;
			break;
		case 22:
			NavAbout = target.As<ToggleButton>();
			NavAbout.Click += OnNav;
			break;
		case 23:
			NavThanks = target.As<ToggleButton>();
			NavThanks.Click += OnNav;
			break;
		case 24:
			NavLicense = target.As<ToggleButton>();
			NavLicense.Click += OnNav;
			break;
		case 25:
			NavLibraries = target.As<ToggleButton>();
			NavLibraries.Click += OnNav;
			break;
		case 26:
			NavLibrariesCount = target.As<TextBlock>();
			break;
		case 27:
			NavBuild = target.As<TextBlock>();
			break;
		}
		_contentLoaded = true;
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public IComponentConnector GetBindingConnector(int connectionId, object target)
	{
		return null;
	}
}
