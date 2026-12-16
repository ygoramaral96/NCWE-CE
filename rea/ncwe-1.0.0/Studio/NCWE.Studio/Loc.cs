using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace NCWE.Studio;

internal static class Loc
{
	public sealed record Language(string Code, string Name, string Culture);

	public static readonly IReadOnlyList<Language> Languages = new _003C_003Ez__ReadOnlyArray<Language>(new Language[6]
	{
		new Language("en", "English", "en-US"),
		new Language("fr", "Français", "fr-FR"),
		new Language("es", "Español", "es-ES"),
		new Language("ja", "日本語", "ja-JP"),
		new Language("pl", "Polski", "pl-PL"),
		new Language("pt", "Português (Brasil)", "pt-BR")
	});

	private static Dictionary<string, string> _catalog = new Dictionary<string, string>(StringComparer.Ordinal);

	private static Dictionary<string, string> _original = new Dictionary<string, string>(StringComparer.Ordinal);

	private static readonly ConditionalWeakTable<object, object> Done = new ConditionalWeakTable<object, object>();

	private static readonly Lazy<DataTemplate> StringTemplate = new Lazy<DataTemplate>(() =>
	{
		Application.Current.Resources["NcweLocText"] = new LocTextConverter();
		return (DataTemplate)XamlReader.Load("<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><TextBlock Text=\"{Binding Converter={StaticResource NcweLocText}}\" /></DataTemplate>");
	});

	public static string Code { get; private set; } = "en";

	public static CultureInfo Culture { get; private set; } = CultureInfo.CurrentCulture;

