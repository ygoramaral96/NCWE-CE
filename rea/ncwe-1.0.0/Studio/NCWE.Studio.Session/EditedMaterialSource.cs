using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Studio.Session;

internal sealed class EditedMaterialSource(IMaterialSource inner) : IMaterialSource
{
	public sealed record Entry(ulong Source, int[] SurfaceParts, Vector2[]?[] Uvs, int[] VertexCounts);

	private readonly ConcurrentDictionary<ulong, Entry> _entries = new ConcurrentDictionary<ulong, Entry>();

	public void Set(ulong key, Entry entry)
	{
		_entries[key] = entry;
	}

	public void Remove(ulong key)
	{
		_entries.TryRemove(key, out Entry _);
	}

	public IReadOnlyDictionary<string, string[]>? PartSlots(ulong key, Func<ulong, IReadOnlyDictionary<string, string[]>?> sourceSlots)
	{
		if (_entries.TryGetValue(key, out Entry entry))
		{
			IReadOnlyDictionary<string, string[]> readOnlyDictionary = sourceSlots(entry.Source);
			if (readOnlyDictionary != null)
			{
				return readOnlyDictionary.ToDictionary((KeyValuePair<string, string[]> s) => s.Key, (KeyValuePair<string, string[]> s) => entry.SurfaceParts.Select((int p) => (p < 0 || p >= s.Value.Length) ? "" : s.Value[p]).ToArray(), StringComparer.Ordinal);
			}
		}
		return null;
	}

	public async Task<MeshSurface?> ReadSurfaceAsync(ulong mesh, CancellationToken cancellation)
	{
		if (!_entries.TryGetValue(mesh, out Entry entry))
		{
			return await inner.ReadSurfaceAsync(mesh, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		}
		MeshSurface meshSurface = await inner.ReadSurfaceAsync(entry.Source, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if ((object)meshSurface == null)
		{
			return null;
		}
		Dictionary<string, SurfaceMaterial[]> appearances = meshSurface.Appearances.ToDictionary((KeyValuePair<string, SurfaceMaterial[]> a) => a.Key, (KeyValuePair<string, SurfaceMaterial[]> a) => entry.SurfaceParts.Select((int p) => (p < 0 || p >= a.Value.Length) ? null : a.Value[p]).ToArray(), StringComparer.Ordinal);
		return new MeshSurface(mesh, entry.Uvs, entry.VertexCounts, appearances);
	}

	public Task<TextureData?> ReadTextureAsync(ulong texture, int maximumSize, CancellationToken cancellation)
	{
		return inner.ReadTextureAsync(texture, maximumSize, cancellation);
	}

	public Task<DecalMaterial?> ReadDecalAsync(ulong material, CancellationToken cancellation)
	{
		return inner.ReadDecalAsync(material, cancellation);
	}

	public Task<MaskData?> ReadMaskAsync(ulong mask, int maximumSize, CancellationToken cancellation)
	{
		return inner.ReadMaskAsync(mask, maximumSize, cancellation);
	}
}
