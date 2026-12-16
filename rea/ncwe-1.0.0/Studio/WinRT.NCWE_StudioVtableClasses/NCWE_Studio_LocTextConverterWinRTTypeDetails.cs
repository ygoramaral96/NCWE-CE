using System.Runtime.InteropServices;
using ABI.Microsoft.UI.Xaml.Data;

namespace WinRT.NCWE_StudioVtableClasses;

internal sealed class NCWE_Studio_LocTextConverterWinRTTypeDetails : IWinRTExposedTypeDetails
{
	public ComWrappers.ComInterfaceEntry[] GetExposedInterfaces()
	{
		return new ComWrappers.ComInterfaceEntry[1]
		{
			new ComWrappers.ComInterfaceEntry
			{
				IID = IValueConverterMethods.IID,
				Vtable = IValueConverterMethods.AbiToProjectionVftablePtr
			}
		};
	}
}
