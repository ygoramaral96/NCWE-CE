using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;
using WinRT;

namespace NCWE.Studio.Viewport;

internal static class SwapChainPanels
{
	private static readonly Guid NativeIid = new Guid("63aad0b8-7c24-40ff-85a8-640d944cc325");

	public unsafe static void Set(SwapChainPanel panel, nint swapChain)
	{
		Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((IWinRTObject)panel).NativeObject.ThisPtr, in NativeIid, out var ppv));
		try
		{
			Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, int>)(*(IntPtr*)((nint)(*(IntPtr*)ppv) + (nint)3 * (nint)sizeof(void*))))(ppv, swapChain));
		}
		finally
		{
			Marshal.Release(ppv);
		}
	}

	public static void Detach(SwapChainPanel panel)
	{
		try
		{
			Set(panel, 0);
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			App.TraceLine("Detaching a swap chain failed: " + ex.Message);
		}
	}
}
