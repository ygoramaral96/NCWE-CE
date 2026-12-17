// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Render;

public static class Gizmo
{
	public static string Version => Marshal.PtrToStringUTF8(NativeVersion());

	[DllImport("ncwe-gizmo", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ncwe_gizmo_version")]
	private static extern nint NativeVersion();

	[DllImport("ncwe-gizmo", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ncwe_gizmo_begin")]
	public static extern void Begin(nint context);

	[DllImport("ncwe-gizmo", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ncwe_gizmo_manipulate")]
	public static extern int Manipulate(in Matrix4x4 view, in Matrix4x4 projection, ref Matrix4x4 model, float x, float y, float w, float h, int operation);

	[DllImport("ncwe-gizmo", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ncwe_gizmo_manipulate_ex")]
	private unsafe static extern int ManipulateEx(in Matrix4x4 view, in Matrix4x4 projection, ref Matrix4x4 model, float x, float y, float w, float h, int operation, int mode, float* snap, float size);

	public unsafe static int Manipulate(in Matrix4x4 view, in Matrix4x4 projection, ref Matrix4x4 model, float x, float y, float w, float h, int operation, bool world, float? snap, float size = 0f)
	{
		float* ptr = stackalloc float[3];
		if (snap.HasValue)
		{
			float valueOrDefault = snap.GetValueOrDefault();
			*ptr = (ptr[1] = (ptr[2] = valueOrDefault));
		}
		return ManipulateEx(in view, in projection, ref model, x, y, w, h, operation, world ? 1 : 0, (!snap.HasValue) ? null : ptr, size);
	}

	[DllImport("ncwe-gizmo", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ncwe_gizmo_using")]
	public static extern int IsUsing();

	[DllImport("ncwe-gizmo", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ncwe_gizmo_over")]
	public static extern int IsOver();
}
