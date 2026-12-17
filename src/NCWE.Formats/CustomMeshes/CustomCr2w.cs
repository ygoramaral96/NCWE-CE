// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Text;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.CustomMeshes;

internal static class CustomCr2w
{
	public static byte[] Write(RedBaseClass root)
	{
		CR2WFile file = new CR2WFile
		{
			RootChunk = root
		};
		using MemoryStream memoryStream = new MemoryStream();
		using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			cR2WWriter.WriteFile(file);
		}
		return memoryStream.ToArray();
	}

	public static CR2WFile Read(byte[] bytes)
	{
		using MemoryStream input = new MemoryStream(bytes);
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException("A generated resource could not be read back.");
		}
		return file;
	}
}
