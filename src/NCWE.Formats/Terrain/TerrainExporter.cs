// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Core.Terrain;
using NCWE.Formats.CustomMeshes;
using WolvenKit.Common.FNV1A;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Terrain;

public static class TerrainExporter
{
	public sealed record FoliageExport(CookedFile? File, IReadOnlyList<PreparedNode> Nodes, IReadOnlyList<ExtraNodeDeletion> Deletions, int Moved, int Removed);

	public const string NodeType = "worldTerrainCollisionNode";

	public const int ProxyLevels = 5;

	public const string FoliageNodeType = "worldFoliageNode";

	public static async Task<TerrainExport> BuildAsync(GameArchiveIndex index, Guid project, IReadOnlyDictionary<string, TerrainCellData> terrain, IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken), IReadOnlyCollection<TerrainShape>? shapes = null)
	{
		ArchiveTerrainSource source = new ArchiveTerrainSource(index);
		TerrainSculptor sculptor = new TerrainSculptor(source);
		sculptor.SetCommitted(terrain);
		if (shapes != null && shapes.Count > 0)
		{
			progress?.Report($"Terrain under {shapes.Count} road(s)...");
			sculptor.Load((from p in shapes.SelectMany((TerrainShape s) => s.Line)
				select TerrainCell.At(p.X, p.Y)).Distinct().SelectMany((TerrainCell c) => Enumerable.Range(-1, 3).SelectMany((int dy) => from dx in Enumerable.Range(-1, 3)
				select new TerrainCell(c.X + dx, c.Y + dy))).Distinct(), cancellation);
			sculptor.SetShapes(shapes);
			sculptor.Load(sculptor.ShapedCells.ToArray(), cancellation);
		}
		TerrainCell[] cells = sculptor.EditedCells.Order().ToArray();
		sculptor.Load(cells.SelectMany((TerrainCell c) => Enumerable.Range(-1, 3).SelectMany((int dy) => from dx in Enumerable.Range(-1, 3)
			select new TerrainCell(c.X + dx, c.Y + dy))).Distinct(), cancellation);
		List<CookedFile> files = new List<CookedFile>();
		List<PreparedNode> nodes = new List<PreparedNode>();
		List<ExtraNodeDeletion> deletions = new List<ExtraNodeDeletion>();
		int sculpted = 0;
		int painted = 0;
		int cut = 0;
		int missing = 0;
		List<string> notes = new List<string>();
		TerrainCell[] array = cells;
		for (int num = 0; num < array.Length; num++)
		{
			TerrainCell cell = array[num];
			cancellation.ThrowIfCancellationRequested();
			TerrainBase @base = sculptor.Base(cell);
			if (@base != null)
			{
				TerrainCellEdit edit = sculptor.Effective(cell);
				if (edit != null)
				{
					if (edit.Height != null || edit.Holes != null || edit.Paint != null)
					{
						progress?.Report($"Terrain cell {cell}: mesh...");
						if (edit.Height != null)
						{
							sculpted++;
						}
						if (edit.Paint != null)
						{
							painted++;
						}
						if (edit.Holes != null)
						{
							cut++;
						}
						List<CookedFile> list = files;
						string meshPath = cell.MeshPath;
						list.Add(new CookedFile(meshPath, await Task.Run(() => CellMesh(index, sculptor, @base, edit), cancellation)));
						progress?.Report($"Terrain cell {cell}: collision...");
						TerrainCollision terrainCollision = await index.FindTerrainCollisionAsync(cell, cancellation);
						if ((object)terrainCollision == null || !terrainCollision.Standard || terrainCollision.Node == null)
						{
							missing++;
							notes.Add($"Cell {cell}: no terrain collision node found; only its look changes.");
						}
						else
						{
							var (node, transform, bounds) = CollisionNode(sculptor, @base, edit, terrainCollision);
							nodes.Add(new PreparedNode($"terrain-collision-{cell}", node, transform, null, bounds));
							deletions.Add(new ExtraNodeDeletion(terrainCollision.SectorPath, terrainCollision.ExpectedNodes, terrainCollision.Placement, "worldTerrainCollisionNode"));
						}
					}
					continue;
				}
			}
			notes.Add($"Cell {cell}: no game terrain there; skipped.");
		}
		int proxies = 0;
		foreach (string path in ProxyPaths(cells).Where(index.Contains))
		{
			cancellation.ThrowIfCancellationRequested();
			progress?.Report("Distant terrain: " + Path.GetFileNameWithoutExtension(path) + "...");
			byte[] array2 = await Task.Run(() => ProxyMesh(index, sculptor, path), cancellation);
			if (array2 != null)
			{
				files.Add(new CookedFile(path, array2));
				proxies++;
			}
		}
		int collisions = nodes.Count;
		progress?.Report("Terrain: plants on the edited ground...");
		FoliageExport foliageExport = await FoliageAsync(index, project, sculptor, cells, cancellation);
		CookedFile file = foliageExport.File;
		if ((object)file != null)
		{
			files.Add(file);
		}
		nodes.AddRange(foliageExport.Nodes);
		deletions.AddRange(foliageExport.Deletions);
		return new TerrainExport(files, nodes, deletions, new TerrainExportSummary(cells.Length, collisions, missing, sculpted, painted, cut, notes.ToArray())
		{
			Proxies = proxies,
			PlantNodes = foliageExport.Deletions.Count,
			PlantsMoved = foliageExport.Moved,
			PlantsRemoved = foliageExport.Removed
		});
	}

	public static IEnumerable<string> ProxyPaths(IEnumerable<TerrainCell> cells)
	{
		return from p in cells.SelectMany((TerrainCell c) => from level in Enumerable.Range(1, 5)
				select (level: level, Block(c, level))).Distinct()
			select ProxyPath(p.level, p.Item2);
	}

	private static TerrainCell Block(TerrainCell cell, int level)
	{
		int num = 1 << level;
		return new TerrainCell((int)Math.Floor((double)(cell.X - 16384) / (double)num) * num + 16384, (int)Math.Floor((double)(cell.Y - 16384) / (double)num) * num + 16384);
	}

	public static string ProxyPath(int level, TerrainCell block)
	{
		return $"base\\worlds\\03_night_city\\sectors\\_global\\terrain\\terrain_aaayaai_prefab_lod{level}_{block.X}_{block.Y}.mesh";
	}

	private static (int Level, TerrainCell Block)? ParseProxy(string path)
	{
		Match match = Regex.Match(Path.GetFileNameWithoutExtension(path), "_prefab_lod(\\d+)_(\\d+)_(\\d+)$");
		if (!match.Success)
		{
			return null;
		}
		return (int.Parse(match.Groups[1].Value), new TerrainCell(int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value)));
	}

	public static byte[]? ProxyMesh(GameArchiveIndex index, TerrainSculptor sculptor, string path)
	{
		(int, TerrainCell)? tuple = ParseProxy(path);
		if (tuple.HasValue)
		{
			(int Level, TerrainCell Block) proxy = tuple.GetValueOrDefault();
			using CR2WFile cR2WFile = index.ReadFile(path);
			if (!(cR2WFile?.RootChunk is CMesh mesh))
			{
				return null;
			}
			int num = 1 << proxy.Level;
			System.Numerics.Vector2 centre = proxy.Block.Minimum + new System.Numerics.Vector2((float)num * 128f / 2f);
			TerrainCellMesh terrainCellMesh = TerrainCellMesh.Read(mesh);
			float moved = 0f;
			TerrainCellMesh.ChunkGeometry[] array = terrainCellMesh.Chunks.Select((TerrainCellMesh.ChunkGeometry c) => new TerrainCellMesh.ChunkGeometry(c.Positions.Select((System.Numerics.Vector3 p) =>
			{
				float num8 = sculptor.DeltaAt(centre + new System.Numerics.Vector2(p.X, p.Y));
				moved = Math.Max(moved, MathF.Abs(num8));
				System.Numerics.Vector3 result = p;
				result.Z = p.Z + num8;
				return result;
			}).ToArray(), c.Indices)).ToArray();
			TerrainCell[] array2 = sculptor.EditedCells.Where((TerrainCell c) => sculptor.Edit(c)?.Paint != null && sculptor.Base(c) != null && Block(c, proxy.Level) == proxy.Block).ToArray();
			if (moved < 0.001f && array2.Length == 0)
			{
				return null;
			}
			float num2 = ArchiveTerrainSource.UvSpan(mesh);
			if (moved >= 0.001f)
			{
				TerrainCellMesh.Write(mesh, array);
				CBitmapTexture cBitmapTexture = cR2WFile.EmbeddedFiles.Select((ICR2WEmbeddedFile e) => e.Content).OfType<CBitmapTexture>().FirstOrDefault((CBitmapTexture t) => (Enums.ETextureCompression)t.Setup.Compression == Enums.ETextureCompression.TCM_Normalmap);
				if (cBitmapTexture != null)
				{
					RgbaImage rgbaImage = XbmReader.Decode(cBitmapTexture);
					if ((object)rgbaImage != null)
					{
						Replace(cBitmapTexture, XbmWriter.Build(TiltNormals(rgbaImage, sculptor, centre, num2), TextureKind.Normal));
					}
				}
			}
			if (array2.Length != 0)
			{
				Multilayer_Mask multilayer_Mask = cR2WFile.EmbeddedFiles.Select((ICR2WEmbeddedFile e) => e.Content).OfType<Multilayer_Mask>().FirstOrDefault();
				if (multilayer_Mask != null && multilayer_Mask.RenderResourceBlob.RenderResourceBlobPC?.Chunk is rendRenderMultilayerMaskBlob blob)
				{
					MaskLayers layers = MultilayerMaskCodec.Decode(blob);
					Dictionary<TerrainCell, (TerrainPaintEdit, TerrainPaintLayers)> dictionary = array2.ToDictionary((TerrainCell c) => c, (TerrainCell c) => (Edit: sculptor.Edit(c).Paint, Layers: sculptor.Edit(c).Paint.Resolve(sculptor.Base(c))));
					int count = Math.Max(layers.Layers.Length, dictionary.Values.Max(((TerrainPaintEdit Edit, TerrainPaintLayers Layers) r) => r.Layers.Count));
					byte[][] array3 = (from l in Enumerable.Range(0, count)
						select (l >= layers.Layers.Length) ? new byte[layers.Width * layers.Height] : layers.Layers[l]).ToArray();
					for (int num3 = 0; num3 < layers.Height; num3++)
					{
						for (int num4 = 0; num4 < layers.Width; num4++)
						{
							System.Numerics.Vector2 vector = centre + new System.Numerics.Vector2((((float)num4 + 0.5f) / (float)layers.Width - 0.5f) * num2, (0.5f - ((float)num3 + 0.5f) / (float)layers.Height) * num2);
							if (!dictionary.TryGetValue(TerrainCell.At(vector), out var value))
							{
								continue;
							}
							System.Numerics.Vector2 vector2 = value.Item2.PixelOf(vector - TerrainCell.At(vector).Centre);
							int num5 = Math.Clamp((int)MathF.Round(vector2.X), 0, value.Item2.Width - 1);
							int num6 = Math.Clamp((int)MathF.Round(vector2.Y), 0, value.Item2.Height - 1);
							for (int num7 = 0; num7 < value.Item2.Count; num7++)
							{
								if (num7 < value.Item1.Layers.Length && value.Item1.Layers[num7] != null)
								{
									array3[num7][num3 * layers.Width + num4] = value.Item2.Layers[num7][num6 * value.Item2.Width + num5];
								}
							}
						}
					}
					MultilayerMaskCodec.Encode(blob, new MaskLayers(layers.Width, layers.Height, array3));
				}
			}
			using MemoryStream memoryStream = new MemoryStream();
			using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
			{
				cR2WWriter.WriteFile(cR2WFile);
			}
			byte[] array4 = memoryStream.ToArray();
			Verify(array4, array.Select((TerrainCellMesh.ChunkGeometry c) => new TerrainMesher.Chunk(c.Positions, c.Indices)).ToArray(), array2.Length != 0);
			return array4;
		}
		return null;
	}

	private static RgbaImage TiltNormals(RgbaImage image, TerrainSculptor sculptor, System.Numerics.Vector2 centre, float span)
	{
		byte[] array = (byte[])image.Pixels.Clone();
		float num = span / (float)image.Width;
		for (int i = 0; i < image.Height; i++)
		{
			for (int j = 0; j < image.Width; j++)
			{
				System.Numerics.Vector2 vector = centre + new System.Numerics.Vector2((((float)j + 0.5f) / (float)image.Width - 0.5f) * span, (0.5f - ((float)i + 0.5f) / (float)image.Height) * span);
				float num2 = (sculptor.DeltaAt(vector + new System.Numerics.Vector2(num, 0f)) - sculptor.DeltaAt(vector - new System.Numerics.Vector2(num, 0f))) / (2f * num);
				float num3 = (sculptor.DeltaAt(vector + new System.Numerics.Vector2(0f, num)) - sculptor.DeltaAt(vector - new System.Numerics.Vector2(0f, num))) / (2f * num);
				if (num2 != 0f || num3 != 0f)
				{
					int num4 = (i * image.Width + j) * 4;
					float num5 = (float)(int)array[num4] / 127.5f - 1f;
					float num6 = (float)(int)array[num4 + 1] / 127.5f - 1f;
					float num7 = MathF.Sqrt(Math.Max(0.0001f, 1f - num5 * num5 - num6 * num6));
					System.Numerics.Vector3 vector2 = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(0f - ((0f - num5) / num7 + num2), 0f - ((0f - num6) / num7 + num3), 1f));
					array[num4] = (byte)Math.Clamp(MathF.Round((vector2.X * 0.5f + 0.5f) * 255f), 0f, 255f);
					array[num4 + 1] = (byte)Math.Clamp(MathF.Round((vector2.Y * 0.5f + 0.5f) * 255f), 0f, 255f);
					array[num4 + 2] = (byte)Math.Clamp(MathF.Round((vector2.Z * 0.5f + 0.5f) * 255f), 0f, 255f);
				}
			}
		}
		return new RgbaImage(image.Width, image.Height, array);
	}

	public static byte[] CellMesh(GameArchiveIndex index, TerrainSculptor sculptor, TerrainBase @base, TerrainCellEdit edit)
	{
		TerrainCell cell = @base.Cell;
		using CR2WFile cR2WFile = index.ReadTerrainCell(cell) ?? throw new FileNotFoundException(cell.MeshPath);
		CMesh mesh = (CMesh)cR2WFile.RootChunk;
		IReadOnlyList<TerrainMesher.Chunk> readOnlyList = TerrainMesher.Build(@base, edit);
		if (readOnlyList.Count == 0)
		{
			readOnlyList = new _003C_003Ez__ReadOnlySingleElementList<TerrainMesher.Chunk>(new TerrainMesher.Chunk(new System.Numerics.Vector3[3]
			{
				new System.Numerics.Vector3(0f, 0f, -5000f),
				new System.Numerics.Vector3(0.01f, 0f, -5000f),
				new System.Numerics.Vector3(0f, 0.01f, -5000f)
			}, new ushort[3] { 0, 1, 2 }));
		}
		TerrainCellMesh.Write(mesh, readOnlyList.Select((TerrainMesher.Chunk c) => new TerrainCellMesh.ChunkGeometry(c.Positions, c.Indices)).ToArray());
		CBitmapTexture[] source = cR2WFile.EmbeddedFiles.Select((ICR2WEmbeddedFile e) => e.Content).OfType<CBitmapTexture>().ToArray();
		if (edit.Height != null)
		{
			CBitmapTexture cBitmapTexture = source.FirstOrDefault((CBitmapTexture t) => (Enums.ETextureCompression)t.Setup.Compression == Enums.ETextureCompression.TCM_Normalmap);
			if (cBitmapTexture != null)
			{
				Replace(cBitmapTexture, XbmWriter.Build(NormalMap(sculptor, @base, Math.Max((int)(uint)cBitmapTexture.Width, RoundUp4(@base.UvSpan))), TextureKind.Normal));
			}
		}
		TerrainPaintEdit paint = edit.Paint;
		if (paint != null)
		{
			Multilayer_Mask multilayer_Mask = cR2WFile.EmbeddedFiles.Select((ICR2WEmbeddedFile e) => e.Content).OfType<Multilayer_Mask>().FirstOrDefault();
			if (multilayer_Mask != null && multilayer_Mask.RenderResourceBlob.RenderResourceBlobPC?.Chunk is rendRenderMultilayerMaskBlob blob)
			{
				TerrainPaintLayers terrainPaintLayers = paint.Resolve(@base);
				MultilayerMaskCodec.Encode(blob, new MaskLayers(terrainPaintLayers.Width, terrainPaintLayers.Height, terrainPaintLayers.Layers));
			}
		}
		byte[] array;
		using (MemoryStream memoryStream = new MemoryStream())
		{
			using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
			{
				cR2WWriter.WriteFile(cR2WFile);
			}
			array = memoryStream.ToArray();
		}
		Verify(array, readOnlyList, edit.Paint != null);
		return array;
	}

	private static int RoundUp4(float value)
	{
		return ((int)MathF.Ceiling(value) + 3) / 4 * 4;
	}

	private static void Replace(CBitmapTexture target, CBitmapTexture built)
	{
		target.Width = built.Width;
		target.Height = built.Height;
		target.Depth = built.Depth;
		target.Setup = built.Setup;
		target.HistBiasMulCoef = built.HistBiasMulCoef;
		target.HistBiasAddCoef = built.HistBiasAddCoef;
		target.RenderTextureResource = built.RenderTextureResource;
	}

	public static RgbaImage NormalMap(TerrainSculptor sculptor, TerrainBase @base, int size)
	{
		byte[] pixels = new byte[size * size * 4];
		System.Numerics.Vector2 centre = @base.Cell.Centre;
		float half = 64f;
		Parallel.For(0, size, (int y) =>
		{
			for (int i = 0; i < size; i++)
			{
				System.Numerics.Vector2 vector = new System.Numerics.Vector2((((float)i + 0.5f) / (float)size - 0.5f) * @base.UvSpan, (0.5f - ((float)y + 0.5f) / (float)size) * @base.UvSpan);
				System.Numerics.Vector2 vector2 = centre + vector;
				float num = (H(vector2 + new System.Numerics.Vector2(1f, 0f)) - H(vector2 - new System.Numerics.Vector2(1f, 0f))) / 2f;
				float num2 = (H(vector2 + new System.Numerics.Vector2(0f, 1f)) - H(vector2 - new System.Numerics.Vector2(0f, 1f))) / 2f;
				System.Numerics.Vector3 vector3 = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(0f - num, 0f - num2, 1f));
				int num3 = (y * size + i) * 4;
				pixels[num3] = (byte)Math.Clamp(MathF.Round((vector3.X * 0.5f + 0.5f) * 255f), 0f, 255f);
				pixels[num3 + 1] = (byte)Math.Clamp(MathF.Round((vector3.Y * 0.5f + 0.5f) * 255f), 0f, 255f);
				pixels[num3 + 2] = (byte)Math.Clamp(MathF.Round((vector3.Z * 0.5f + 0.5f) * 255f), 0f, 255f);
				pixels[num3 + 3] = byte.MaxValue;
			}
		});
		return new RgbaImage(size, size, pixels);
		float H(System.Numerics.Vector2 at)
		{
			float? num = sculptor.HeightAt(at);
			if (num.HasValue)
			{
				return num.GetValueOrDefault();
			}
			System.Numerics.Vector2 position = centre + System.Numerics.Vector2.Clamp(at - centre, new System.Numerics.Vector2(0f - half), new System.Numerics.Vector2(half));
			return sculptor.HeightAt(position).GetValueOrDefault();
		}
	}

	private static void Verify(byte[] bytes, IReadOnlyList<TerrainMesher.Chunk> chunks, bool painted)
	{
		using MemoryStream input = new MemoryStream(bytes);
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != EFileReadErrorCodes.NoError || !(file?.RootChunk is CMesh mesh))
		{
			throw new InvalidDataException("A terrain cell mesh could not be read back.");
		}
		using (file)
		{
			TerrainCellMesh terrainCellMesh = TerrainCellMesh.Read(mesh);
			if (terrainCellMesh.Chunks.Length != chunks.Count)
			{
				throw new InvalidDataException("A terrain cell mesh lost chunks when written.");
			}
			for (int i = 0; i < chunks.Count; i++)
			{
				if (terrainCellMesh.Chunks[i].Positions.Length != chunks[i].Positions.Length || !((ReadOnlySpan<ushort>)terrainCellMesh.Chunks[i].Indices.AsSpan()).SequenceEqual((ReadOnlySpan<ushort>)chunks[i].Indices))
				{
					throw new InvalidDataException("A terrain cell mesh's triangles changed when written.");
				}
				for (int j = 0; j < chunks[i].Positions.Length; j++)
				{
					if (System.Numerics.Vector3.Distance(terrainCellMesh.Chunks[i].Positions[j], chunks[i].Positions[j]) > 0.05f)
					{
						throw new InvalidDataException("A terrain cell mesh's heights changed when written.");
					}
				}
			}
			if (painted && file.EmbeddedFiles.Select((ICR2WEmbeddedFile e) => e.Content).OfType<Multilayer_Mask>().FirstOrDefault()?.RenderResourceBlob.RenderResourceBlobPC?.Chunk is rendRenderMultilayerMaskBlob blob)
			{
				MultilayerMaskCodec.Decode(blob);
			}
		}
	}

	public static (worldTerrainCollisionNode Node, PlacementTransform Transform, Bounds3 Bounds) CollisionNode(TerrainSculptor sculptor, TerrainBase @base, TerrainCellEdit edit, TerrainCollision collision)
	{
		PhysxHeightField physxHeightField = collision.Field.Clone();
		int rows = physxHeightField.Rows;
		int columns = physxHeightField.Columns;
		float[] array = new float[rows * columns];
		TerrainPaintLayers terrainPaintLayers = edit.Paint?.Resolve(@base);
		TerrainPaintLayers terrainPaintLayers2 = ((terrainPaintLayers == null) ? null : @base.Paint.Resample(terrainPaintLayers.Width, terrainPaintLayers.Height));
		System.Numerics.Vector2 centre = @base.Cell.Centre;
		for (int i = 0; i < rows; i++)
		{
			for (int j = 0; j < columns; j++)
			{
				int num = physxHeightField.Index(i, j);
				System.Numerics.Vector2 vector = collision.SamplePosition(i, j);
				long gx = (long)MathF.Round(vector.X / 0.5f);
				long gy = (long)MathF.Round(vector.Y / 0.5f);
				float num2 = collision.ActorPosition.Z + (float)physxHeightField.Heights[num] * collision.HeightScale + sculptor.LatticeDelta(gx, gy).GetValueOrDefault();
				array[num] = num2;
				byte b = (byte)(physxHeightField.Material0[num] & 0x80);
				if (sculptor.IsHole(vector + new System.Numerics.Vector2(0.25f)))
				{
					physxHeightField.Material0[num] = (byte)(b | 0x7F);
					physxHeightField.Material1[num] = 127;
				}
				else
				{
					if ((physxHeightField.Material0[num] & 0x7F) == 127 || terrainPaintLayers == null || terrainPaintLayers2 == null)
					{
						continue;
					}
					System.Numerics.Vector2 vector2 = terrainPaintLayers.PixelOf(vector + new System.Numerics.Vector2(0.25f) - centre);
					int num3 = (int)MathF.Round(vector2.X);
					int num4 = (int)MathF.Round(vector2.Y);
					if (num3 >= 0 && num4 >= 0 && num3 < terrainPaintLayers.Width && num4 < terrainPaintLayers.Height)
					{
						int num5 = terrainPaintLayers.Dominant(num3, num4);
						int num6 = terrainPaintLayers2.Dominant(num3, num4);
						if (num5 != num6 && num5 < collision.MaterialIndices.Length)
						{
							physxHeightField.Material0[num] = (byte)(b | num5);
							physxHeightField.Material1[num] = (byte)num5;
						}
					}
				}
			}
		}
		float num7 = array.Min();
		float num8 = array.Max();
		float num9 = Math.Max((num8 - num7) / 32766f, 1E-05f);
		for (int k = 0; k < array.Length; k++)
		{
			physxHeightField.Heights[k] = (short)Math.Clamp(MathF.Round((array[k] - num7) / num9), 0f, 32766f);
		}
		worldTerrainCollisionNode worldTerrainCollisionNode2 = (worldTerrainCollisionNode)collision.Node.DeepCopy();
		worldTerrainCollisionNode2.HeightfieldGeometry = new SerializationDeferredDataBuffer(physxHeightField.ToBytes());
		worldTerrainCollisionNode2.HeightScale = num9;
		worldTerrainCollisionNode2.ActorTransform.Position.Z = num7;
		float num10 = (num8 - num7) / 2f;
		if (num10 + 1f > (float)worldTerrainCollisionNode2.Extents.Z)
		{
			worldTerrainCollisionNode2.Extents = new WolvenKit.RED4.Types.Vector4
			{
				X = worldTerrainCollisionNode2.Extents.X,
				Y = worldTerrainCollisionNode2.Extents.Y,
				Z = num10 + 1f,
				W = worldTerrainCollisionNode2.Extents.W
			};
		}
		System.Numerics.Vector3 position = new System.Numerics.Vector3(collision.NodePosition.X, collision.NodePosition.Y, (num7 + num8) / 2f);
		return new ValueTuple<worldTerrainCollisionNode, PlacementTransform, Bounds3>(item3: new Bounds3(new System.Numerics.Vector3(centre.X - 64f - 2f, centre.Y - 64f - 2f, num7), new System.Numerics.Vector3(centre.X + 64f + 2f, centre.Y + 64f + 2f, num8)), item1: worldTerrainCollisionNode2, item2: PlacementTransform.Identity with
		{
			Position = position
		});
	}

	public static string FoliagePath(Guid project)
	{
		return WorldResourceWriter.Namespace(project) + "\\terrain\\plants.cfoliage";
	}

	public static async Task<FoliageExport> FoliageAsync(GameArchiveIndex index, Guid project, TerrainSculptor sculptor, IReadOnlyCollection<TerrainCell> cells, CancellationToken cancellation = default(CancellationToken))
	{
		if (cells.Count == 0)
		{
			return new FoliageExport(null, Array.Empty<PreparedNode>(), Array.Empty<ExtraNodeDeletion>(), 0, 0);
		}
		System.Numerics.Vector2 minimum = new System.Numerics.Vector2(cells.Min((TerrainCell c) => c.Minimum.X) - 64f, cells.Min((TerrainCell c) => c.Minimum.Y) - 64f);
		System.Numerics.Vector2 maximum = new System.Numerics.Vector2(cells.Max((TerrainCell c) => c.Minimum.X) + 128f + 64f, cells.Max((TerrainCell c) => c.Minimum.Y) + 128f + 64f);
		IReadOnlyList<FoliagePlacement> source = await index.FindFoliageAsync(minimum, maximum, cancellation);
		List<FoliageStance> list = new List<FoliageStance>();
		List<(int, int)> list2 = new List<(int, int)>();
		List<PreparedNode> list3 = new List<PreparedNode>();
		List<ExtraNodeDeletion> list4 = new List<ExtraNodeDeletion>();
		int num = 0;
		int num2 = 0;
		ulong num3 = 0uL;
		string text = FoliagePath(project);
		foreach (FoliagePlacement item3 in source.OrderBy((FoliagePlacement f) => f.SectorPath, StringComparer.Ordinal).ThenBy((FoliagePlacement f) => f.Placement))
		{
			cancellation.ThrowIfCancellationRequested();
			PlacementTransform t = item3.Transform;
			System.Numerics.Quaternion rotation = System.Numerics.Quaternion.Inverse(t.Rotation);
			FoliageStance[] array = new FoliageStance[item3.Stances.Length];
			bool[] array2 = new bool[item3.Stances.Length];
			int num4 = 0;
			int num5 = 0;
			for (int num6 = 0; num6 < array.Length; num6++)
			{
				FoliageStance foliageStance = item3.Stances[num6];
				System.Numerics.Vector3 position = t.Position + System.Numerics.Vector3.Transform(foliageStance.Position * t.Scale, t.Rotation);
				array[num6] = foliageStance;
				array2[num6] = true;
				TerrainFollow.Follow? follow = sculptor.OnEditedGround(position, 2.5f, 1f);
				if (follow.HasValue)
				{
					TerrainFollow.Follow valueOrDefault = follow.GetValueOrDefault();
					if (valueOrDefault.Gone)
					{
						array2[num6] = false;
						num5++;
						continue;
					}
					System.Numerics.Vector3 vector = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(0f, 0f, valueOrDefault.Delta), rotation) / System.Numerics.Vector3.Max(System.Numerics.Vector3.Abs(t.Scale), new System.Numerics.Vector3(0.0001f));
					array[num6] = foliageStance with
					{
						Position = foliageStance.Position + vector
					};
					num4++;
				}
			}
			if (num4 == 0 && num5 == 0)
			{
				continue;
			}
			list4.Add(new ExtraNodeDeletion(item3.SectorPath, item3.ExpectedNodes, item3.Placement, "worldFoliageNode"));
			num += num4;
			num2 += num5;
			bool num7 = item3.Buckets.Length != 0 && item3.Buckets[0].Sub == 0 && item3.Buckets.Zip(item3.Buckets.Skip(1)).All((((int Sub, int Count) First, (int Sub, int Count) Second) p) => p.First.Sub + p.First.Count == p.Second.Sub) && item3.Buckets[^1].Sub + item3.Buckets[^1].Count == array.Length;
			int count = list.Count;
			int count2 = list2.Count;
			if (num7)
			{
				(int, int)[] buckets = item3.Buckets;
				for (int num8 = 0; num8 < buckets.Length; num8++)
				{
					(int, int) tuple = buckets[num8];
					int item = tuple.Item1;
					int item2 = tuple.Item2;
					int num9 = list.Count - count;
					for (int num10 = item; num10 < item + item2; num10++)
					{
						if (array2[num10])
						{
							list.Add(array[num10]);
						}
					}
					if (list.Count - count > num9)
					{
						list2.Add((num9, list.Count - count - num9));
					}
				}
			}
			else
			{
				for (int num11 = 0; num11 < array.Length; num11++)
				{
					list.Add(array2[num11] ? array[num11] : (array[num11] with
					{
						Scale = 0.0001f
					}));
				}
				list2.AddRange(item3.Buckets);
			}
			int num12 = list.Count - count;
			if (num12 != 0)
			{
				num3 = ((num3 == 0L) ? item3.Resource : num3);
				worldFoliageNode node = item3.Node;
				node.FoliageResource = new CResourceAsyncReference<worldFoliageCompiledResource>(text);
				node.PopulationSpanInfo = new worldFoliagePopulationSpanInfo
				{
					StancesBegin = (uint)count,
					StancesCount = (uint)num12,
					CketBegin = (uint)count2,
					CketCount = (uint)(list2.Count - count2)
				};
				System.Numerics.Vector3[] source2 = (from s in list.Skip(count).Take(num12)
					select s.Position).ToArray();
				System.Numerics.Vector3 vector2 = source2.Aggregate(System.Numerics.Vector3.Min);
				System.Numerics.Vector3 vector3 = source2.Aggregate(System.Numerics.Vector3.Max);
				Box foliageLocalBounds = node.FoliageLocalBounds;
				node.FoliageLocalBounds = new Box
				{
					Min = new WolvenKit.RED4.Types.Vector4
					{
						X = MathF.Min(foliageLocalBounds.Min.X, vector2.X),
						Y = MathF.Min(foliageLocalBounds.Min.Y, vector2.Y),
						Z = MathF.Min(foliageLocalBounds.Min.Z, vector2.Z),
						W = foliageLocalBounds.Min.W
					},
					Max = new WolvenKit.RED4.Types.Vector4
					{
						X = MathF.Max(foliageLocalBounds.Max.X, vector3.X),
						Y = MathF.Max(foliageLocalBounds.Max.Y, vector3.Y),
						Z = MathF.Max(foliageLocalBounds.Max.Z, vector3.Z),
						W = foliageLocalBounds.Max.W
					}
				};
				System.Numerics.Vector3[] source3 = source2.Select((System.Numerics.Vector3 p) => t.Position + System.Numerics.Vector3.Transform(p * t.Scale, t.Rotation)).ToArray();
				float z = (float)node.MeshHeight * 4f + 2f;
				list3.Add(new PreparedNode(Bounds: new Bounds3(source3.Aggregate(System.Numerics.Vector3.Min) - new System.Numerics.Vector3(2f, 2f, 1f), source3.Aggregate(System.Numerics.Vector3.Max) + new System.Numerics.Vector3(2f, 2f, z)), Id: $"terrain-plants-{FNV1A64HashAlgorithm.HashString(item3.SectorPath):x16}-{item3.Placement}", Node: node, Transform: t, GlobalReference: null));
			}
		}
		if (list4.Count == 0)
		{
			return new FoliageExport(null, Array.Empty<PreparedNode>(), Array.Empty<ExtraNodeDeletion>(), 0, 0);
		}
		return new FoliageExport((list.Count == 0) ? null : new CookedFile(text, FoliageResource(index, index.FoliageTemplate(num3), list, list2)), list3, list4, num, num2);
	}

	public static byte[] FoliageResource(GameArchiveIndex index, ulong template, IReadOnlyList<FoliageStance> stances, IReadOnlyList<(int Sub, int Count)> buckets)
	{
		using CR2WFile cR2WFile = index.ReadFile(template) ?? throw new InvalidDataException("The game's foliage resource could not be read.");
		if (cR2WFile.RootChunk is worldFoliageCompiledResource { DataBuffer: { } dataBuffer } worldFoliageCompiledResource2)
		{
			RedBuffer buffer = dataBuffer.Buffer;
			if (buffer != null && buffer.Data is FoliageBuffer foliageBuffer)
			{
				foliageBuffer.Populations.Clear();
				foliageBuffer.Buckets.Clear();
				foreach (FoliageStance stance in stances)
				{
					foliageBuffer.Populations.Add(new Foliage_Class1
					{
						Position = new WolvenKit.RED4.Types.Vector3
						{
							X = stance.Position.X,
							Y = stance.Position.Y,
							Z = stance.Position.Z
						},
						Scale = stance.Scale,
						Rotation = new WolvenKit.RED4.Types.Vector4
						{
							X = stance.Rotation.X,
							Y = stance.Rotation.Y,
							Z = stance.Rotation.Z,
							W = stance.Rotation.W
						}
					});
				}
				foreach (var (num, num2) in buckets)
				{
					foliageBuffer.Buckets.Add(new Foliage_BucketClass
					{
						PopulationSubIndex = (uint)num,
						PopulationCount = (uint)num2
					});
				}
				worldFoliageCompiledResource2.PopulationCount = (uint)stances.Count;
				worldFoliageCompiledResource2.BucketCount = (uint)buckets.Count;
				byte[] array;
				using (MemoryStream memoryStream = new MemoryStream())
				{
					using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
					{
						cR2WWriter.WriteFile(cR2WFile);
					}
					array = memoryStream.ToArray();
				}
				using MemoryStream input = new MemoryStream(array);
				using CR2WReader cR2WReader = new CR2WReader(input);
				if (cR2WReader.ReadFile(out CR2WFile file) == EFileReadErrorCodes.NoError && file?.RootChunk is worldFoliageCompiledResource { DataBuffer: { } dataBuffer2 })
				{
					buffer = dataBuffer2.Buffer;
					if (buffer != null && buffer.Data is FoliageBuffer foliageBuffer2 && foliageBuffer2.Populations.Count == stances.Count && foliageBuffer2.Buckets.Count == buckets.Count)
					{
						using (file)
						{
							for (int i = 0; i < stances.Count; i++)
							{
								if (MathF.Abs(foliageBuffer2.Populations[i].Position.Z - stances[i].Position.Z) > 0.01f)
								{
									throw new InvalidDataException("The plants' heights changed when written.");
								}
							}
						}
						return array;
					}
				}
				throw new InvalidDataException("The plants' foliage resource could not be read back.");
			}
		}
		throw new InvalidDataException("Not a compiled foliage resource.");
	}
}
