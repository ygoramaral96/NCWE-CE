// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Formats.CustomMeshes;
using SixLabors.ImageSharp;

namespace NCWE.Formats.Fx;

public sealed class VfxLibrarySource(VfxLibrary library) : ICustomVfxSource
{
	public VfxLibrary Library => library;

	public bool Has(string path)
	{
		string text = VfxPaths.IdOf(path);
		if (text != null)
		{
			return library.Contains(text);
		}
		return false;
	}

	public FxEffect? ReadEffect(string path)
	{
		if (path.EndsWith(".effect", StringComparison.OrdinalIgnoreCase))
		{
			string text = VfxPaths.IdOf(path);
			if (text != null)
			{
				VfxAsset vfxAsset = library.Get(text);
				if (vfxAsset != null)
				{
					return VfxCompiler.ToEffect(vfxAsset);
				}
			}
		}
		return null;
	}

	public FxSystem? ReadParticleSystem(string path)
	{
		if (path.EndsWith(".particle", StringComparison.OrdinalIgnoreCase))
		{
			string text = VfxPaths.IdOf(path);
			if (text != null)
			{
				VfxAsset vfxAsset = library.Get(text);
				if (vfxAsset != null)
				{
					return VfxCompiler.ToSystem(vfxAsset);
				}
			}
		}
		return null;
	}

	public TextureData? Texture(ulong hash, int maximumSize)
	{
		string text = library.TextureFileByHash(hash);
		if (text == null)
		{
			return null;
		}
		try
		{
			return VfxTextureFiles.Load(text, maximumSize);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is NotSupportedException || ex is UnknownImageFormatException || ex is InvalidImageContentException) ? true : false)
		{
			return null;
		}
	}

	public IReadOnlyList<CookedFile> Cook(string path, List<string>? notes = null)
	{
		string text = VfxPaths.IdOf(path);
		VfxAsset? obj = ((text != null) ? library.Get(text) : null) ?? throw new FileNotFoundException("This effect is no longer in your VFX library: " + path);
		obj.Emitters = obj.Emitters.Select((VfxEmitter e) => VfxMerge.MergeDuplicates(e, notes)).ToList();
		return VfxResourceWriter.Cook(obj, (string name) => (!File.Exists(library.TextureFile(name))) ? null : File.ReadAllBytes(library.TextureFile(name)), notes);
	}
}
