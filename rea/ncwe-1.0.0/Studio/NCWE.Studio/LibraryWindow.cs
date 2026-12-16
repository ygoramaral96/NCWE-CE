using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Formats.GameAudio;
using NCWE.Studio.Viewport;
using WinRT;
using WinRT.Interop;
using WinRT.NCWE_StudioVtableClasses;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.Markup.IComponentConnector")]
[WinRTExposedType(typeof(NCWE_Studio_MainWindowWinRTTypeDetails))]
public sealed class LibraryWindow : Window, IComponentConnector
{
	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private interface ILibraryWindow_Bindings
	{
		void Initialize();

		void Update();

		void StopTracking();

		void DisconnectUnloadedObject(int connectionId);
	}

	private interface ILibraryWindow_BindingsScopeConnector
	{
		WeakReference Parent { get; set; }

		bool ContainsElement(int connectionId);

		void RegisterForElementConnection(int connectionId, IComponentConnector connector);
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	private static class XamlBindingSetters
	{
		public static void Set_Microsoft_UI_Xaml_FrameworkElement_Tag(FrameworkElement obj, object value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = XamlBindingHelper.ConvertValue(typeof(object), targetNullValue);
			}
			obj.Tag = value;
		}

		public static void Set_Microsoft_UI_Xaml_UIElement_AllowDrop(UIElement obj, bool value)
		{
			obj.AllowDrop = value;
		}

		public static void Set_Microsoft_UI_Xaml_Controls_FontIcon_Glyph(FontIcon obj, string value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = targetNullValue;
			}
			obj.Glyph = value ?? string.Empty;
		}

