using System.Runtime.InteropServices;
using ABI.Microsoft.UI.Xaml;
using ABI.Microsoft.UI.Xaml.Markup;

namespace WinRT.NCWE_StudioVtableClasses;

internal sealed class NCWE_Studio_MainWindow_MainWindow_obj282_BindingsWinRTTypeDetails : IWinRTExposedTypeDetails
{
	public ComWrappers.ComInterfaceEntry[] GetExposedInterfaces()
	{
		return new ComWrappers.ComInterfaceEntry[3]
		{
			new ComWrappers.ComInterfaceEntry
			{
				IID = IDataTemplateExtensionMethods.IID,
				Vtable = IDataTemplateExtensionMethods.AbiToProjectionVftablePtr
			},
			new ComWrappers.ComInterfaceEntry
			{
				IID = IDataTemplateComponentMethods.IID,
				Vtable = IDataTemplateComponentMethods.AbiToProjectionVftablePtr
			},
			new ComWrappers.ComInterfaceEntry
			{
				IID = IComponentConnectorMethods.IID,
				Vtable = IComponentConnectorMethods.AbiToProjectionVftablePtr
			}
		};
	}
}
