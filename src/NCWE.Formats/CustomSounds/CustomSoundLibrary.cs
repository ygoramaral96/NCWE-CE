// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using NCWE.Core;

namespace NCWE.Formats.CustomSounds;

public sealed class CustomSoundLibrary
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	private readonly object _gate = new object();

	private Dictionary<string, CustomSoundInfo>? _items;

	public string Directory { get; }

	public long Revision { get; private set; }

	public event Action? Changed;

	public CustomSoundLibrary(string directory)
	{
		Directory = directory;
		System.IO.Directory.CreateDirectory(directory);
	}

	public string Folder(string id)
	{
		return Path.Combine(Directory, id);
	}

	public string FilePath(CustomSoundInfo info)
	{
		return Path.Combine(Folder(info.Id), info.File);
	}

	private string InfoPath(string id)
	{
		return Path.Combine(Folder(id), "sound.json");
	}

	private Dictionary<string, CustomSoundInfo> Items()
	{
		lock (_gate)
		{
			if (_items != null)
			{
				return _items;
			}
			Dictionary<string, CustomSoundInfo> dictionary = new Dictionary<string, CustomSoundInfo>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in System.IO.Directory.EnumerateDirectories(Directory))
			{
				string fileName = Path.GetFileName(item);
				if (!CustomMeshPaths.IsValidId(fileName) || !File.Exists(InfoPath(fileName)))
				{
					continue;
				}
				try
				{
					CustomSoundInfo customSoundInfo = JsonSerializer.Deserialize<CustomSoundInfo>(File.ReadAllText(InfoPath(fileName)), Json);
					if ((object)customSoundInfo != null && customSoundInfo.Id == fileName && File.Exists(Path.Combine(item, customSoundInfo.File)))
					{
						dictionary[fileName] = customSoundInfo;
					}
				}
				catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
				{
				}
			}
			return _items = dictionary;
		}
	}

	public IReadOnlyList<CustomSoundInfo> List()
	{
		lock (_gate)
		{
			return Items().Values.OrderBy((CustomSoundInfo i) => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
		}
	}

	public CustomSoundInfo? Get(string id)
	{
		lock (_gate)
		{
			return Items().GetValueOrDefault(id);
		}
	}

	public CustomSoundInfo Import(string path, string? name = null, IProgress<string>? progress = null)
	{
		if (!AudioFiles.IsAudio(path))
		{
			throw new InvalidDataException(Path.GetFileName(path) + ": import MP3, WAV, OGG, FLAC, M4A, AAC or WMA files.");
		}
		name = (string.IsNullOrWhiteSpace(name) ? Pretty(Path.GetFileNameWithoutExtension(path)) : name.Trim());
		progress?.Report("Reading " + Path.GetFileName(path));
		AudioProbe audioProbe = AudioFiles.Probe(path);
		string text = CustomMeshPaths.NewId(name, "sound");
		string text2 = Folder(text);
		string text3 = text2 + ".partial";
		System.IO.Directory.CreateDirectory(text3);
		try
		{
			List<string> list = new List<string>();
			string text4 = AudioFiles.Open77Problem(audioProbe);
			string path2;
			if (text4 != null)
			{
				progress?.Report("Converting " + Path.GetFileName(path) + ": " + text4);
				path2 = AudioFiles.ConvertForOpen77(path, Path.Combine(text3, "sound"), list);
				list[list.Count - 1] = text4 + ": " + list[list.Count - 1];
				audioProbe = AudioFiles.Probe(path2);
				path2 = Path.GetFileName(path2);
			}
			else
			{
				path2 = "sound" + audioProbe.Extension;
				File.Copy(path, Path.Combine(text3, path2));
			}
			CustomSoundInfo customSoundInfo = new CustomSoundInfo(text, name)
			{
				File = path2,
				SourceFile = Path.GetFileName(path),
				Duration = Math.Round(audioProbe.Duration, 3),
				SampleRate = audioProbe.SampleRate,
				Channels = audioProbe.Channels,
				Bytes = audioProbe.Bytes,
				Converted = (list.Count > 0),
				Warnings = ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray())
			};
			File.WriteAllText(Path.Combine(text3, "sound.json"), JsonSerializer.Serialize(customSoundInfo, Json));
			System.IO.Directory.Move(text3, text2);
			lock (_gate)
			{
				Items()[text] = customSoundInfo;
			}
			Touched();
			return customSoundInfo;
		}
		catch
		{
			TryDelete(text3);
			throw;
		}
	}

	public CustomSoundInfo Rename(string id, string name)
	{
		CustomSoundInfo? customSoundInfo = Get(id) ?? throw new InvalidOperationException("This sound is no longer in the library.");
		if (string.IsNullOrWhiteSpace(name))
		{
			throw new ArgumentException("A sound needs a name.");
		}
		CustomSoundInfo customSoundInfo2 = customSoundInfo with
		{
			Name = name.Trim(),
			Modified = DateTimeOffset.UtcNow
		};
		string text = InfoPath(id);
		File.WriteAllText(text + ".tmp", JsonSerializer.Serialize(customSoundInfo2, Json));
		File.Move(text + ".tmp", text, overwrite: true);
		lock (_gate)
		{
			Items()[id] = customSoundInfo2;
		}
		Touched();
		return customSoundInfo2;
	}

	public void Delete(string id)
	{
		lock (_gate)
		{
			Items().Remove(id);
		}
		TryDelete(Folder(id));
		Touched();
	}

	public void Reload()
	{
		lock (_gate)
		{
			_items = null;
		}
		Touched();
	}

	private void Touched()
	{
		Revision++;
		Changed?.Invoke();
	}

	private static string Pretty(string name)
	{
		string text = name.Replace('_', ' ').Replace('-', ' ').Trim();
		if (text == null || text.Length <= 0)
		{
			return "Sound";
		}
		return char.ToUpperInvariant(text[0]) + text.Substring(1);
	}

	private static void TryDelete(string folder)
	{
		try
		{
			if (System.IO.Directory.Exists(folder))
			{
				System.IO.Directory.Delete(folder, recursive: true);
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}
}
