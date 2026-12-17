// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace NCWE.Export;

internal static class Dpapi
{
	private struct Blob
	{
		public int Size;

		public nint Data;
	}

	private const int UiForbidden = 1;

	[DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CryptProtectData(ref Blob data, string? description, ref Blob entropy, nint reserved, nint prompt, int flags, out Blob result);

	[DllImport("crypt32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CryptUnprotectData(ref Blob data, nint description, ref Blob entropy, nint reserved, nint prompt, int flags, out Blob result);

	[DllImport("kernel32.dll")]
	private static extern nint LocalFree(nint memory);

	public static byte[] Protect(byte[] data, byte[] entropy)
	{
		return Run(data, entropy, protect: true);
	}

	public static byte[] Unprotect(byte[] data, byte[] entropy)
	{
		return Run(data, entropy, protect: false);
	}

	private static byte[] Run(byte[] data, byte[] entropy, bool protect)
	{
		if (!OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("The Open//77 session is kept with Windows data protection.");
		}
		GCHandle gCHandle = GCHandle.Alloc(data, GCHandleType.Pinned);
		GCHandle gCHandle2 = GCHandle.Alloc(entropy, GCHandleType.Pinned);
		try
		{
			Blob data2 = new Blob
			{
				Size = data.Length,
				Data = gCHandle.AddrOfPinnedObject()
			};
			Blob entropy2 = new Blob
			{
				Size = entropy.Length,
				Data = gCHandle2.AddrOfPinnedObject()
			};
			if (!(protect ? CryptProtectData(ref data2, "NCWE Open77 session", ref entropy2, IntPtr.Zero, IntPtr.Zero, 1, out var result) : CryptUnprotectData(ref data2, IntPtr.Zero, ref entropy2, IntPtr.Zero, IntPtr.Zero, 1, out result)))
			{
				throw new CryptographicException(Marshal.GetLastWin32Error());
			}
			try
			{
				byte[] array = new byte[result.Size];
				Marshal.Copy(result.Data, array, 0, result.Size);
				return array;
			}
			finally
			{
				LocalFree(result.Data);
			}
		}
		finally
		{
			gCHandle.Free();
			gCHandle2.Free();
		}
	}
}
