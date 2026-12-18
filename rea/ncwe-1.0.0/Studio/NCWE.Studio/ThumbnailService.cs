using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Media.Imaging;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Render;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace NCWE.Studio;

internal sealed class ThumbnailService : IDisposable
{
	public const int Width = 224;

	public const int Height = 168;

	public const int SurfaceSize = 256;

	private const int InFlight = 4;

	private const int RendersPerFrame = 2;

	private const int Keep = 420;

	private readonly GameArchiveIndex _index;

	private readonly string _folder = CacheFolder.Current("Thumbnails-v3");

	private readonly HashSet<string> _requested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private readonly Queue<LibraryItem> _queue = new Queue<LibraryItem>();

	private readonly List<(LibraryItem Item, Task<MeshAsset?> Mesh)> _loading = new List<(LibraryItem, Task<MeshAsset>)>();

	private readonly LinkedList<LibraryItem> _shown = new LinkedList<LibraryItem>();

	private readonly CancellationTokenSource _stop = new CancellationTokenSource();

	private D3DRenderer? _renderer;

	private readonly SceneCamera _camera = new SceneCamera
	{
		Pitch = 0.38f,
		Yaw = 0.85f
	};

	public int Pending => _queue.Count + _loading.Count;

	public ThumbnailService(GameArchiveIndex index)
	{
		_index = index;
		Directory.CreateDirectory(_folder);
	}

	public void Request(LibraryItem item)
	{
		if ((object)item.Thumbnail != null)
		{
			Remember(item);
		}
		else if (_requested.Add(item.Key))
		{
			_queue.Enqueue(item);
		}
	}

	public void Forget(LibraryItem item)
	{
		if ((object)item.Thumbnail == null)
		{
			_requested.Remove(item.Key);
		}
	}

	public void Pump()
	{
		LibraryItem result;
		while (_loading.Count < 4 && _queue.TryDequeue(out result))
		{
			if (_requested.Contains(result.Key))
			{
				string text = FileFor(result);
				if (File.Exists(text))
				{
					LoadAsync(result, text);
				}
				else if (File.Exists(text + ".none"))
				{
					result.NoPreview = true;
				}
				else
				{
					_loading.Add((result, LoadMesh(result)));
				}
			}
		}
		int num = 0;
		for (int i = 0; i < _loading.Count && num < 2; i++)
		{
			var (libraryItem, task) = _loading[i];
			if (!task.IsCompleted)
			{
				continue;
			}
			_loading.RemoveAt(i--);
			MeshAsset result2 = task.Result;
			if ((object)result2 != null)
			{
				MeshPart[] parts = result2.Parts;
				if (parts != null && parts.Length > 0)
				{
					Render(libraryItem, result2);
					num++;
					continue;
				}
			}
			libraryItem.NoPreview = true;
			if ((object)task.Result != null)
			{
				try
				{
					File.WriteAllBytes(FileFor(libraryItem) + ".none", default(ReadOnlySpan<byte>));
				}
				catch (IOException)
				{
				}
			}
		}
	}

	private Task<MeshAsset?> LoadMesh(LibraryItem item)
	{
		return Task.Run(async () =>
		{
			_ = 1;
			try
			{
				return (!item.IsEntity) ? (await _index.ReadSurfacedMeshAsync(item.Resource.Hash, 256, _stop.Token)) : (await _index.ReadEntityMeshAsync(item.Resource.Hash, "", surfaced: true, 256, _stop.Token));
			}
			catch (Exception)
			{
				return (MeshAsset)null;
			}
		});
	}

	private void Render(LibraryItem item, MeshAsset mesh)
	{
		try
		{
			if (_renderer == null)
			{
				_renderer = D3DRenderer.ForComposition(224, 168);
			}
			_renderer.SetMesh(mesh);
			_camera.Fit(mesh.Bounds, 1.3333334f, anyYaw: false, 1.08f);
			_renderer.ResizeScene(224, 168);
			_renderer.RenderScene(_camera, mesh.LodMasks.FirstOrDefault(1u), Array.Empty<bool>());
			var (pixels, width, height) = _renderer.Capture(sceneOnly: true);
			_renderer.SetMesh(null);
			item.Thumbnail = Bitmap(pixels, width, height);
			Remember(item);
			SaveAsync(FileFor(item), pixels, width, height);
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
		}
	}

	private static WriteableBitmap Bitmap(byte[] pixels, int width, int height)
	{
		WriteableBitmap writeableBitmap = new WriteableBitmap(width, height);
		using (Stream stream = writeableBitmap.PixelBuffer.AsStream())
		{
			stream.Write(pixels);
		}
		writeableBitmap.Invalidate();
		return writeableBitmap;
	}

	private async Task LoadAsync(LibraryItem item, string file)
	{
		try
		{
			BitmapImage image = new BitmapImage
			{
				DecodePixelWidth = 224
			};
			using FileStream stream = File.OpenRead(file);
			await image.SetSourceAsync(stream.AsRandomAccessStream());
			item.Thumbnail = image;
			Remember(item);
		}
		catch (Exception)
		{
			_requested.Remove(item.Key);
		}
	}

	private static async Task SaveAsync(string file, byte[] pixels, int width, int height)
	{
		_ = 3;
		try
		{
			using InMemoryRandomAccessStream memory = new InMemoryRandomAccessStream();
			BitmapEncoder bitmapEncoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, memory);
			bitmapEncoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)width, (uint)height, 96.0, 96.0, pixels);
			await bitmapEncoder.FlushAsync();
			byte[] bytes = new byte[memory.Size];
			using (DataReader reader = new DataReader(memory.GetInputStreamAt(0uL)))
			{
				await reader.LoadAsync((uint)memory.Size);
				reader.ReadBytes(bytes);
			}
			await File.WriteAllBytesAsync(file, bytes);
		}
		catch (Exception)
		{
		}
	}

	private void Remember(LibraryItem item)
	{
		_shown.Remove(item);
		_shown.AddFirst(item);
		while (_shown.Count > 420)
		{
			LibraryItem value = _shown.Last.Value;
			_shown.RemoveLast();
			value.Thumbnail = null;
			_requested.Remove(value.Key);
		}
	}

	public void Invalidate(LibraryItem item)
	{
		string text = FileFor(item);
		try
		{
			File.Delete(text);
			File.Delete(text + ".none");
		}
		catch (IOException)
		{
		}
		_requested.Remove(item.Key);
		item.Thumbnail = null;
		item.NoPreview = false;
	}

	private string FileFor(LibraryItem item)
	{
		return Path.Combine(_folder, $"{item.Resource.Hash:x16}.png");
	}

	public void Dispose()
	{
		_stop.Cancel();
		_renderer?.Dispose();
		_renderer = null;
	}
}
