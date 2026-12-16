using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Core.Terrain;

namespace NCWE.Studio.Session;

internal sealed class TerrainMaterialSource(IMaterialSource inner, StudioSession session, Func<ulong, TerrainCell?> cellOfMesh, Func<TerrainCell, (MaskData? Mask, TextureData? Normal, TextureData? Tint)> readCell) : IMaterialSource
{
	private enum Embedded
	{
		Mask,
		Normal,
		Tint
	}

	private readonly ConcurrentDictionary<ulong, (TerrainCell Cell, Embedded Kind)> _embedded = new ConcurrentDictionary<ulong, (TerrainCell, Embedded)>();

	private readonly ConcurrentDictionary<TerrainCell, Lazy<(MaskData? Mask, TextureData? Normal, TextureData? Tint)>> _cells = new ConcurrentDictionary<TerrainCell, Lazy<(MaskData, TextureData, TextureData)>>();

	public async Task<MeshSurface?> ReadSurfaceAsync(ulong mesh, CancellationToken cancellation)
	{
		MeshSurface meshSurface = await inner.ReadSurfaceAsync(mesh, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		SurfaceMaterial surfaceMaterial = meshSurface?.Appearances.Values.SelectMany((SurfaceMaterial[] m) => m).FirstOrDefault((SurfaceMaterial m) =>
		{
			if ((object)m != null && m.Kind == SurfaceKind.Multilayer)
			{
				Vector4 generatedUv = m.GeneratedUv;
				return generatedUv != default(Vector4);
			}
			return false;
		});
		if ((object)surfaceMaterial != null)
		{
			TerrainCell? terrainCell = cellOfMesh(mesh);
			if (terrainCell.HasValue)
			{
				TerrainCell valueOrDefault = terrainCell.GetValueOrDefault();
				_embedded[surfaceMaterial.Mask] = (valueOrDefault, Embedded.Mask);
				if (surfaceMaterial.GlobalNormal != 0L)
				{
					_embedded[surfaceMaterial.GlobalNormal] = (valueOrDefault, Embedded.Normal);
				}
				if (surfaceMaterial.BaseColor != 0L)
				{
					_embedded[surfaceMaterial.BaseColor] = (valueOrDefault, Embedded.Tint);
				}
				if (!session.TerrainSurfaces.TryGetValue(mesh, out StudioSession.TerrainSurfaceState value))
				{
					return meshSurface;
				}
				SurfaceMaterial element = surfaceMaterial with
				{
					Key = $"{surfaceMaterial.Key}:ncwe-terrain:{value.Cell}",
					Mask = value.Mask,
					GlobalNormal = 0uL
				};
				Vector4 gen = surfaceMaterial.GeneratedUv;
				Vector2[][] source = value.Positions.Select((Vector2[] part) => part.Select((Vector2 l) => new Vector2(l.X * gen.X + gen.Z, 1f - (l.Y * gen.Y + gen.W))).ToArray()).ToArray();
				SurfaceMaterial[] value2 = (from m in Enumerable.Repeat(element, value.Counts.Length)
					select (m)).ToArray();
				return new MeshSurface(mesh, source.Select((Vector2[] u) => u).ToArray(), value.Counts, new Dictionary<string, SurfaceMaterial[]> { ["default"] = value2 });
			}
		}
		return meshSurface;
	}

	private (MaskData? Mask, TextureData? Normal, TextureData? Tint) Cell(TerrainCell cell)
	{
		(MaskData, TextureData, TextureData) value = _cells.GetOrAdd(cell, (TerrainCell c) => new Lazy<(MaskData, TextureData, TextureData)>(() => ((MaskData? Mask, TextureData? Normal, TextureData? Tint))readCell(c))).Value;
		if (_cells.Count > 96)
		{
			TerrainCell[] array = _cells.Keys.Take(_cells.Count - 64).ToArray();
			foreach (TerrainCell key in array)
			{
				_cells.TryRemove(key, out Lazy<(MaskData, TextureData, TextureData)> _);
			}
		}
		return value;
	}

	public Task<TextureData?> ReadTextureAsync(ulong texture, int maximumSize, CancellationToken cancellation)
	{
		if (_embedded.TryGetValue(texture, out var e) && e.Kind != Embedded.Mask)
		{
			return Task.Run(() => (e.Kind != Embedded.Normal) ? Cell(e.Cell).Tint : Cell(e.Cell).Normal, cancellation);
		}
		return inner.ReadTextureAsync(texture, maximumSize, cancellation);
	}

	public Task<DecalMaterial?> ReadDecalAsync(ulong material, CancellationToken cancellation)
	{
		return inner.ReadDecalAsync(material, cancellation);
	}

	public Task<MaskData?> ReadMaskAsync(ulong mask, int maximumSize, CancellationToken cancellation)
	{
		if (session.TerrainMasks.TryGetValue(mask, out MaskData value))
		{
			return Task.FromResult(value);
		}
		if (_embedded.TryGetValue(mask, out var e) && e.Kind == Embedded.Mask)
		{
			return Task.Run(() => Cell(e.Cell).Mask, cancellation);
		}
		return inner.ReadMaskAsync(mask, maximumSize, cancellation);
	}
}
