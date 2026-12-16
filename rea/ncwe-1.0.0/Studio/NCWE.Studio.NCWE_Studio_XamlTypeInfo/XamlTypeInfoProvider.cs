using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.XamlTypeInfo;
using NCWE.Studio.Animation;
using NCWE.Studio.Credits;
using NCWE.Studio.UvEditor;
using NCWE.Studio.Vfx;
using Windows.Globalization.NumberFormatting;
using Windows.UI;

namespace NCWE.Studio.NCWE_Studio_XamlTypeInfo;

[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
[DebuggerNonUserCode]
internal class XamlTypeInfoProvider
{
	private Dictionary<string, IXamlType> _xamlTypeCacheByName = new Dictionary<string, IXamlType>();

	private Dictionary<Type, IXamlType> _xamlTypeCacheByType = new Dictionary<Type, IXamlType>();

	private Dictionary<string, IXamlMember> _xamlMembers = new Dictionary<string, IXamlMember>();

	private string[] _typeNameTable;

	private Type[] _typeTable;

	private List<IXamlMetadataProvider> _otherProviders;

	private List<IXamlMetadataProvider> OtherProviders
	{
		get
		{
			if (_otherProviders == null)
			{
				List<IXamlMetadataProvider> list = new List<IXamlMetadataProvider>();
				IXamlMetadataProvider item = new XamlControlsXamlMetaDataProvider();
				list.Add(item);
				_otherProviders = list;
			}
			return _otherProviders;
		}
	}

	public IXamlType GetXamlTypeByType(Type type)
	{
		IXamlType value;
		lock (_xamlTypeCacheByType)
		{
			if (_xamlTypeCacheByType.TryGetValue(type, out value))
			{
				return value;
			}
			int num = LookupTypeIndexByType(type);
			if (num != -1)
			{
				value = CreateXamlType(num);
			}
			XamlUserType xamlUserType = value as XamlUserType;
			if (value == null || (xamlUserType != null && xamlUserType.IsReturnTypeStub && !xamlUserType.IsLocalType))
			{
				IXamlType xamlType = CheckOtherMetadataProvidersForType(type);
				if (xamlType != null && (xamlType.IsConstructible || value == null))
				{
					value = xamlType;
				}
			}
			if (value != null)
			{
				_xamlTypeCacheByName.Add(value.FullName, value);
				_xamlTypeCacheByType.Add(value.UnderlyingType, value);
			}
		}
		return value;
	}

	public IXamlType GetXamlTypeByName(string typeName)
	{
		if (string.IsNullOrEmpty(typeName))
		{
			return null;
		}
		IXamlType value;
		lock (_xamlTypeCacheByType)
		{
			if (_xamlTypeCacheByName.TryGetValue(typeName, out value))
			{
				return value;
			}
			int num = LookupTypeIndexByName(typeName);
			if (num != -1)
			{
				value = CreateXamlType(num);
			}
			XamlUserType xamlUserType = value as XamlUserType;
			if (value == null || (xamlUserType != null && xamlUserType.IsReturnTypeStub && !xamlUserType.IsLocalType))
			{
				IXamlType xamlType = CheckOtherMetadataProvidersForName(typeName);
				if (xamlType != null && (xamlType.IsConstructible || value == null))
				{
					value = xamlType;
				}
			}
			if (value != null)
			{
				_xamlTypeCacheByName.Add(value.FullName, value);
				_xamlTypeCacheByType.Add(value.UnderlyingType, value);
			}
		}
		return value;
	}

	public IXamlMember GetMemberByLongName(string longMemberName)
	{
		if (string.IsNullOrEmpty(longMemberName))
		{
			return null;
		}
		IXamlMember value;
		lock (_xamlMembers)
		{
			if (_xamlMembers.TryGetValue(longMemberName, out value))
			{
				return value;
			}
			value = CreateXamlMember(longMemberName);
			if (value != null)
			{
				_xamlMembers.Add(longMemberName, value);
			}
		}
		return value;
	}

	private void InitTypeTables()
	{
		_typeNameTable = new string[79];
		_typeNameTable[0] = "Microsoft.UI.Xaml.Controls.XamlControlsResources";
		_typeNameTable[1] = "Microsoft.UI.Xaml.ResourceDictionary";
		_typeNameTable[2] = "Object";
		_typeNameTable[3] = "Boolean";
		_typeNameTable[4] = "Microsoft.UI.Xaml.CornerRadius";
		_typeNameTable[5] = "System.ValueType";
		_typeNameTable[6] = "Double";
		_typeNameTable[7] = "Microsoft.UI.Xaml.Thickness";
		_typeNameTable[8] = "Windows.UI.Color";
		_typeNameTable[9] = "Byte";
		_typeNameTable[10] = "NCWE.Studio.Animation.AnimTimeline";
		_typeNameTable[11] = "Microsoft.UI.Xaml.Controls.Grid";
		_typeNameTable[12] = "Microsoft.UI.Xaml.Controls.Panel";
		_typeNameTable[13] = "NCWE.Studio.Animation.LocomotionCanvas";
		_typeNameTable[14] = "Microsoft.UI.Xaml.Controls.SelectorBar";
		_typeNameTable[15] = "Microsoft.UI.Xaml.Controls.Control";
		_typeNameTable[16] = "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.SelectorBarItem>";
		_typeNameTable[17] = "Microsoft.UI.Xaml.Controls.SelectorBarItem";
		_typeNameTable[18] = "Microsoft.UI.Xaml.Controls.ItemContainer";
		_typeNameTable[19] = "Microsoft.UI.Xaml.UIElement";
		_typeNameTable[20] = "String";
		_typeNameTable[21] = "Microsoft.UI.Xaml.Controls.IconElement";
		_typeNameTable[22] = "Microsoft.UI.Xaml.Controls.DropDownButton";
		_typeNameTable[23] = "Microsoft.UI.Xaml.Controls.Button";
		_typeNameTable[24] = "Microsoft.UI.Xaml.Controls.ContentControl";
		_typeNameTable[25] = "NCWE.Studio.Animation.AnimWorkspace";
		_typeNameTable[26] = "Microsoft.UI.Xaml.Controls.UserControl";
		_typeNameTable[27] = "NCWE.Studio.Credits.CreditsView";
		_typeNameTable[28] = "NCWE.Studio.LibraryWindow";
		_typeNameTable[29] = "Microsoft.UI.Xaml.Window";
		_typeNameTable[30] = "NCWE.Studio.Vfx.VfxWorkspace";
		_typeNameTable[31] = "Microsoft.UI.Xaml.Controls.ProgressRing";
		_typeNameTable[32] = "Microsoft.UI.Xaml.Controls.ProgressRingTemplateSettings";
		_typeNameTable[33] = "Microsoft.UI.Xaml.DependencyObject";
		_typeNameTable[34] = "Microsoft.UI.Xaml.Controls.ProgressBar";
		_typeNameTable[35] = "Microsoft.UI.Xaml.Controls.Primitives.RangeBase";
		_typeNameTable[36] = "Microsoft.UI.Xaml.Controls.ProgressBarTemplateSettings";
		_typeNameTable[37] = "NCWE.Studio.SizerGrid";
		_typeNameTable[38] = "NCWE.Studio.UvEditor.UvEditorPane";
		_typeNameTable[39] = "NCWE.Studio.PanelSection";
		_typeNameTable[40] = "Microsoft.UI.Xaml.Controls.StackPanel";
		_typeNameTable[41] = "Microsoft.UI.Xaml.Controls.NumberBox";
		_typeNameTable[42] = "Microsoft.UI.Xaml.Controls.NumberBoxSpinButtonPlacementMode";
		_typeNameTable[43] = "System.Enum";
		_typeNameTable[44] = "Microsoft.UI.Xaml.DataTemplate";
		_typeNameTable[45] = "Windows.Globalization.NumberFormatting.INumberFormatter2";
		_typeNameTable[46] = "Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase";
		_typeNameTable[47] = "Microsoft.UI.Xaml.Media.SolidColorBrush";
		_typeNameTable[48] = "Microsoft.UI.Xaml.TextReadingOrder";
		_typeNameTable[49] = "Microsoft.UI.Xaml.Controls.NumberBoxValidationMode";
		_typeNameTable[50] = "Microsoft.UI.Xaml.Controls.Expander";
		_typeNameTable[51] = "Microsoft.UI.Xaml.Controls.ExpandDirection";
		_typeNameTable[52] = "Microsoft.UI.Xaml.Controls.DataTemplateSelector";
		_typeNameTable[53] = "Microsoft.UI.Xaml.Controls.ExpanderTemplateSettings";
		_typeNameTable[54] = "NCWE.Studio.AssetGrid";
		_typeNameTable[55] = "System.Collections.Generic.IReadOnlyList`1<NCWE.Studio.LibraryItem>";
		_typeNameTable[56] = "NCWE.Studio.LibraryItem";
		_typeNameTable[57] = "Microsoft.UI.Xaml.Controls.ColorPicker";
		_typeNameTable[58] = "Microsoft.UI.Xaml.Controls.ColorSpectrumComponents";
		_typeNameTable[59] = "Microsoft.UI.Xaml.Controls.ColorSpectrumShape";
		_typeNameTable[60] = "Int32";
		_typeNameTable[61] = "Microsoft.UI.Xaml.Controls.Orientation";
		_typeNameTable[62] = "System.Nullable`1<Windows.UI.Color>";
		_typeNameTable[63] = "NCWE.Studio.GripBorder";
		_typeNameTable[64] = "Microsoft.UI.Xaml.Controls.RadioMenuFlyoutItem";
		_typeNameTable[65] = "Microsoft.UI.Xaml.Controls.MenuFlyoutItem";
		_typeNameTable[66] = "Microsoft.UI.Xaml.Controls.MenuFlyoutSubItem";
		_typeNameTable[67] = "Microsoft.UI.Xaml.Controls.MenuBar";
		_typeNameTable[68] = "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.MenuBarItem>";
		_typeNameTable[69] = "Microsoft.UI.Xaml.Controls.MenuBarItem";
		_typeNameTable[70] = "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.MenuFlyoutItemBase>";
		_typeNameTable[71] = "Microsoft.UI.Xaml.Controls.MenuFlyoutItemBase";
		_typeNameTable[72] = "NCWE.Studio.MainWindow";
		_typeNameTable[73] = "NCWE.Studio.McpWindow";
		_typeNameTable[74] = "NCWE.Studio.SplashWindow";
		_typeNameTable[75] = "NCWE.Studio.Vfx.VfxTimeline";
		_typeNameTable[76] = "NCWE.Studio.Vfx.VfxCurveEditor";
		_typeNameTable[77] = "Microsoft.UI.Xaml.Controls.TreeViewNode";
		_typeNameTable[78] = "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.TreeViewNode>";
		_typeTable = new Type[79];
		_typeTable[0] = typeof(XamlControlsResources);
		_typeTable[1] = typeof(ResourceDictionary);
		_typeTable[2] = typeof(object);
		_typeTable[3] = typeof(bool);
		_typeTable[4] = typeof(CornerRadius);
		_typeTable[5] = typeof(ValueType);
		_typeTable[6] = typeof(double);
		_typeTable[7] = typeof(Thickness);
		_typeTable[8] = typeof(Color);
		_typeTable[9] = typeof(byte);
		_typeTable[10] = typeof(AnimTimeline);
		_typeTable[11] = typeof(Grid);
		_typeTable[12] = typeof(Panel);
		_typeTable[13] = typeof(LocomotionCanvas);
		_typeTable[14] = typeof(SelectorBar);
		_typeTable[15] = typeof(Control);
		_typeTable[16] = typeof(IList<SelectorBarItem>);
		_typeTable[17] = typeof(SelectorBarItem);
		_typeTable[18] = typeof(ItemContainer);
		_typeTable[19] = typeof(UIElement);
		_typeTable[20] = typeof(string);
		_typeTable[21] = typeof(IconElement);
		_typeTable[22] = typeof(DropDownButton);
		_typeTable[23] = typeof(Button);
		_typeTable[24] = typeof(ContentControl);
		_typeTable[25] = typeof(AnimWorkspace);
		_typeTable[26] = typeof(UserControl);
		_typeTable[27] = typeof(CreditsView);
		_typeTable[28] = typeof(LibraryWindow);
		_typeTable[29] = typeof(Window);
		_typeTable[30] = typeof(VfxWorkspace);
		_typeTable[31] = typeof(ProgressRing);
		_typeTable[32] = typeof(ProgressRingTemplateSettings);
		_typeTable[33] = typeof(DependencyObject);
		_typeTable[34] = typeof(ProgressBar);
		_typeTable[35] = typeof(RangeBase);
		_typeTable[36] = typeof(ProgressBarTemplateSettings);
		_typeTable[37] = typeof(SizerGrid);
		_typeTable[38] = typeof(UvEditorPane);
		_typeTable[39] = typeof(PanelSection);
		_typeTable[40] = typeof(StackPanel);
		_typeTable[41] = typeof(NumberBox);
		_typeTable[42] = typeof(NumberBoxSpinButtonPlacementMode);
		_typeTable[43] = typeof(Enum);
		_typeTable[44] = typeof(DataTemplate);
		_typeTable[45] = typeof(INumberFormatter2);
		_typeTable[46] = typeof(FlyoutBase);
		_typeTable[47] = typeof(SolidColorBrush);
		_typeTable[48] = typeof(TextReadingOrder);
		_typeTable[49] = typeof(NumberBoxValidationMode);
		_typeTable[50] = typeof(Expander);
		_typeTable[51] = typeof(ExpandDirection);
		_typeTable[52] = typeof(DataTemplateSelector);
		_typeTable[53] = typeof(ExpanderTemplateSettings);
		_typeTable[54] = typeof(AssetGrid);
		_typeTable[55] = typeof(IReadOnlyList<LibraryItem>);
		_typeTable[56] = typeof(LibraryItem);
		_typeTable[57] = typeof(ColorPicker);
		_typeTable[58] = typeof(ColorSpectrumComponents);
		_typeTable[59] = typeof(ColorSpectrumShape);
		_typeTable[60] = typeof(int);
		_typeTable[61] = typeof(Orientation);
		_typeTable[62] = typeof(Color?);
		_typeTable[63] = typeof(GripBorder);
		_typeTable[64] = typeof(RadioMenuFlyoutItem);
		_typeTable[65] = typeof(MenuFlyoutItem);
		_typeTable[66] = typeof(MenuFlyoutSubItem);
		_typeTable[67] = typeof(MenuBar);
		_typeTable[68] = typeof(IList<MenuBarItem>);
		_typeTable[69] = typeof(MenuBarItem);
		_typeTable[70] = typeof(IList<MenuFlyoutItemBase>);
		_typeTable[71] = typeof(MenuFlyoutItemBase);
		_typeTable[72] = typeof(MainWindow);
		_typeTable[73] = typeof(McpWindow);
		_typeTable[74] = typeof(SplashWindow);
		_typeTable[75] = typeof(VfxTimeline);
		_typeTable[76] = typeof(VfxCurveEditor);
		_typeTable[77] = typeof(TreeViewNode);
		_typeTable[78] = typeof(IList<TreeViewNode>);
	}

	private int LookupTypeIndexByName(string typeName)
	{
		if (_typeNameTable == null)
		{
			InitTypeTables();
		}
		for (int i = 0; i < _typeNameTable.Length; i++)
		{
			if (string.CompareOrdinal(_typeNameTable[i], typeName) == 0)
			{
				return i;
			}
		}
		return -1;
	}

	private int LookupTypeIndexByType(Type type)
	{
		if (_typeTable == null)
		{
			InitTypeTables();
		}
		for (int i = 0; i < _typeTable.Length; i++)
		{
			if (type == _typeTable[i])
			{
				return i;
			}
		}
		return -1;
	}

	private object Activate_0_XamlControlsResources()
	{
		return new XamlControlsResources();
	}

	private object Activate_10_AnimTimeline()
	{
		return new AnimTimeline();
	}

	private object Activate_13_LocomotionCanvas()
	{
		return new LocomotionCanvas();
	}

	private object Activate_14_SelectorBar()
	{
		return new SelectorBar();
	}

	private object Activate_17_SelectorBarItem()
	{
		return new SelectorBarItem();
	}

	private object Activate_18_ItemContainer()
	{
		return new ItemContainer();
	}

	private object Activate_22_DropDownButton()
	{
		return new DropDownButton();
	}

	private object Activate_25_AnimWorkspace()
	{
		return new AnimWorkspace();
	}

	private object Activate_30_VfxWorkspace()
	{
		return new VfxWorkspace();
	}

	private object Activate_31_ProgressRing()
	{
		return new ProgressRing();
	}

	private object Activate_34_ProgressBar()
	{
		return new ProgressBar();
	}

	private object Activate_37_SizerGrid()
	{
		return new SizerGrid();
	}

	private object Activate_38_UvEditorPane()
	{
		return new UvEditorPane();
	}

	private object Activate_39_PanelSection()
	{
		return new PanelSection();
	}

	private object Activate_41_NumberBox()
	{
		return new NumberBox();
	}

	private object Activate_50_Expander()
	{
		return new Expander();
	}

	private object Activate_54_AssetGrid()
	{
		return new AssetGrid();
	}

	private object Activate_57_ColorPicker()
	{
		return new ColorPicker();
	}

	private object Activate_63_GripBorder()
	{
		return new GripBorder();
	}

	private object Activate_64_RadioMenuFlyoutItem()
	{
		return new RadioMenuFlyoutItem();
	}

	private object Activate_67_MenuBar()
	{
		return new MenuBar();
	}

	private object Activate_69_MenuBarItem()
	{
		return new MenuBarItem();
	}

	private object Activate_72_MainWindow()
	{
		return new MainWindow();
	}

	private object Activate_74_SplashWindow()
	{
		return new SplashWindow();
	}

	private object Activate_75_VfxTimeline()
	{
		return new VfxTimeline();
	}

	private object Activate_76_VfxCurveEditor()
	{
		return new VfxCurveEditor();
	}

	private object Activate_77_TreeViewNode()
	{
		return new TreeViewNode();
	}

	private void StaticInitializer_0_XamlControlsResources()
	{
		RuntimeHelpers.RunClassConstructor(typeof(XamlControlsResources).TypeHandle);
	}

	private void StaticInitializer_4_CornerRadius()
	{
		RuntimeHelpers.RunClassConstructor(typeof(CornerRadius).TypeHandle);
	}

	private void StaticInitializer_5_ValueType()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ValueType).TypeHandle);
	}

	private void StaticInitializer_7_Thickness()
	{
		RuntimeHelpers.RunClassConstructor(typeof(Thickness).TypeHandle);
	}

	private void StaticInitializer_8_Color()
	{
		RuntimeHelpers.RunClassConstructor(typeof(Color).TypeHandle);
	}

	private void StaticInitializer_9_Byte()
	{
		RuntimeHelpers.RunClassConstructor(typeof(byte).TypeHandle);
	}

	private void StaticInitializer_10_AnimTimeline()
	{
		RuntimeHelpers.RunClassConstructor(typeof(AnimTimeline).TypeHandle);
	}

	private void StaticInitializer_13_LocomotionCanvas()
	{
		RuntimeHelpers.RunClassConstructor(typeof(LocomotionCanvas).TypeHandle);
	}

	private void StaticInitializer_14_SelectorBar()
	{
		RuntimeHelpers.RunClassConstructor(typeof(SelectorBar).TypeHandle);
	}

	private void StaticInitializer_16_IList()
	{
		RuntimeHelpers.RunClassConstructor(typeof(IList<SelectorBarItem>).TypeHandle);
	}

	private void StaticInitializer_17_SelectorBarItem()
	{
		RuntimeHelpers.RunClassConstructor(typeof(SelectorBarItem).TypeHandle);
	}

	private void StaticInitializer_18_ItemContainer()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ItemContainer).TypeHandle);
	}

	private void StaticInitializer_22_DropDownButton()
	{
		RuntimeHelpers.RunClassConstructor(typeof(DropDownButton).TypeHandle);
	}

	private void StaticInitializer_25_AnimWorkspace()
	{
		RuntimeHelpers.RunClassConstructor(typeof(AnimWorkspace).TypeHandle);
	}

	private void StaticInitializer_27_CreditsView()
	{
		RuntimeHelpers.RunClassConstructor(typeof(CreditsView).TypeHandle);
	}

	private void StaticInitializer_28_LibraryWindow()
	{
		RuntimeHelpers.RunClassConstructor(typeof(LibraryWindow).TypeHandle);
	}

	private void StaticInitializer_30_VfxWorkspace()
	{
		RuntimeHelpers.RunClassConstructor(typeof(VfxWorkspace).TypeHandle);
	}

	private void StaticInitializer_31_ProgressRing()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ProgressRing).TypeHandle);
	}

	private void StaticInitializer_32_ProgressRingTemplateSettings()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ProgressRingTemplateSettings).TypeHandle);
	}

	private void StaticInitializer_34_ProgressBar()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ProgressBar).TypeHandle);
	}

	private void StaticInitializer_36_ProgressBarTemplateSettings()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ProgressBarTemplateSettings).TypeHandle);
	}

	private void StaticInitializer_37_SizerGrid()
	{
		RuntimeHelpers.RunClassConstructor(typeof(SizerGrid).TypeHandle);
	}

	private void StaticInitializer_38_UvEditorPane()
	{
		RuntimeHelpers.RunClassConstructor(typeof(UvEditorPane).TypeHandle);
	}

	private void StaticInitializer_39_PanelSection()
	{
		RuntimeHelpers.RunClassConstructor(typeof(PanelSection).TypeHandle);
	}

	private void StaticInitializer_41_NumberBox()
	{
		RuntimeHelpers.RunClassConstructor(typeof(NumberBox).TypeHandle);
	}

	private void StaticInitializer_42_NumberBoxSpinButtonPlacementMode()
	{
		RuntimeHelpers.RunClassConstructor(typeof(NumberBoxSpinButtonPlacementMode).TypeHandle);
	}

	private void StaticInitializer_43_Enum()
	{
		RuntimeHelpers.RunClassConstructor(typeof(Enum).TypeHandle);
	}

	private void StaticInitializer_45_INumberFormatter2()
	{
		RuntimeHelpers.RunClassConstructor(typeof(INumberFormatter2).TypeHandle);
	}

	private void StaticInitializer_49_NumberBoxValidationMode()
	{
		RuntimeHelpers.RunClassConstructor(typeof(NumberBoxValidationMode).TypeHandle);
	}

	private void StaticInitializer_50_Expander()
	{
		RuntimeHelpers.RunClassConstructor(typeof(Expander).TypeHandle);
	}

	private void StaticInitializer_51_ExpandDirection()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ExpandDirection).TypeHandle);
	}

	private void StaticInitializer_53_ExpanderTemplateSettings()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ExpanderTemplateSettings).TypeHandle);
	}

	private void StaticInitializer_54_AssetGrid()
	{
		RuntimeHelpers.RunClassConstructor(typeof(AssetGrid).TypeHandle);
	}

	private void StaticInitializer_55_IReadOnlyList()
	{
		RuntimeHelpers.RunClassConstructor(typeof(IReadOnlyList<LibraryItem>).TypeHandle);
	}

	private void StaticInitializer_56_LibraryItem()
	{
		RuntimeHelpers.RunClassConstructor(typeof(LibraryItem).TypeHandle);
	}

	private void StaticInitializer_57_ColorPicker()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ColorPicker).TypeHandle);
	}

	private void StaticInitializer_58_ColorSpectrumComponents()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ColorSpectrumComponents).TypeHandle);
	}

	private void StaticInitializer_59_ColorSpectrumShape()
	{
		RuntimeHelpers.RunClassConstructor(typeof(ColorSpectrumShape).TypeHandle);
	}

	private void StaticInitializer_62_Nullable()
	{
		RuntimeHelpers.RunClassConstructor(typeof(Color?).TypeHandle);
	}

	private void StaticInitializer_63_GripBorder()
	{
		RuntimeHelpers.RunClassConstructor(typeof(GripBorder).TypeHandle);
	}

	private void StaticInitializer_64_RadioMenuFlyoutItem()
	{
		RuntimeHelpers.RunClassConstructor(typeof(RadioMenuFlyoutItem).TypeHandle);
	}

	private void StaticInitializer_67_MenuBar()
	{
		RuntimeHelpers.RunClassConstructor(typeof(MenuBar).TypeHandle);
	}

	private void StaticInitializer_68_IList()
	{
		RuntimeHelpers.RunClassConstructor(typeof(IList<MenuBarItem>).TypeHandle);
	}

	private void StaticInitializer_69_MenuBarItem()
	{
		RuntimeHelpers.RunClassConstructor(typeof(MenuBarItem).TypeHandle);
	}

	private void StaticInitializer_70_IList()
	{
		RuntimeHelpers.RunClassConstructor(typeof(IList<MenuFlyoutItemBase>).TypeHandle);
	}

	private void StaticInitializer_72_MainWindow()
	{
		RuntimeHelpers.RunClassConstructor(typeof(MainWindow).TypeHandle);
	}

	private void StaticInitializer_73_McpWindow()
	{
		RuntimeHelpers.RunClassConstructor(typeof(McpWindow).TypeHandle);
	}

	private void StaticInitializer_74_SplashWindow()
	{
		RuntimeHelpers.RunClassConstructor(typeof(SplashWindow).TypeHandle);
	}

	private void StaticInitializer_75_VfxTimeline()
	{
		RuntimeHelpers.RunClassConstructor(typeof(VfxTimeline).TypeHandle);
	}

	private void StaticInitializer_76_VfxCurveEditor()
	{
		RuntimeHelpers.RunClassConstructor(typeof(VfxCurveEditor).TypeHandle);
	}

	private void StaticInitializer_77_TreeViewNode()
	{
		RuntimeHelpers.RunClassConstructor(typeof(TreeViewNode).TypeHandle);
	}

	private void StaticInitializer_78_IList()
	{
		RuntimeHelpers.RunClassConstructor(typeof(IList<TreeViewNode>).TypeHandle);
	}

	private void MapAdd_0_XamlControlsResources(object instance, object key, object item)
	{
		((IDictionary<object, object>)instance).Add(key, item);
	}

	private void VectorAdd_16_IList(object instance, object item)
	{
		ICollection<SelectorBarItem> collection = (ICollection<SelectorBarItem>)instance;
		SelectorBarItem item2 = (SelectorBarItem)item;
		collection.Add(item2);
	}

	private void VectorAdd_68_IList(object instance, object item)
	{
		ICollection<MenuBarItem> collection = (ICollection<MenuBarItem>)instance;
		MenuBarItem item2 = (MenuBarItem)item;
		collection.Add(item2);
	}

	private void VectorAdd_70_IList(object instance, object item)
	{
		ICollection<MenuFlyoutItemBase> collection = (ICollection<MenuFlyoutItemBase>)instance;
		MenuFlyoutItemBase item2 = (MenuFlyoutItemBase)item;
		collection.Add(item2);
	}

	private void VectorAdd_78_IList(object instance, object item)
	{
		ICollection<TreeViewNode> collection = (ICollection<TreeViewNode>)instance;
		TreeViewNode item2 = (TreeViewNode)item;
		collection.Add(item2);
	}

	private IXamlType CreateXamlType(int typeIndex)
	{
		XamlSystemBaseType result = null;
		string fullName = _typeNameTable[typeIndex];
		Type type = _typeTable[typeIndex];
		switch (typeIndex)
		{
		case 0:
		{
			XamlUserType xamlUserType49 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.ResourceDictionary"));
			xamlUserType49.Activator = Activate_0_XamlControlsResources;
			xamlUserType49.StaticInitializer = StaticInitializer_0_XamlControlsResources;
			xamlUserType49.DictionaryAdd = MapAdd_0_XamlControlsResources;
			xamlUserType49.AddMemberName("UseCompactResources");
			result = xamlUserType49;
			break;
		}
		case 1:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 2:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 3:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 4:
		{
			XamlUserType xamlUserType48 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.ValueType"));
			xamlUserType48.StaticInitializer = StaticInitializer_4_CornerRadius;
			xamlUserType48.AddMemberName("TopLeft");
			xamlUserType48.AddMemberName("TopRight");
			xamlUserType48.AddMemberName("BottomRight");
			xamlUserType48.AddMemberName("BottomLeft");
			result = xamlUserType48;
			break;
		}
		case 5:
			result = new XamlUserType(this, fullName, type, GetXamlTypeByName("Object"))
			{
				StaticInitializer = StaticInitializer_5_ValueType
			};
			break;
		case 6:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 7:
		{
			XamlUserType xamlUserType47 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.ValueType"));
			xamlUserType47.StaticInitializer = StaticInitializer_7_Thickness;
			xamlUserType47.AddMemberName("Left");
			xamlUserType47.AddMemberName("Top");
			xamlUserType47.AddMemberName("Right");
			xamlUserType47.AddMemberName("Bottom");
			result = xamlUserType47;
			break;
		}
		case 8:
		{
			XamlUserType xamlUserType46 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.ValueType"));
			xamlUserType46.StaticInitializer = StaticInitializer_8_Color;
			xamlUserType46.AddMemberName("A");
			xamlUserType46.AddMemberName("R");
			xamlUserType46.AddMemberName("G");
			xamlUserType46.AddMemberName("B");
			result = xamlUserType46;
			break;
		}
		case 9:
		{
			XamlUserType xamlUserType45 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.ValueType"));
			xamlUserType45.StaticInitializer = StaticInitializer_9_Byte;
			xamlUserType45.SetIsReturnTypeStub();
			result = xamlUserType45;
			break;
		}
		case 10:
		{
			XamlUserType xamlUserType44 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Grid"));
			xamlUserType44.Activator = Activate_10_AnimTimeline;
			xamlUserType44.StaticInitializer = StaticInitializer_10_AnimTimeline;
			xamlUserType44.SetIsLocalType();
			result = xamlUserType44;
			break;
		}
		case 11:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 12:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 13:
		{
			XamlUserType xamlUserType43 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Grid"));
			xamlUserType43.Activator = Activate_13_LocomotionCanvas;
			xamlUserType43.StaticInitializer = StaticInitializer_13_LocomotionCanvas;
			xamlUserType43.SetIsLocalType();
			result = xamlUserType43;
			break;
		}
		case 14:
		{
			XamlUserType xamlUserType42 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Control"));
			xamlUserType42.Activator = Activate_14_SelectorBar;
			xamlUserType42.StaticInitializer = StaticInitializer_14_SelectorBar;
			xamlUserType42.SetContentPropertyName("Microsoft.UI.Xaml.Controls.SelectorBar.Items");
			xamlUserType42.AddMemberName("Items");
			xamlUserType42.AddMemberName("SelectedItem");
			result = xamlUserType42;
			break;
		}
		case 15:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 16:
		{
			XamlUserType xamlUserType41 = new XamlUserType(this, fullName, type, null);
			xamlUserType41.StaticInitializer = StaticInitializer_16_IList;
			xamlUserType41.CollectionAdd = VectorAdd_16_IList;
			xamlUserType41.SetIsReturnTypeStub();
			result = xamlUserType41;
			break;
		}
		case 17:
		{
			XamlUserType xamlUserType40 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ItemContainer"));
			xamlUserType40.Activator = Activate_17_SelectorBarItem;
			xamlUserType40.StaticInitializer = StaticInitializer_17_SelectorBarItem;
			xamlUserType40.SetContentPropertyName("Microsoft.UI.Xaml.Controls.ItemContainer.Child");
			xamlUserType40.AddMemberName("Text");
			xamlUserType40.AddMemberName("Icon");
			result = xamlUserType40;
			break;
		}
		case 18:
		{
			XamlUserType xamlUserType39 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Control"));
			xamlUserType39.Activator = Activate_18_ItemContainer;
			xamlUserType39.StaticInitializer = StaticInitializer_18_ItemContainer;
			xamlUserType39.SetContentPropertyName("Microsoft.UI.Xaml.Controls.ItemContainer.Child");
			xamlUserType39.AddMemberName("Child");
			xamlUserType39.AddMemberName("IsSelected");
			result = xamlUserType39;
			break;
		}
		case 19:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 20:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 21:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 22:
			result = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Button"))
			{
				Activator = Activate_22_DropDownButton,
				StaticInitializer = StaticInitializer_22_DropDownButton
			};
			break;
		case 23:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 24:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 25:
		{
			XamlUserType xamlUserType38 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.UserControl"));
			xamlUserType38.Activator = Activate_25_AnimWorkspace;
			xamlUserType38.StaticInitializer = StaticInitializer_25_AnimWorkspace;
			xamlUserType38.AddMemberName("IsOpen");
			xamlUserType38.SetIsLocalType();
			result = xamlUserType38;
			break;
		}
		case 26:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 27:
		{
			XamlUserType xamlUserType37 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.UserControl"));
			xamlUserType37.StaticInitializer = StaticInitializer_27_CreditsView;
			xamlUserType37.AddMemberName("Page");
			xamlUserType37.SetIsLocalType();
			result = xamlUserType37;
			break;
		}
		case 28:
		{
			XamlUserType xamlUserType36 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Window"));
			xamlUserType36.StaticInitializer = StaticInitializer_28_LibraryWindow;
			xamlUserType36.SetIsLocalType();
			result = xamlUserType36;
			break;
		}
		case 29:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 30:
		{
			XamlUserType xamlUserType35 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.UserControl"));
			xamlUserType35.Activator = Activate_30_VfxWorkspace;
			xamlUserType35.StaticInitializer = StaticInitializer_30_VfxWorkspace;
			xamlUserType35.AddMemberName("IsOpen");
			xamlUserType35.SetIsLocalType();
			result = xamlUserType35;
			break;
		}
		case 31:
		{
			XamlUserType xamlUserType34 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Control"));
			xamlUserType34.Activator = Activate_31_ProgressRing;
			xamlUserType34.StaticInitializer = StaticInitializer_31_ProgressRing;
			xamlUserType34.AddMemberName("IsActive");
			xamlUserType34.AddMemberName("IsIndeterminate");
			xamlUserType34.AddMemberName("Maximum");
			xamlUserType34.AddMemberName("Minimum");
			xamlUserType34.AddMemberName("TemplateSettings");
			xamlUserType34.AddMemberName("Value");
			result = xamlUserType34;
			break;
		}
		case 32:
		{
			XamlUserType xamlUserType33 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.DependencyObject"));
			xamlUserType33.StaticInitializer = StaticInitializer_32_ProgressRingTemplateSettings;
			xamlUserType33.SetIsReturnTypeStub();
			result = xamlUserType33;
			break;
		}
		case 33:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 34:
		{
			XamlUserType xamlUserType32 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Primitives.RangeBase"));
			xamlUserType32.Activator = Activate_34_ProgressBar;
			xamlUserType32.StaticInitializer = StaticInitializer_34_ProgressBar;
			xamlUserType32.AddMemberName("IsIndeterminate");
			xamlUserType32.AddMemberName("ShowError");
			xamlUserType32.AddMemberName("ShowPaused");
			xamlUserType32.AddMemberName("TemplateSettings");
			result = xamlUserType32;
			break;
		}
		case 35:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 36:
		{
			XamlUserType xamlUserType31 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.DependencyObject"));
			xamlUserType31.StaticInitializer = StaticInitializer_36_ProgressBarTemplateSettings;
			xamlUserType31.SetIsReturnTypeStub();
			result = xamlUserType31;
			break;
		}
		case 37:
		{
			XamlUserType xamlUserType30 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Grid"));
			xamlUserType30.Activator = Activate_37_SizerGrid;
			xamlUserType30.StaticInitializer = StaticInitializer_37_SizerGrid;
			xamlUserType30.AddMemberName("Vertical");
			xamlUserType30.SetIsLocalType();
			result = xamlUserType30;
			break;
		}
		case 38:
		{
			XamlUserType xamlUserType29 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Grid"));
			xamlUserType29.Activator = Activate_38_UvEditorPane;
			xamlUserType29.StaticInitializer = StaticInitializer_38_UvEditorPane;
			xamlUserType29.AddMemberName("IsOpen");
			xamlUserType29.SetIsLocalType();
			result = xamlUserType29;
			break;
		}
		case 39:
		{
			XamlUserType xamlUserType28 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.StackPanel"));
			xamlUserType28.Activator = Activate_39_PanelSection;
			xamlUserType28.StaticInitializer = StaticInitializer_39_PanelSection;
			xamlUserType28.AddMemberName("Header");
			xamlUserType28.AddMemberName("Key");
			xamlUserType28.AddMemberName("HeaderActions");
			xamlUserType28.AddMemberName("IsExpanded");
			xamlUserType28.SetIsLocalType();
			result = xamlUserType28;
			break;
		}
		case 40:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 41:
		{
			XamlUserType xamlUserType27 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Control"));
			xamlUserType27.Activator = Activate_41_NumberBox;
			xamlUserType27.StaticInitializer = StaticInitializer_41_NumberBox;
			xamlUserType27.AddMemberName("SpinButtonPlacementMode");
			xamlUserType27.AddMemberName("Minimum");
			xamlUserType27.AddMemberName("Maximum");
			xamlUserType27.AddMemberName("SmallChange");
			xamlUserType27.AddMemberName("Value");
			xamlUserType27.AddMemberName("LargeChange");
			xamlUserType27.AddMemberName("Header");
			xamlUserType27.AddMemberName("PlaceholderText");
			xamlUserType27.AddMemberName("AcceptsExpression");
			xamlUserType27.AddMemberName("Description");
			xamlUserType27.AddMemberName("HeaderTemplate");
			xamlUserType27.AddMemberName("IsWrapEnabled");
			xamlUserType27.AddMemberName("NumberFormatter");
			xamlUserType27.AddMemberName("PreventKeyboardDisplayOnProgrammaticFocus");
			xamlUserType27.AddMemberName("SelectionFlyout");
			xamlUserType27.AddMemberName("SelectionHighlightColor");
			xamlUserType27.AddMemberName("Text");
			xamlUserType27.AddMemberName("TextReadingOrder");
			xamlUserType27.AddMemberName("ValidationMode");
			result = xamlUserType27;
			break;
		}
		case 42:
		{
			XamlUserType xamlUserType26 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.Enum"));
			xamlUserType26.StaticInitializer = StaticInitializer_42_NumberBoxSpinButtonPlacementMode;
			xamlUserType26.AddEnumValue("Hidden", NumberBoxSpinButtonPlacementMode.Hidden);
			xamlUserType26.AddEnumValue("Compact", NumberBoxSpinButtonPlacementMode.Compact);
			xamlUserType26.AddEnumValue("Inline", NumberBoxSpinButtonPlacementMode.Inline);
			result = xamlUserType26;
			break;
		}
		case 43:
			result = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.ValueType"))
			{
				StaticInitializer = StaticInitializer_43_Enum
			};
			break;
		case 44:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 45:
		{
			XamlUserType xamlUserType25 = new XamlUserType(this, fullName, type, null);
			xamlUserType25.StaticInitializer = StaticInitializer_45_INumberFormatter2;
			xamlUserType25.SetIsReturnTypeStub();
			result = xamlUserType25;
			break;
		}
		case 46:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 47:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 48:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 49:
		{
			XamlUserType xamlUserType24 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.Enum"));
			xamlUserType24.StaticInitializer = StaticInitializer_49_NumberBoxValidationMode;
			xamlUserType24.AddEnumValue("InvalidInputOverwritten", NumberBoxValidationMode.InvalidInputOverwritten);
			xamlUserType24.AddEnumValue("Disabled", NumberBoxValidationMode.Disabled);
			result = xamlUserType24;
			break;
		}
		case 50:
		{
			XamlUserType xamlUserType23 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ContentControl"));
			xamlUserType23.Activator = Activate_50_Expander;
			xamlUserType23.StaticInitializer = StaticInitializer_50_Expander;
			xamlUserType23.AddMemberName("Header");
			xamlUserType23.AddMemberName("ExpandDirection");
			xamlUserType23.AddMemberName("HeaderTemplate");
			xamlUserType23.AddMemberName("HeaderTemplateSelector");
			xamlUserType23.AddMemberName("IsExpanded");
			xamlUserType23.AddMemberName("TemplateSettings");
			result = xamlUserType23;
			break;
		}
		case 51:
		{
			XamlUserType xamlUserType22 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.Enum"));
			xamlUserType22.StaticInitializer = StaticInitializer_51_ExpandDirection;
			xamlUserType22.AddEnumValue("Down", ExpandDirection.Down);
			xamlUserType22.AddEnumValue("Up", ExpandDirection.Up);
			result = xamlUserType22;
			break;
		}
		case 52:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 53:
		{
			XamlUserType xamlUserType21 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.DependencyObject"));
			xamlUserType21.StaticInitializer = StaticInitializer_53_ExpanderTemplateSettings;
			xamlUserType21.SetIsReturnTypeStub();
			result = xamlUserType21;
			break;
		}
		case 54:
		{
			XamlUserType xamlUserType20 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.UserControl"));
			xamlUserType20.Activator = Activate_54_AssetGrid;
			xamlUserType20.StaticInitializer = StaticInitializer_54_AssetGrid;
			xamlUserType20.AddMemberName("CanDragToWorld");
			xamlUserType20.AddMemberName("CardWidth");
			xamlUserType20.AddMemberName("Items");
			xamlUserType20.AddMemberName("SelectedItem");
			xamlUserType20.SetIsLocalType();
			result = xamlUserType20;
			break;
		}
		case 55:
		{
			XamlUserType xamlUserType19 = new XamlUserType(this, fullName, type, null);
			xamlUserType19.StaticInitializer = StaticInitializer_55_IReadOnlyList;
			xamlUserType19.SetIsReturnTypeStub();
			result = xamlUserType19;
			break;
		}
		case 56:
		{
			XamlUserType xamlUserType18 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Object"));
			xamlUserType18.StaticInitializer = StaticInitializer_56_LibraryItem;
			xamlUserType18.SetIsReturnTypeStub();
			xamlUserType18.SetIsLocalType();
			result = xamlUserType18;
			break;
		}
		case 57:
		{
			XamlUserType xamlUserType17 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Control"));
			xamlUserType17.Activator = Activate_57_ColorPicker;
			xamlUserType17.StaticInitializer = StaticInitializer_57_ColorPicker;
			xamlUserType17.AddMemberName("IsAlphaEnabled");
			xamlUserType17.AddMemberName("IsMoreButtonVisible");
			xamlUserType17.AddMemberName("IsColorSliderVisible");
			xamlUserType17.AddMemberName("IsHexInputVisible");
			xamlUserType17.AddMemberName("Color");
			xamlUserType17.AddMemberName("ColorSpectrumComponents");
			xamlUserType17.AddMemberName("ColorSpectrumShape");
			xamlUserType17.AddMemberName("IsAlphaSliderVisible");
			xamlUserType17.AddMemberName("IsAlphaTextInputVisible");
			xamlUserType17.AddMemberName("IsColorChannelTextInputVisible");
			xamlUserType17.AddMemberName("IsColorPreviewVisible");
			xamlUserType17.AddMemberName("IsColorSpectrumVisible");
			xamlUserType17.AddMemberName("MaxHue");
			xamlUserType17.AddMemberName("MaxSaturation");
			xamlUserType17.AddMemberName("MaxValue");
			xamlUserType17.AddMemberName("MinHue");
			xamlUserType17.AddMemberName("MinSaturation");
			xamlUserType17.AddMemberName("MinValue");
			xamlUserType17.AddMemberName("Orientation");
			xamlUserType17.AddMemberName("PreviousColor");
			result = xamlUserType17;
			break;
		}
		case 58:
		{
			XamlUserType xamlUserType16 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.Enum"));
			xamlUserType16.StaticInitializer = StaticInitializer_58_ColorSpectrumComponents;
			xamlUserType16.AddEnumValue("HueValue", ColorSpectrumComponents.HueValue);
			xamlUserType16.AddEnumValue("ValueHue", ColorSpectrumComponents.ValueHue);
			xamlUserType16.AddEnumValue("HueSaturation", ColorSpectrumComponents.HueSaturation);
			xamlUserType16.AddEnumValue("SaturationHue", ColorSpectrumComponents.SaturationHue);
			xamlUserType16.AddEnumValue("SaturationValue", ColorSpectrumComponents.SaturationValue);
			xamlUserType16.AddEnumValue("ValueSaturation", ColorSpectrumComponents.ValueSaturation);
			result = xamlUserType16;
			break;
		}
		case 59:
		{
			XamlUserType xamlUserType15 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.Enum"));
			xamlUserType15.StaticInitializer = StaticInitializer_59_ColorSpectrumShape;
			xamlUserType15.AddEnumValue("Box", ColorSpectrumShape.Box);
			xamlUserType15.AddEnumValue("Ring", ColorSpectrumShape.Ring);
			result = xamlUserType15;
			break;
		}
		case 60:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 61:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 62:
		{
			XamlUserType xamlUserType14 = new XamlUserType(this, fullName, type, GetXamlTypeByName("System.ValueType"));
			xamlUserType14.SetBoxedType(GetXamlTypeByName("Windows.UI.Color"));
			xamlUserType14.BoxInstance = xamlUserType14.BoxType<Color>;
			xamlUserType14.StaticInitializer = StaticInitializer_62_Nullable;
			xamlUserType14.SetIsReturnTypeStub();
			result = xamlUserType14;
			break;
		}
		case 63:
		{
			XamlUserType xamlUserType13 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ContentControl"));
			xamlUserType13.Activator = Activate_63_GripBorder;
			xamlUserType13.StaticInitializer = StaticInitializer_63_GripBorder;
			xamlUserType13.SetIsLocalType();
			result = xamlUserType13;
			break;
		}
		case 64:
		{
			XamlUserType xamlUserType12 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.MenuFlyoutItem"));
			xamlUserType12.Activator = Activate_64_RadioMenuFlyoutItem;
			xamlUserType12.StaticInitializer = StaticInitializer_64_RadioMenuFlyoutItem;
			xamlUserType12.AddMemberName("GroupName");
			xamlUserType12.AddMemberName("IsChecked");
			xamlUserType12.AddMemberName("AreCheckStatesEnabled");
			result = xamlUserType12;
			break;
		}
		case 65:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 66:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 67:
		{
			XamlUserType xamlUserType11 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Control"));
			xamlUserType11.Activator = Activate_67_MenuBar;
			xamlUserType11.StaticInitializer = StaticInitializer_67_MenuBar;
			xamlUserType11.SetContentPropertyName("Microsoft.UI.Xaml.Controls.MenuBar.Items");
			xamlUserType11.AddMemberName("Items");
			result = xamlUserType11;
			break;
		}
		case 68:
		{
			XamlUserType xamlUserType10 = new XamlUserType(this, fullName, type, null);
			xamlUserType10.StaticInitializer = StaticInitializer_68_IList;
			xamlUserType10.CollectionAdd = VectorAdd_68_IList;
			xamlUserType10.SetIsReturnTypeStub();
			result = xamlUserType10;
			break;
		}
		case 69:
		{
			XamlUserType xamlUserType9 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Control"));
			xamlUserType9.Activator = Activate_69_MenuBarItem;
			xamlUserType9.StaticInitializer = StaticInitializer_69_MenuBarItem;
			xamlUserType9.SetContentPropertyName("Microsoft.UI.Xaml.Controls.MenuBarItem.Items");
			xamlUserType9.AddMemberName("Items");
			xamlUserType9.AddMemberName("Title");
			result = xamlUserType9;
			break;
		}
		case 70:
		{
			XamlUserType xamlUserType8 = new XamlUserType(this, fullName, type, null);
			xamlUserType8.StaticInitializer = StaticInitializer_70_IList;
			xamlUserType8.CollectionAdd = VectorAdd_70_IList;
			xamlUserType8.SetIsReturnTypeStub();
			result = xamlUserType8;
			break;
		}
		case 71:
			result = new XamlSystemBaseType(fullName, type);
			break;
		case 72:
		{
			XamlUserType xamlUserType7 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Window"));
			xamlUserType7.Activator = Activate_72_MainWindow;
			xamlUserType7.StaticInitializer = StaticInitializer_72_MainWindow;
			xamlUserType7.SetIsLocalType();
			result = xamlUserType7;
			break;
		}
		case 73:
		{
			XamlUserType xamlUserType6 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Window"));
			xamlUserType6.StaticInitializer = StaticInitializer_73_McpWindow;
			xamlUserType6.SetIsLocalType();
			result = xamlUserType6;
			break;
		}
		case 74:
		{
			XamlUserType xamlUserType5 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Window"));
			xamlUserType5.Activator = Activate_74_SplashWindow;
			xamlUserType5.StaticInitializer = StaticInitializer_74_SplashWindow;
			xamlUserType5.SetIsLocalType();
			result = xamlUserType5;
			break;
		}
		case 75:
		{
			XamlUserType xamlUserType4 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Grid"));
			xamlUserType4.Activator = Activate_75_VfxTimeline;
			xamlUserType4.StaticInitializer = StaticInitializer_75_VfxTimeline;
			xamlUserType4.SetIsLocalType();
			result = xamlUserType4;
			break;
		}
		case 76:
		{
			XamlUserType xamlUserType3 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Grid"));
			xamlUserType3.Activator = Activate_76_VfxCurveEditor;
			xamlUserType3.StaticInitializer = StaticInitializer_76_VfxCurveEditor;
			xamlUserType3.AddMemberName("Title");
			xamlUserType3.SetIsLocalType();
			result = xamlUserType3;
			break;
		}
		case 77:
		{
			XamlUserType xamlUserType2 = new XamlUserType(this, fullName, type, GetXamlTypeByName("Microsoft.UI.Xaml.DependencyObject"));
			xamlUserType2.Activator = Activate_77_TreeViewNode;
			xamlUserType2.StaticInitializer = StaticInitializer_77_TreeViewNode;
			xamlUserType2.AddMemberName("Children");
			xamlUserType2.AddMemberName("Content");
			xamlUserType2.AddMemberName("Depth");
			xamlUserType2.AddMemberName("HasChildren");
			xamlUserType2.AddMemberName("HasUnrealizedChildren");
			xamlUserType2.AddMemberName("IsExpanded");
			xamlUserType2.AddMemberName("Parent");
			xamlUserType2.SetIsBindable();
			result = xamlUserType2;
			break;
		}
		case 78:
		{
			XamlUserType xamlUserType = new XamlUserType(this, fullName, type, null);
			xamlUserType.StaticInitializer = StaticInitializer_78_IList;
			xamlUserType.CollectionAdd = VectorAdd_78_IList;
			xamlUserType.SetIsReturnTypeStub();
			result = xamlUserType;
			break;
		}
		}
		return result;
	}

	private IXamlType CheckOtherMetadataProvidersForName(string typeName)
	{
		IXamlType xamlType = null;
		IXamlType result = null;
		foreach (IXamlMetadataProvider otherProvider in OtherProviders)
		{
			xamlType = otherProvider.GetXamlType(typeName);
			if (xamlType != null)
			{
				if (xamlType.IsConstructible)
				{
					return xamlType;
				}
				result = xamlType;
			}
		}
		return result;
	}

	private IXamlType CheckOtherMetadataProvidersForType(Type type)
	{
		IXamlType xamlType = null;
		IXamlType result = null;
		foreach (IXamlMetadataProvider otherProvider in OtherProviders)
		{
			xamlType = otherProvider.GetXamlType(type);
			if (xamlType != null)
			{
				if (xamlType.IsConstructible)
				{
					return xamlType;
				}
				result = xamlType;
			}
		}
		return result;
	}

	private object get_0_XamlControlsResources_UseCompactResources(object instance)
	{
		return ((XamlControlsResources)instance).UseCompactResources;
	}

	private void set_0_XamlControlsResources_UseCompactResources(object instance, object Value)
	{
		((XamlControlsResources)instance).UseCompactResources = (bool)Value;
	}

	private object get_1_CornerRadius_TopLeft(object instance)
	{
		return ((CornerRadius)instance).TopLeft;
	}

	private void set_1_CornerRadius_TopLeft(object instance, object Value)
	{
		CornerRadius cornerRadius = (CornerRadius)instance;
		cornerRadius.TopLeft = (double)Value;
	}

	private object get_2_CornerRadius_TopRight(object instance)
	{
		return ((CornerRadius)instance).TopRight;
	}

	private void set_2_CornerRadius_TopRight(object instance, object Value)
	{
		CornerRadius cornerRadius = (CornerRadius)instance;
		cornerRadius.TopRight = (double)Value;
	}

	private object get_3_CornerRadius_BottomRight(object instance)
	{
		return ((CornerRadius)instance).BottomRight;
	}

	private void set_3_CornerRadius_BottomRight(object instance, object Value)
	{
		CornerRadius cornerRadius = (CornerRadius)instance;
		cornerRadius.BottomRight = (double)Value;
	}

	private object get_4_CornerRadius_BottomLeft(object instance)
	{
		return ((CornerRadius)instance).BottomLeft;
	}

	private void set_4_CornerRadius_BottomLeft(object instance, object Value)
	{
		CornerRadius cornerRadius = (CornerRadius)instance;
		cornerRadius.BottomLeft = (double)Value;
	}

	private object get_5_Thickness_Left(object instance)
	{
		return ((Thickness)instance).Left;
	}

	private void set_5_Thickness_Left(object instance, object Value)
	{
		Thickness thickness = (Thickness)instance;
		thickness.Left = (double)Value;
	}

	private object get_6_Thickness_Top(object instance)
	{
		return ((Thickness)instance).Top;
	}

	private void set_6_Thickness_Top(object instance, object Value)
	{
		Thickness thickness = (Thickness)instance;
		thickness.Top = (double)Value;
	}

	private object get_7_Thickness_Right(object instance)
	{
		return ((Thickness)instance).Right;
	}

	private void set_7_Thickness_Right(object instance, object Value)
	{
		Thickness thickness = (Thickness)instance;
		thickness.Right = (double)Value;
	}

	private object get_8_Thickness_Bottom(object instance)
	{
		return ((Thickness)instance).Bottom;
	}

	private void set_8_Thickness_Bottom(object instance, object Value)
	{
		Thickness thickness = (Thickness)instance;
		thickness.Bottom = (double)Value;
	}

	private object get_9_Color_A(object instance)
	{
		return ((Color)instance).A;
	}

	private void set_9_Color_A(object instance, object Value)
	{
		Color color = (Color)instance;
		color.A = (byte)Value;
	}

	private object get_10_Color_R(object instance)
	{
		return ((Color)instance).R;
	}

	private void set_10_Color_R(object instance, object Value)
	{
		Color color = (Color)instance;
		color.R = (byte)Value;
	}

	private object get_11_Color_G(object instance)
	{
		return ((Color)instance).G;
	}

	private void set_11_Color_G(object instance, object Value)
	{
		Color color = (Color)instance;
		color.G = (byte)Value;
	}

	private object get_12_Color_B(object instance)
	{
		return ((Color)instance).B;
	}

	private void set_12_Color_B(object instance, object Value)
	{
		Color color = (Color)instance;
		color.B = (byte)Value;
	}

	private object get_13_SelectorBar_Items(object instance)
	{
		return ((SelectorBar)instance).Items;
	}

	private object get_14_ItemContainer_Child(object instance)
	{
		return ((ItemContainer)instance).Child;
	}

	private void set_14_ItemContainer_Child(object instance, object Value)
	{
		((ItemContainer)instance).Child = (UIElement)Value;
	}

	private object get_15_SelectorBarItem_Text(object instance)
	{
		return ((SelectorBarItem)instance).Text;
	}

	private void set_15_SelectorBarItem_Text(object instance, object Value)
	{
		((SelectorBarItem)instance).Text = (string)Value;
	}

	private object get_16_ItemContainer_IsSelected(object instance)
	{
		return ((ItemContainer)instance).IsSelected;
	}

	private void set_16_ItemContainer_IsSelected(object instance, object Value)
	{
		((ItemContainer)instance).IsSelected = (bool)Value;
	}

	private object get_17_SelectorBarItem_Icon(object instance)
	{
		return ((SelectorBarItem)instance).Icon;
	}

	private void set_17_SelectorBarItem_Icon(object instance, object Value)
	{
		((SelectorBarItem)instance).Icon = (IconElement)Value;
	}

	private object get_18_SelectorBar_SelectedItem(object instance)
	{
		return ((SelectorBar)instance).SelectedItem;
	}

	private void set_18_SelectorBar_SelectedItem(object instance, object Value)
	{
		((SelectorBar)instance).SelectedItem = (SelectorBarItem)Value;
	}

	private object get_19_AnimWorkspace_IsOpen(object instance)
	{
		return ((AnimWorkspace)instance).IsOpen;
	}

	private object get_20_CreditsView_Page(object instance)
	{
		return ((CreditsView)instance).Page;
	}

	private object get_21_VfxWorkspace_IsOpen(object instance)
	{
		return ((VfxWorkspace)instance).IsOpen;
	}

	private object get_22_ProgressRing_IsActive(object instance)
	{
		return ((ProgressRing)instance).IsActive;
	}

	private void set_22_ProgressRing_IsActive(object instance, object Value)
	{
		((ProgressRing)instance).IsActive = (bool)Value;
	}

	private object get_23_ProgressRing_IsIndeterminate(object instance)
	{
		return ((ProgressRing)instance).IsIndeterminate;
	}

	private void set_23_ProgressRing_IsIndeterminate(object instance, object Value)
	{
		((ProgressRing)instance).IsIndeterminate = (bool)Value;
	}

	private object get_24_ProgressRing_Maximum(object instance)
	{
		return ((ProgressRing)instance).Maximum;
	}

	private void set_24_ProgressRing_Maximum(object instance, object Value)
	{
		((ProgressRing)instance).Maximum = (double)Value;
	}

	private object get_25_ProgressRing_Minimum(object instance)
	{
		return ((ProgressRing)instance).Minimum;
	}

	private void set_25_ProgressRing_Minimum(object instance, object Value)
	{
		((ProgressRing)instance).Minimum = (double)Value;
	}

	private object get_26_ProgressRing_TemplateSettings(object instance)
	{
		return ((ProgressRing)instance).TemplateSettings;
	}

	private object get_27_ProgressRing_Value(object instance)
	{
		return ((ProgressRing)instance).Value;
	}

	private void set_27_ProgressRing_Value(object instance, object Value)
	{
		((ProgressRing)instance).Value = (double)Value;
	}

	private object get_28_ProgressBar_IsIndeterminate(object instance)
	{
		return ((ProgressBar)instance).IsIndeterminate;
	}

	private void set_28_ProgressBar_IsIndeterminate(object instance, object Value)
	{
		((ProgressBar)instance).IsIndeterminate = (bool)Value;
	}

	private object get_29_ProgressBar_ShowError(object instance)
	{
		return ((ProgressBar)instance).ShowError;
	}

	private void set_29_ProgressBar_ShowError(object instance, object Value)
	{
		((ProgressBar)instance).ShowError = (bool)Value;
	}

	private object get_30_ProgressBar_ShowPaused(object instance)
	{
		return ((ProgressBar)instance).ShowPaused;
	}

	private void set_30_ProgressBar_ShowPaused(object instance, object Value)
	{
		((ProgressBar)instance).ShowPaused = (bool)Value;
	}

	private object get_31_ProgressBar_TemplateSettings(object instance)
	{
		return ((ProgressBar)instance).TemplateSettings;
	}

	private object get_32_SizerGrid_Vertical(object instance)
	{
		return ((SizerGrid)instance).Vertical;
	}

	private void set_32_SizerGrid_Vertical(object instance, object Value)
	{
		((SizerGrid)instance).Vertical = (bool)Value;
	}

	private object get_33_UvEditorPane_IsOpen(object instance)
	{
		return ((UvEditorPane)instance).IsOpen;
	}

	private object get_34_PanelSection_Header(object instance)
	{
		return ((PanelSection)instance).Header;
	}

	private void set_34_PanelSection_Header(object instance, object Value)
	{
		((PanelSection)instance).Header = (string)Value;
	}

	private object get_35_PanelSection_Key(object instance)
	{
		return ((PanelSection)instance).Key;
	}

	private void set_35_PanelSection_Key(object instance, object Value)
	{
		((PanelSection)instance).Key = (string)Value;
	}

	private object get_36_PanelSection_HeaderActions(object instance)
	{
		return ((PanelSection)instance).HeaderActions;
	}

	private void set_36_PanelSection_HeaderActions(object instance, object Value)
	{
		((PanelSection)instance).HeaderActions = Value;
	}

	private object get_37_PanelSection_IsExpanded(object instance)
	{
		return ((PanelSection)instance).IsExpanded;
	}

	private void set_37_PanelSection_IsExpanded(object instance, object Value)
	{
		((PanelSection)instance).IsExpanded = (bool)Value;
	}

	private object get_38_NumberBox_SpinButtonPlacementMode(object instance)
	{
		return ((NumberBox)instance).SpinButtonPlacementMode;
	}

	private void set_38_NumberBox_SpinButtonPlacementMode(object instance, object Value)
	{
		((NumberBox)instance).SpinButtonPlacementMode = (NumberBoxSpinButtonPlacementMode)Value;
	}

	private object get_39_NumberBox_Minimum(object instance)
	{
		return ((NumberBox)instance).Minimum;
	}

	private void set_39_NumberBox_Minimum(object instance, object Value)
	{
		((NumberBox)instance).Minimum = (double)Value;
	}

	private object get_40_NumberBox_Maximum(object instance)
	{
		return ((NumberBox)instance).Maximum;
	}

	private void set_40_NumberBox_Maximum(object instance, object Value)
	{
		((NumberBox)instance).Maximum = (double)Value;
	}

	private object get_41_NumberBox_SmallChange(object instance)
	{
		return ((NumberBox)instance).SmallChange;
	}

	private void set_41_NumberBox_SmallChange(object instance, object Value)
	{
		((NumberBox)instance).SmallChange = (double)Value;
	}

	private object get_42_NumberBox_Value(object instance)
	{
		return ((NumberBox)instance).Value;
	}

	private void set_42_NumberBox_Value(object instance, object Value)
	{
		((NumberBox)instance).Value = (double)Value;
	}

	private object get_43_NumberBox_LargeChange(object instance)
	{
		return ((NumberBox)instance).LargeChange;
	}

	private void set_43_NumberBox_LargeChange(object instance, object Value)
	{
		((NumberBox)instance).LargeChange = (double)Value;
	}

	private object get_44_NumberBox_Header(object instance)
	{
		return ((NumberBox)instance).Header;
	}

	private void set_44_NumberBox_Header(object instance, object Value)
	{
		((NumberBox)instance).Header = Value;
	}

	private object get_45_NumberBox_PlaceholderText(object instance)
	{
		return ((NumberBox)instance).PlaceholderText;
	}

	private void set_45_NumberBox_PlaceholderText(object instance, object Value)
	{
		((NumberBox)instance).PlaceholderText = (string)Value;
	}

	private object get_46_NumberBox_AcceptsExpression(object instance)
	{
		return ((NumberBox)instance).AcceptsExpression;
	}

	private void set_46_NumberBox_AcceptsExpression(object instance, object Value)
	{
		((NumberBox)instance).AcceptsExpression = (bool)Value;
	}

	private object get_47_NumberBox_Description(object instance)
	{
		return ((NumberBox)instance).Description;
	}

	private void set_47_NumberBox_Description(object instance, object Value)
	{
		((NumberBox)instance).Description = Value;
	}

	private object get_48_NumberBox_HeaderTemplate(object instance)
	{
		return ((NumberBox)instance).HeaderTemplate;
	}

	private void set_48_NumberBox_HeaderTemplate(object instance, object Value)
	{
		((NumberBox)instance).HeaderTemplate = (DataTemplate)Value;
	}

	private object get_49_NumberBox_IsWrapEnabled(object instance)
	{
		return ((NumberBox)instance).IsWrapEnabled;
	}

	private void set_49_NumberBox_IsWrapEnabled(object instance, object Value)
	{
		((NumberBox)instance).IsWrapEnabled = (bool)Value;
	}

	private object get_50_NumberBox_NumberFormatter(object instance)
	{
		return ((NumberBox)instance).NumberFormatter;
	}

	private void set_50_NumberBox_NumberFormatter(object instance, object Value)
	{
		((NumberBox)instance).NumberFormatter = (INumberFormatter2)Value;
	}

	private object get_51_NumberBox_PreventKeyboardDisplayOnProgrammaticFocus(object instance)
	{
		return ((NumberBox)instance).PreventKeyboardDisplayOnProgrammaticFocus;
	}

	private void set_51_NumberBox_PreventKeyboardDisplayOnProgrammaticFocus(object instance, object Value)
	{
		((NumberBox)instance).PreventKeyboardDisplayOnProgrammaticFocus = (bool)Value;
	}

	private object get_52_NumberBox_SelectionFlyout(object instance)
	{
		return ((NumberBox)instance).SelectionFlyout;
	}

	private void set_52_NumberBox_SelectionFlyout(object instance, object Value)
	{
		((NumberBox)instance).SelectionFlyout = (FlyoutBase)Value;
	}

	private object get_53_NumberBox_SelectionHighlightColor(object instance)
	{
		return ((NumberBox)instance).SelectionHighlightColor;
	}

	private void set_53_NumberBox_SelectionHighlightColor(object instance, object Value)
	{
		((NumberBox)instance).SelectionHighlightColor = (SolidColorBrush)Value;
	}

	private object get_54_NumberBox_Text(object instance)
	{
		return ((NumberBox)instance).Text;
	}

	private void set_54_NumberBox_Text(object instance, object Value)
	{
		((NumberBox)instance).Text = (string)Value;
	}

	private object get_55_NumberBox_TextReadingOrder(object instance)
	{
		return ((NumberBox)instance).TextReadingOrder;
	}

	private void set_55_NumberBox_TextReadingOrder(object instance, object Value)
	{
		((NumberBox)instance).TextReadingOrder = (TextReadingOrder)Value;
	}

	private object get_56_NumberBox_ValidationMode(object instance)
	{
		return ((NumberBox)instance).ValidationMode;
	}

	private void set_56_NumberBox_ValidationMode(object instance, object Value)
	{
		((NumberBox)instance).ValidationMode = (NumberBoxValidationMode)Value;
	}

	private object get_57_Expander_Header(object instance)
	{
		return ((Expander)instance).Header;
	}

	private void set_57_Expander_Header(object instance, object Value)
	{
		((Expander)instance).Header = Value;
	}

	private object get_58_Expander_ExpandDirection(object instance)
	{
		return ((Expander)instance).ExpandDirection;
	}

	private void set_58_Expander_ExpandDirection(object instance, object Value)
	{
		((Expander)instance).ExpandDirection = (ExpandDirection)Value;
	}

	private object get_59_Expander_HeaderTemplate(object instance)
	{
		return ((Expander)instance).HeaderTemplate;
	}

	private void set_59_Expander_HeaderTemplate(object instance, object Value)
	{
		((Expander)instance).HeaderTemplate = (DataTemplate)Value;
	}

	private object get_60_Expander_HeaderTemplateSelector(object instance)
	{
		return ((Expander)instance).HeaderTemplateSelector;
	}

	private void set_60_Expander_HeaderTemplateSelector(object instance, object Value)
	{
		((Expander)instance).HeaderTemplateSelector = (DataTemplateSelector)Value;
	}

	private object get_61_Expander_IsExpanded(object instance)
	{
		return ((Expander)instance).IsExpanded;
	}

	private void set_61_Expander_IsExpanded(object instance, object Value)
	{
		((Expander)instance).IsExpanded = (bool)Value;
	}

	private object get_62_Expander_TemplateSettings(object instance)
	{
		return ((Expander)instance).TemplateSettings;
	}

	private object get_63_AssetGrid_CanDragToWorld(object instance)
	{
		return ((AssetGrid)instance).CanDragToWorld;
	}

	private void set_63_AssetGrid_CanDragToWorld(object instance, object Value)
	{
		((AssetGrid)instance).CanDragToWorld = (bool)Value;
	}

	private object get_64_AssetGrid_CardWidth(object instance)
	{
		return ((AssetGrid)instance).CardWidth;
	}

	private void set_64_AssetGrid_CardWidth(object instance, object Value)
	{
		((AssetGrid)instance).CardWidth = (double)Value;
	}

	private object get_65_AssetGrid_Items(object instance)
	{
		return ((AssetGrid)instance).Items;
	}

	private object get_66_AssetGrid_SelectedItem(object instance)
	{
		return ((AssetGrid)instance).SelectedItem;
	}

	private object get_67_ColorPicker_IsAlphaEnabled(object instance)
	{
		return ((ColorPicker)instance).IsAlphaEnabled;
	}

	private void set_67_ColorPicker_IsAlphaEnabled(object instance, object Value)
	{
		((ColorPicker)instance).IsAlphaEnabled = (bool)Value;
	}

	private object get_68_ColorPicker_IsMoreButtonVisible(object instance)
	{
		return ((ColorPicker)instance).IsMoreButtonVisible;
	}

	private void set_68_ColorPicker_IsMoreButtonVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsMoreButtonVisible = (bool)Value;
	}

	private object get_69_ColorPicker_IsColorSliderVisible(object instance)
	{
		return ((ColorPicker)instance).IsColorSliderVisible;
	}

	private void set_69_ColorPicker_IsColorSliderVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsColorSliderVisible = (bool)Value;
	}

	private object get_70_ColorPicker_IsHexInputVisible(object instance)
	{
		return ((ColorPicker)instance).IsHexInputVisible;
	}

	private void set_70_ColorPicker_IsHexInputVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsHexInputVisible = (bool)Value;
	}

	private object get_71_ColorPicker_Color(object instance)
	{
		return ((ColorPicker)instance).Color;
	}

	private void set_71_ColorPicker_Color(object instance, object Value)
	{
		((ColorPicker)instance).Color = (Color)Value;
	}

	private object get_72_ColorPicker_ColorSpectrumComponents(object instance)
	{
		return ((ColorPicker)instance).ColorSpectrumComponents;
	}

	private void set_72_ColorPicker_ColorSpectrumComponents(object instance, object Value)
	{
		((ColorPicker)instance).ColorSpectrumComponents = (ColorSpectrumComponents)Value;
	}

	private object get_73_ColorPicker_ColorSpectrumShape(object instance)
	{
		return ((ColorPicker)instance).ColorSpectrumShape;
	}

	private void set_73_ColorPicker_ColorSpectrumShape(object instance, object Value)
	{
		((ColorPicker)instance).ColorSpectrumShape = (ColorSpectrumShape)Value;
	}

	private object get_74_ColorPicker_IsAlphaSliderVisible(object instance)
	{
		return ((ColorPicker)instance).IsAlphaSliderVisible;
	}

	private void set_74_ColorPicker_IsAlphaSliderVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsAlphaSliderVisible = (bool)Value;
	}

	private object get_75_ColorPicker_IsAlphaTextInputVisible(object instance)
	{
		return ((ColorPicker)instance).IsAlphaTextInputVisible;
	}

	private void set_75_ColorPicker_IsAlphaTextInputVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsAlphaTextInputVisible = (bool)Value;
	}

	private object get_76_ColorPicker_IsColorChannelTextInputVisible(object instance)
	{
		return ((ColorPicker)instance).IsColorChannelTextInputVisible;
	}

	private void set_76_ColorPicker_IsColorChannelTextInputVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsColorChannelTextInputVisible = (bool)Value;
	}

	private object get_77_ColorPicker_IsColorPreviewVisible(object instance)
	{
		return ((ColorPicker)instance).IsColorPreviewVisible;
	}

	private void set_77_ColorPicker_IsColorPreviewVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsColorPreviewVisible = (bool)Value;
	}

	private object get_78_ColorPicker_IsColorSpectrumVisible(object instance)
	{
		return ((ColorPicker)instance).IsColorSpectrumVisible;
	}

	private void set_78_ColorPicker_IsColorSpectrumVisible(object instance, object Value)
	{
		((ColorPicker)instance).IsColorSpectrumVisible = (bool)Value;
	}

	private object get_79_ColorPicker_MaxHue(object instance)
	{
		return ((ColorPicker)instance).MaxHue;
	}

	private void set_79_ColorPicker_MaxHue(object instance, object Value)
	{
		((ColorPicker)instance).MaxHue = (int)Value;
	}

	private object get_80_ColorPicker_MaxSaturation(object instance)
	{
		return ((ColorPicker)instance).MaxSaturation;
	}

	private void set_80_ColorPicker_MaxSaturation(object instance, object Value)
	{
		((ColorPicker)instance).MaxSaturation = (int)Value;
	}

	private object get_81_ColorPicker_MaxValue(object instance)
	{
		return ((ColorPicker)instance).MaxValue;
	}

	private void set_81_ColorPicker_MaxValue(object instance, object Value)
	{
		((ColorPicker)instance).MaxValue = (int)Value;
	}

	private object get_82_ColorPicker_MinHue(object instance)
	{
		return ((ColorPicker)instance).MinHue;
	}

	private void set_82_ColorPicker_MinHue(object instance, object Value)
	{
		((ColorPicker)instance).MinHue = (int)Value;
	}

	private object get_83_ColorPicker_MinSaturation(object instance)
	{
		return ((ColorPicker)instance).MinSaturation;
	}

	private void set_83_ColorPicker_MinSaturation(object instance, object Value)
	{
		((ColorPicker)instance).MinSaturation = (int)Value;
	}

	private object get_84_ColorPicker_MinValue(object instance)
	{
		return ((ColorPicker)instance).MinValue;
	}

	private void set_84_ColorPicker_MinValue(object instance, object Value)
	{
		((ColorPicker)instance).MinValue = (int)Value;
	}

	private object get_85_ColorPicker_Orientation(object instance)
	{
		return ((ColorPicker)instance).Orientation;
	}

	private void set_85_ColorPicker_Orientation(object instance, object Value)
	{
		((ColorPicker)instance).Orientation = (Orientation)Value;
	}

	private object get_86_ColorPicker_PreviousColor(object instance)
	{
		return ((ColorPicker)instance).PreviousColor;
	}

	private void set_86_ColorPicker_PreviousColor(object instance, object Value)
	{
		((ColorPicker)instance).PreviousColor = (Color?)Value;
	}

	private object get_87_RadioMenuFlyoutItem_GroupName(object instance)
	{
		return ((RadioMenuFlyoutItem)instance).GroupName;
	}

	private void set_87_RadioMenuFlyoutItem_GroupName(object instance, object Value)
	{
		((RadioMenuFlyoutItem)instance).GroupName = (string)Value;
	}

	private object get_88_RadioMenuFlyoutItem_IsChecked(object instance)
	{
		return ((RadioMenuFlyoutItem)instance).IsChecked;
	}

	private void set_88_RadioMenuFlyoutItem_IsChecked(object instance, object Value)
	{
		((RadioMenuFlyoutItem)instance).IsChecked = (bool)Value;
	}

	private object get_89_RadioMenuFlyoutItem_AreCheckStatesEnabled(object instance)
	{
		return RadioMenuFlyoutItem.GetAreCheckStatesEnabled((MenuFlyoutSubItem)instance);
	}

	private void set_89_RadioMenuFlyoutItem_AreCheckStatesEnabled(object instance, object Value)
	{
		RadioMenuFlyoutItem.SetAreCheckStatesEnabled((MenuFlyoutSubItem)instance, (bool)Value);
	}

	private object get_90_MenuBar_Items(object instance)
	{
		return ((MenuBar)instance).Items;
	}

	private object get_91_MenuBarItem_Items(object instance)
	{
		return ((MenuBarItem)instance).Items;
	}

	private object get_92_MenuBarItem_Title(object instance)
	{
		return ((MenuBarItem)instance).Title;
	}

	private void set_92_MenuBarItem_Title(object instance, object Value)
	{
		((MenuBarItem)instance).Title = (string)Value;
	}

	private object get_93_VfxCurveEditor_Title(object instance)
	{
		return ((VfxCurveEditor)instance).Title;
	}

	private object get_94_TreeViewNode_Children(object instance)
	{
		return ((TreeViewNode)instance).Children;
	}

	private object get_95_TreeViewNode_Content(object instance)
	{
		return ((TreeViewNode)instance).Content;
	}

	private void set_95_TreeViewNode_Content(object instance, object Value)
	{
		((TreeViewNode)instance).Content = Value;
	}

	private object get_96_TreeViewNode_Depth(object instance)
	{
		return ((TreeViewNode)instance).Depth;
	}

	private object get_97_TreeViewNode_HasChildren(object instance)
	{
		return ((TreeViewNode)instance).HasChildren;
	}

	private object get_98_TreeViewNode_HasUnrealizedChildren(object instance)
	{
		return ((TreeViewNode)instance).HasUnrealizedChildren;
	}

	private void set_98_TreeViewNode_HasUnrealizedChildren(object instance, object Value)
	{
		((TreeViewNode)instance).HasUnrealizedChildren = (bool)Value;
	}

	private object get_99_TreeViewNode_IsExpanded(object instance)
	{
		return ((TreeViewNode)instance).IsExpanded;
	}

	private void set_99_TreeViewNode_IsExpanded(object instance, object Value)
	{
		((TreeViewNode)instance).IsExpanded = (bool)Value;
	}

	private object get_100_TreeViewNode_Parent(object instance)
	{
		return ((TreeViewNode)instance).Parent;
	}

	private IXamlMember CreateXamlMember(string longMemberName)
	{
		XamlMember xamlMember = null;
		switch (longMemberName)
		{
		case "Microsoft.UI.Xaml.Controls.XamlControlsResources.UseCompactResources":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.XamlControlsResources");
			xamlMember = new XamlMember(this, "UseCompactResources", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_0_XamlControlsResources_UseCompactResources;
			xamlMember.Setter = set_0_XamlControlsResources_UseCompactResources;
			break;
		case "Microsoft.UI.Xaml.CornerRadius.TopLeft":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.CornerRadius");
			xamlMember = new XamlMember(this, "TopLeft", "Double");
			xamlMember.Getter = get_1_CornerRadius_TopLeft;
			xamlMember.Setter = set_1_CornerRadius_TopLeft;
			break;
		case "Microsoft.UI.Xaml.CornerRadius.TopRight":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.CornerRadius");
			xamlMember = new XamlMember(this, "TopRight", "Double");
			xamlMember.Getter = get_2_CornerRadius_TopRight;
			xamlMember.Setter = set_2_CornerRadius_TopRight;
			break;
		case "Microsoft.UI.Xaml.CornerRadius.BottomRight":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.CornerRadius");
			xamlMember = new XamlMember(this, "BottomRight", "Double");
			xamlMember.Getter = get_3_CornerRadius_BottomRight;
			xamlMember.Setter = set_3_CornerRadius_BottomRight;
			break;
		case "Microsoft.UI.Xaml.CornerRadius.BottomLeft":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.CornerRadius");
			xamlMember = new XamlMember(this, "BottomLeft", "Double");
			xamlMember.Getter = get_4_CornerRadius_BottomLeft;
			xamlMember.Setter = set_4_CornerRadius_BottomLeft;
			break;
		case "Microsoft.UI.Xaml.Thickness.Left":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Thickness");
			xamlMember = new XamlMember(this, "Left", "Double");
			xamlMember.Getter = get_5_Thickness_Left;
			xamlMember.Setter = set_5_Thickness_Left;
			break;
		case "Microsoft.UI.Xaml.Thickness.Top":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Thickness");
			xamlMember = new XamlMember(this, "Top", "Double");
			xamlMember.Getter = get_6_Thickness_Top;
			xamlMember.Setter = set_6_Thickness_Top;
			break;
		case "Microsoft.UI.Xaml.Thickness.Right":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Thickness");
			xamlMember = new XamlMember(this, "Right", "Double");
			xamlMember.Getter = get_7_Thickness_Right;
			xamlMember.Setter = set_7_Thickness_Right;
			break;
		case "Microsoft.UI.Xaml.Thickness.Bottom":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Thickness");
			xamlMember = new XamlMember(this, "Bottom", "Double");
			xamlMember.Getter = get_8_Thickness_Bottom;
			xamlMember.Setter = set_8_Thickness_Bottom;
			break;
		case "Windows.UI.Color.A":
			_ = (XamlUserType)GetXamlTypeByName("Windows.UI.Color");
			xamlMember = new XamlMember(this, "A", "Byte");
			xamlMember.Getter = get_9_Color_A;
			xamlMember.Setter = set_9_Color_A;
			break;
		case "Windows.UI.Color.R":
			_ = (XamlUserType)GetXamlTypeByName("Windows.UI.Color");
			xamlMember = new XamlMember(this, "R", "Byte");
			xamlMember.Getter = get_10_Color_R;
			xamlMember.Setter = set_10_Color_R;
			break;
		case "Windows.UI.Color.G":
			_ = (XamlUserType)GetXamlTypeByName("Windows.UI.Color");
			xamlMember = new XamlMember(this, "G", "Byte");
			xamlMember.Getter = get_11_Color_G;
			xamlMember.Setter = set_11_Color_G;
			break;
		case "Windows.UI.Color.B":
			_ = (XamlUserType)GetXamlTypeByName("Windows.UI.Color");
			xamlMember = new XamlMember(this, "B", "Byte");
			xamlMember.Getter = get_12_Color_B;
			xamlMember.Setter = set_12_Color_B;
			break;
		case "Microsoft.UI.Xaml.Controls.SelectorBar.Items":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.SelectorBar");
			xamlMember = new XamlMember(this, "Items", "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.SelectorBarItem>");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_13_SelectorBar_Items;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.ItemContainer.Child":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ItemContainer");
			xamlMember = new XamlMember(this, "Child", "Microsoft.UI.Xaml.UIElement");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_14_ItemContainer_Child;
			xamlMember.Setter = set_14_ItemContainer_Child;
			break;
		case "Microsoft.UI.Xaml.Controls.SelectorBarItem.Text":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.SelectorBarItem");
			xamlMember = new XamlMember(this, "Text", "String");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_15_SelectorBarItem_Text;
			xamlMember.Setter = set_15_SelectorBarItem_Text;
			break;
		case "Microsoft.UI.Xaml.Controls.ItemContainer.IsSelected":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ItemContainer");
			xamlMember = new XamlMember(this, "IsSelected", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_16_ItemContainer_IsSelected;
			xamlMember.Setter = set_16_ItemContainer_IsSelected;
			break;
		case "Microsoft.UI.Xaml.Controls.SelectorBarItem.Icon":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.SelectorBarItem");
			xamlMember = new XamlMember(this, "Icon", "Microsoft.UI.Xaml.Controls.IconElement");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_17_SelectorBarItem_Icon;
			xamlMember.Setter = set_17_SelectorBarItem_Icon;
			break;
		case "Microsoft.UI.Xaml.Controls.SelectorBar.SelectedItem":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.SelectorBar");
			xamlMember = new XamlMember(this, "SelectedItem", "Microsoft.UI.Xaml.Controls.SelectorBarItem");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_18_SelectorBar_SelectedItem;
			xamlMember.Setter = set_18_SelectorBar_SelectedItem;
			break;
		case "NCWE.Studio.Animation.AnimWorkspace.IsOpen":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.Animation.AnimWorkspace");
			xamlMember = new XamlMember(this, "IsOpen", "Boolean");
			xamlMember.Getter = get_19_AnimWorkspace_IsOpen;
			xamlMember.SetIsReadOnly();
			break;
		case "NCWE.Studio.Credits.CreditsView.Page":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.Credits.CreditsView");
			xamlMember = new XamlMember(this, "Page", "String");
			xamlMember.Getter = get_20_CreditsView_Page;
			xamlMember.SetIsReadOnly();
			break;
		case "NCWE.Studio.Vfx.VfxWorkspace.IsOpen":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.Vfx.VfxWorkspace");
			xamlMember = new XamlMember(this, "IsOpen", "Boolean");
			xamlMember.Getter = get_21_VfxWorkspace_IsOpen;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressRing.IsActive":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressRing");
			xamlMember = new XamlMember(this, "IsActive", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_22_ProgressRing_IsActive;
			xamlMember.Setter = set_22_ProgressRing_IsActive;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressRing.IsIndeterminate":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressRing");
			xamlMember = new XamlMember(this, "IsIndeterminate", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_23_ProgressRing_IsIndeterminate;
			xamlMember.Setter = set_23_ProgressRing_IsIndeterminate;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressRing.Maximum":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressRing");
			xamlMember = new XamlMember(this, "Maximum", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_24_ProgressRing_Maximum;
			xamlMember.Setter = set_24_ProgressRing_Maximum;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressRing.Minimum":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressRing");
			xamlMember = new XamlMember(this, "Minimum", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_25_ProgressRing_Minimum;
			xamlMember.Setter = set_25_ProgressRing_Minimum;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressRing.TemplateSettings":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressRing");
			xamlMember = new XamlMember(this, "TemplateSettings", "Microsoft.UI.Xaml.Controls.ProgressRingTemplateSettings");
			xamlMember.Getter = get_26_ProgressRing_TemplateSettings;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressRing.Value":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressRing");
			xamlMember = new XamlMember(this, "Value", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_27_ProgressRing_Value;
			xamlMember.Setter = set_27_ProgressRing_Value;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressBar.IsIndeterminate":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressBar");
			xamlMember = new XamlMember(this, "IsIndeterminate", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_28_ProgressBar_IsIndeterminate;
			xamlMember.Setter = set_28_ProgressBar_IsIndeterminate;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressBar.ShowError":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressBar");
			xamlMember = new XamlMember(this, "ShowError", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_29_ProgressBar_ShowError;
			xamlMember.Setter = set_29_ProgressBar_ShowError;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressBar.ShowPaused":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressBar");
			xamlMember = new XamlMember(this, "ShowPaused", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_30_ProgressBar_ShowPaused;
			xamlMember.Setter = set_30_ProgressBar_ShowPaused;
			break;
		case "Microsoft.UI.Xaml.Controls.ProgressBar.TemplateSettings":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ProgressBar");
			xamlMember = new XamlMember(this, "TemplateSettings", "Microsoft.UI.Xaml.Controls.ProgressBarTemplateSettings");
			xamlMember.Getter = get_31_ProgressBar_TemplateSettings;
			xamlMember.SetIsReadOnly();
			break;
		case "NCWE.Studio.SizerGrid.Vertical":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.SizerGrid");
			xamlMember = new XamlMember(this, "Vertical", "Boolean");
			xamlMember.Getter = get_32_SizerGrid_Vertical;
			xamlMember.Setter = set_32_SizerGrid_Vertical;
			break;
		case "NCWE.Studio.UvEditor.UvEditorPane.IsOpen":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.UvEditor.UvEditorPane");
			xamlMember = new XamlMember(this, "IsOpen", "Boolean");
			xamlMember.Getter = get_33_UvEditorPane_IsOpen;
			xamlMember.SetIsReadOnly();
			break;
		case "NCWE.Studio.PanelSection.Header":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.PanelSection");
			xamlMember = new XamlMember(this, "Header", "String");
			xamlMember.Getter = get_34_PanelSection_Header;
			xamlMember.Setter = set_34_PanelSection_Header;
			break;
		case "NCWE.Studio.PanelSection.Key":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.PanelSection");
			xamlMember = new XamlMember(this, "Key", "String");
			xamlMember.Getter = get_35_PanelSection_Key;
			xamlMember.Setter = set_35_PanelSection_Key;
			break;
		case "NCWE.Studio.PanelSection.HeaderActions":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.PanelSection");
			xamlMember = new XamlMember(this, "HeaderActions", "Object");
			xamlMember.Getter = get_36_PanelSection_HeaderActions;
			xamlMember.Setter = set_36_PanelSection_HeaderActions;
			break;
		case "NCWE.Studio.PanelSection.IsExpanded":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.PanelSection");
			xamlMember = new XamlMember(this, "IsExpanded", "Boolean");
			xamlMember.Getter = get_37_PanelSection_IsExpanded;
			xamlMember.Setter = set_37_PanelSection_IsExpanded;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.SpinButtonPlacementMode":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "SpinButtonPlacementMode", "Microsoft.UI.Xaml.Controls.NumberBoxSpinButtonPlacementMode");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_38_NumberBox_SpinButtonPlacementMode;
			xamlMember.Setter = set_38_NumberBox_SpinButtonPlacementMode;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.Minimum":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "Minimum", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_39_NumberBox_Minimum;
			xamlMember.Setter = set_39_NumberBox_Minimum;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.Maximum":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "Maximum", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_40_NumberBox_Maximum;
			xamlMember.Setter = set_40_NumberBox_Maximum;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.SmallChange":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "SmallChange", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_41_NumberBox_SmallChange;
			xamlMember.Setter = set_41_NumberBox_SmallChange;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.Value":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "Value", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_42_NumberBox_Value;
			xamlMember.Setter = set_42_NumberBox_Value;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.LargeChange":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "LargeChange", "Double");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_43_NumberBox_LargeChange;
			xamlMember.Setter = set_43_NumberBox_LargeChange;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.Header":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "Header", "Object");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_44_NumberBox_Header;
			xamlMember.Setter = set_44_NumberBox_Header;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.PlaceholderText":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "PlaceholderText", "String");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_45_NumberBox_PlaceholderText;
			xamlMember.Setter = set_45_NumberBox_PlaceholderText;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.AcceptsExpression":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "AcceptsExpression", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_46_NumberBox_AcceptsExpression;
			xamlMember.Setter = set_46_NumberBox_AcceptsExpression;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.Description":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "Description", "Object");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_47_NumberBox_Description;
			xamlMember.Setter = set_47_NumberBox_Description;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.HeaderTemplate":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "HeaderTemplate", "Microsoft.UI.Xaml.DataTemplate");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_48_NumberBox_HeaderTemplate;
			xamlMember.Setter = set_48_NumberBox_HeaderTemplate;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.IsWrapEnabled":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "IsWrapEnabled", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_49_NumberBox_IsWrapEnabled;
			xamlMember.Setter = set_49_NumberBox_IsWrapEnabled;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.NumberFormatter":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "NumberFormatter", "Windows.Globalization.NumberFormatting.INumberFormatter2");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_50_NumberBox_NumberFormatter;
			xamlMember.Setter = set_50_NumberBox_NumberFormatter;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.PreventKeyboardDisplayOnProgrammaticFocus":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "PreventKeyboardDisplayOnProgrammaticFocus", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_51_NumberBox_PreventKeyboardDisplayOnProgrammaticFocus;
			xamlMember.Setter = set_51_NumberBox_PreventKeyboardDisplayOnProgrammaticFocus;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.SelectionFlyout":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "SelectionFlyout", "Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_52_NumberBox_SelectionFlyout;
			xamlMember.Setter = set_52_NumberBox_SelectionFlyout;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.SelectionHighlightColor":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "SelectionHighlightColor", "Microsoft.UI.Xaml.Media.SolidColorBrush");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_53_NumberBox_SelectionHighlightColor;
			xamlMember.Setter = set_53_NumberBox_SelectionHighlightColor;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.Text":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "Text", "String");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_54_NumberBox_Text;
			xamlMember.Setter = set_54_NumberBox_Text;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.TextReadingOrder":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "TextReadingOrder", "Microsoft.UI.Xaml.TextReadingOrder");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_55_NumberBox_TextReadingOrder;
			xamlMember.Setter = set_55_NumberBox_TextReadingOrder;
			break;
		case "Microsoft.UI.Xaml.Controls.NumberBox.ValidationMode":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.NumberBox");
			xamlMember = new XamlMember(this, "ValidationMode", "Microsoft.UI.Xaml.Controls.NumberBoxValidationMode");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_56_NumberBox_ValidationMode;
			xamlMember.Setter = set_56_NumberBox_ValidationMode;
			break;
		case "Microsoft.UI.Xaml.Controls.Expander.Header":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Expander");
			xamlMember = new XamlMember(this, "Header", "Object");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_57_Expander_Header;
			xamlMember.Setter = set_57_Expander_Header;
			break;
		case "Microsoft.UI.Xaml.Controls.Expander.ExpandDirection":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Expander");
			xamlMember = new XamlMember(this, "ExpandDirection", "Microsoft.UI.Xaml.Controls.ExpandDirection");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_58_Expander_ExpandDirection;
			xamlMember.Setter = set_58_Expander_ExpandDirection;
			break;
		case "Microsoft.UI.Xaml.Controls.Expander.HeaderTemplate":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Expander");
			xamlMember = new XamlMember(this, "HeaderTemplate", "Microsoft.UI.Xaml.DataTemplate");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_59_Expander_HeaderTemplate;
			xamlMember.Setter = set_59_Expander_HeaderTemplate;
			break;
		case "Microsoft.UI.Xaml.Controls.Expander.HeaderTemplateSelector":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Expander");
			xamlMember = new XamlMember(this, "HeaderTemplateSelector", "Microsoft.UI.Xaml.Controls.DataTemplateSelector");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_60_Expander_HeaderTemplateSelector;
			xamlMember.Setter = set_60_Expander_HeaderTemplateSelector;
			break;
		case "Microsoft.UI.Xaml.Controls.Expander.IsExpanded":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Expander");
			xamlMember = new XamlMember(this, "IsExpanded", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_61_Expander_IsExpanded;
			xamlMember.Setter = set_61_Expander_IsExpanded;
			break;
		case "Microsoft.UI.Xaml.Controls.Expander.TemplateSettings":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.Expander");
			xamlMember = new XamlMember(this, "TemplateSettings", "Microsoft.UI.Xaml.Controls.ExpanderTemplateSettings");
			xamlMember.Getter = get_62_Expander_TemplateSettings;
			xamlMember.SetIsReadOnly();
			break;
		case "NCWE.Studio.AssetGrid.CanDragToWorld":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.AssetGrid");
			xamlMember = new XamlMember(this, "CanDragToWorld", "Boolean");
			xamlMember.Getter = get_63_AssetGrid_CanDragToWorld;
			xamlMember.Setter = set_63_AssetGrid_CanDragToWorld;
			break;
		case "NCWE.Studio.AssetGrid.CardWidth":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.AssetGrid");
			xamlMember = new XamlMember(this, "CardWidth", "Double");
			xamlMember.Getter = get_64_AssetGrid_CardWidth;
			xamlMember.Setter = set_64_AssetGrid_CardWidth;
			break;
		case "NCWE.Studio.AssetGrid.Items":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.AssetGrid");
			xamlMember = new XamlMember(this, "Items", "System.Collections.Generic.IReadOnlyList`1<NCWE.Studio.LibraryItem>");
			xamlMember.Getter = get_65_AssetGrid_Items;
			xamlMember.SetIsReadOnly();
			break;
		case "NCWE.Studio.AssetGrid.SelectedItem":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.AssetGrid");
			xamlMember = new XamlMember(this, "SelectedItem", "NCWE.Studio.LibraryItem");
			xamlMember.Getter = get_66_AssetGrid_SelectedItem;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsAlphaEnabled":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsAlphaEnabled", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_67_ColorPicker_IsAlphaEnabled;
			xamlMember.Setter = set_67_ColorPicker_IsAlphaEnabled;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsMoreButtonVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsMoreButtonVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_68_ColorPicker_IsMoreButtonVisible;
			xamlMember.Setter = set_68_ColorPicker_IsMoreButtonVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsColorSliderVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsColorSliderVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_69_ColorPicker_IsColorSliderVisible;
			xamlMember.Setter = set_69_ColorPicker_IsColorSliderVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsHexInputVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsHexInputVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_70_ColorPicker_IsHexInputVisible;
			xamlMember.Setter = set_70_ColorPicker_IsHexInputVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.Color":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "Color", "Windows.UI.Color");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_71_ColorPicker_Color;
			xamlMember.Setter = set_71_ColorPicker_Color;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.ColorSpectrumComponents":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "ColorSpectrumComponents", "Microsoft.UI.Xaml.Controls.ColorSpectrumComponents");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_72_ColorPicker_ColorSpectrumComponents;
			xamlMember.Setter = set_72_ColorPicker_ColorSpectrumComponents;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.ColorSpectrumShape":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "ColorSpectrumShape", "Microsoft.UI.Xaml.Controls.ColorSpectrumShape");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_73_ColorPicker_ColorSpectrumShape;
			xamlMember.Setter = set_73_ColorPicker_ColorSpectrumShape;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsAlphaSliderVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsAlphaSliderVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_74_ColorPicker_IsAlphaSliderVisible;
			xamlMember.Setter = set_74_ColorPicker_IsAlphaSliderVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsAlphaTextInputVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsAlphaTextInputVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_75_ColorPicker_IsAlphaTextInputVisible;
			xamlMember.Setter = set_75_ColorPicker_IsAlphaTextInputVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsColorChannelTextInputVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsColorChannelTextInputVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_76_ColorPicker_IsColorChannelTextInputVisible;
			xamlMember.Setter = set_76_ColorPicker_IsColorChannelTextInputVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsColorPreviewVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsColorPreviewVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_77_ColorPicker_IsColorPreviewVisible;
			xamlMember.Setter = set_77_ColorPicker_IsColorPreviewVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.IsColorSpectrumVisible":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "IsColorSpectrumVisible", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_78_ColorPicker_IsColorSpectrumVisible;
			xamlMember.Setter = set_78_ColorPicker_IsColorSpectrumVisible;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.MaxHue":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "MaxHue", "Int32");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_79_ColorPicker_MaxHue;
			xamlMember.Setter = set_79_ColorPicker_MaxHue;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.MaxSaturation":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "MaxSaturation", "Int32");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_80_ColorPicker_MaxSaturation;
			xamlMember.Setter = set_80_ColorPicker_MaxSaturation;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.MaxValue":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "MaxValue", "Int32");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_81_ColorPicker_MaxValue;
			xamlMember.Setter = set_81_ColorPicker_MaxValue;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.MinHue":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "MinHue", "Int32");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_82_ColorPicker_MinHue;
			xamlMember.Setter = set_82_ColorPicker_MinHue;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.MinSaturation":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "MinSaturation", "Int32");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_83_ColorPicker_MinSaturation;
			xamlMember.Setter = set_83_ColorPicker_MinSaturation;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.MinValue":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "MinValue", "Int32");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_84_ColorPicker_MinValue;
			xamlMember.Setter = set_84_ColorPicker_MinValue;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.Orientation":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "Orientation", "Microsoft.UI.Xaml.Controls.Orientation");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_85_ColorPicker_Orientation;
			xamlMember.Setter = set_85_ColorPicker_Orientation;
			break;
		case "Microsoft.UI.Xaml.Controls.ColorPicker.PreviousColor":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.ColorPicker");
			xamlMember = new XamlMember(this, "PreviousColor", "System.Nullable`1<Windows.UI.Color>");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_86_ColorPicker_PreviousColor;
			xamlMember.Setter = set_86_ColorPicker_PreviousColor;
			break;
		case "Microsoft.UI.Xaml.Controls.RadioMenuFlyoutItem.GroupName":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.RadioMenuFlyoutItem");
			xamlMember = new XamlMember(this, "GroupName", "String");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_87_RadioMenuFlyoutItem_GroupName;
			xamlMember.Setter = set_87_RadioMenuFlyoutItem_GroupName;
			break;
		case "Microsoft.UI.Xaml.Controls.RadioMenuFlyoutItem.IsChecked":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.RadioMenuFlyoutItem");
			xamlMember = new XamlMember(this, "IsChecked", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_88_RadioMenuFlyoutItem_IsChecked;
			xamlMember.Setter = set_88_RadioMenuFlyoutItem_IsChecked;
			break;
		case "Microsoft.UI.Xaml.Controls.RadioMenuFlyoutItem.AreCheckStatesEnabled":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.RadioMenuFlyoutItem");
			xamlMember = new XamlMember(this, "AreCheckStatesEnabled", "Boolean");
			xamlMember.SetTargetTypeName("Microsoft.UI.Xaml.Controls.MenuFlyoutSubItem");
			xamlMember.SetIsDependencyProperty();
			xamlMember.SetIsAttachable();
			xamlMember.Getter = get_89_RadioMenuFlyoutItem_AreCheckStatesEnabled;
			xamlMember.Setter = set_89_RadioMenuFlyoutItem_AreCheckStatesEnabled;
			break;
		case "Microsoft.UI.Xaml.Controls.MenuBar.Items":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.MenuBar");
			xamlMember = new XamlMember(this, "Items", "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.MenuBarItem>");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_90_MenuBar_Items;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.MenuBarItem.Items":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.MenuBarItem");
			xamlMember = new XamlMember(this, "Items", "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.MenuFlyoutItemBase>");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_91_MenuBarItem_Items;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.MenuBarItem.Title":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.MenuBarItem");
			xamlMember = new XamlMember(this, "Title", "String");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_92_MenuBarItem_Title;
			xamlMember.Setter = set_92_MenuBarItem_Title;
			break;
		case "NCWE.Studio.Vfx.VfxCurveEditor.Title":
			_ = (XamlUserType)GetXamlTypeByName("NCWE.Studio.Vfx.VfxCurveEditor");
			xamlMember = new XamlMember(this, "Title", "String");
			xamlMember.Getter = get_93_VfxCurveEditor_Title;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.TreeViewNode.Children":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember = new XamlMember(this, "Children", "System.Collections.Generic.IList`1<Microsoft.UI.Xaml.Controls.TreeViewNode>");
			xamlMember.Getter = get_94_TreeViewNode_Children;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.TreeViewNode.Content":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember = new XamlMember(this, "Content", "Object");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_95_TreeViewNode_Content;
			xamlMember.Setter = set_95_TreeViewNode_Content;
			break;
		case "Microsoft.UI.Xaml.Controls.TreeViewNode.Depth":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember = new XamlMember(this, "Depth", "Int32");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_96_TreeViewNode_Depth;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.TreeViewNode.HasChildren":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember = new XamlMember(this, "HasChildren", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_97_TreeViewNode_HasChildren;
			xamlMember.SetIsReadOnly();
			break;
		case "Microsoft.UI.Xaml.Controls.TreeViewNode.HasUnrealizedChildren":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember = new XamlMember(this, "HasUnrealizedChildren", "Boolean");
			xamlMember.Getter = get_98_TreeViewNode_HasUnrealizedChildren;
			xamlMember.Setter = set_98_TreeViewNode_HasUnrealizedChildren;
			break;
		case "Microsoft.UI.Xaml.Controls.TreeViewNode.IsExpanded":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember = new XamlMember(this, "IsExpanded", "Boolean");
			xamlMember.SetIsDependencyProperty();
			xamlMember.Getter = get_99_TreeViewNode_IsExpanded;
			xamlMember.Setter = set_99_TreeViewNode_IsExpanded;
			break;
		case "Microsoft.UI.Xaml.Controls.TreeViewNode.Parent":
			_ = (XamlUserType)GetXamlTypeByName("Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember = new XamlMember(this, "Parent", "Microsoft.UI.Xaml.Controls.TreeViewNode");
			xamlMember.Getter = get_100_TreeViewNode_Parent;
			xamlMember.SetIsReadOnly();
			break;
		}
		return xamlMember;
	}
}
