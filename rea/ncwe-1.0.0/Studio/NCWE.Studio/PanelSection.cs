using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_PanelSectionWinRTTypeDetails))]
public sealed class PanelSection : StackPanel
{
	private readonly Grid _header = new Grid
	{
		Height = 32.0,
		Padding = new Thickness(10.0, 0.0, 8.0, 0.0),
		Background = new SolidColorBrush(Colors.Transparent),
		ColumnSpacing = 8.0
	};

	private readonly FontIcon _chevron = new FontIcon
	{
		Glyph = "\ue70d",
		FontSize = 9.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _title = new TextBlock
	{
		FontSize = 12.0,
		FontWeight = FontWeights.SemiBold,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly ContentPresenter _actions = new ContentPresenter
	{
		VerticalAlignment = VerticalAlignment.Center
	};

	private bool _expanded = true;

	private bool _restored;

	internal static ICollection<string>? Collapsed { get; set; }

	internal static Action? CollapsedChanged { get; set; }

	public string Header
	{
		get
		{
			return _title.Text;
		}
		set
		{
			_title.Text = value;
		}
	}

	public object? HeaderActions
	{
		get
		{
			return _actions.Content;
		}
		set
		{
			_actions.Content = value;
		}
	}

	public string? Key { get; set; }

	public bool IsExpanded
	{
		get
		{
			return _expanded;
		}
		set
		{
			if (_expanded != value)
			{
				_expanded = value;
				UpdateState();
			}
		}
	}

	private string StateKey => Key ?? Header;

	public PanelSection()
	{
		_header.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(12.0)
		});
		_header.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		_header.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_chevron.Foreground = (Brush)Application.Current.Resources["TextTertiaryBrush"];
		_title.Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"];
		Grid.SetColumn(_title, 1);
		Grid.SetColumn(_actions, 2);
		_header.Children.Add(_chevron);
		_header.Children.Add(_title);
		_header.Children.Add(_actions);
		_header.Tapped += OnHeaderTapped;
		Children.Add(_header);
		BorderBrush = (Brush)Application.Current.Resources["HairlineBrush"];
		BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			foreach (FrameworkElement item in Children.OfType<FrameworkElement>())
			{
				if (item != _header && item.Margin == default(Thickness))
				{
					item.Margin = new Thickness(12.0, 0.0, 12.0, 14.0);
				}
			}
			if (!_restored && Collapsed != null && Collapsed.Contains(StateKey))
			{
				IsExpanded = false;
			}
			_restored = true;
			UpdateState();
		};
	}

	private void OnHeaderTapped(object sender, TappedRoutedEventArgs e)
	{
		if (e.OriginalSource is DependencyObject source && IsInsideActions(source))
		{
			return;
		}
		IsExpanded = !IsExpanded;
		ICollection<string> collapsed = Collapsed;
		if (collapsed != null)
		{
			if (IsExpanded)
			{
				collapsed.Remove(StateKey);
			}
			else if (!collapsed.Contains(StateKey))
			{
				collapsed.Add(StateKey);
			}
			CollapsedChanged?.Invoke();
		}
		e.Handled = true;
	}

	private bool IsInsideActions(DependencyObject source)
	{
		DependencyObject dependencyObject = source;
		while ((object)dependencyObject != null && dependencyObject != _header)
		{
			if ((dependencyObject is ButtonBase || dependencyObject is ToggleSwitch || dependencyObject is TextBox || dependencyObject is ComboBox) ? true : false)
			{
				return true;
			}
			dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
		}
		return false;
	}

	private void UpdateState()
	{
		foreach (UIElement item in Children.OfType<UIElement>())
		{
			if (item != _header)
			{
				item.Visibility = ((!_expanded) ? Visibility.Collapsed : Visibility.Visible);
			}
		}
		_chevron.Glyph = (_expanded ? "\ue70d" : "\ue76c");
	}
}
