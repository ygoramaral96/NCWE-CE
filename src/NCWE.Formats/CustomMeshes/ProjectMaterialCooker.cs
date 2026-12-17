// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.CustomMeshes;

public static class ProjectMaterialCooker
{
	public const int MaxTextureSize = 2048;

	public static IReadOnlyList<CookedFile> Cook(Guid project, ProjectMaterial material, MaterialStore? store, CancellationToken cancellation = default(CancellationToken))
	{
		List<CookedFile> list = new List<CookedFile>();
		foreach (MaterialInstances.OwnTexture item in MaterialInstances.OwnTextures(material.Material))
		{
			cancellation.ThrowIfCancellationRequested();
			string path = store?.TexturePath(item.File) ?? throw new FileNotFoundException($"Material \"{material.Name}\": its texture {item.File} is not in this computer's material store (Materials\\textures).");
			RgbaImage rgbaImage = item.Prepare(TextureFiles.Fit(TextureFiles.Load(path), 2048));
			list.Add(new CookedFile(MaterialPaths.Texture(project, material, item.Channel), XbmWriter.Write(rgbaImage, item.Kind(rgbaImage))));
		}
		CMaterialInstance root = MaterialInstances.Build(material.Material, (string channel, string _) => MaterialPaths.Texture(project, material, channel));
		list.Insert(0, new CookedFile(MaterialPaths.Instance(project, material), CustomCr2w.Write(root)));
		return list;
	}
}
