using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ABI.System.Collections.Generic;

namespace WinRT.NCWE_StudioGenericHelpers;

internal static class KeyValuePair_ulong_string
{
	private static readonly bool _initialized = Init();

	internal static bool Initialized => _initialized;

	private unsafe static bool Init()
	{
		return KeyValuePairMethods<ulong, ulong, string, nint>.InitCcw((delegate* unmanaged[Stdcall]<nint, ulong*, int>)(&Do_Abi_get_Key_0), (delegate* unmanaged[Stdcall]<nint, nint*, int>)(&Do_Abi_get_Value_1));
	}

	[UnmanagedCallersOnly(CallConvs = new Type[] { typeof(CallConvStdcall) })]
	private unsafe static int Do_Abi_get_Key_0(nint thisPtr, ulong* __return_value__)
	{
		ulong num = 0uL;
		*__return_value__ = 0uL;
		try
		{
			num = KeyValuePairMethods<ulong, string>.Abi_get_Key_0(thisPtr);
			*__return_value__ = num;
		}
		catch (Exception ex)
		{
			ExceptionHelpers.SetErrorInfo(ex);
			return ExceptionHelpers.GetHRForException(ex);
		}
		return 0;
	}

	[UnmanagedCallersOnly(CallConvs = new Type[] { typeof(CallConvStdcall) })]
	private unsafe static int Do_Abi_get_Value_1(nint thisPtr, nint* __return_value__)
	{
		string text = null;
		*__return_value__ = 0;
		try
		{
			text = KeyValuePairMethods<ulong, string>.Abi_get_Value_1(thisPtr);
			*__return_value__ = MarshalString.FromManaged(text);
		}
		catch (Exception ex)
		{
			ExceptionHelpers.SetErrorInfo(ex);
			return ExceptionHelpers.GetHRForException(ex);
		}
		return 0;
	}
}
