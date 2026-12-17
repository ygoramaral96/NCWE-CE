// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NCWE.Formats.CustomMeshes;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class MaterialVariants
{
	public static byte[] Write(byte[] mesh, IReadOnlyDictionary<string, string> slots)
	{
		using CR2WFile cR2WFile = CustomCr2w.Read(mesh);
		Apply((cR2WFile.RootChunk as CMesh) ?? throw new InvalidDataException("Not a mesh."), slots);
		using MemoryStream memoryStream = new MemoryStream();
		using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			cR2WWriter.WriteFile(cR2WFile);
		}
		byte[] array = memoryStream.ToArray();
		using CR2WFile cR2WFile2 = CustomCr2w.Read(array);
		if (!(cR2WFile2.RootChunk is CMesh cMesh))
		{
			throw new InvalidDataException("A mesh variant cannot be read back.");
		}
		foreach (KeyValuePair<string, string> slot2 in slots)
		{
			var (slot, text3) = slot2;
			CMeshMaterialEntry cMeshMaterialEntry = cMesh.MaterialEntries.FirstOrDefault((CMeshMaterialEntry x) => x.Name.ToString() == slot);
			if (cMeshMaterialEntry == null || (bool)cMeshMaterialEntry.IsLocalInstance || (ushort)cMeshMaterialEntry.Index >= cMesh.ExternalMaterials.Count || !string.Equals(cMesh.ExternalMaterials[(ushort)cMeshMaterialEntry.Index].DepotPath.GetResolvedText(), text3, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException($"The mesh variant's slot {slot} does not refer to {text3}.");
			}
		}
		return array;
	}

	public static void Apply(CMesh mesh, IReadOnlyDictionary<string, string> slots)
	{
		foreach (KeyValuePair<string, string> slot2 in slots)
		{
			var (slot, path) = slot2;
			CMeshMaterialEntry? cMeshMaterialEntry = mesh.MaterialEntries.FirstOrDefault((CMeshMaterialEntry e) => e.Name.ToString() == slot) ?? throw new InvalidDataException("The mesh has no slot " + slot + ".");
			int num = mesh.ExternalMaterials.Select((CResourceAsyncReference<IMaterial> m, int i) => (m: m, i: i)).FirstOrDefault(((CResourceAsyncReference<IMaterial> m, int i) x) => string.Equals(x.m.DepotPath.GetResolvedText(), path, StringComparison.OrdinalIgnoreCase)).i;
			if (num >= mesh.ExternalMaterials.Count || !string.Equals(mesh.ExternalMaterials[num].DepotPath.GetResolvedText(), path, StringComparison.OrdinalIgnoreCase))
			{
				num = mesh.ExternalMaterials.Count;
				mesh.ExternalMaterials.Add(new CResourceAsyncReference<IMaterial>(path));
			}
			cMeshMaterialEntry.IsLocalInstance = false;
			cMeshMaterialEntry.Index = (ushort)num;
		}
	}
}
