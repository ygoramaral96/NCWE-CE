using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using NCWE.Formats;
using NCWE.Studio.Viewport;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_Vfx_VfxWorkspaceWinRTTypeDetails))]
public sealed class AssetGrid : UserControl, IComponentConnector
{
	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private interface IAssetGrid_Bindings
	{
		void Initialize();

		void Update();

		void StopTracking();

		void DisconnectUnloadedObject(int connectionId);
	}

	private interface IAssetGrid_BindingsScopeConnector
	{
		WeakReference Parent { get; set; }

		bool ContainsElement(int connectionId);

		void RegisterForElementConnection(int connectionId, IComponentConnector connector);
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	private static class XamlBindingSetters
	{
		public static void Set_Microsoft_UI_Xaml_Controls_ToolTipService_ToolTip(DependencyObject obj, object value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = XamlBindingHelper.ConvertValue(typeof(object), targetNullValue);
			}
			ToolTipService.SetToolTip(obj, value);
		}

		public static void Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(TextBlock obj, string value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = targetNullValue;
			}
			obj.Text = value ?? string.Empty;
		}

		public static void Set_Microsoft_UI_Xaml_Controls_FontIcon_Glyph(FontIcon obj, string value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = targetNullValue;
			}
			obj.Glyph = value ?? string.Empty;
		}

		public static void Set_Microsoft_UI_Xaml_UIElement_Visibility(UIElement obj, Visibility value)
		{
			obj.Visibility = value;
		}

		public static void Set_Microsoft_UI_Xaml_Controls_Image_Source(Image obj, ImageSource value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = (ImageSource)XamlBindingHelper.ConvertValue(typeof(ImageSource), targetNullValue);
			}
			obj.Source = value;
		}

		public static void Set_Microsoft_UI_Xaml_Controls_Border_Background(Border obj, Brush value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = (Brush)XamlBindingHelper.ConvertValue(typeof(Brush), targetNullValue);
			}
			obj.Background = value;
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	[WinRTRuntimeClassName("Microsoft.UI.Xaml.IDataTemplateExtension")]
	[WinRTExposedType(typeof(NCWE_Studio_MainWindow_MainWindow_obj282_BindingsWinRTTypeDetails))]
	private class AssetGrid_obj9_Bindings : IDataTemplateExtension, IDataTemplateComponent, IComponentConnector, IAssetGrid_Bindings
	{
		[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
		[DebuggerNonUserCode]
		private class AssetGrid_obj9_BindingsTracking
		{
			private WeakReference<AssetGrid_obj9_Bindings> weakRefToBindingObj;

			public AssetGrid_obj9_BindingsTracking(AssetGrid_obj9_Bindings obj)
			{
				weakRefToBindingObj = new WeakReference<AssetGrid_obj9_Bindings>(obj);
			}

			public AssetGrid_obj9_Bindings TryGetBindingObject()
			{
				AssetGrid_obj9_Bindings target = null;
				if (weakRefToBindingObj != null)
				{
					weakRefToBindingObj.TryGetTarget(out target);
					if (target == null)
					{
						weakRefToBindingObj = null;
						ReleaseAllListeners();
					}
				}
				return target;
			}

			public void ReleaseAllListeners()
			{
				UpdateChildListeners_(null);
			}

			public void PropertyChanged_(object sender, PropertyChangedEventArgs e)
			{
				AssetGrid_obj9_Bindings assetGrid_obj9_Bindings = TryGetBindingObject();
				if (assetGrid_obj9_Bindings == null)
				{
					return;
				}
				string propertyName = e.PropertyName;
				LibraryItem libraryItem = sender as LibraryItem;
				if (string.IsNullOrEmpty(propertyName))
				{
					if (libraryItem != null)
					{
						assetGrid_obj9_Bindings.Update_PlaceholderGlyph(libraryItem.PlaceholderGlyph, 1073741824);
						assetGrid_obj9_Bindings.Update_PlaceholderVisibility(libraryItem.PlaceholderVisibility, 1073741824);
						assetGrid_obj9_Bindings.Update_Thumbnail(libraryItem.Thumbnail, 1073741824);
					}
					return;
				}
				switch (propertyName)
				{
				case "PlaceholderGlyph":
					if (libraryItem != null)
					{
						assetGrid_obj9_Bindings.Update_PlaceholderGlyph(libraryItem.PlaceholderGlyph, 1073741824);
					}
					break;
				case "PlaceholderVisibility":
					if (libraryItem != null)
					{
						assetGrid_obj9_Bindings.Update_PlaceholderVisibility(libraryItem.PlaceholderVisibility, 1073741824);
					}
					break;
				case "Thumbnail":
					if (libraryItem != null)
					{
						assetGrid_obj9_Bindings.Update_Thumbnail(libraryItem.Thumbnail, 1073741824);
					}
					break;
				}
			}

			public void UpdateChildListeners_(LibraryItem obj)
			{
				AssetGrid_obj9_Bindings assetGrid_obj9_Bindings = TryGetBindingObject();
				if (assetGrid_obj9_Bindings != null)
				{
					if (assetGrid_obj9_Bindings.dataRoot != null)
					{
						((INotifyPropertyChanged)assetGrid_obj9_Bindings.dataRoot).PropertyChanged -= PropertyChanged_;
					}
					if (obj != null)
					{
						assetGrid_obj9_Bindings.dataRoot = obj;
						((INotifyPropertyChanged)obj).PropertyChanged += PropertyChanged_;
					}
				}
			}
		}

		private LibraryItem dataRoot;

		private bool initialized;

		private const int NOT_PHASED = int.MinValue;

		private const int DATA_CHANGED = 1073741824;

		private bool removedDataContextHandler;

		private WeakReference obj9;

		private TextBlock obj10;

		private FontIcon obj11;

		private Image obj12;

		private Border obj13;

		private TextBlock obj14;

		private AssetGrid_obj9_BindingsTracking bindingsTracking;

		public AssetGrid_obj9_Bindings()
		{
			bindingsTracking = new AssetGrid_obj9_BindingsTracking(this);
		}

		public void Connect(int connectionId, object target)
		{
			switch (connectionId)
			{
			case 9:
				obj9 = new WeakReference(target.As<Grid>());
				break;
			case 10:
				obj10 = target.As<TextBlock>();
				break;
			case 11:
				obj11 = target.As<FontIcon>();
				break;
			case 12:
				obj12 = target.As<Image>();
				break;
			case 13:
				obj13 = target.As<Border>();
				break;
			case 14:
				obj14 = target.As<TextBlock>();
				break;
			}
		}

		[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
		[DebuggerNonUserCode]
		public IComponentConnector GetBindingConnector(int connectionId, object target)
		{
			return null;
		}

		public void DataContextChangedHandler(FrameworkElement sender, DataContextChangedEventArgs args)
		{
			if (SetDataRoot(args.NewValue))
			{
				Update();
			}
		}

		public bool ProcessBinding(uint phase)
		{
			throw new NotImplementedException();
		}

		public int ProcessBindings(ContainerContentChangingEventArgs args)
		{
			int nextPhase = -1;
			ProcessBindings(args.Item, args.ItemIndex, (int)args.Phase, out nextPhase);
			return nextPhase;
		}

		public void ResetTemplate()
		{
			Recycle();
		}

		public void ProcessBindings(object item, int itemIndex, int phase, out int nextPhase)
		{
			nextPhase = -1;
			if (phase == 0)
			{
				nextPhase = -1;
				SetDataRoot(item);
				if (!removedDataContextHandler)
				{
					removedDataContextHandler = true;
					Grid grid = obj9.Target as Grid;
					if (grid != null)
					{
						grid.DataContextChanged -= DataContextChangedHandler;
					}
				}
				initialized = true;
			}
			Update_(item.As<LibraryItem>(), 1 << phase);
		}

		public void Recycle()
		{
			bindingsTracking.ReleaseAllListeners();
		}

		public void Initialize()
		{
			if (!initialized)
			{
				Update();
			}
		}

		public void Update()
		{
			Update_(dataRoot, int.MinValue);
			initialized = true;
		}

		public void StopTracking()
		{
			bindingsTracking.ReleaseAllListeners();
			initialized = false;
		}

		public void DisconnectUnloadedObject(int connectionId)
		{
			throw new ArgumentException("No unloadable elements to disconnect.");
		}

		public bool SetDataRoot(object newDataRoot)
		{
			bindingsTracking.ReleaseAllListeners();
			if (newDataRoot != null)
			{
				dataRoot = newDataRoot.As<LibraryItem>();
				return true;
			}
			return false;
		}

		private void Update_(LibraryItem obj, int phase)
		{
			bindingsTracking.UpdateChildListeners_(obj);
			if (obj != null)
			{
				if ((phase & -2147483647) != 0)
				{
					Update_Resource(obj.Resource, phase);
					Update_Name(obj.Name, phase);
				}
				if ((phase & -1073741823) != 0)
				{
					Update_PlaceholderGlyph(obj.PlaceholderGlyph, phase);
					Update_PlaceholderVisibility(obj.PlaceholderVisibility, phase);
					Update_Thumbnail(obj.Thumbnail, phase);
				}
				if ((phase & -2147483647) != 0)
				{
					Update_KindBrush(obj.KindBrush, phase);
					Update_BadgeVisibility(obj.BadgeVisibility, phase);
					Update_KindLabel(obj.KindLabel, phase);
				}
			}
		}

		private void Update_Resource(ArchiveResource obj, int phase)
		{
			if (obj != null && (phase & -2147483647) != 0)
			{
				Update_Resource_Path(obj.Path, phase);
			}
		}

		private void Update_Resource_Path(string obj, int phase)
		{
			if ((phase & -2147483647) != 0 && obj9.Target as Grid != null)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_ToolTipService_ToolTip(obj9.Target as Grid, obj, null);
			}
		}

		private void Update_Name(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj10, obj, null);
			}
		}

		private void Update_PlaceholderGlyph(string obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_FontIcon_Glyph(obj11, obj, null);
			}
		}

		private void Update_PlaceholderVisibility(Visibility obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_UIElement_Visibility(obj11, obj);
			}
		}

		private void Update_Thumbnail(ImageSource obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_Image_Source(obj12, obj, null);
			}
		}

		private void Update_KindBrush(Brush obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_Border_Background(obj13, obj, null);
			}
		}

		private void Update_BadgeVisibility(Visibility obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_UIElement_Visibility(obj13, obj);
			}
		}

		private void Update_KindLabel(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj14, obj, null);
			}
		}
	}

	private GameArchiveIndex? _index;

	private ThumbnailService? _thumbnails;

	private AssetPreview? _hover;

	private LibraryItem? _hoverItem;

	private CancellationTokenSource? _hoverDelay;

	private bool _syncing;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private GridView Cards;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Canvas HoverLayer;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel EmptyState;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon EmptyGlyph;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EmptyText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SwapChainPanel HoverPanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private IAssetGrid_Bindings Bindings;

	public bool CanDragToWorld { get; set; } = true;

	public double CardWidth { get; set; } = 118.0;

	public IReadOnlyList<LibraryItem> Items { get; private set; } = Array.Empty<LibraryItem>();

	public LibraryItem? SelectedItem => Cards.SelectedItem as LibraryItem;

	public event Action<LibraryItem?>? ItemSelected;

	public event Action<LibraryItem>? ItemInvoked;

	public event Action<LibraryItem, FrameworkElement, Point>? ItemContext;

	public AssetGrid()
	{
		InitializeComponent();
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			FitColumns();
		};
		Cards.Loaded += (object _, RoutedEventArgs _) =>
		{
			FitColumns();
			ScrollViewer scrollViewer = Descendant<ScrollViewer>(Cards);
			if ((object)scrollViewer != null)
			{
				scrollViewer.ViewChanging += (object? obj, ScrollViewerViewChangingEventArgs e) =>
				{
					HideHover();
				};
			}
		};
		Cards.PointerExited += (object _, PointerRoutedEventArgs _) =>
		{
			HideHover();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			HideHover();
		};
	}

	internal void Attach(GameArchiveIndex index, ThumbnailService thumbnails)
	{
		_index = index;
		_thumbnails = thumbnails;
	}

	public void Show(IReadOnlyList<LibraryItem> items, string emptyText = "Nothing found.", LibraryItem? select = null)
	{
		emptyText = Loc.T(emptyText);
		HideHover();
		Items = items;
		_syncing = true;
		Cards.ItemsSource = items;
		if (select != null && items.Contains(select))
		{
			Cards.SelectedItem = select;
			Cards.ScrollIntoView(select);
		}
		_syncing = false;
		EmptyState.Visibility = ((items.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		EmptyText.Text = emptyText;
	}

	public void Select(LibraryItem? item)
	{
		_syncing = true;
		Cards.SelectedItem = item;
		if (item != null)
		{
			Cards.ScrollIntoView(item);
		}
		_syncing = false;
	}

	public void SelectIndex(int index)
	{
		if (index >= 0 && index < Items.Count)
		{
			Cards.SelectedIndex = index;
			Cards.ScrollIntoView(Items[index]);
		}
	}

	private void FitColumns()
	{
		if (Cards.ItemsPanelRoot is ItemsWrapGrid itemsWrapGrid && !(ActualWidth < 40.0))
		{
			double num = ActualWidth - 14.0;
			int num2 = Math.Max(2, (int)(num / CardWidth));
			double num3 = (itemsWrapGrid.ItemWidth = Math.Floor(num / (double)num2));
			itemsWrapGrid.ItemHeight = Math.Round((num3 - 6.0) * 0.75) + 26.0 + 6.0;
		}
	}

	private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_syncing)
		{
			ItemSelected?.Invoke(Cards.SelectedItem as LibraryItem);
		}
	}

	private void OnDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
	{
		if (Cards.SelectedItem is LibraryItem obj)
		{
			ItemInvoked?.Invoke(obj);
		}
	}

	private void OnRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		if (ItemContext != null && (e.OriginalSource as FrameworkElement)?.DataContext is LibraryItem libraryItem && e.OriginalSource is FrameworkElement frameworkElement)
		{
			Cards.SelectedItem = libraryItem;
			ItemContext(libraryItem, frameworkElement, e.GetPosition(frameworkElement));
			e.Handled = true;
		}
	}

	private void OnCardsKey(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter && Cards.SelectedItem is LibraryItem obj)
		{
			ItemInvoked?.Invoke(obj);
			e.Handled = true;
		}
	}

	private void OnDragStarting(object sender, DragItemsStartingEventArgs e)
	{
		List<LibraryItem> list = e.Items.OfType<LibraryItem>().ToList();
		if (!CanDragToWorld || list.Count == 0)
		{
			e.Cancel = true;
			return;
		}
		App.Breadcrumb($"drag {list.Count} asset(s) from the Add panel");
		LibraryWindow.BeginDrag(list);
		e.Data.SetText("ncwe-library\n" + string.Join("\n", list.Select((LibraryItem i) => i.Key)));
		e.Data.RequestedOperation = DataPackageOperation.Copy;
	}

	private void OnContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
	{
		if (args.Item is LibraryItem item && _thumbnails != null)
		{
			if (_hoverItem != null && args.InRecycleQueue && args.Item == _hoverItem)
			{
				HideHover();
			}
			if (args.InRecycleQueue)
			{
				_thumbnails.Forget(item);
			}
			else
			{
				_thumbnails.Request(item);
			}
		}
	}

	private void OnCardEntered(object sender, PointerRoutedEventArgs e)
	{
		if (sender is Grid { DataContext: LibraryItem dataContext } grid && grid.Children.Count > 0 && grid.Children[0] is Grid host)
		{
			HoverAsync(dataContext, host, 350);
		}
	}

	private void OnCardExited(object sender, PointerRoutedEventArgs e)
	{
		HideHover();
	}

	private async Task HoverAsync(LibraryItem item, Grid host, int delayMs)
	{
		HideHover();
		if (item.NoPreview || _index == null)
		{
			return;
		}
		CancellationTokenSource cancellationTokenSource = (_hoverDelay = new CancellationTokenSource());
		try
		{
			await Task.Delay(delayMs, cancellationTokenSource.Token);
		}
		catch (TaskCanceledException)
		{
			return;
		}
		if (host.ActualWidth < 8.0 || !Place(host))
		{
			return;
		}
		AssetPreview hover = _hover;
		if (hover != null && hover.Failed)
		{
			_hover.Dispose();
			_hover = null;
		}
		if (_hover == null)
		{
			try
			{
				_hover = new AssetPreview(HoverPanel)
				{
					Spin = 0.9f
				};
			}
			catch (Exception e)
			{
				App.WriteCrash(e);
				return;
			}
			_hover.Presented += () =>
			{
				if (_hoverItem != null)
				{
					HoverPanel.Opacity = 1.0;
				}
			};
		}
		_hoverItem = item;
		_hover.Active = true;
		App.Breadcrumb("hover preview " + item.Resource.Path);
		_hover.ShowItem(_index, item.Resource, item.IsEntity, "", 256, quick: false, 0.85f, 0.38f);
	}

	private bool Place(FrameworkElement host)
	{
		Rect rect;
		try
		{
			rect = host.TransformToVisual(HoverLayer).TransformBounds(new Rect(0.0, 0.0, host.ActualWidth, host.ActualHeight));
		}
		catch (Exception ex) when ((ex is ArgumentException || ex is COMException) ? true : false)
		{
			return false;
		}
		if (rect.Height <= 28.0)
		{
			return false;
		}
		Canvas.SetLeft(HoverPanel, rect.X);
		Canvas.SetTop(HoverPanel, rect.Y + 20.0);
		HoverPanel.Width = Math.Max(0.0, rect.Width);
		HoverPanel.Height = Math.Max(0.0, rect.Height - 20.0);
		return true;
	}

	private void OnHoverLayerSize(object sender, SizeChangedEventArgs e)
	{
		HoverLayer.Clip = new RectangleGeometry
		{
			Rect = new Rect(0.0, 0.0, e.NewSize.Width, e.NewSize.Height)
		};
	}

	public void HideHover()
	{
		_hoverDelay?.Cancel();
		_hoverDelay = null;
		if (_hoverItem != null)
		{
			_hoverItem = null;
			HoverPanel.Opacity = 0.0;
			if (_hover != null)
			{
				_hover.Active = false;
				_hover.Clear();
			}
		}
	}

	public void Release()
	{
		HideHover();
		_hover?.Dispose();
		_hover = null;
	}

	private static T? Descendant<T>(DependencyObject root) where T : DependencyObject
	{
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is T result)
			{
				return result;
			}
			T val = Descendant<T>(child);
			if ((object)val != null)
			{
				return val;
			}
		}
		return null;
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///Sidebar/AssetGrid.xaml");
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
			Cards = target.As<GridView>();
			Cards.DragItemsStarting += OnDragStarting;
			Cards.SelectionChanged += OnSelectionChanged;
			Cards.DoubleTapped += OnDoubleTapped;
			Cards.RightTapped += OnRightTapped;
			Cards.ContainerContentChanging += OnContainerChanging;
			Cards.KeyDown += OnCardsKey;
			break;
		case 3:
			HoverLayer = target.As<Canvas>();
			HoverLayer.SizeChanged += OnHoverLayerSize;
			break;
		case 4:
			EmptyState = target.As<StackPanel>();
			break;
		case 5:
			EmptyGlyph = target.As<FontIcon>();
			break;
		case 6:
			EmptyText = target.As<TextBlock>();
			break;
		case 7:
			HoverPanel = target.As<SwapChainPanel>();
			break;
		case 9:
		{
			Grid grid = target.As<Grid>();
			grid.PointerEntered += OnCardEntered;
			grid.PointerExited += OnCardExited;
			break;
		}
		}
		_contentLoaded = true;
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public IComponentConnector GetBindingConnector(int connectionId, object target)
	{
		IComponentConnector result = null;
		if (connectionId == 9)
		{
			Grid grid = (Grid)target;
			AssetGrid_obj9_Bindings assetGrid_obj9_Bindings = new AssetGrid_obj9_Bindings();
			result = assetGrid_obj9_Bindings;
			assetGrid_obj9_Bindings.SetDataRoot(grid.DataContext);
			grid.DataContextChanged += assetGrid_obj9_Bindings.DataContextChangedHandler;
			DataTemplate.SetExtensionInstance(grid, assetGrid_obj9_Bindings);
			XamlBindingHelper.SetDataTemplateComponent(grid, assetGrid_obj9_Bindings);
		}
		return result;
	}
}
