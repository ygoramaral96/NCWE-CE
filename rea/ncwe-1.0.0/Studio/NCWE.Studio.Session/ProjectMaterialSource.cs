using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Formats.CustomMeshes;

namespace NCWE.Studio.Session;

internal sealed class ProjectMaterialSource(IMaterialSource inner, GameArchiveIndex index, Func<ulong, IReadOnlyDictionary<string, string[]>?>? partSlots = null, Func<ulong, MeshSurface?>? own = null) : IMaterialSource
{
	public sealed record Dressing(ulong Base, IReadOnlyDictionary<string, SurfaceMaterial?> Slots, MeshAsset? Custom);

	private sealed record OwnTexture(string File, Func<RgbaImage, RgbaImage> Prepare, bool Srgb);

	private readonly ConcurrentDictionary<ulong, Dressing> _dressings = new ConcurrentDictionary<ulong, Dressing>();

	private readonly ConcurrentDictionary<ulong, OwnTexture> _textures = new ConcurrentDictionary<ulong, OwnTexture>();

	public void Dress(ulong key, Dressing dressing)
	{
		_dressings[key] = dressing;
	}

	public void Undress(ulong key)
	{
		_dressings.TryRemove(key, out Dressing _);
	}

	public string Texture(string file, string code, Func<RgbaImage, RgbaImage> prepare, bool srgb)
	{
		string text = $"ncwe\\preview\\{CustomMeshInfo.Fnv1a64(file):x16}\\{code}.xbm";
		_textures[CustomMeshInfo.Fnv1a64(text)] = new OwnTexture(file, prepare, srgb);
		return text;
	}

	public async Task<MeshSurface?> ReadSurfaceAsync(ulong mesh, CancellationToken cancellation)
	{
		if (!_dressings.TryGetValue(mesh, out Dressing dressing))
		{
			bool flag = own != null;
			MeshSurface meshSurface = default;
			if (flag)
			{
				meshSurface = await Task.Run(() => own(mesh), cancellation).ConfigureAwait(continueOnCapturedContext: false);
				flag = (object)meshSurface != null;
			}
			if (flag)
			{
				return meshSurface;
			}
			return await inner.ReadSurfaceAsync(mesh, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		}
		MeshAsset custom = dressing.Custom;
		MeshSurface meshSurface2 = (((object)custom == null) ? (await inner.ReadSurfaceAsync(dressing.Base, cancellation).ConfigureAwait(continueOnCapturedContext: false)) : CustomSurface(dressing.Base, custom));
		MeshSurface basis = meshSurface2;
		if ((object)basis == null)
		{
			return null;
		}
		IReadOnlyDictionary<string, string[]> readOnlyDictionary = await Task.Run(() => partSlots?.Invoke(dressing.Base) ?? index.PartSlots(dressing.Base), cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if (readOnlyDictionary == null)
		{
			return basis with
			{
				Mesh = mesh
			};
		}
		Dictionary<string, SurfaceMaterial[]> dictionary = new Dictionary<string, SurfaceMaterial[]>(StringComparer.Ordinal);
		foreach (var (key, array2) in basis.Appearances)
		{
			string[] map = readOnlyDictionary.GetValueOrDefault(key) ?? readOnlyDictionary.GetValueOrDefault("default") ?? readOnlyDictionary.Values.FirstOrDefault();
			dictionary[key] = ((map == null || map.Length != array2.Length) ? array2 : array2.Select((SurfaceMaterial material, int k) => (!dressing.Slots.TryGetValue(map[k], out SurfaceMaterial value)) ? material : value).ToArray());
		}
		return basis with
		{
			Mesh = mesh,
			Appearances = dictionary
		};
	}

	private static MeshSurface CustomSurface(ulong hash, MeshAsset asset)
	{
		return new MeshSurface(hash, asset.Parts.Select((MeshPart p) =>
		{
			Vector2[] uv = p.Uv;
			return (uv == null || uv.Length <= 0) ? null : uv;
		}).ToArray(), asset.Parts.Select((MeshPart p) => p.Vertices.Length).ToArray(), new Dictionary<string, SurfaceMaterial[]> { ["default"] = new SurfaceMaterial[asset.Parts.Length] });
	}

	public Task<TextureData?> ReadTextureAsync(ulong texture, int maximumSize, CancellationToken cancellation)
	{
		if (!_textures.TryGetValue(texture, out OwnTexture own2))
		{
			return inner.ReadTextureAsync(texture, maximumSize, cancellation);
		}
		return Task.Run(() =>
		{
			try
			{
				return Mips(own2.Prepare(TextureFiles.Fit(TextureFiles.Load(own2.File), Math.Clamp(maximumSize, 16, 2048))), own2.Srgb);
			}
			catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is UnauthorizedAccessException || ex is NotSupportedException) ? true : false)
			{
				return (TextureData)null;
			}
		}, cancellation);
	}

	public Task<DecalMaterial?> ReadDecalAsync(ulong material, CancellationToken cancellation)
	{
		return inner.ReadDecalAsync(material, cancellation);
	}

	public Task<MaskData?> ReadMaskAsync(ulong mask, int maximumSize, CancellationToken cancellation)
	{
		return inner.ReadMaskAsync(mask, maximumSize, cancellation);
	}

	private static TextureData Mips(RgbaImage image, bool srgb)
	{
		List<byte[]> list = new List<byte[]> { image.Pixels };
		List<int> list2 = new List<int> { image.Width * 4 };
		int num = image.Width;
		int num2 = image.Height;
		byte[] array = image.Pixels;
		while (num > 1 || num2 > 1)
		{
			int num3 = Math.Max(1, num / 2);
			int num4 = Math.Max(1, num2 / 2);
			byte[] array2 = new byte[num3 * num4 * 4];
			for (int i = 0; i < num4; i++)
			{
				for (int j = 0; j < num3; j++)
				{
					for (int k = 0; k < 4; k++)
					{
						int num5 = 0;
						for (int l = 0; l < 2; l++)
						{
							for (int m = 0; m < 2; m++)
							{
								num5 += array[(Math.Min(num2 - 1, i * 2 + l) * num + Math.Min(num - 1, j * 2 + m)) * 4 + k];
							}
						}
						array2[(i * num3 + j) * 4 + k] = (byte)((num5 + 2) / 4);
					}
				}
			}
			list.Add(array2);
			list2.Add(num3 * 4);
			num = num3;
			num2 = num4;
			array = array2;
		}
		return new TextureData(image.Width, image.Height, TextureEncoding.Rgba8, srgb, list.ToArray(), list2.ToArray());
	}
}
