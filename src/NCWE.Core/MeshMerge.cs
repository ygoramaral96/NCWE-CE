// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public static class MeshMerge
{
	public static MeshAsset Merge(string resourcePath, IEnumerable<(MeshAsset Mesh, PlacementTransform Local, string Appearance)> sources)
	{
		List<MeshPart> list = new List<MeshPart>();
		List<SurfaceTexture> list2 = new List<SurfaceTexture>();
		List<Vector4> list3 = new List<Vector4>();
		bool flag = false;
		foreach (var source in sources)
		{
			MeshAsset item = source.Mesh;
			PlacementTransform item2 = source.Local;
			string item3 = source.Appearance;
			Matrix4x4 viewMatrix = item2.ViewMatrix;
			Matrix4x4.Invert(viewMatrix, out var result);
			Matrix4x4 matrix = Matrix4x4.Transpose(result);
			IReadOnlyDictionary<string, Vector4[]> appearanceColors = item.AppearanceColors;
			Vector4[] array = ((appearanceColors != null) ? (appearanceColors.GetValueOrDefault(item3) ?? appearanceColors.GetValueOrDefault("default")) : null);
			uint num = ((item.Parts.Length == 0) ? 1u : item.Parts.Min((MeshPart p) => p.LodMask));
			for (int num2 = 0; num2 < item.Parts.Length; num2++)
			{
				MeshPart meshPart = item.Parts[num2];
				if (meshPart.LodMask == num)
				{
					MeshVertex[] array2 = new MeshVertex[meshPart.Vertices.Length];
					for (int num3 = 0; num3 < array2.Length; num3++)
					{
						Vector3 value = Vector3.TransformNormal(meshPart.Vertices[num3].Normal, matrix);
						array2[num3] = new MeshVertex(Vector3.Transform(meshPart.Vertices[num3].Position, viewMatrix), (value.LengthSquared() > 1E-12f) ? Vector3.Normalize(value) : Vector3.UnitY);
					}
					list.Add(meshPart with
					{
						Vertices = array2,
						LodMask = 1u
					});
					IReadOnlyList<SurfaceTexture> partTextures = item.PartTextures;
					SurfaceTexture surfaceTexture = ((partTextures != null && num2 < partTextures.Count) ? partTextures[num2] : null);
					list2.Add(surfaceTexture);
					flag |= (object)surfaceTexture != null;
					list3.Add((array != null && num2 < array.Length) ? array[num2] : default(Vector4));
				}
			}
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("Nothing to merge: the entity has no displayable mesh.");
		}
		return new MeshAsset(resourcePath, "merged:" + resourcePath + ":" + list.Count, list.ToArray(), Bounds3.From(list.SelectMany((MeshPart p) => p.Vertices.Select((MeshVertex v) => v.Position))), "", 0.0)
		{
			PartTextures = (flag ? list2 : null),
			AppearanceColors = new Dictionary<string, Vector4[]> { ["default"] = list3.ToArray() }
		};
	}
}
