using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace NCWE.Studio;

internal static class MenuItemExtensions
{
	public static MenuFlyoutItem With(this MenuFlyoutItem item, Action action)
	{
		item.Click += (object _, RoutedEventArgs _) =>
		{
			action();
		};
		return item;
	}
}
