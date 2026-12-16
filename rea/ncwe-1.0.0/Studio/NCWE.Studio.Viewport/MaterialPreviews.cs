using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using NCWE.Core;
using NCWE.Formats.CustomMeshes;
using NCWE.Render;

namespace NCWE.Studio.Viewport;

internal sealed class MaterialPreviews : IDisposable
{
	private sealed class Request(object owner, SurfaceMaterial material, int size, float yaw, float pitch, Action<WriteableBitmap, bool> done)
	{
		public int Attempts;

		public bool Keep;

		public WriteableBitmap? Bitmap;

		public object Owner { get; } = owner;

		public SurfaceMaterial Material { get; } = material;

		public int Size { get; } = size;

		public float Yaw { get; set; } = yaw;

		public float Pitch { get; set; } = pitch;

		public float Distance { get; set; } = 2.9f;

		public float Light { get; set; }

		public Action<WriteableBitmap, bool> Done { get; } = done;
	}

	private const float DefaultYaw = 0.6f;

	private const float DefaultPitch = 0.35f;

	private D3DRenderer? _renderer;

	private readonly DispatcherQueueTimer _timer;

	private readonly List<Request> _queue = new List<Request>();

	private IMaterialSource? _source;

	private readonly Dictionary<(string Key, int Size), WriteableBitmap> _kept = new Dictionary<(string, int), WriteableBitmap>();

	private readonly string _folder = CacheFolder.Current("Spheres-v2");

	public IMaterialSource? Source
	{
		get
		{
			return _source;
		}
		set
		{
			_source = value;
			if (_renderer != null)
			{
				_renderer.MaterialSource = value;
				_renderer.ResetMaterials();
			}
		}
	}

	public MaterialPreviews(DispatcherQueue queue)
	{
		_timer = queue.CreateTimer();
		_timer.Interval = TimeSpan.FromMilliseconds(25L);
		_timer.OnTick(Step, "E:\\SteamLibrary\\steamapps\\common\\Cyberpunk 2077\\ncwe-studio\\src\\NCWE.Studio\\Viewport\\MaterialPreviews.cs", 44);
	}

	public WriteableBitmap? Kept(SurfaceMaterial material, int size)
	{
		if (_kept.TryGetValue((material.Key, size), out WriteableBitmap value))
		{
			return value;
		}
		string path = KeptFile(material.Key, size);
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			RgbaImage rgbaImage = TextureFiles.Load(path);
			if (rgbaImage.Width != size || rgbaImage.Height != size)
			{
				return null;
			}
			byte[] pixels = rgbaImage.Pixels;
			byte[] array = new byte[pixels.Length];
			for (int i = 0; i < pixels.Length; i += 4)
			{
				array[i] = pixels[i + 2];
				array[i + 1] = pixels[i + 1];
				array[i + 2] = pixels[i];
				array[i + 3] = byte.MaxValue;
			}
			value = new WriteableBitmap(size, size);
			using (Stream stream = value.PixelBuffer.AsStream())
			{
				stream.Write(array);
			}
			value.Invalidate();
			return _kept[(material.Key, size)] = value;
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			return null;
		}
	}

	private string KeptFile(string key, int size)
	{
		return Path.Combine(_folder, $"{CustomMeshInfo.Fnv1a64(key):x16}-{size}.png");
	}

	private void Keep(Request request, byte[] bgra)
	{
		if ((object)request.Bitmap == null || request.Material.Key.Length == 0)
		{
			return;
		}
		_kept[(request.Material.Key, request.Size)] = request.Bitmap;
		string file = KeptFile(request.Material.Key, request.Size);
		int size = request.Size;
		byte[] rgba = new byte[bgra.Length];
		for (int i = 0; i < bgra.Length; i += 4)
		{
			rgba[i] = bgra[i + 2];
			rgba[i + 1] = bgra[i + 1];
			rgba[i + 2] = bgra[i];
			rgba[i + 3] = byte.MaxValue;
		}
		Task.Run(() =>
		{
			try
			{
				Directory.CreateDirectory(_folder);
				string text = file + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
				TextureFiles.SavePng(new RgbaImage(size, size, rgba), text);
				File.Move(text, file, overwrite: true);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		});
	}

	public void Enqueue(object owner, SurfaceMaterial material, int size, Action<WriteableBitmap, bool> done, float yaw = 0.6f, float pitch = 0.35f)
	{
		bool flag = yaw == 0.6f && pitch == 0.35f;
		if (flag)
		{
			WriteableBitmap writeableBitmap = Kept(material, size);
			if ((object)writeableBitmap != null)
			{
				done(writeableBitmap, arg2: true);
				return;
			}
		}
		_queue.Add(new Request(owner, material, size, yaw, pitch, done)
		{
			Keep = flag
		});
		if (!_timer.IsRunning)
		{
			_timer.Start();
		}
	}

	public void Cancel(object owner)
	{
		_queue.RemoveAll((Request r) => r.Owner == owner);
	}

	public WriteableBitmap? RenderNow(object owner, SurfaceMaterial material, int size, float yaw, float pitch, Action<WriteableBitmap, bool> done, float distance = 2.9f, float light = 0f)
	{
		Cancel(owner);
		Request request = new Request(owner, material, size, yaw, pitch, done)
		{
			Distance = distance,
			Light = light
		};
		if (!Render(request))
		{
			_queue.Insert(0, request);
			if (!_timer.IsRunning)
			{
				_timer.Start();
			}
		}
		return request.Bitmap;
	}

	private void Step()
	{
		if (_queue.Count == 0)
		{
			_timer.Stop();
			return;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		int num = _queue.Count;
		while (num > 0 && _queue.Count > 0 && stopwatch.ElapsedMilliseconds < 12)
		{
			Request request = _queue[0];
			_queue.RemoveAt(0);
			bool flag;
			try
			{
				flag = Render(request);
			}
			catch (Exception ex) when (!(ex is OutOfMemoryException))
			{
				flag = true;
			}
			if (!flag && ++request.Attempts < 500)
			{
				_queue.Add(request);
			}
			num--;
		}
	}

	private bool Render(Request request)
	{
		if (_source == null)
		{
			return true;
		}
		if (_renderer == null)
		{
			_renderer = D3DRenderer.ForComposition(request.Size, request.Size);
			_renderer.MaterialSource = _source;
			_renderer.Atmosphere = false;
		}
		_renderer.ResizeScene(request.Size, request.Size);
		bool flag = _renderer.RenderMaterialBall(request.Material, request.Yaw, request.Pitch, request.Distance, request.Light);
		(byte[] Pixels, int Width, int Height) tuple = _renderer.Capture(sceneOnly: true);
		byte[] item = tuple.Pixels;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		for (int i = 3; i < item.Length; i += 4)
		{
			item[i] = byte.MaxValue;
		}
		if ((object)request.Bitmap == null || request.Bitmap.PixelWidth != item2)
		{
			request.Bitmap = new WriteableBitmap(item2, item3);
		}
		using (Stream stream = request.Bitmap.PixelBuffer.AsStream())
		{
			stream.Write(item);
		}
		request.Bitmap.Invalidate();
		if (flag && request.Keep)
		{
			Keep(request, item);
		}
		request.Done(request.Bitmap, flag);
		return flag;
	}

	public void Dispose()
	{
		_timer.Stop();
		_queue.Clear();
		_renderer?.Dispose();
	}
}
