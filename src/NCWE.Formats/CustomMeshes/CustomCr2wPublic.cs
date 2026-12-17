// SPDX-License-Identifier: GPL-3.0-only
using WolvenKit.RED4.Archive.CR2W;

namespace NCWE.Formats.CustomMeshes;

public static class CustomCr2wPublic
{
	public static CR2WFile Read(byte[] bytes)
	{
		return CustomCr2w.Read(bytes);
	}
}
