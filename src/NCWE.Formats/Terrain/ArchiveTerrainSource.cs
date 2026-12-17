// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core.Terrain;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Terrain;

public sealed class ArchiveTerrainSource(GameArchiveIndex index) : ITerrainSource
{
	public const string SetupPath = "base\\worlds\\03_night_city\\multilayer_terrain.mlsetup";

	private string[]? _layerNames;

	public TerrainBase? Read(TerrainCell cell, CancellationToken cancellation = default(CancellationToken))
	{
		using CR2WFile cR2WFile = index.ReadTerrainCell(cell);
		if (!(cR2WFile?.RootChunk is CMesh mesh))
		{
			return null;
		}
		cancellation.ThrowIfCancellationRequested();
		float[] array = Rasterize(TerrainCellMesh.Read(mesh));
		bool[] array2 = new bool[16384];
		for (int i = 0; i < 128; i++)
		{
			for (int j = 0; j < 128; j++)
			{
				array2[i * 128 + j] = !float.IsNaN(array[TerrainBase.Index(j * 2 + 1, i * 2 + 1)]);
			}
		}
		float num = UvSpan(mesh);
		TerrainPaintLayers paint;
		if (cR2WFile.EmbeddedFiles.Select((ICR2WEmbeddedFile e) => e.Content).OfType<Multilayer_Mask>().FirstOrDefault()?.RenderResourceBlob.RenderResourceBlobPC?.Chunk is rendRenderMultilayerMaskBlob blob)
		{
			MaskLayers maskLayers = MultilayerMaskCodec.Decode(blob);
			paint = new TerrainPaintLayers
			{
				Width = maskLayers.Width,
				Height = maskLayers.Height,
				Span = num,
				Layers = maskLayers.Layers
			};
		}
		else
		{
			byte[] array3 = new byte[256];
			Array.Fill(array3, byte.MaxValue);
			paint = new TerrainPaintLayers
			{
				Width = 16,
				Height = 16,
				Span = num,
				Layers = new byte[1][] { array3 }
			};
		}
		return new TerrainBase
		{
			Cell = cell,
			Visual = array,
			Covered = array2,
			UvSpan = num,
			Paint = paint,
			LayerNames = LayerNames()
		};
	}

	public static float UvSpan(CMesh mesh)
	{
		foreach (CMaterialInstance item in mesh.PreloadLocalMaterialInstances.Select((CHandle<IMaterial> h) => h.Chunk).OfType<CMaterialInstance>())
		{
			foreach (CKeyValuePair value in item.Values)
			{
				if (value.Key == (CName)"UVGenScaleOffset" && value.Value is WolvenKit.RED4.Types.Vector4 vector && (float)vector.X > 1E-05f)
				{
					return 1f / vector.X;
				}
			}
		}
		return 130f;
	}

	public string[] LayerNames()
	{
		if (_layerNames != null)
		{
			return _layerNames;
		}
		string[] layerNames = Array.Empty<string>();
		try
		{
			using CR2WFile cR2WFile = index.ReadFile("base\\worlds\\03_night_city\\multilayer_terrain.mlsetup");
			if (cR2WFile?.RootChunk is Multilayer_Setup { Layers: var layers })
			{
				layerNames = layers.Select((Multilayer_Layer l) => Path.GetFileNameWithoutExtension(l.Material.DepotPath.GetResolvedText() ?? "")).ToArray();
			}
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is IOException || ex is InvalidCastException) ? true : false)
		{
		}
		return _layerNames = layerNames;
	}

	public static float[] Rasterize(TerrainCellMesh geometry)
	{
		float[] array = new float[66049];
		Array.Fill(array, float.NaN);
		foreach (var item4 in geometry.Triangles())
		{
			System.Numerics.Vector3 item = item4.A;
			System.Numerics.Vector3 item2 = item4.B;
			System.Numerics.Vector3 item3 = item4.C;
			System.Numerics.Vector2 vector = new System.Numerics.Vector2((item.X + 64f) / 0.5f, (item.Y + 64f) / 0.5f);
			System.Numerics.Vector2 vector2 = new System.Numerics.Vector2((item2.X + 64f) / 0.5f, (item2.Y + 64f) / 0.5f);
			System.Numerics.Vector2 vector3 = new System.Numerics.Vector2((item3.X + 64f) / 0.5f, (item3.Y + 64f) / 0.5f);
			float num = (vector2.X - vector.X) * (vector3.Y - vector.Y) - (vector3.X - vector.X) * (vector2.Y - vector.Y);
			if (MathF.Abs(num) < 1E-09f)
			{
				continue;
			}
			int num2 = Math.Max(0, (int)MathF.Floor(MathF.Min(vector.X, MathF.Min(vector2.X, vector3.X))));
			int num3 = Math.Min(256, (int)MathF.Ceiling(MathF.Max(vector.X, MathF.Max(vector2.X, vector3.X))));
			int num4 = Math.Max(0, (int)MathF.Floor(MathF.Min(vector.Y, MathF.Min(vector2.Y, vector3.Y))));
			int num5 = Math.Min(256, (int)MathF.Ceiling(MathF.Max(vector.Y, MathF.Max(vector2.Y, vector3.Y))));
			for (int i = num4; i <= num5; i++)
			{
				for (int j = num2; j <= num3; j++)
				{
					float num6 = ((vector2.X - (float)j) * (vector3.Y - (float)i) - (vector3.X - (float)j) * (vector2.Y - (float)i)) / num;
					float num7 = ((vector3.X - (float)j) * (vector.Y - (float)i) - (vector.X - (float)j) * (vector3.Y - (float)i)) / num;
					float num8 = 1f - num6 - num7;
					if (!(num6 < -0.0001f) && !(num7 < -0.0001f) && !(num8 < -0.0001f))
					{
						array[TerrainBase.Index(j, i)] = num6 * item.Z + num7 * item2.Z + num8 * item3.Z;
					}
				}
			}
		}
		return array;
	}
}