	public static string WindowsLanguage
	{
		get
		{
			try
			{
				return CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).TwoLetterISOLanguageName;
			}
			catch (CultureNotFoundException)
			{
				return "en";
			}
		}
	}

	[DllImport("kernel32.dll")]
	private static extern ushort GetUserDefaultUILanguage();

	public static string Resolve(string? preference)
	{
		string wanted = ((string.IsNullOrWhiteSpace(preference) || preference == "auto") ? WindowsLanguage : preference.Trim().ToLowerInvariant());
		if (!Languages.Any((Language l) => l.Code == wanted))
		{
			return "en";
		}
		return wanted;
	}

	public static void Initialize(string? preference)
	{
		Code = Resolve(preference);
		Culture = CultureInfo.CurrentCulture;
		if (Code != "en")
		{
			CultureInfo cultureInfo = (CultureInfo)CultureInfo.GetCultureInfo(Languages.First((Language l) => l.Code == Code).Culture).Clone();
			cultureInfo.NumberFormat = (NumberFormatInfo)CultureInfo.CurrentCulture.NumberFormat.Clone();
			Culture = CultureInfo.ReadOnly(cultureInfo);
		}
		_catalog = ((Code == "en") ? new Dictionary<string, string>(StringComparer.Ordinal) : Catalog(Code));
		_original = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var (value, key) in _catalog)
		{
			_original.TryAdd(key, value);
		}
	}

	public static Dictionary<string, string> Catalog(string code)
	{
		using Stream stream = typeof(Loc).Assembly.GetManifestResourceStream("NCWE.Studio.Localization." + code + ".json");
		if (stream == null)
		{
			return new Dictionary<string, string>(StringComparer.Ordinal);
		}
		return (JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>()).Where((KeyValuePair<string, string> e) => !string.IsNullOrEmpty(e.Value)).ToDictionary((KeyValuePair<string, string> e) => e.Key, (KeyValuePair<string, string> e) => e.Value, StringComparer.Ordinal);
	}

	public static string T(string english)
	{
		if (!_catalog.TryGetValue(english, out string value))
		{
			return english;
		}
		return value;
	}

	public static string F(string english, params object?[] args)
	{
		try
		{
			return string.Format(Culture, T(english), args);
		}
		catch (FormatException)
		{
			return string.Format(Culture, english, args);
		}
	}

	public static string Original(string shown)
	{
		if (!_original.TryGetValue(shown, out string value))
		{
			return shown;
		}
		return value;
	}

	public static void Translate(Window window)
	{
		if (Code == "en")
		{
			return;
		}
		if (!string.IsNullOrEmpty(window.Title))
		{
			window.Title = T(window.Title);
		}
		if (window.Content is FrameworkElement frameworkElement)
		{
			frameworkElement.Language = Languages.First((Language l) => l.Code == Code).Culture;
		}
		Walk(window.Content);
	}

	public static void Translate(object? root)
	{
		if (!(Code == "en"))
		{
			Walk(root);
		}
	}

	private static void Walk(object? node)
	{
		bool flag = ((node == null || node is string) ? true : false);
		if (flag || Done.TryGetValue(node, out object value))
		{
			return;
		}
		Done.Add(node, node);
		if (!(node is MenuBar menuBar))
		{
			if (!(node is MenuBarItem menuBarItem))
			{
				if (!(node is MenuFlyoutSubItem menuFlyoutSubItem))
				{
					if (!(node is MenuFlyoutItem menuFlyoutItem))
					{
						if (node is MenuFlyout menuFlyout)
						{
							{
								foreach (MenuFlyoutItemBase item in menuFlyout.Items)
								{
									Walk(item);
								}
								return;
							}
						}
						if (node is Flyout flyout)
						{
							Walk(flyout.Content);
							return;
						}
					}
					else
					{
						menuFlyoutItem.Text = T(menuFlyoutItem.Text);
					}
				}
				else
				{
					menuFlyoutSubItem.Text = T(menuFlyoutSubItem.Text);
					foreach (MenuFlyoutItemBase item2 in menuFlyoutSubItem.Items)
					{
						Walk(item2);
					}
				}
			}
			else
			{
				menuBarItem.Title = T(menuBarItem.Title);
				foreach (MenuFlyoutItemBase item3 in menuBarItem.Items)
				{
					Walk(item3);
				}
			}
		}
		else
		{
			foreach (MenuBarItem item4 in menuBar.Items)
			{
				Walk(item4);
			}
		}
		if (!(node is DependencyObject))
		{
			return;
		}
		if (node is FrameworkElement frameworkElement)
		{
			value = ToolTipService.GetToolTip(frameworkElement);
			if (!(value is string english))
			{
				if (value is ToolTip { Content: string content } toolTip)
				{
					toolTip.Content = T(content);
				}
			}
			else
			{
				ToolTipService.SetToolTip(frameworkElement, T(english));
			}
			string name = AutomationProperties.GetName(frameworkElement);
			if (name != null && name.Length > 0)
			{
				AutomationProperties.SetName(frameworkElement, T(name));
			}
			Walk(frameworkElement.ContextFlyout);
			Walk(FlyoutBase.GetAttachedFlyout(frameworkElement));
		}
		if (!(node is TextBlock textBlock))
		{
			if (!(node is TextBox textBox))
			{
				if (!(node is NumberBox numberBox))
				{
					if (!(node is AutoSuggestBox autoSuggestBox))
					{
						if (!(node is ToggleSwitch toggleSwitch))
						{
							if (!(node is Slider slider))
							{
								if (!(node is ComboBox comboBox))
								{
									if (!(node is SelectorBarItem selectorBarItem))
									{
										if (!(node is SelectorBar selectorBar))
										{
											if (!(node is PanelSection panelSection))
											{
												if (!(node is Expander expander))
												{
													if (!(node is ContentControl contentControl))
													{
														if (!(node is UserControl userControl))
														{
															if (!(node is Panel panel))
															{
																if (!(node is Border border))
																{
																	if (node is Viewbox viewbox)
																	{
																		Walk(viewbox.Child);
																	}
																}
																else
																{
																	Walk(border.Child);
																}
															}
															else
															{
																foreach (UIElement child in panel.Children)
																{
																	Walk(child);
																}
															}
														}
														else
														{
															Walk(userControl.Content);
														}
													}
													else
													{
														if (contentControl.Content is string english2)
														{
															contentControl.Content = T(english2);
														}
														else
														{
															Walk(contentControl.Content);
														}
														if (contentControl is Button { Flyout: { } flyout2 })
														{
															Walk(flyout2);
														}
													}
												}
												else
												{
													expander.Header = Header(expander.Header);
													Walk(expander.Content);
												}
											}
											else
											{
												panelSection.Header = T(panelSection.Header);
												Walk(panelSection.HeaderActions);
												foreach (UIElement child2 in panelSection.Children)
												{
													Walk(child2);
												}
											}
										}
										else
										{
											foreach (SelectorBarItem item5 in selectorBar.Items)
											{
												Walk(item5);
											}
										}
									}
									else
									{
										selectorBarItem.Text = T(selectorBarItem.Text);
									}
								}
								else
								{
									comboBox.Header = Header(comboBox.Header);
									comboBox.PlaceholderText = T(comboBox.PlaceholderText);
									if ((object)comboBox.ItemTemplate == null && comboBox.Items.Any((object i) => i is string))
									{
										comboBox.ItemTemplate = StringTemplate.Value;
									}
									foreach (object item6 in comboBox.Items)
									{
										Walk(item6);
									}
								}
							}
							else
							{
								slider.Header = Header(slider.Header);
							}
						}
						else
						{
							toggleSwitch.Header = Header(toggleSwitch.Header);
							if (toggleSwitch.OnContent is string english3)
							{
								toggleSwitch.OnContent = T(english3);
							}
							if (toggleSwitch.OffContent is string english4)
							{
								toggleSwitch.OffContent = T(english4);
							}
						}
					}
					else
					{
						autoSuggestBox.Header = Header(autoSuggestBox.Header);
						autoSuggestBox.PlaceholderText = T(autoSuggestBox.PlaceholderText);
					}
				}
				else
				{
					numberBox.Header = Header(numberBox.Header);
					numberBox.PlaceholderText = T(numberBox.PlaceholderText);
				}
			}
			else
			{
				textBox.Header = Header(textBox.Header);
				textBox.PlaceholderText = T(textBox.PlaceholderText);
			}
		}
		else if (!(textBlock.ReadLocalValue(TextBlock.TextProperty) is BindingExpression))
		{
			textBlock.Text = T(textBlock.Text);
		}
		if (!(node is ItemsControl itemsControl) || itemsControl is ComboBox)
		{
			return;
		}
		foreach (object item7 in itemsControl.Items)
		{
			Walk(item7);
		}
		if (!(itemsControl is ListViewBase listViewBase))
		{
			return;
		}
		listViewBase.ContainerContentChanging += (ListViewBase _, ContainerContentChangingEventArgs args) =>
		{
			if (!args.InRecycleQueue)
			{
				TranslateTips(args.ItemContainer.ContentTemplateRoot);
			}
		};
	}

	private static object? Header(object? header)
	{
		if (!(header is string english))
		{
			return header;
		}
		return T(english);
	}

	private static void TranslateTips(DependencyObject? root)
	{
		if ((object)root != null)
		{
			if (root is FrameworkElement frameworkElement && ToolTipService.GetToolTip(frameworkElement) is string english && !Done.TryGetValue(frameworkElement, out object _))
			{
				Done.Add(frameworkElement, frameworkElement);
				ToolTipService.SetToolTip(frameworkElement, T(english));
			}
			int childrenCount = VisualTreeHelper.GetChildrenCount(root);
			for (int i = 0; i < childrenCount; i++)
			{
				TranslateTips(VisualTreeHelper.GetChild(root, i));
			}
		}
	}
}