		public static void Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(TextBlock obj, string value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = targetNullValue;
			}
			obj.Text = value ?? string.Empty;
		}

		public static void Set_Microsoft_UI_Xaml_Controls_ToolTipService_ToolTip(DependencyObject obj, object value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = XamlBindingHelper.ConvertValue(typeof(object), targetNullValue);
			}
			ToolTipService.SetToolTip(obj, value);
		}

		public static void Set_Microsoft_UI_Xaml_Controls_IconElement_Foreground(IconElement obj, Brush value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = (Brush)XamlBindingHelper.ConvertValue(typeof(Brush), targetNullValue);
			}
			obj.Foreground = value;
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

		public static void Set_Microsoft_UI_Xaml_Controls_ContentControl_Content(ContentControl obj, object value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = XamlBindingHelper.ConvertValue(typeof(object), targetNullValue);
			}
			obj.Content = value;
		}

		public static void Set_Microsoft_UI_Xaml_Controls_Control_Foreground(Control obj, Brush value, string targetNullValue)
		{
			if (value == null && targetNullValue != null)
			{
				value = (Brush)XamlBindingHelper.ConvertValue(typeof(Brush), targetNullValue);
			}
			obj.Foreground = value;
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	[WinRTRuntimeClassName("Microsoft.UI.Xaml.IDataTemplateExtension")]
	[WinRTExposedType(typeof(NCWE_Studio_MainWindow_MainWindow_obj282_BindingsWinRTTypeDetails))]
	private class LibraryWindow_obj4_Bindings : IDataTemplateExtension, IDataTemplateComponent, IComponentConnector, ILibraryWindow_Bindings
	{
		[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
		[DebuggerNonUserCode]
		private class LibraryWindow_obj4_BindingsTracking
		{
			private WeakReference<LibraryWindow_obj4_Bindings> weakRefToBindingObj;

			public LibraryWindow_obj4_BindingsTracking(LibraryWindow_obj4_Bindings obj)
			{
				weakRefToBindingObj = new WeakReference<LibraryWindow_obj4_Bindings>(obj);
			}

			public LibraryWindow_obj4_Bindings TryGetBindingObject()
			{
				LibraryWindow_obj4_Bindings target = null;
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
				LibraryWindow_obj4_Bindings libraryWindow_obj4_Bindings = TryGetBindingObject();
				if (libraryWindow_obj4_Bindings == null)
				{
					return;
				}
				string propertyName = e.PropertyName;
				LibraryNavItem libraryNavItem = sender as LibraryNavItem;
				if (string.IsNullOrEmpty(propertyName))
				{
					if (libraryNavItem != null)
					{
						libraryWindow_obj4_Bindings.Update_CountText(libraryNavItem.CountText, 1073741824);
					}
				}
				else if (propertyName == "CountText" && libraryNavItem != null)
				{
					libraryWindow_obj4_Bindings.Update_CountText(libraryNavItem.CountText, 1073741824);
				}
			}

			public void UpdateChildListeners_(LibraryNavItem obj)
			{
				LibraryWindow_obj4_Bindings libraryWindow_obj4_Bindings = TryGetBindingObject();
				if (libraryWindow_obj4_Bindings != null)
				{
					if (libraryWindow_obj4_Bindings.dataRoot != null)
					{
						((INotifyPropertyChanged)libraryWindow_obj4_Bindings.dataRoot).PropertyChanged -= PropertyChanged_;
					}
					if (obj != null)
					{
						libraryWindow_obj4_Bindings.dataRoot = obj;
						((INotifyPropertyChanged)obj).PropertyChanged += PropertyChanged_;
					}
				}
			}
		}

		private LibraryNavItem dataRoot;

		private bool initialized;

		private const int NOT_PHASED = int.MinValue;

		private const int DATA_CHANGED = 1073741824;

		private bool removedDataContextHandler;

		private WeakReference obj4;

		private FontIcon obj5;

		private TextBlock obj6;

		private TextBlock obj7;

		private LibraryWindow_obj4_BindingsTracking bindingsTracking;

		public LibraryWindow_obj4_Bindings()
		{
			bindingsTracking = new LibraryWindow_obj4_BindingsTracking(this);
		}

		public void Connect(int connectionId, object target)
		{
			switch (connectionId)
			{
			case 4:
				obj4 = new WeakReference(target.As<Grid>());
				break;
			case 5:
				obj5 = target.As<FontIcon>();
				break;
			case 6:
				obj6 = target.As<TextBlock>();
				break;
			case 7:
				obj7 = target.As<TextBlock>();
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
					Grid grid = obj4.Target as Grid;
					if (grid != null)
					{
						grid.DataContextChanged -= DataContextChangedHandler;
					}
				}
				initialized = true;
			}
			Update_(item.As<LibraryNavItem>(), 1 << phase);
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
				dataRoot = newDataRoot.As<LibraryNavItem>();
				return true;
			}
			return false;
		}

		private void Update_(LibraryNavItem obj, int phase)
		{
			bindingsTracking.UpdateChildListeners_(obj);
			if (obj != null)
			{
				if ((phase & -2147483647) != 0)
				{
					Update_CanDrop(obj.CanDrop, phase);
					Update_Glyph(obj.Glyph, phase);
					Update_Title(obj.Title, phase);
				}
				if ((phase & -1073741823) != 0)
				{
					Update_CountText(obj.CountText, phase);
				}
			}
			if ((phase & -2147483647) != 0 && obj4.Target as Grid != null)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_FrameworkElement_Tag(obj4.Target as Grid, obj, null);
			}
		}

		private void Update_CanDrop(bool obj, int phase)
		{
			if ((phase & -2147483647) != 0 && obj4.Target as Grid != null)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_UIElement_AllowDrop(obj4.Target as Grid, obj);
			}
		}

		private void Update_Glyph(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_FontIcon_Glyph(obj5, obj, null);
			}
		}

		private void Update_Title(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj6, obj, null);
			}
		}

		private void Update_CountText(string obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj7, obj, null);
			}
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	[WinRTRuntimeClassName("Microsoft.UI.Xaml.IDataTemplateExtension")]
	[WinRTExposedType(typeof(NCWE_Studio_MainWindow_MainWindow_obj282_BindingsWinRTTypeDetails))]
	private class LibraryWindow_obj25_Bindings : IDataTemplateExtension, IDataTemplateComponent, IComponentConnector, ILibraryWindow_Bindings
	{
		private LibraryEffectItem dataRoot;

		private bool initialized;

		private const int NOT_PHASED = int.MinValue;

		private const int DATA_CHANGED = 1073741824;

		private bool removedDataContextHandler;

		private WeakReference obj25;

		private FontIcon obj26;

		private TextBlock obj27;

		private TextBlock obj28;

		public void Connect(int connectionId, object target)
		{
			switch (connectionId)
			{
			case 25:
				obj25 = new WeakReference(target.As<Grid>());
				break;
			case 26:
				obj26 = target.As<FontIcon>();
				break;
			case 27:
				obj27 = target.As<TextBlock>();
				break;
			case 28:
				obj28 = target.As<TextBlock>();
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
					Grid grid = obj25.Target as Grid;
					if (grid != null)
					{
						grid.DataContextChanged -= DataContextChangedHandler;
					}
				}
				initialized = true;
			}
			Update_(item.As<LibraryEffectItem>(), 1 << phase);
		}

		public void Recycle()
		{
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
		}

		public void DisconnectUnloadedObject(int connectionId)
		{
			throw new ArgumentException("No unloadable elements to disconnect.");
		}

		public bool SetDataRoot(object newDataRoot)
		{
			if (newDataRoot != null)
			{
				dataRoot = newDataRoot.As<LibraryEffectItem>();
				return true;
			}
			return false;
		}

		private void Update_(LibraryEffectItem obj, int phase)
		{
			if (obj != null && (phase & -2147483647) != 0)
			{
				Update_Path(obj.Path, phase);
				Update_Glyph(obj.Glyph, phase);
				Update_Name(obj.Name, phase);
				Update_Folder(obj.Folder, phase);
			}
		}

		private void Update_Path(string obj, int phase)
		{
			if ((phase & -2147483647) != 0 && obj25.Target as Grid != null)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_ToolTipService_ToolTip(obj25.Target as Grid, obj, null);
			}
		}

		private void Update_Glyph(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_FontIcon_Glyph(obj26, obj, null);
			}
		}

		private void Update_Name(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj27, obj, null);
			}
		}

		private void Update_Folder(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj28, obj, null);
			}
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	[WinRTRuntimeClassName("Microsoft.UI.Xaml.IDataTemplateExtension")]
	[WinRTExposedType(typeof(NCWE_Studio_MainWindow_MainWindow_obj282_BindingsWinRTTypeDetails))]
	private class LibraryWindow_obj38_Bindings : IDataTemplateExtension, IDataTemplateComponent, IComponentConnector, ILibraryWindow_Bindings
	{
		[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
		[DebuggerNonUserCode]
		private class LibraryWindow_obj38_BindingsTracking
		{
			private WeakReference<LibraryWindow_obj38_Bindings> weakRefToBindingObj;

			public LibraryWindow_obj38_BindingsTracking(LibraryWindow_obj38_Bindings obj)
			{
				weakRefToBindingObj = new WeakReference<LibraryWindow_obj38_Bindings>(obj);
			}

			public LibraryWindow_obj38_Bindings TryGetBindingObject()
			{
				LibraryWindow_obj38_Bindings target = null;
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
				LibraryWindow_obj38_Bindings libraryWindow_obj38_Bindings = TryGetBindingObject();
				if (libraryWindow_obj38_Bindings == null)
				{
					return;
				}
				string propertyName = e.PropertyName;
				LibrarySoundItem librarySoundItem = sender as LibrarySoundItem;
				if (string.IsNullOrEmpty(propertyName))
				{
					if (librarySoundItem != null)
					{
						libraryWindow_obj38_Bindings.Update_Glyph(librarySoundItem.Glyph, 1073741824);
						libraryWindow_obj38_Bindings.Update_GlyphBrush(librarySoundItem.GlyphBrush, 1073741824);
					}
				}
				else if (!(propertyName == "Glyph"))
				{
					if (propertyName == "GlyphBrush" && librarySoundItem != null)
					{
						libraryWindow_obj38_Bindings.Update_GlyphBrush(librarySoundItem.GlyphBrush, 1073741824);
					}
				}
				else if (librarySoundItem != null)
				{
					libraryWindow_obj38_Bindings.Update_Glyph(librarySoundItem.Glyph, 1073741824);
				}
			}

			public void UpdateChildListeners_(LibrarySoundItem obj)
			{
				LibraryWindow_obj38_Bindings libraryWindow_obj38_Bindings = TryGetBindingObject();
				if (libraryWindow_obj38_Bindings != null)
				{
					if (libraryWindow_obj38_Bindings.dataRoot != null)
					{
						((INotifyPropertyChanged)libraryWindow_obj38_Bindings.dataRoot).PropertyChanged -= PropertyChanged_;
					}
					if (obj != null)
					{
						libraryWindow_obj38_Bindings.dataRoot = obj;
						((INotifyPropertyChanged)obj).PropertyChanged += PropertyChanged_;
					}
				}
			}
		}

		private LibrarySoundItem dataRoot;

		private bool initialized;

		private const int NOT_PHASED = int.MinValue;

		private const int DATA_CHANGED = 1073741824;

		private bool removedDataContextHandler;

		private WeakReference obj38;

		private FontIcon obj39;

		private TextBlock obj40;

		private TextBlock obj41;

		private LibraryWindow_obj38_BindingsTracking bindingsTracking;

		public LibraryWindow_obj38_Bindings()
		{
			bindingsTracking = new LibraryWindow_obj38_BindingsTracking(this);
		}

		public void Connect(int connectionId, object target)
		{
			switch (connectionId)
			{
			case 38:
				obj38 = new WeakReference(target.As<Grid>());
				break;
			case 39:
				obj39 = target.As<FontIcon>();
				break;
			case 40:
				obj40 = target.As<TextBlock>();
				break;
			case 41:
				obj41 = target.As<TextBlock>();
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
					Grid grid = obj38.Target as Grid;
					if (grid != null)
					{
						grid.DataContextChanged -= DataContextChangedHandler;
					}
				}
				initialized = true;
			}
			Update_(item.As<LibrarySoundItem>(), 1 << phase);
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
				dataRoot = newDataRoot.As<LibrarySoundItem>();
				return true;
			}
			return false;
		}

		private void Update_(LibrarySoundItem obj, int phase)
		{
			bindingsTracking.UpdateChildListeners_(obj);
			if (obj != null)
			{
				if ((phase & -2147483647) != 0)
				{
					Update_Tags(obj.Tags, phase);
				}
				if ((phase & -1073741823) != 0)
				{
					Update_Glyph(obj.Glyph, phase);
					Update_GlyphBrush(obj.GlyphBrush, phase);
				}
				if ((phase & -2147483647) != 0)
				{
					Update_Name(obj.Name, phase);
					Update_Detail(obj.Detail, phase);
				}
			}
		}

		private void Update_Tags(string obj, int phase)
		{
			if ((phase & -2147483647) != 0 && obj38.Target as Grid != null)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_ToolTipService_ToolTip(obj38.Target as Grid, obj, null);
			}
		}

		private void Update_Glyph(string obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_FontIcon_Glyph(obj39, obj, null);
			}
		}

		private void Update_GlyphBrush(Brush obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_IconElement_Foreground(obj39, obj, null);
			}
		}

		private void Update_Name(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj40, obj, null);
			}
		}

		private void Update_Detail(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj41, obj, null);
			}
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	[WinRTRuntimeClassName("Microsoft.UI.Xaml.IDataTemplateExtension")]
	[WinRTExposedType(typeof(NCWE_Studio_MainWindow_MainWindow_obj282_BindingsWinRTTypeDetails))]
	private class LibraryWindow_obj54_Bindings : IDataTemplateExtension, IDataTemplateComponent, IComponentConnector, ILibraryWindow_Bindings
	{
		private string dataRoot;

		private bool initialized;

		private const int NOT_PHASED = int.MinValue;

		private const int DATA_CHANGED = 1073741824;

		private bool removedDataContextHandler;

		private WeakReference obj54;

		private TextBlock obj55;

		public void Connect(int connectionId, object target)
		{
			switch (connectionId)
			{
			case 54:
				obj54 = new WeakReference(target.As<Border>());
				break;
			case 55:
				obj55 = target.As<TextBlock>();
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
					Border border = obj54.Target as Border;
					if (border != null)
					{
						border.DataContextChanged -= DataContextChangedHandler;
					}
				}
				initialized = true;
			}
			Update_(item.As<string>(), 1 << phase);
		}

		public void Recycle()
		{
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
		}

		public void DisconnectUnloadedObject(int connectionId)
		{
			throw new ArgumentException("No unloadable elements to disconnect.");
		}

		public bool SetDataRoot(object newDataRoot)
		{
			if (newDataRoot != null)
			{
				dataRoot = newDataRoot.As<string>();
				return true;
			}
			return false;
		}

		private void Update_(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj55, obj, null);
			}
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	[WinRTRuntimeClassName("Microsoft.UI.Xaml.IDataTemplateExtension")]
	[WinRTExposedType(typeof(NCWE_Studio_MainWindow_MainWindow_obj282_BindingsWinRTTypeDetails))]
	private class LibraryWindow_obj81_Bindings : IDataTemplateExtension, IDataTemplateComponent, IComponentConnector, ILibraryWindow_Bindings
	{
		[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
		[DebuggerNonUserCode]
		private class LibraryWindow_obj81_BindingsTracking
		{
			private WeakReference<LibraryWindow_obj81_Bindings> weakRefToBindingObj;

			public LibraryWindow_obj81_BindingsTracking(LibraryWindow_obj81_Bindings obj)
			{
				weakRefToBindingObj = new WeakReference<LibraryWindow_obj81_Bindings>(obj);
			}

			public LibraryWindow_obj81_Bindings TryGetBindingObject()
			{
				LibraryWindow_obj81_Bindings target = null;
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
				LibraryWindow_obj81_Bindings libraryWindow_obj81_Bindings = TryGetBindingObject();
				if (libraryWindow_obj81_Bindings == null)
				{
					return;
				}
				string propertyName = e.PropertyName;
				LibraryItem libraryItem = sender as LibraryItem;
				if (string.IsNullOrEmpty(propertyName))
				{
					if (libraryItem != null)
					{
						libraryWindow_obj81_Bindings.Update_PlaceholderVisibility(libraryItem.PlaceholderVisibility, 1073741824);
						libraryWindow_obj81_Bindings.Update_Thumbnail(libraryItem.Thumbnail, 1073741824);
						libraryWindow_obj81_Bindings.Update_StarGlyph(libraryItem.StarGlyph, 1073741824);
						libraryWindow_obj81_Bindings.Update_StarBrush(libraryItem.StarBrush, 1073741824);
						libraryWindow_obj81_Bindings.Update_PlaceholderGlyph(libraryItem.PlaceholderGlyph, 1073741824);
						libraryWindow_obj81_Bindings.Update_PlaceholderText(libraryItem.PlaceholderText, 1073741824);
					}
					return;
				}
				switch (propertyName)
				{
				case "PlaceholderVisibility":
					if (libraryItem != null)
					{
						libraryWindow_obj81_Bindings.Update_PlaceholderVisibility(libraryItem.PlaceholderVisibility, 1073741824);
					}
					break;
				case "Thumbnail":
					if (libraryItem != null)
					{
						libraryWindow_obj81_Bindings.Update_Thumbnail(libraryItem.Thumbnail, 1073741824);
					}
					break;
				case "StarGlyph":
					if (libraryItem != null)
					{
						libraryWindow_obj81_Bindings.Update_StarGlyph(libraryItem.StarGlyph, 1073741824);
					}
					break;
				case "StarBrush":
					if (libraryItem != null)
					{
						libraryWindow_obj81_Bindings.Update_StarBrush(libraryItem.StarBrush, 1073741824);
					}
					break;
				case "PlaceholderGlyph":
					if (libraryItem != null)
					{
						libraryWindow_obj81_Bindings.Update_PlaceholderGlyph(libraryItem.PlaceholderGlyph, 1073741824);
					}
					break;
				case "PlaceholderText":
					if (libraryItem != null)
					{
						libraryWindow_obj81_Bindings.Update_PlaceholderText(libraryItem.PlaceholderText, 1073741824);
					}
					break;
				}
			}

			public void UpdateChildListeners_(LibraryItem obj)
			{
				LibraryWindow_obj81_Bindings libraryWindow_obj81_Bindings = TryGetBindingObject();
				if (libraryWindow_obj81_Bindings != null)
				{
					if (libraryWindow_obj81_Bindings.dataRoot != null)
					{
						((INotifyPropertyChanged)libraryWindow_obj81_Bindings.dataRoot).PropertyChanged -= PropertyChanged_;
					}
					if (obj != null)
					{
						libraryWindow_obj81_Bindings.dataRoot = obj;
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

		private WeakReference obj81;

		private TextBlock obj82;

		private TextBlock obj83;

		private StackPanel obj84;

		private Image obj85;

		private Border obj86;

		private Button obj87;

		private TextBlock obj88;

		private FontIcon obj89;

		private TextBlock obj90;

		private LibraryWindow_obj81_BindingsTracking bindingsTracking;

		public LibraryWindow_obj81_Bindings()
		{
			bindingsTracking = new LibraryWindow_obj81_BindingsTracking(this);
		}

		public void Connect(int connectionId, object target)
		{
			switch (connectionId)
			{
			case 81:
				obj81 = new WeakReference(target.As<Grid>());
				break;
			case 82:
				obj82 = target.As<TextBlock>();
				break;
			case 83:
				obj83 = target.As<TextBlock>();
				break;
			case 84:
				obj84 = target.As<StackPanel>();
				break;
			case 85:
				obj85 = target.As<Image>();
				break;
			case 86:
				obj86 = target.As<Border>();
				break;
			case 87:
				obj87 = target.As<Button>();
				break;
			case 88:
				obj88 = target.As<TextBlock>();
				break;
			case 89:
				obj89 = target.As<FontIcon>();
				break;
			case 90:
				obj90 = target.As<TextBlock>();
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
					Grid grid = obj81.Target as Grid;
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
					Update_CategoryLabel(obj.CategoryLabel, phase);
				}
				if ((phase & -1073741823) != 0)
				{
					Update_PlaceholderVisibility(obj.PlaceholderVisibility, phase);
					Update_Thumbnail(obj.Thumbnail, phase);
				}
				if ((phase & -2147483647) != 0)
				{
					Update_KindBrush(obj.KindBrush, phase);
				}
				if ((phase & -1073741823) != 0)
				{
					Update_StarGlyph(obj.StarGlyph, phase);
					Update_StarBrush(obj.StarBrush, phase);
				}
				if ((phase & -2147483647) != 0)
				{
					Update_KindLabel(obj.KindLabel, phase);
				}
				if ((phase & -1073741823) != 0)
				{
					Update_PlaceholderGlyph(obj.PlaceholderGlyph, phase);
					Update_PlaceholderText(obj.PlaceholderText, phase);
				}
			}
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_FrameworkElement_Tag(obj87, obj, null);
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
			if ((phase & -2147483647) != 0 && obj81.Target as Grid != null)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_ToolTipService_ToolTip(obj81.Target as Grid, obj, null);
			}
		}

		private void Update_Name(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj82, obj, null);
			}
		}

		private void Update_CategoryLabel(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj83, obj, null);
			}
		}

		private void Update_PlaceholderVisibility(Visibility obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_UIElement_Visibility(obj84, obj);
			}
		}

		private void Update_Thumbnail(ImageSource obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_Image_Source(obj85, obj, null);
			}
		}

		private void Update_KindBrush(Brush obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_Border_Background(obj86, obj, null);
			}
		}

		private void Update_StarGlyph(string obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_ContentControl_Content(obj87, obj, null);
			}
		}

		private void Update_StarBrush(Brush obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_Control_Foreground(obj87, obj, null);
			}
		}

		private void Update_KindLabel(string obj, int phase)
		{
			if ((phase & -2147483647) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj88, obj, null);
			}
		}

		private void Update_PlaceholderGlyph(string obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_FontIcon_Glyph(obj89, obj, null);
			}
		}

		private void Update_PlaceholderText(string obj, int phase)
		{
			if ((phase & -1073741823) != 0)
			{
				XamlBindingSetters.Set_Microsoft_UI_Xaml_Controls_TextBlock_Text(obj90, obj, null);
			}
		}
	}

	private const int MaxEffectRows = 3000;

	private List<LibraryEffectItem> _effects = new List<LibraryEffectItem>();

	private List<LibraryEffectItem> _effectResults = new List<LibraryEffectItem>();

	private EffectPreview? _effectPreview;

	private CancellationTokenSource? _effectSearchDelay;

	private int _effectVersion;

	private bool _effectsRequested;

	private string _effectKind = "All";

	private const int MaxSoundRows = 2000;

	private List<LibrarySoundItem> _sounds = new List<LibrarySoundItem>();

	private List<LibrarySoundItem> _soundResults = new List<LibrarySoundItem>();

	private LibrarySoundItem? _playingSound;

	private CancellationTokenSource? _soundSearchDelay;

	private int _soundVersion;

	private bool _soundsRequested;

	private bool _soundsSyncing;

	private string? _soundTag;

	private readonly MainWindow _main;

	private readonly GameArchiveIndex _index;

	private readonly LibraryStore _store = LibraryStore.Load();

	private readonly ThumbnailService _thumbnails;

	private List<LibraryItem> _all = new List<LibraryItem>();

	private Dictionary<string, LibraryItem> _byPath = new Dictionary<string, LibraryItem>(StringComparer.OrdinalIgnoreCase);

	private readonly List<LibraryNavItem> _browse = new List<LibraryNavItem>();

	private readonly List<LibraryNavItem> _folders = new List<LibraryNavItem>();

	private readonly List<LibraryNavItem> _categories = new List<LibraryNavItem>();

	private LibraryNavItem? _scope;

	private string _kind = "All";

	private string? _folderFilter;

	private CancellationTokenSource? _searchDelay;

	private int _refreshVersion;

	private bool _syncing;

	private bool _closed;

	private List<LibraryItem> _results = new List<LibraryItem>();

	private LibraryItem? _current;

	private string _appearance = "";

	private string _entityClass = "";

	private AssetPreview? _preview;

	private int _shownPending = -1;

	internal const string DragPrefix = "ncwe-library";

	private AssetPreview? _hover;

	private LibraryItem? _hoverItem;

	private CancellationTokenSource? _hoverDelay;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid Root;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatusText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock ThumbnailStatus;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid SoundsPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid EffectsPage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button EffectPlaceButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private CheckBox EffectSoundsBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EffectName;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EffectInfo;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox EffectPath;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SwapChainPanel EffectPanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EffectPanelHint;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton EffectPauseButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView EffectList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel EffectsMessage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EffectsMessageText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EffectResultCount;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox EffectSearchBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton EffectKindAll;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton EffectKindEffects;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton EffectKindSystems;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView SoundList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel SoundsMessage;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock SoundsMessageText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock SoundResultCount;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox SoundSearchBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox SoundTagBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button SoundStopButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer DetailsPanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel NoSelection;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel AppearancePanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock SelectionNote;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button PlaceButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button PlaceFrontButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ItemsControl FolderChips;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private DropDownButton FavoriteButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon FavoriteGlyph;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock FavoriteText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private MenuFlyout FavoriteMenu;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox AppearanceBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock DetailName;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock DetailInfo;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox DetailPath;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Border DetailKindBadge;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock DetailCategory;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock DetailKind;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SwapChainPanel PreviewPanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock PreviewHint;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton SpinButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private GridView Cards;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Canvas HoverLayer;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel EmptyState;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon EmptyGlyph;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EmptyTitle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock EmptyText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SwapChainPanel HoverPanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock ScopeTitle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button FolderChip;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock ResultCount;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton SmallCards;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton LargeCards;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock FolderChipText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox SearchBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox SortBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton KindAll;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton KindProps;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton KindEntities;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView BrowseList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView FolderList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView CategoryList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button NewFolderButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Flyout NewFolderFlyout;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox NewFolderName;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ColumnDefinition CaptionColumn;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid DragRegion;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ILibraryWindow_Bindings Bindings;

	private bool EffectsShown => EffectsPage.Visibility == Visibility.Visible;

	private bool SoundsShown => SoundsPage.Visibility == Visibility.Visible;

	internal static IReadOnlyList<LibraryItem> Dragged { get; private set; } = Array.Empty<LibraryItem>();

	private string DefaultFolder
	{
		get
		{
			LibraryNavItem scope = _scope;
			if (scope != null && scope.Kind == "Folder")
			{
				string value = scope.Value;
				if (value != null && _store.Folders.Contains(value))
				{
					return value;
				}
			}
			return _store.Folders[0];
		}
	}

	private void ShowEffectsPage(bool show)
	{
		EffectsPage.Visibility = ((!show) ? Visibility.Collapsed : Visibility.Visible);
		EffectPreview effectPreview = _effectPreview;
		if (effectPreview != null)
		{
			effectPreview.Active = show;
		}
		if (show)
		{
			HideHover();
			if (!_effectsRequested)
			{
				_effectsRequested = true;
				LoadEffectsAsync();
			}
			EffectSearchBox.Focus(FocusState.Programmatic);
		}
	}

	private async Task LoadEffectsAsync()
	{
		EffectsMessage.Visibility = Visibility.Visible;
		EffectsMessageText.Text = Loc.T("Reading the game's effects…");
		GameArchiveIndex index = _index;
		List<LibraryEffectItem> list = await Task.Run(() => (from p in index.PathsWithExtension(".effect", ".particle").Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string p) => Path.GetFileNameWithoutExtension(p), StringComparer.OrdinalIgnoreCase)
			select new LibraryEffectItem(p)).ToList());
		if (!_closed)
		{
			_effects = list;
			LibraryNavItem libraryNavItem = _browse.FirstOrDefault((LibraryNavItem n) => n.Kind == "Effects");
			if (libraryNavItem != null)
			{
				libraryNavItem.Count = list.Count;
			}
			RefreshEffects();
		}
	}

	private async void OnEffectSearchChanged(object sender, TextChangedEventArgs e)
	{
		_effectSearchDelay?.Cancel();
		CancellationTokenSource cancellationTokenSource = (_effectSearchDelay = new CancellationTokenSource());
		try
		{
			await Task.Delay(140, cancellationTokenSource.Token);
		}
		catch (TaskCanceledException)
		{
			return;
		}
		RefreshEffects();
	}

	private void OnEffectKind(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: string tag })
		{
			_effectKind = tag;
			EffectKindAll.IsChecked = tag == "All";
			EffectKindEffects.IsChecked = tag == "Effects";
			EffectKindSystems.IsChecked = tag == "Systems";
			RefreshEffects();
		}
	}

	private async void RefreshEffects()
	{
		if (_effects.Count == 0)
		{
			return;
		}
		int version = ++_effectVersion;
		string[] words = EffectSearchBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		string kind = _effectKind;
		List<LibraryEffectItem> all = _effects;
		List<LibraryEffectItem> list = await Task.Run(() => all.Where((LibraryEffectItem i) => (kind == "All" || kind == "Effects" == i.IsEffect) && words.All((string w) => i.Path.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList());
		if (version == _effectVersion && !_closed)
		{
			_effectResults = list;
			LibraryEffectItem libraryEffectItem = EffectList.SelectedItem as LibraryEffectItem;
			EffectList.ItemsSource = ((list.Count > 3000) ? list.GetRange(0, 3000) : list);
			if (libraryEffectItem != null && list.Contains(libraryEffectItem))
			{
				EffectList.SelectedItem = libraryEffectItem;
			}
			TextBlock effectResultCount = EffectResultCount;
			string text;
			if (list.Count > 3000)
			{
				text = Loc.F("{0:N0} effects, the first {1:N0} shown: search to narrow", list.Count, 3000);
			}
			else
			{
				text = ((list.Count == 1) ? Loc.T("1 effect") : Loc.F("{0:N0} effects", list.Count));
			}
			effectResultCount.Text = text;
			EffectsMessage.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			if (list.Count == 0)
			{
				EffectsMessageText.Text = Loc.T("No effect of the game matches. Try fewer or other words (fire, smoke, steam, sparks, dust, water, explosion…).");
			}
			StatusText.Text = Loc.T("Click an effect to play it · drag to turn around it, wheel to zoom · Enter or double-click places it in front of the camera");
		}
	}

	private void OnEffectSelected(object sender, SelectionChangedEventArgs e)
	{
		if (EffectList.SelectedItem is LibraryEffectItem item)
		{
			ShowEffect(item);
		}
	}

	private void ShowEffect(LibraryEffectItem item)
	{
		EffectPreview effectPreview = _effectPreview;
		if (effectPreview != null && effectPreview.Failed)
		{
			effectPreview.Dispose();
			_effectPreview = null;
		}
		if (_effectPreview == null)
		{
			_effectPreview = new EffectPreview(EffectPanel, _index);
			_effectPreview.InfoChanged += () =>
			{
				if (!_closed)
				{
					EffectPreview effectPreview2 = _effectPreview;
					if (effectPreview2 != null)
					{
						EffectInfo.Text = effectPreview2.Info;
					}
				}
			};
			_effectPreview.Sound = (string name) =>
			{
				if (EffectSoundsBox.IsChecked == true && EffectsShown)
				{
					_main.ListenGameEventAsync(name, restart: true);
				}
			};
		}
		_effectPreview.Active = EffectsShown;
		_effectPreview.Paused = false;
		EffectPauseButton.IsChecked = false;
		_effectPreview.Show(item.Path);
		EffectPanelHint.Visibility = Visibility.Collapsed;
		EffectName.Text = item.Name;
		EffectPath.Text = item.Path;
		EffectPath.Visibility = Visibility.Visible;
		EffectPlaceButton.IsEnabled = true;
	}

	private void OnEffectRestart(object sender, RoutedEventArgs e)
	{
		_effectPreview?.Restart();
	}

	private void OnEffectPause(object sender, RoutedEventArgs e)
	{
		EffectPreview effectPreview = _effectPreview;
		if (effectPreview != null)
		{
			effectPreview.Paused = EffectPauseButton.IsChecked == true;
		}
	}

	private void OnEffectPlace(object sender, RoutedEventArgs e)
	{
		PlaceSelectedEffect();
	}

	private void OnEffectDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
	{
		PlaceSelectedEffect();
	}

	private void PlaceSelectedEffect()
	{
		if (EffectList.SelectedItem is LibraryEffectItem libraryEffectItem)
		{
			StatusText.Text = (_main.PlaceEffectInFront(libraryEffectItem.Path) ? Loc.F("{0} placed in front of the editor's camera.", libraryEffectItem.Name) : Loc.T("It could not be placed: open a project first."));
		}
	}

	private void OnEffectSearchKey(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Down && EffectList.Items.Count > 0)
		{
			EffectList.SelectedIndex = Math.Max(0, EffectList.SelectedIndex);
			EffectList.Focus(FocusState.Keyboard);
			e.Handled = true;
		}
		else if (e.Key == VirtualKey.Enter && EffectList.SelectedItem != null)
		{
			PlaceSelectedEffect();
			e.Handled = true;
		}
	}

	private void DisposeEffects()
	{
		_effectPreview?.Dispose();
		_effectPreview = null;
	}

	internal object EffectsState()
	{
		return new
		{
			shown = EffectsShown,
			loaded = _effects.Count,
			results = _effectResults.Count,
			query = EffectSearchBox.Text,
			kind = _effectKind,
			first = (from i in _effectResults.Take(5)
				select i.Path).ToArray(),
			selected = (EffectList.SelectedItem as LibraryEffectItem)?.Path,
			preview = _effectPreview?.Diagnostic(),
			message = ((EffectsMessage.Visibility == Visibility.Visible) ? EffectsMessageText.Text : null)
		};
	}

	internal void SearchEffects(string text)
	{
		EffectSearchBox.Text = text;
		RefreshEffects();
	}

	internal void SelectEffect(int index)
	{
		if (index >= 0 && index < _effectResults.Count)
		{
			EffectList.SelectedItem = _effectResults[index];
			EffectList.ScrollIntoView(_effectResults[index]);
		}
	}

	internal (byte[] Pixels, int Width, int Height)? CaptureEffect()
	{
		return _effectPreview?.Capture();
	}

	private void ShowSoundsPage(bool show)
	{
		SoundsPage.Visibility = ((!show) ? Visibility.Collapsed : Visibility.Visible);
		if (show)
		{
			HideHover();
			if (!_soundsRequested)
			{
				_soundsRequested = true;
				LoadSoundsAsync();
			}
			SoundSearchBox.Focus(FocusState.Programmatic);
		}
	}

	private async Task LoadSoundsAsync()
	{
		SoundsMessage.Visibility = Visibility.Visible;
		SoundsMessageText.Text = Loc.T("Reading the game's sounds…");
		GameSounds sounds = await _main.GameSoundsAsync();
		if (_closed)
		{
			return;
		}
		if (sounds == null)
		{
			SoundsMessageText.Text = _main.GameSoundsError;
			_soundsRequested = false;
			return;
		}
		List<LibrarySoundItem> list = await Task.Run(() => (from e in sounds.Events.Where((GameSoundEvent e) => e.Playable).OrderBy((GameSoundEvent e) => e.Name, StringComparer.Ordinal)
			select new LibrarySoundItem(e)).ToList());
		if (_closed)
		{
			return;
		}
		_sounds = list;
		List<ComboBoxItem> list2 = (from g in (from g in list.SelectMany((LibrarySoundItem i) => i.Sound.Tags).GroupBy((string t) => t, StringComparer.OrdinalIgnoreCase)
				where g.Count() >= 12
				select g).OrderBy((IGrouping<string, string> g) => g.Key, StringComparer.OrdinalIgnoreCase)
			select new ComboBoxItem
			{
				Content = $"{g.Key}  ({g.Count():N0})",
				Tag = g.Key
			}).ToList();
		_soundsSyncing = true;
		SoundTagBox.Items.Clear();
		SoundTagBox.Items.Add(new ComboBoxItem
		{
			Content = Loc.T("Every tag"),
			Tag = ""
		});
		foreach (ComboBoxItem item in list2)
		{
			SoundTagBox.Items.Add(item);
		}
		SoundTagBox.SelectedIndex = 0;
		_soundsSyncing = false;
		LibraryNavItem libraryNavItem = _browse.FirstOrDefault((LibraryNavItem n) => n.Kind == "Sounds");
		if (libraryNavItem != null)
		{
			libraryNavItem.Count = list.Count;
		}
		RefreshSounds();
	}

	private async void OnSoundSearchChanged(object sender, TextChangedEventArgs e)
	{
		_soundSearchDelay?.Cancel();
		CancellationTokenSource cancellationTokenSource = (_soundSearchDelay = new CancellationTokenSource());
		try
		{
			await Task.Delay(140, cancellationTokenSource.Token);
		}
		catch (TaskCanceledException)
		{
			return;
		}
		RefreshSounds();
	}

	private void OnSoundTagChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_soundsSyncing)
		{
			_soundTag = (((SoundTagBox.SelectedItem as ComboBoxItem)?.Tag is string { Length: >0 } text) ? text : null);
			RefreshSounds();
		}
	}

	private async void RefreshSounds()
	{
		if (_sounds.Count == 0)
		{
			return;
		}
		int version = ++_soundVersion;
		string[] words = SoundSearchBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		string tag = _soundTag;
		List<LibrarySoundItem> all = _sounds;
		List<LibrarySoundItem> list = await Task.Run(() => all.Where((LibrarySoundItem i) => (tag == null || i.Sound.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) && words.All((string w) => i.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || i.Sound.Tags.Any((string t) => t.Contains(w, StringComparison.OrdinalIgnoreCase)))).ToList());
		if (version == _soundVersion && !_closed)
		{
			_soundResults = list;
			SoundList.ItemsSource = ((list.Count > 2000) ? list.GetRange(0, 2000) : list);
			TextBlock soundResultCount = SoundResultCount;
			string text;
			if (list.Count > 2000)
			{
				text = Loc.F("{0:N0} sounds, the first {1:N0} shown: search to narrow", list.Count, 2000);
			}
			else
			{
				text = ((list.Count == 1) ? Loc.T("1 sound") : Loc.F("{0:N0} sounds", list.Count));
			}
			soundResultCount.Text = text;
			SoundsMessage.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
			if (list.Count == 0)
			{
				SoundsMessageText.Text = Loc.T("No sound of the game matches. Try fewer or other words (the names are the game's: amb, dev, w_gun, v_car, mus…).");
			}
			StatusText.Text = Loc.T("Click a sound to listen, again to stop · Enter plays the selected one · Ctrl+C copies its name");
		}
	}

	private void OnSoundItemClick(object sender, ItemClickEventArgs e)
	{
		if (e.ClickedItem is LibrarySoundItem item)
		{
			ToggleSound(item);
		}
	}

	private void OnSoundListKey(object sender, KeyRoutedEventArgs e)
	{
		if (SoundList.SelectedItem is LibrarySoundItem librarySoundItem)
		{
			VirtualKey key = e.Key;
			if ((key == VirtualKey.Enter || key == VirtualKey.Space) ? true : false)
			{
				ToggleSound(librarySoundItem);
				e.Handled = true;
			}
			else if (e.Key == VirtualKey.C && InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down))
			{
				DataPackage dataPackage = new DataPackage();
				dataPackage.SetText(librarySoundItem.Name);
				Clipboard.SetContent(dataPackage);
				StatusText.Text = Loc.F("{0} copied.", librarySoundItem.Name);
				e.Handled = true;
			}
		}
	}

	private void OnSoundSearchKey(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Down && SoundList.Items.Count != 0)
		{
			SoundList.SelectedIndex = Math.Max(0, SoundList.SelectedIndex);
			SoundList.Focus(FocusState.Keyboard);
			e.Handled = true;
		}
	}

	private void ToggleSound(LibrarySoundItem item)
	{
		SoundList.SelectedItem = item;
		_main.ListenGameEventAsync(item.Playing ? null : item.Name);
	}

	private void OnSoundStop(object sender, RoutedEventArgs e)
	{
		_main.ListenGameEventAsync(null);
	}

	private void UpdateSoundsPage()
	{
		if (!SoundsShown && _playingSound == null)
		{
			return;
		}
		string playing = _main.PlayingGameEvent;
		LibrarySoundItem playingSound = _playingSound;
		if (playingSound != null && playingSound.Name != playing)
		{
			playingSound.Playing = false;
			_playingSound = null;
		}
		if (playing != null && _playingSound == null && _sounds.Count > 0)
		{
			LibrarySoundItem librarySoundItem = _soundResults.FirstOrDefault((LibrarySoundItem i) => i.Name == playing);
			if (librarySoundItem != null)
			{
				librarySoundItem.Playing = true;
				_playingSound = librarySoundItem;
			}
		}
		SoundStopButton.IsEnabled = playing != null;
	}

	internal object SoundsState()
	{
		return new
		{
			shown = SoundsShown,
			loaded = _sounds.Count,
			results = _soundResults.Count,
			query = SoundSearchBox.Text,
			tag = _soundTag,
			playing = _main.PlayingGameEvent,
			first = (from i in _soundResults.Take(5)
				select new { i.Name, i.Detail }).ToArray(),
			message = ((SoundsMessage.Visibility == Visibility.Visible) ? SoundsMessageText.Text : null)
		};
	}

	internal void SearchSounds(string text)
	{
		SoundSearchBox.Text = text;
		RefreshSounds();
	}

	internal static void BeginDrag(IReadOnlyList<LibraryItem> items)
	{
		Dragged = items;
	}

	internal LibraryWindow(MainWindow main, GameArchiveIndex index)
	{
		_main = main;
		_index = index;
		InitializeComponent();
		Brand.SetIcon(this);
		Loc.Translate(this);
		_thumbnails = new ThumbnailService(index);
		ExtendsContentIntoTitleBar = true;
		SetTitleBar(DragRegion);
		AppWindowTitleBar titleBar = AppWindow.TitleBar;
		titleBar.ButtonBackgroundColor = Colors.Transparent;
		titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
		titleBar.ButtonForegroundColor = ColorHelper.FromArgb(byte.MaxValue, 236, 239, 244);
		titleBar.ButtonHoverBackgroundColor = ColorHelper.FromArgb(byte.MaxValue, 34, 39, 51);
		titleBar.ButtonPressedBackgroundColor = ColorHelper.FromArgb(byte.MaxValue, 42, 47, 58);
		nint windowHandle = WindowNative.GetWindowHandle(this);
		double num = NativeInput.Dpi(windowHandle);
		CaptionColumn.Width = new GridLength(Math.Max(140.0, (double)titleBar.RightInset / num));
		SetWindowLongPtr(windowHandle, -8, WindowNative.GetWindowHandle(main));
		RectInt32 workArea = DisplayArea.GetFromWindowId(main.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
		int[] windowSize = _store.WindowSize;
		int val;
		if (windowSize != null && windowSize.Length == 2)
		{
			int num2 = windowSize[0];
			val = num2;
		}
		else
		{
			val = (int)(1440.0 * num);
		}
		int num3 = Math.Min(val, workArea.Width - 40);
		windowSize = _store.WindowSize;
		int val2;
		if (windowSize != null && windowSize.Length == 2)
		{
			int num4 = windowSize[1];
			val2 = num4;
		}
		else
		{
			val2 = (int)(880.0 * num);
		}
		int num5 = Math.Min(val2, workArea.Height - 40);
		AppWindow.MoveAndResize(new RectInt32(workArea.X + (workArea.Width - num3) / 2, workArea.Y + (workArea.Height - num5) / 2, num3, num5));
		if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
		{
			overlappedPresenter.PreferredMinimumWidth = (int)(980.0 * num);
			overlappedPresenter.PreferredMinimumHeight = (int)(560.0 * num);
		}
		string kindFilter = _store.KindFilter;
		_kind = (((kindFilter == "Props" || kindFilter == "Entities") ? true : false) ? _store.KindFilter : "All");
		KindAll.IsChecked = _kind == "All";
		KindProps.IsChecked = _kind == "Props";
		KindEntities.IsChecked = _kind == "Entities";
		SmallCards.IsChecked = _store.SmallCards;
		LargeCards.IsChecked = !_store.SmallCards;
		Cards.Loaded += (object _, RoutedEventArgs _) =>
		{
			ApplyCardSize();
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
		AddAccelerator(VirtualKey.F, VirtualKeyModifiers.Control, () =>
		{
			SearchBox.Focus(FocusState.Keyboard);
			SearchBox.SelectAll();
		});
		AddAccelerator(VirtualKey.L, VirtualKeyModifiers.Control, () =>
		{
			SearchBox.Focus(FocusState.Keyboard);
		});
		CompositionTarget.Rendering += OnRendering;
		Closed += OnClosed;
		ResultCount.Text = Loc.T("Reading the game's catalog…");
		LoadAsync();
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

	private void AddAccelerator(VirtualKey key, VirtualKeyModifiers modifiers, Action action)
	{
		KeyboardAccelerator keyboardAccelerator = new KeyboardAccelerator
		{
			Key = key,
			Modifiers = modifiers
		};
		keyboardAccelerator.Invoked += (KeyboardAccelerator _, KeyboardAcceleratorInvokedEventArgs e) =>
		{
			action();
			e.Handled = true;
		};
		Root.KeyboardAccelerators.Add(keyboardAccelerator);
	}

	private async Task LoadAsync()
	{
		try
		{
			_all = await Task.Run(() => LibraryCatalog.Build(_index));
		}
		catch (Exception ex)
		{
			ResultCount.Text = Loc.F("The catalog could not be read: {0}", ex.Message);
			return;
		}
		if (_closed)
		{
			return;
		}
		_byPath = new Dictionary<string, LibraryItem>(StringComparer.OrdinalIgnoreCase);
		foreach (LibraryItem item in _all)
		{
			_byPath.TryAdd(item.Key, item);
		}
		foreach (LibraryFavorite favorite in _store.Favorites)
		{
			if (_byPath.TryGetValue(favorite.Path, out LibraryItem value))
			{
				value.IsFavorite = true;
			}
		}
		BuildNavigation();
		SelectScope(_store.Scope, _store.ScopeValue);
		SearchBox.Focus(FocusState.Programmatic);
	}

	private void BuildNavigation()
	{
		_browse.Clear();
		_browse.Add(new LibraryNavItem("All", Loc.T("Everything"), "\ue8a9"));
		_browse.Add(new LibraryNavItem("Recent", Loc.T("Recently used"), "\ue81c"));
		_browse.Add(new LibraryNavItem("Sounds", Loc.T("Game sounds"), "\ue8d6"));
		_browse.Add(new LibraryNavItem("Effects", Loc.T("Visual effects"), "\ue945"));
		_categories.Clear();
		(string, string)[] categories = LibraryCatalog.Categories;
		for (int i = 0; i < categories.Length; i++)
		{
			var (text, glyph) = categories[i];
			_categories.Add(new LibraryNavItem("Category", Loc.T(text), glyph, text));
		}
		BuildFolders();
		_syncing = true;
		BrowseList.ItemsSource = _browse.ToList();
		CategoryList.ItemsSource = _categories.ToList();
		_syncing = false;
		UpdateCounts();
	}

	private void BuildFolders()
	{
		_folders.Clear();
		_folders.Add(new LibraryNavItem("AllFavorites", Loc.T("All favorites"), "\ue735"));
		foreach (string folder in _store.Folders)
		{
			_folders.Add(new LibraryNavItem("Folder", Loc.T(folder), "\ue8b7", folder));
		}
		bool syncing = _syncing;
		_syncing = true;
		FolderList.ItemsSource = _folders.ToList();
		LibraryNavItem scope = _scope;
		bool flag;
		if (scope != null)
		{
			string kind = scope.Kind;
			if (kind == "Folder" || kind == "AllFavorites")
			{
				flag = true;
				goto IL_00f7;
			}
		}
		flag = false;
		goto IL_00f7;
		IL_00f7:
		if (flag)
		{
			LibraryNavItem libraryNavItem = _folders.FirstOrDefault((LibraryNavItem f) => f.Kind == scope.Kind && f.Value == scope.Value);
			if (libraryNavItem != null)
			{
				FolderList.SelectedItem = libraryNavItem;
				_scope = libraryNavItem;
			}
		}
		_syncing = syncing;
	}

	private bool Matches(LibraryItem item)
	{
		string kind = _kind;
		if (!(kind == "Props"))
		{
			if (kind == "Entities")
			{
				return item.IsEntity;
			}
			return true;
		}
		return !item.IsEntity;
	}

	private void UpdateCounts()
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>();
		int num = 0;
		foreach (LibraryItem item in _all)
		{
			if (Matches(item))
			{
				num++;
				dictionary[item.Category] = dictionary.GetValueOrDefault(item.Category) + 1;
			}
		}
		foreach (LibraryNavItem item2 in _browse)
		{
			string kind = item2.Kind;
			if ((!(kind == "Sounds") && !(kind == "Effects")) || 1 == 0)
			{
				item2.Count = ((item2.Kind == "All") ? num : Enumerable.Count(_store.Recent, (string p) => _byPath.TryGetValue(p, out LibraryItem value) && Matches(value)));
			}
		}
		foreach (LibraryNavItem category in _categories)
		{
			category.Count = dictionary.GetValueOrDefault(category.Value);
		}
		foreach (LibraryNavItem nav in _folders)
		{
			nav.Count = ((nav.Kind == "AllFavorites") ? _store.Favorites.Select((LibraryFavorite f) => f.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() : Enumerable.Count(_store.Favorites, (LibraryFavorite f) => f.Folder == nav.Value));
		}
	}

	private void SelectScope(string kind, string? value)
	{
		LibraryNavItem libraryNavItem = _browse.Concat(_folders).Concat(_categories).FirstOrDefault((LibraryNavItem n) => n.Kind == kind && n.Value == value) ?? _browse[0];
		_syncing = true;
		BrowseList.SelectedItem = (_browse.Contains(libraryNavItem) ? libraryNavItem : null);
		FolderList.SelectedItem = (_folders.Contains(libraryNavItem) ? libraryNavItem : null);
		CategoryList.SelectedItem = (_categories.Contains(libraryNavItem) ? libraryNavItem : null);
		_syncing = false;
		_scope = libraryNavItem;
		ScopeTitle.Text = libraryNavItem.Title;
		ShowSoundsPage(libraryNavItem.Kind == "Sounds");
		ShowEffectsPage(libraryNavItem.Kind == "Effects");
		string kind2 = libraryNavItem.Kind;
		if ((!(kind2 == "Sounds") && !(kind2 == "Effects")) || 1 == 0)
		{
			Refresh();
		}
	}

	private void OnNavSelected(object sender, SelectionChangedEventArgs e)
	{
		if (!_syncing && sender is ListView { SelectedItem: LibraryNavItem selectedItem })
		{
			_folderFilter = null;
			SelectScope(selectedItem.Kind, selectedItem.Value);
			_store.Scope = selectedItem.Kind;
			_store.ScopeValue = selectedItem.Value;
		}
	}

	private void OnKindFilter(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: string tag })
		{
			_kind = tag;
			_store.KindFilter = tag;
			KindAll.IsChecked = tag == "All";
			KindProps.IsChecked = tag == "Props";
			KindEntities.IsChecked = tag == "Entities";
			UpdateCounts();
			Refresh();
		}
	}

	private void OnSortChanged(object sender, SelectionChangedEventArgs e)
	{
		Refresh();
	}

	private async void OnSearchChanged(object sender, TextChangedEventArgs e)
	{
		_searchDelay?.Cancel();
		CancellationTokenSource cancellationTokenSource = (_searchDelay = new CancellationTokenSource());
		try
		{
			await Task.Delay(140, cancellationTokenSource.Token);
		}
		catch (TaskCanceledException)
		{
			return;
		}
		Refresh();
	}

	private void OnClearFolderFilter(object sender, RoutedEventArgs e)
	{
		_folderFilter = null;
		Refresh();
	}

	private void OnSameFolder(object sender, RoutedEventArgs e)
	{
		if (_current != null)
		{
			_folderFilter = _current.Folder;
			if (SearchBox.Text.Length > 0)
			{
				SearchBox.Text = "";
			}
			Refresh();
		}
	}

	private async void Refresh()
	{
		LibraryNavItem scope = _scope;
		if (scope == null || _all.Count == 0)
		{
			return;
		}
		int version = ++_refreshVersion;
		string query = SearchBox.Text.Trim();
		string kind = _kind;
		string folder = _folderFilter;
		int sort = SortBox.SelectedIndex;
		IReadOnlyList<LibraryItem> source = scope.Kind switch
		{
			"Recent" => (IReadOnlyList<LibraryItem>)_store.Recent.Select((string p) => _byPath.GetValueOrDefault(p)).OfType<LibraryItem>().ToList(), 
			"AllFavorites" => (from f in _store.Favorites
				orderby f.Added descending
				select _byPath.GetValueOrDefault(f.Path)).OfType<LibraryItem>().Distinct().ToList(), 
			"Folder" => (from f in _store.Favorites
				where f.Folder == scope.Value
				orderby f.Added descending
				select _byPath.GetValueOrDefault(f.Path)).OfType<LibraryItem>().Distinct().ToList(), 
			_ => _all, 
		};
		string category = ((scope.Kind == "Category") ? scope.Value : null);
		List<LibraryItem> list = await Task.Run(() =>
		{
			IEnumerable<LibraryItem> source2 = source.Where((LibraryItem i) => (kind == "All" || kind == "Entities" == i.IsEntity) && (category == null || i.Category == category) && (folder == null || string.Equals(i.Folder, folder, StringComparison.OrdinalIgnoreCase)));
			List<LibraryItem> list2 = ((query.Length > 0) ? LibraryCatalog.Search(source2, query, int.MaxValue) : source2.ToList());
			return sort switch
			{
				1 => list2.OrderBy((LibraryItem i) => i.Name, StringComparer.OrdinalIgnoreCase).ToList(), 
				2 => list2.OrderBy((LibraryItem i) => i.Folder, StringComparer.OrdinalIgnoreCase).ThenBy((LibraryItem i) => i.Name, StringComparer.OrdinalIgnoreCase).ToList(), 
				_ => list2, 
			};
		});
		if (version == _refreshVersion && !_closed)
		{
			_results = list;
			_syncing = true;
			Cards.ItemsSource = list;
			ApplyCardSize();
			if (_current != null && list.Contains(_current))
			{
				Cards.SelectedItem = _current;
			}
			_syncing = false;
			ScopeTitle.Text = scope.Title;
			FolderChip.Visibility = ((folder == null) ? Visibility.Collapsed : Visibility.Visible);
			FolderChipText.Text = folder ?? "";
			string text = kind;
			string text2;
			if (text == "Props")
			{
				text2 = Loc.T("props");
			}
			else
			{
				text2 = ((!(text == "Entities")) ? Loc.T("props and entities") : Loc.T("entities"));
			}
			string value = text2;
			ResultCount.Text = ((query.Length > 0) ? Loc.F("{0:N0} {1} for “{2}”", list.Count, (list.Count == 1) ? Loc.T("match") : Loc.T("matches"), query) : $"{list.Count:N0} {value}");
			ShowEmptyState(list.Count == 0, scope, query);
		}
	}

	private void ShowEmptyState(bool empty, LibraryNavItem scope, string query)
	{
		EmptyState.Visibility = ((!empty) ? Visibility.Collapsed : Visibility.Visible);
		if (empty)
		{
			FontIcon emptyGlyph = EmptyGlyph;
			TextBlock emptyTitle = EmptyTitle;
			TextBlock emptyText = EmptyText;
			string kind = scope.Kind;
			(emptyGlyph.Glyph, emptyTitle.Text, emptyText.Text) = ((query.Length > 0) ? ("\ue721", Loc.T("Nothing found"), Loc.F("Nothing matches “{0}” here. Try fewer or shorter words, another category, or All instead of Props or Entities.", query)) : (kind switch
			{
				"Folder" => ("\ue8b7", Loc.T("This folder is empty"), Loc.T("Drag cards onto it, or use the star and the Favorite menu of any item to keep it here.")), 
				"AllFavorites" => ("\ue734", Loc.T("No favorites yet"), Loc.T("Click the star of a card (or press F) to keep it here, and create folders to sort what you find.")), 
				"Recent" => ("\ue81c", Loc.T("Nothing used yet"), Loc.T("Items you place from the library are listed here, newest first.")), 
				_ => ("\ue721", Loc.T("Nothing here"), Loc.T("This category has no item of the chosen kind.")), 
			}));
		}
	}

	private void OnCardContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
	{
		if (args.Item is LibraryItem item)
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

	private void OnRendering(object? sender, object e)
	{
		if (_closed)
		{
			return;
		}
		try
		{
			UpdateSoundsPage();
			_thumbnails.Pump();
			int pending = _thumbnails.Pending;
			if (pending != _shownPending)
			{
				_shownPending = pending;
				ThumbnailStatus.Text = ((pending > 0) ? Loc.F("Rendering previews · {0}", pending) : "");
			}
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			App.WriteCrash(ex);
		}
	}

	private void OnCardSize(object sender, RoutedEventArgs e)
	{
		_store.SmallCards = sender is FrameworkElement { Tag: string tag } && tag == "Small";
		SmallCards.IsChecked = _store.SmallCards;
		LargeCards.IsChecked = !_store.SmallCards;
		ApplyCardSize();
	}

	private void ApplyCardSize()
	{
		if (Cards.ItemsPanelRoot is ItemsWrapGrid itemsWrapGrid)
		{
			ItemsWrapGrid itemsWrapGrid2 = itemsWrapGrid;
			ItemsWrapGrid itemsWrapGrid3 = itemsWrapGrid;
			if (!_store.SmallCards)
			{
				double itemWidth = 194.0;
				double itemHeight = 200.0;
				itemsWrapGrid2.ItemWidth = itemWidth;
				itemsWrapGrid3.ItemHeight = itemHeight;
			}
			else
			{
				double itemHeight = 150.0;
				double itemWidth = 164.0;
				itemsWrapGrid2.ItemWidth = itemHeight;
				itemsWrapGrid3.ItemHeight = itemWidth;
			}
		}
	}

	private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e)
	{
		if (sender is Grid { DataContext: LibraryItem dataContext } grid && grid.Children.Count > 0 && grid.Children[0] is FrameworkElement thumb)
		{
			HoverAsync(dataContext, thumb, 320);
		}
	}

	private void OnCardPointerExited(object sender, PointerRoutedEventArgs e)
	{
		HideHover();
	}

	private async Task HoverAsync(LibraryItem item, FrameworkElement thumb, int delayMs)
	{
		HideHover();
		if (item.NoPreview || _closed || !(thumb is Grid host))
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
		App.Breadcrumb("library hover preview " + item.Resource.Path);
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
		if (rect.Height <= 38.0)
		{
			return false;
		}
		Canvas.SetLeft(HoverPanel, rect.X);
		Canvas.SetTop(HoverPanel, rect.Y + 30.0);
		HoverPanel.Width = Math.Max(0.0, rect.Width);
		HoverPanel.Height = Math.Max(0.0, rect.Height - 30.0);
		return true;
	}

	private void OnHoverLayerSize(object sender, SizeChangedEventArgs e)
	{
		HoverLayer.Clip = new RectangleGeometry
		{
			Rect = new Rect(0.0, 0.0, e.NewSize.Width, e.NewSize.Height)
		};
	}

	private void HideHover()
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

	private List<LibraryItem> Selection()
	{
		List<LibraryItem> list = Cards.SelectedItems.OfType<LibraryItem>().ToList();
		if (list.Count == 0 && _current != null)
		{
			list.Add(_current);
		}
		return list;
	}

	private void OnCardSelected(object sender, SelectionChangedEventArgs e)
	{
		if (_syncing)
		{
			return;
		}
		List<LibraryItem> list = Cards.SelectedItems.OfType<LibraryItem>().ToList();
		LibraryItem libraryItem = e.AddedItems.OfType<LibraryItem>().LastOrDefault() ?? ((_current != null && list.Contains(_current)) ? _current : list.LastOrDefault());
		if (libraryItem != null)
		{
			if (libraryItem != _current)
			{
				ShowDetails(libraryItem);
			}
			UpdateSelectionNote();
		}
	}

	private async void ShowDetails(LibraryItem item)
	{
		_current = item;
		_appearance = "";
		_entityClass = "";
		NoSelection.Visibility = Visibility.Collapsed;
		DetailsPanel.Visibility = Visibility.Visible;
		DetailName.Text = item.Name;
		DetailKind.Text = item.KindLabel;
		DetailKindBadge.Background = item.KindBrush;
		DetailCategory.Text = item.CategoryLabel;
		DetailPath.Text = item.Resource.Path;
		DetailInfo.Text = "";
		UpdateFavoriteState();
		if (_preview == null)
		{
			_preview = CreatePreview();
		}
		PreviewHint.Text = ((_preview == null) ? Loc.T("3D preview unavailable.") : "");
		_syncing = true;
		AppearanceBox.ItemsSource = null;
		AppearancePanel.Visibility = Visibility.Collapsed;
		_syncing = false;
		_preview?.ShowItem(_index, item.Resource, item.IsEntity, "");
		if (!item.IsEntity)
		{
			return;
		}
		EntityVisual entityVisual = await Task.Run(() => _index.ResolveEntity(item.Resource.Hash, ""));
		if (_current != item || _closed)
		{
			return;
		}
		if ((object)entityVisual == null)
		{
			DetailInfo.Text = Loc.T("This entity template could not be read.");
			return;
		}
		_entityClass = entityVisual.EntityClass;
		string text = _store.Favorites.FirstOrDefault((LibraryFavorite f) => string.Equals(f.Path, item.Key, StringComparison.OrdinalIgnoreCase) && f.Appearance.Length > 0)?.Appearance ?? "";
		_appearance = (entityVisual.Appearances.Contains(text) ? text : entityVisual.Appearance);
		if (_appearance != entityVisual.Appearance)
		{
			_preview?.ShowItem(_index, item.Resource, entity: true, _appearance);
		}
		if (entityVisual.Appearances.Length > 1)
		{
			_syncing = true;
			AppearanceBox.ItemsSource = entityVisual.Appearances.ToList();
			AppearanceBox.SelectedItem = _appearance;
			_syncing = false;
			AppearancePanel.Visibility = Visibility.Visible;
		}
		if (_preview != null)
		{
			DetailInfo.Text = Describe(_preview.Info);
		}
	}

	private string Describe(string previewInfo)
	{
		LibraryItem current = _current;
		if (current == null || !current.IsEntity)
		{
			return previewInfo;
		}
		string text = ((_entityClass.Length > 0) ? _entityClass : "Entity");
		if (_current.Resource.Path.Contains("\\devices\\doors\\", StringComparison.OrdinalIgnoreCase))
		{
			text += Loc.T(" · placed as a door element");
		}
		if (previewInfo.Length <= 0)
		{
			return text;
		}
		return text + "\n" + previewInfo;
	}

	private AssetPreview? CreatePreview()
	{
		try
		{
			AssetPreview preview = new AssetPreview(PreviewPanel)
			{
				Active = true
			};
			preview.InfoChanged += () =>
			{
				DetailInfo.Text = Describe(preview.Info);
				if (_current != null)
				{
					MeshAsset mesh = preview.Mesh;
					if ((object)mesh != null)
					{
						MeshPart[] parts = mesh.Parts;
						if (parts != null && parts.Length == 0 && !preview.Info.StartsWith("Loading", StringComparison.Ordinal))
						{
							PreviewHint.Text = Loc.T("Nothing to draw: this entity has no mesh.");
							return;
						}
					}
				}
				PreviewHint.Text = (preview.Info.StartsWith("No preview", StringComparison.Ordinal) ? preview.Info : "");
			};
			return preview;
		}
		catch (Exception ex)
		{
			DetailInfo.Text = Loc.F("Preview unavailable: {0}", ex.Message);
			return null;
		}
	}

	private void OnAppearanceChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_syncing)
		{
			LibraryItem current = _current;
			if (current != null && current.IsEntity && AppearanceBox.SelectedItem is string appearance)
			{
				_appearance = appearance;
				_preview?.ShowItem(_index, current.Resource, entity: true, appearance);
			}
		}
	}

	private void OnSpin(object sender, RoutedEventArgs e)
	{
		if (_preview != null)
		{
			_preview.Spin = ((SpinButton.IsChecked == true) ? 0.35f : 0f);
		}
	}

	private void OnResetPreview(object sender, RoutedEventArgs e)
	{
		LibraryItem current = _current;
		if (current != null)
		{
			_preview?.ShowItem(_index, current.Resource, current.IsEntity, _appearance, 1024, quick: true, 0.85f);
		}
	}

	private void OnCopyPath(object sender, RoutedEventArgs e)
	{
		if (_current != null)
		{
			DataPackage dataPackage = new DataPackage();
			dataPackage.SetText(_current.Resource.Path);
			Clipboard.SetContent(dataPackage);
			StatusText.Text = Loc.F("Copied {0}", _current.Resource.Path);
		}
	}

	private void UpdateSelectionNote()
	{
		int count = Cards.SelectedItems.Count;
		SelectionNote.Visibility = ((count <= 1) ? Visibility.Collapsed : Visibility.Visible);
		SelectionNote.Text = Loc.F("{0} items selected: the star, the Favorite menu and dragging apply to all of them.", count);
	}

	private void OnPlace(object sender, RoutedEventArgs e)
	{
		Place(inFront: false);
	}

	private void OnPlaceInFront(object sender, RoutedEventArgs e)
	{
		Place(inFront: true);
	}

	private void OnCardDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
	{
		if ((e.OriginalSource as FrameworkElement)?.DataContext is LibraryItem libraryItem && libraryItem != _current)
		{
			ShowDetails(libraryItem);
		}
		Place(inFront: true);
	}

	private void Place(bool inFront)
	{
		LibraryItem current = _current;
		if (current == null)
		{
			return;
		}
		string text = _main.PlaceFromLibrary(current.Resource, current.IsEntity, current.IsEntity ? _appearance : "", inFront);
		if (text == null)
		{
			StatusText.Text = Loc.F("Nothing was placed: {0}", _main.LibraryStatus());
			return;
		}
		_store.Touch(current.Key);
		UpdateCounts();
		StatusText.Text = text;
		if (!inFront)
		{
			_main.Activate();
		}
	}

	private void SetFavorite(IReadOnlyList<LibraryItem> items, bool favorite, string? folder = null)
	{
		foreach (LibraryItem item in items)
		{
			if (favorite)
			{
				_store.Add(item.Key, folder ?? DefaultFolder, (item == _current && item.IsEntity) ? _appearance : "");
			}
			else
			{
				_store.Remove(item.Key, folder);
			}
			item.IsFavorite = _store.IsFavorite(item.Key);
		}
		UpdateCounts();
		UpdateFavoriteState();
		TextBlock statusText = StatusText;
		string text;
		if (favorite)
		{
			text = Loc.F("{0} added to {1}.", Describe(items), folder ?? DefaultFolder);
		}
		else
		{
			text = ((folder == null) ? Loc.F("{0} removed from the favorites.", Describe(items)) : Loc.F("{0} removed from {1}.", Describe(items), folder));
		}
		statusText.Text = text;
	}

	private static string Describe(IReadOnlyList<LibraryItem> items)
	{
		if (items.Count != 1)
		{
			return Loc.F("{0} items", items.Count);
		}
		return items[0].Name;
	}

	private void ToggleFavorite(IReadOnlyList<LibraryItem> items)
	{
		if (items.Count != 0)
		{
			LibraryNavItem scope = _scope;
			string folder = ((scope != null && scope.Kind == "Folder") ? DefaultFolder : null);
			bool flag = items.All((LibraryItem i) => (folder != null) ? _store.IsIn(i.Key, folder) : i.IsFavorite);
			SetFavorite(items, !flag, folder);
		}
	}

	private void OnCardStar(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { Tag: LibraryItem tag })
		{
			List<LibraryItem> list = Cards.SelectedItems.OfType<LibraryItem>().ToList();
			List<LibraryItem> list2;
			if (!list.Contains(tag))
			{
				int num = 1;
				list2 = new List<LibraryItem>(num);
				CollectionsMarshal.SetCount(list2, num);
				CollectionsMarshal.AsSpan(list2)[0] = tag;
			}
			else
			{
				list2 = list;
			}
			ToggleFavorite(list2);
		}
	}

	private void UpdateFavoriteState()
	{
		LibraryItem item = _current;
		if (item != null)
		{
			List<string> list = (from f in _store.Favorites
				where string.Equals(f.Path, item.Key, StringComparison.OrdinalIgnoreCase)
				select f.Folder).Distinct().ToList();
			FavoriteGlyph.Glyph = ((list.Count > 0) ? "\ue735" : "\ue734");
			FavoriteGlyph.Foreground = (Brush)Application.Current.Resources[(list.Count > 0) ? "AccentBrush" : "TextPrimaryBrush"];
			TextBlock favoriteText = FavoriteText;
			int count = list.Count;
			favoriteText.Text = count switch
			{
				0 => Loc.T("Favorite"), 
				1 => Loc.T("In 1 folder"), 
				_ => Loc.F("In {0} folders", count), 
			};
			FolderChips.ItemsSource = list;
		}
	}

	private void OnFavoriteMenuOpening(object? sender, object e)
	{
		FavoriteMenu.Items.Clear();
		List<LibraryItem> items = Selection();
		if (items.Count == 0)
		{
			return;
		}
		foreach (string folder in _store.Folders)
		{
			bool inside = items.All((LibraryItem i) => _store.IsIn(i.Key, folder));
			ToggleMenuFlyoutItem toggleMenuFlyoutItem = new ToggleMenuFlyoutItem
			{
				Text = folder,
				IsChecked = inside,
				Icon = new FontIcon
				{
					Glyph = "\ue8b7"
				}
			};
			toggleMenuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				SetFavorite(items, !inside, folder);
			};
			FavoriteMenu.Items.Add(toggleMenuFlyoutItem);
		}
		FavoriteMenu.Items.Add(new MenuFlyoutSeparator());
		MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
		{
			Text = Loc.T("New folder…"),
			Icon = new FontIcon
			{
				Glyph = "\ue8f4"
			}
		};
		menuFlyoutItem.Click += async (object _, RoutedEventArgs _) =>
		{
			string text = await AskName(Loc.T("New folder"), "", "Create");
			if (text != null && _store.AddFolder(text))
			{
				BuildFolders();
				SetFavorite(items, favorite: true, text);
			}
		};
		FavoriteMenu.Items.Add(menuFlyoutItem);
		if (items.Any((LibraryItem i) => i.IsFavorite))
		{
			MenuFlyoutItem menuFlyoutItem2 = new MenuFlyoutItem
			{
				Text = Loc.T("Remove from every folder"),
				Icon = new FontIcon
				{
					Glyph = "\ue74d"
				}
			};
			menuFlyoutItem2.Click += (object _, RoutedEventArgs _) =>
			{
				SetFavorite(items, favorite: false);
			};
			FavoriteMenu.Items.Add(menuFlyoutItem2);
		}
	}

	private void OnNewFolderOpened(object? sender, object e)
	{
		NewFolderName.Text = "";
		NewFolderName.Focus(FocusState.Programmatic);
	}

	private void OnNewFolderKey(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter)
		{
			CreateFolder();
			e.Handled = true;
		}
	}

	private void OnCreateFolder(object sender, RoutedEventArgs e)
	{
		CreateFolder();
	}

	private void CreateFolder()
	{
		string text = NewFolderName.Text.Trim();
		if (!_store.AddFolder(text))
		{
			NewFolderName.PlaceholderText = ((text.Length == 0) ? Loc.T("Type a name") : Loc.T("That folder already exists"));
			NewFolderName.Text = "";
			return;
		}
		NewFolderFlyout.Hide();
		BuildFolders();
		UpdateCounts();
		StatusText.Text = Loc.F("Folder {0} created. Drag cards onto it to fill it.", text);
	}

	private void OnFolderRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		if (!((e.OriginalSource as FrameworkElement)?.DataContext is LibraryNavItem { Kind: "Folder" } libraryNavItem))
		{
			return;
		}
		string folder = libraryNavItem.Value;
		if (folder == null)
		{
			return;
		}
		MenuFlyout menuFlyout = new MenuFlyout();
		MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
		{
			Text = Loc.T("Rename…"),
			Icon = new FontIcon
			{
				Glyph = "\ue8ac"
			}
		};
		menuFlyoutItem.Click += async (object _, RoutedEventArgs _) =>
		{
			string text = await AskName(Loc.T("Rename folder"), folder, "Rename");
			if (text != null)
			{
				_store.RenameFolder(folder, text);
				if (_scope?.Value == folder)
				{
					_scope = new LibraryNavItem("Folder", text.Trim(), "\ue8b7", text.Trim());
					_store.ScopeValue = text.Trim();
				}
				BuildFolders();
				UpdateCounts();
				if (_scope?.Kind == "Folder")
				{
					ScopeTitle.Text = _scope.Title;
				}
			}
		};
		MenuFlyoutItem menuFlyoutItem2 = new MenuFlyoutItem
		{
			Text = Loc.T("Delete folder"),
			Icon = new FontIcon
			{
				Glyph = "\ue74d"
			}
		};
		menuFlyoutItem2.Click += async (object _, RoutedEventArgs _) =>
		{
			int num = Enumerable.Count(_store.Favorites, (LibraryFavorite f) => f.Folder == folder);
			bool flag = num > 0;
			if (flag)
			{
				flag = !(await Confirm(Loc.F("Delete {0}?", folder), Loc.F("Its {0} favorite{1} will be removed from this folder (the game files are not touched).", num, (num == 1) ? "" : "s"), "Delete"));
			}
			if (!flag)
			{
				_store.DeleteFolder(folder);
				foreach (LibraryItem item in _all.Where((LibraryItem i) => i.IsFavorite))
				{
					item.IsFavorite = _store.IsFavorite(item.Key);
				}
				BuildFolders();
				UpdateCounts();
				UpdateFavoriteState();
				if (_scope?.Value == folder)
				{
					SelectScope("AllFavorites", null);
				}
			}
		};
		menuFlyout.Items.Add(menuFlyoutItem);
		menuFlyout.Items.Add(menuFlyoutItem2);
		menuFlyout.ShowAt((FrameworkElement)e.OriginalSource, e.GetPosition((FrameworkElement)e.OriginalSource));
		e.Handled = true;
	}

	private async Task<string?> AskName(string title, string initial, string action)
	{
		TextBox box = new TextBox
		{
			Text = initial,
			PlaceholderText = Loc.T("Folder name")
		};
		box.SelectAll();
		return (await new ContentDialog
		{
			Title = title,
			Content = box,
			PrimaryButtonText = action,
			CloseButtonText = Loc.T("Cancel"),
			DefaultButton = ContentDialogButton.Primary,
			XamlRoot = Root.XamlRoot
		}.ShowAsync() == ContentDialogResult.Primary && box.Text.Trim().Length > 0) ? box.Text.Trim() : null;
	}

	private async Task<bool> Confirm(string title, string text, string action)
	{
		return await new ContentDialog
		{
			Title = title,
			Content = text,
			PrimaryButtonText = action,
			CloseButtonText = Loc.T("Cancel"),
			DefaultButton = ContentDialogButton.Close,
			XamlRoot = Root.XamlRoot
		}.ShowAsync() == ContentDialogResult.Primary;
	}

	private void OnCardRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		if (!((e.OriginalSource as FrameworkElement)?.DataContext is LibraryItem item))
		{
			return;
		}
		if (!Cards.SelectedItems.Contains(item))
		{
			Cards.SelectedItems.Clear();
			Cards.SelectedItems.Add(item);
		}
		List<LibraryItem> items = Selection();
		MenuFlyout menu = new MenuFlyout();
		Add(Loc.T("Place in the world"), "\ue710", () =>
		{
			Place(inFront: false);
		});
		Add(Loc.T("Place in front of the camera"), "\ue7b5", () =>
		{
			Place(inFront: true);
		});
		menu.Items.Add(new MenuFlyoutSeparator());
		MenuFlyoutSubItem menuFlyoutSubItem = new MenuFlyoutSubItem
		{
			Text = Loc.T("Add to folder"),
			Icon = new FontIcon
			{
				Glyph = "\ue8b7"
			}
		};
		foreach (string folder in _store.Folders)
		{
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = folder
			};
			menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				SetFavorite(items, favorite: true, folder);
			};
			menuFlyoutSubItem.Items.Add(menuFlyoutItem);
		}
		menu.Items.Add(menuFlyoutSubItem);
		LibraryNavItem scope = _scope;
		if (scope != null && scope.Kind == "Folder")
		{
			string current = scope.Value;
			if (current != null)
			{
				Add(Loc.F("Remove from {0}", current), "\ue74d", () =>
				{
					SetFavorite(items, favorite: false, current);
					Refresh();
				});
				goto IL_0242;
			}
		}
		if (items.Any((LibraryItem i) => i.IsFavorite))
		{
			Add(Loc.T("Remove from every folder"), "\ue74d", () =>
			{
				SetFavorite(items, favorite: false);
			});
		}
		goto IL_0242;
		IL_0242:
		menu.Items.Add(new MenuFlyoutSeparator());
		Add(Loc.T("Show the same folder"), "\ue8b7", () =>
		{
			OnSameFolder(this, new RoutedEventArgs());
		});
		Add(Loc.T("Copy path"), "\ue8c8", () =>
		{
			OnCopyPath(this, new RoutedEventArgs());
		});
		menu.ShowAt((FrameworkElement)e.OriginalSource, e.GetPosition((FrameworkElement)e.OriginalSource));
		e.Handled = true;
		void Add(string text, string glyph, Action action, bool enabled = true)
		{
			MenuFlyoutItem menuFlyoutItem2 = new MenuFlyoutItem
			{
				Text = text,
				Icon = new FontIcon
				{
					Glyph = glyph
				},
				IsEnabled = enabled
			};
			menuFlyoutItem2.Click += (object _, RoutedEventArgs _) =>
			{
				action();
			};
			menu.Items.Add(menuFlyoutItem2);
		}
	}

	private void OnCardsKey(object sender, KeyRoutedEventArgs e)
	{
		switch (e.Key)
		{
		default:
			return;
		case VirtualKey.Enter:
			Place(inFront: true);
			break;
		case VirtualKey.F:
			ToggleFavorite(Selection());
			break;
		case VirtualKey.Delete:
		{
			LibraryNavItem scope = _scope;
			if (scope != null && scope.Kind == "Folder")
			{
				string value = scope.Value;
				if (value != null)
				{
					SetFavorite(Selection(), favorite: false, value);
					Refresh();
					break;
				}
				return;
			}
			return;
		}
		}
		e.Handled = true;
	}

	private void OnSearchKey(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Escape && SearchBox.Text.Length > 0)
		{
			SearchBox.Text = "";
			e.Handled = true;
			return;
		}
		VirtualKey key = e.Key;
		bool flag = ((key == VirtualKey.Enter || key == VirtualKey.Down) ? true : false);
		if (flag && _results.Count > 0)
		{
			if (Cards.SelectedItems.Count == 0)
			{
				Cards.SelectedIndex = 0;
			}
			(Cards.ContainerFromIndex(Math.Max(0, Cards.SelectedIndex)) as Control)?.Focus(FocusState.Keyboard);
			e.Handled = true;
		}
	}

	private void OnCardsDragStarting(object sender, DragItemsStartingEventArgs e)
	{
		Dragged = e.Items.OfType<LibraryItem>().ToList();
		if (Dragged.Count == 0)
		{
			e.Cancel = true;
			return;
		}
		App.Breadcrumb($"drag {Dragged.Count} asset(s) from the library");
		e.Data.SetText("ncwe-library\n" + string.Join("\n", Dragged.Select((LibraryItem i) => i.Key)));
		e.Data.RequestedOperation = DataPackageOperation.Copy;
		StatusText.Text = Loc.F("Drop on a favorite folder to keep {0}, or into the world to place {1} there.", Describe(Dragged), (Dragged.Count == 1) ? Loc.T("it") : Loc.T("them"));
	}

	private void OnNavDragOver(object sender, DragEventArgs e)
	{
		if (Dragged.Count != 0 && sender is FrameworkElement { Tag: LibraryNavItem { CanDrop: not false } tag })
		{
			e.AcceptedOperation = DataPackageOperation.Copy;
			e.DragUIOverride.Caption = Loc.F("Add to {0}", (tag.Kind == "Folder") ? tag.Title : Loc.T(_store.Folders[0]));
			e.DragUIOverride.IsGlyphVisible = false;
		}
	}

	private void OnNavDrop(object sender, DragEventArgs e)
	{
		if (Dragged.Count != 0 && sender is FrameworkElement { Tag: LibraryNavItem { CanDrop: not false } tag })
		{
			SetFavorite(Dragged, favorite: true, (tag.Kind == "Folder") ? tag.Value : _store.Folders[0]);
			Dragged = Array.Empty<LibraryItem>();
		}
	}

	internal void Dropped(LibraryItem item, string? placed)
	{
		if (placed != null)
		{
			_store.Touch(item.Key);
			UpdateCounts();
			StatusText.Text = placed;
			Dragged = Array.Empty<LibraryItem>();
		}
	}

	internal string AppearanceFor(LibraryItem item)
	{
		if (item != _current)
		{
			return "";
		}
		return _appearance;
	}

	internal object State()
	{
		int count = _all.Count;
		string scope = _scope?.Kind;
		string? scopeValue = _scope?.Value;
		string kind = _kind;
		string text = SearchBox.Text;
		string? folderFilter = _folderFilter;
		int count2 = _results.Count;
		var first = (from i in _results.Take(12)
			select new
			{
				Name = i.Name,
				path = i.Key,
				IsEntity = i.IsEntity,
				Category = i.Category,
				IsFavorite = i.IsFavorite,
				thumbnail = ((object)i.Thumbnail != null),
				NoPreview = i.NoPreview
			}).ToArray();
		string hovered = _hoverItem?.Key;
		bool hoverShown = HoverPanel.Opacity > 0.0;
		string current = _current?.Key;
		string appearance = _appearance;
		int appearances = ((AppearanceBox.ItemsSource is List<string> list) ? list.Count : 0);
		string preview = _preview?.Info;
		int pending = _thumbnails.Pending;
		var folders = _store.Folders.Select((string f) => new
		{
			name = f,
			count = Enumerable.Count(_store.Favorites, (LibraryFavorite x) => x.Folder == f)
		}).ToArray();
		string[] recent = _store.Recent.Take(10).ToArray();
		string text2 = StatusText.Text;
		bool empty = EmptyState.Visibility == Visibility.Visible;
		int valueOrDefault = (_preview?.Mesh?.Parts.Length).GetValueOrDefault();
		AssetPreview? preview2 = _preview;
		int? num;
		if (preview2 == null)
		{
			num = null;
		}
		else
		{
			MeshAsset? mesh = preview2.Mesh;
			if ((object)mesh == null)
			{
				num = null;
			}
			else
			{
				IReadOnlyList<SurfaceTexture?>? partTextures = mesh.PartTextures;
				num = ((partTextures != null) ? new int?(Enumerable.Count(partTextures, (SurfaceTexture t) => (object)t != null)) : ((int?)null));
			}
		}
		int? num2 = num;
		return new
		{
			ok = true,
			items = count,
			scope = scope,
			scopeValue = scopeValue,
			kind = kind,
			query = text,
			folderFilter = folderFilter,
			results = count2,
			first = first,
			hovered = hovered,
			hoverShown = hoverShown,
			current = current,
			appearance = appearance,
			appearances = appearances,
			preview = preview,
			pendingThumbnails = pending,
			folders = folders,
			recent = recent,
			status = text2,
			empty = empty,
			previewParts = valueOrDefault,
			previewTextured = num2.GetValueOrDefault(),
			surfaceErrors = _index.SurfaceErrors.TakeLast(6).ToArray(),
			entityErrors = _index.EntityErrors.TakeLast(4).ToArray(),
			sounds = SoundsState(),
			effects = EffectsState()
		};
	}

	internal void Automate(string action, string? value, int index)
	{
		switch (action)
		{
		case "search":
			SearchBox.Text = value ?? "";
			_searchDelay?.Cancel();
			Refresh();
			break;
		case "kind":
			OnKindFilter(new Button
			{
				Tag = value
			}, new RoutedEventArgs());
			break;
		case "scope":
			_folderFilter = null;
			SelectScope(value ?? "All", null);
			break;
		case "category":
			_folderFilter = null;
			SelectScope("Category", value);
			break;
		case "folder":
			_folderFilter = null;
			SelectScope("Folder", value);
			break;
		case "select":
			if (index >= 0 && index < _results.Count)
			{
				Cards.SelectedItems.Clear();
				Cards.SelectedItem = _results[index];
				Cards.ScrollIntoView(_results[index]);
			}
			break;
		case "favorite":
			ToggleFavorite(Selection());
			break;
		case "add-to":
			if (value != null)
			{
				SetFavorite(Selection(), favorite: true, value);
			}
			break;
		case "new-folder":
			if (value != null && _store.AddFolder(value))
			{
				BuildFolders();
				UpdateCounts();
			}
			break;
		case "rename-folder":
		{
			string[] array = value?.Split('|');
			if (array != null && array.Length == 2)
			{
				string text = array[0];
				string to = array[1];
				_store.RenameFolder(text, to);
				BuildFolders();
				UpdateCounts();
			}
			break;
		}
		case "delete-folder":
			if (value == null)
			{
				break;
			}
			_store.DeleteFolder(value);
			foreach (LibraryItem item in _all.Where((LibraryItem i) => i.IsFavorite))
			{
				item.IsFavorite = _store.IsFavorite(item.Key);
			}
			BuildFolders();
			UpdateCounts();
			break;
		case "appearance":
			if (value != null && AppearanceBox.ItemsSource is List<string> list && list.Contains(value))
			{
				AppearanceBox.SelectedItem = value;
			}
			break;
		case "same-folder":
			OnSameFolder(this, new RoutedEventArgs());
			break;
		case "sounds-search":
			SearchSounds(value ?? "");
			break;
		case "effects-search":
			SearchEffects(value ?? "");
			break;
		case "effects-select":
			SelectEffect(index);
			break;
		case "effects-capture":
			if (value != null)
			{
				(byte[], int, int)? tuple = CaptureEffect();
				if (tuple.HasValue)
				{
					(byte[], int, int) valueOrDefault = tuple.GetValueOrDefault();
					Automation.WritePng(value, valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
				}
			}
			break;
		case "sounds-play":
			if (index >= 0 && index < _soundResults.Count)
			{
				ToggleSound(_soundResults[index]);
			}
			break;
		case "place":
			Place(index > 0);
			break;
		case "small":
			OnCardSize(new Button
			{
				Tag = ((value == "true") ? "Small" : "Large")
			}, new RoutedEventArgs());
			break;
		case "sort":
			SortBox.SelectedIndex = Math.Clamp(index, 0, 2);
			break;
		case "hover":
			if (index >= 0 && index < _results.Count && Cards.ContainerFromIndex(index) is GridViewItem { ContentTemplateRoot: Grid contentTemplateRoot } && contentTemplateRoot.Children[0] is FrameworkElement thumb)
			{
				HoverAsync(_results[index], thumb, 0);
			}
			else
			{
				HideHover();
			}
			break;
		default:
			throw new ArgumentException("Unknown library action " + action);
		}
	}

	private void OnClosed(object sender, WindowEventArgs args)
	{
		DisposeEffects();
		_closed = true;
		CompositionTarget.Rendering -= OnRendering;
		SizeInt32 size = AppWindow.Size;
		_store.WindowSize = new int[2] { size.Width, size.Height };
		_store.Save();
		_preview?.Dispose();
		_preview = null;
		_hoverDelay?.Cancel();
		_hover?.Dispose();
		_hover = null;
		_thumbnails.Dispose();
		Dragged = Array.Empty<LibraryItem>();
		_main.LibraryClosed(this);
	}

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", ExactSpelling = true)]
	[LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
	private static extern nint SetWindowLongPtr(nint window, int index, nint value);

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///Library/LibraryWindow.xaml");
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
			Root = target.As<Grid>();
			break;
		case 4:
		{
			Grid grid2 = target.As<Grid>();
			grid2.DragOver += OnNavDragOver;
			grid2.Drop += OnNavDrop;
			break;
		}
		case 8:
			StatusText = target.As<TextBlock>();
			break;
		case 9:
			ThumbnailStatus = target.As<TextBlock>();
			break;
		case 10:
			SoundsPage = target.As<Grid>();
			break;
		case 11:
			EffectsPage = target.As<Grid>();
			break;
		case 12:
			EffectPlaceButton = target.As<Button>();
			EffectPlaceButton.Click += OnEffectPlace;
			break;
		case 13:
			EffectSoundsBox = target.As<CheckBox>();
			break;
		case 14:
			EffectName = target.As<TextBlock>();
			break;
		case 15:
			EffectInfo = target.As<TextBlock>();
			break;
		case 16:
			EffectPath = target.As<TextBox>();
			break;
		case 17:
			EffectPanel = target.As<SwapChainPanel>();
			break;
		case 18:
			EffectPanelHint = target.As<TextBlock>();
			break;
		case 19:
			target.As<Button>().Click += OnEffectRestart;
			break;
		case 20:
			EffectPauseButton = target.As<ToggleButton>();
			EffectPauseButton.Click += OnEffectPause;
			break;
		case 21:
			EffectList = target.As<ListView>();
			EffectList.SelectionChanged += OnEffectSelected;
			EffectList.DoubleTapped += OnEffectDoubleTapped;
			break;
		case 22:
			EffectsMessage = target.As<StackPanel>();
			break;
		case 23:
			EffectsMessageText = target.As<TextBlock>();
			break;
		case 29:
			EffectResultCount = target.As<TextBlock>();
			break;
		case 30:
			EffectSearchBox = target.As<TextBox>();
			EffectSearchBox.TextChanged += OnEffectSearchChanged;
			EffectSearchBox.KeyDown += OnEffectSearchKey;
			break;
		case 31:
			EffectKindAll = target.As<ToggleButton>();
			EffectKindAll.Click += OnEffectKind;
			break;
		case 32:
			EffectKindEffects = target.As<ToggleButton>();
			EffectKindEffects.Click += OnEffectKind;
			break;
		case 33:
			EffectKindSystems = target.As<ToggleButton>();
			EffectKindSystems.Click += OnEffectKind;
			break;
		case 34:
			SoundList = target.As<ListView>();
			SoundList.ItemClick += OnSoundItemClick;
			SoundList.KeyDown += OnSoundListKey;
			break;
		case 35:
			SoundsMessage = target.As<StackPanel>();
			break;
		case 36:
			SoundsMessageText = target.As<TextBlock>();
			break;
		case 42:
			SoundResultCount = target.As<TextBlock>();
			break;
		case 43:
			SoundSearchBox = target.As<TextBox>();
			SoundSearchBox.TextChanged += OnSoundSearchChanged;
			SoundSearchBox.KeyDown += OnSoundSearchKey;
			break;
		case 44:
			SoundTagBox = target.As<ComboBox>();
			SoundTagBox.SelectionChanged += OnSoundTagChanged;
			break;
		case 45:
			SoundStopButton = target.As<Button>();
			SoundStopButton.Click += OnSoundStop;
			break;
		case 46:
			DetailsPanel = target.As<ScrollViewer>();
			break;
		case 47:
			NoSelection = target.As<StackPanel>();
			break;
		case 48:
			AppearancePanel = target.As<StackPanel>();
			break;
		case 49:
			SelectionNote = target.As<TextBlock>();
			break;
		case 50:
			PlaceButton = target.As<Button>();
			PlaceButton.Click += OnPlace;
			break;
		case 51:
			PlaceFrontButton = target.As<Button>();
			PlaceFrontButton.Click += OnPlaceInFront;
			break;
		case 52:
			FolderChips = target.As<ItemsControl>();
			break;
		case 56:
			FavoriteButton = target.As<DropDownButton>();
			break;
		case 57:
			target.As<Button>().Click += OnSameFolder;
			break;
		case 58:
			FavoriteGlyph = target.As<FontIcon>();
			break;
		case 59:
			FavoriteText = target.As<TextBlock>();
			break;
		case 60:
			FavoriteMenu = target.As<MenuFlyout>();
			FavoriteMenu.Opening += OnFavoriteMenuOpening;
			break;
		case 61:
			AppearanceBox = target.As<ComboBox>();
			AppearanceBox.SelectionChanged += OnAppearanceChanged;
			break;
		case 62:
			DetailName = target.As<TextBlock>();
			break;
		case 63:
			DetailInfo = target.As<TextBlock>();
			break;
		case 64:
			DetailPath = target.As<TextBox>();
			break;
		case 65:
			target.As<Button>().Click += OnCopyPath;
			break;
		case 66:
			DetailKindBadge = target.As<Border>();
			break;
		case 67:
			DetailCategory = target.As<TextBlock>();
			break;
		case 68:
			DetailKind = target.As<TextBlock>();
			break;
		case 69:
			PreviewPanel = target.As<SwapChainPanel>();
			break;
		case 70:
			PreviewHint = target.As<TextBlock>();
			break;
		case 71:
			SpinButton = target.As<ToggleButton>();
			SpinButton.Click += OnSpin;
			break;
		case 72:
			target.As<Button>().Click += OnResetPreview;
			break;
		case 73:
			Cards = target.As<GridView>();
			Cards.DragItemsStarting += OnCardsDragStarting;
			Cards.SelectionChanged += OnCardSelected;
			Cards.DoubleTapped += OnCardDoubleTapped;
			Cards.RightTapped += OnCardRightTapped;
			Cards.ContainerContentChanging += OnCardContainerChanging;
			Cards.KeyDown += OnCardsKey;
			break;
		case 74:
			HoverLayer = target.As<Canvas>();
			HoverLayer.SizeChanged += OnHoverLayerSize;
			break;
		case 75:
			EmptyState = target.As<StackPanel>();
			break;
		case 76:
			EmptyGlyph = target.As<FontIcon>();
			break;
		case 77:
			EmptyTitle = target.As<TextBlock>();
			break;
		case 78:
			EmptyText = target.As<TextBlock>();
			break;
		case 79:
			HoverPanel = target.As<SwapChainPanel>();
			break;
		case 81:
		{
			Grid grid = target.As<Grid>();
			grid.PointerEntered += OnCardPointerEntered;
			grid.PointerExited += OnCardPointerExited;
			break;
		}
		case 87:
			target.As<Button>().Click += OnCardStar;
			break;
		case 91:
			ScopeTitle = target.As<TextBlock>();
			break;
		case 92:
			FolderChip = target.As<Button>();
			FolderChip.Click += OnClearFolderFilter;
			break;
		case 93:
			ResultCount = target.As<TextBlock>();
			break;
		case 94:
			SmallCards = target.As<ToggleButton>();
			SmallCards.Click += OnCardSize;
			break;
		case 95:
			LargeCards = target.As<ToggleButton>();
			LargeCards.Click += OnCardSize;
			break;
		case 96:
			FolderChipText = target.As<TextBlock>();
			break;
		case 97:
			SearchBox = target.As<TextBox>();
			SearchBox.TextChanged += OnSearchChanged;
			SearchBox.KeyDown += OnSearchKey;
			break;
		case 98:
			SortBox = target.As<ComboBox>();
			SortBox.SelectionChanged += OnSortChanged;
			break;
		case 99:
			KindAll = target.As<ToggleButton>();
			KindAll.Click += OnKindFilter;
			break;
		case 100:
			KindProps = target.As<ToggleButton>();
			KindProps.Click += OnKindFilter;
			break;
		case 101:
			KindEntities = target.As<ToggleButton>();
			KindEntities.Click += OnKindFilter;
			break;
		case 102:
			BrowseList = target.As<ListView>();
			BrowseList.SelectionChanged += OnNavSelected;
			break;
		case 103:
			FolderList = target.As<ListView>();
			FolderList.SelectionChanged += OnNavSelected;
			FolderList.RightTapped += OnFolderRightTapped;
			break;
		case 104:
			CategoryList = target.As<ListView>();
			CategoryList.SelectionChanged += OnNavSelected;
			break;
		case 105:
			NewFolderButton = target.As<Button>();
			break;
		case 106:
			NewFolderFlyout = target.As<Flyout>();
			NewFolderFlyout.Opened += OnNewFolderOpened;
			break;
		case 107:
			NewFolderName = target.As<TextBox>();
			NewFolderName.KeyDown += OnNewFolderKey;
			break;
		case 108:
			target.As<Button>().Click += OnCreateFolder;
			break;
		case 109:
			CaptionColumn = target.As<ColumnDefinition>();
			break;
		case 110:
			DragRegion = target.As<Grid>();
			break;
		}
		_contentLoaded = true;
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public IComponentConnector GetBindingConnector(int connectionId, object target)
	{
		IComponentConnector result = null;
		switch (connectionId)
		{
		case 4:
		{
			Grid grid4 = (Grid)target;
			LibraryWindow_obj4_Bindings libraryWindow_obj4_Bindings = new LibraryWindow_obj4_Bindings();
			result = libraryWindow_obj4_Bindings;
			libraryWindow_obj4_Bindings.SetDataRoot(grid4.DataContext);
			grid4.DataContextChanged += libraryWindow_obj4_Bindings.DataContextChangedHandler;
			DataTemplate.SetExtensionInstance(grid4, libraryWindow_obj4_Bindings);
			XamlBindingHelper.SetDataTemplateComponent(grid4, libraryWindow_obj4_Bindings);
			break;
		}
		case 25:
		{
			Grid grid3 = (Grid)target;
			LibraryWindow_obj25_Bindings libraryWindow_obj25_Bindings = new LibraryWindow_obj25_Bindings();
			result = libraryWindow_obj25_Bindings;
			libraryWindow_obj25_Bindings.SetDataRoot(grid3.DataContext);
			grid3.DataContextChanged += libraryWindow_obj25_Bindings.DataContextChangedHandler;
			DataTemplate.SetExtensionInstance(grid3, libraryWindow_obj25_Bindings);
			XamlBindingHelper.SetDataTemplateComponent(grid3, libraryWindow_obj25_Bindings);
			break;
		}
		case 38:
		{
			Grid grid2 = (Grid)target;
			LibraryWindow_obj38_Bindings libraryWindow_obj38_Bindings = new LibraryWindow_obj38_Bindings();
			result = libraryWindow_obj38_Bindings;
			libraryWindow_obj38_Bindings.SetDataRoot(grid2.DataContext);
			grid2.DataContextChanged += libraryWindow_obj38_Bindings.DataContextChangedHandler;
			DataTemplate.SetExtensionInstance(grid2, libraryWindow_obj38_Bindings);
			XamlBindingHelper.SetDataTemplateComponent(grid2, libraryWindow_obj38_Bindings);
			break;
		}
		case 54:
		{
			Border border = (Border)target;
			LibraryWindow_obj54_Bindings libraryWindow_obj54_Bindings = new LibraryWindow_obj54_Bindings();
			result = libraryWindow_obj54_Bindings;
			libraryWindow_obj54_Bindings.SetDataRoot(border.DataContext);
			border.DataContextChanged += libraryWindow_obj54_Bindings.DataContextChangedHandler;
			DataTemplate.SetExtensionInstance(border, libraryWindow_obj54_Bindings);
			XamlBindingHelper.SetDataTemplateComponent(border, libraryWindow_obj54_Bindings);
			break;
		}
		case 81:
		{
			Grid grid = (Grid)target;
			LibraryWindow_obj81_Bindings libraryWindow_obj81_Bindings = new LibraryWindow_obj81_Bindings();
			result = libraryWindow_obj81_Bindings;
			libraryWindow_obj81_Bindings.SetDataRoot(grid.DataContext);
			grid.DataContextChanged += libraryWindow_obj81_Bindings.DataContextChangedHandler;
			DataTemplate.SetExtensionInstance(grid, libraryWindow_obj81_Bindings);
			XamlBindingHelper.SetDataTemplateComponent(grid, libraryWindow_obj81_Bindings);
			break;
		}
		}
		return result;
	}
}
