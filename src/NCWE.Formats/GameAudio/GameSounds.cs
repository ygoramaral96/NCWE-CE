// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using NVorbis;
using WolvenKit.Common.FNV1A;
using WolvenKit.Common.Services;
using WolvenKit.Core.Wwise;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.GameAudio;

public sealed class GameSounds : IDisposable
{
	public const string MetadataPath = "base\\sound\\metadata\\cooked_metadata.audio_metadata";

	private List<(string Name, RedBaseClass Entry)>? _metadata;

	private const string Folder = "base\\sound\\soundbanks\\";

	private readonly List<Archive> _archives = new List<Archive>();

	private readonly Dictionary<ulong, FileEntry> _entries = new Dictionary<ulong, FileEntry>();

	private readonly Dictionary<Archive, MemoryMappedFile> _mappings = new Dictionary<Archive, MemoryMappedFile>();

	private readonly WwiseHierarchy _hierarchy = new WwiseHierarchy();

	private readonly Dictionary<string, GameSoundEvent> _byName = new Dictionary<string, GameSoundEvent>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<uint, int> _opus = new Dictionary<uint, int>();

	private readonly List<string> _bankPaths = new List<string>();

	private readonly List<string> _loadedBanks = new List<string>();

	private byte[] _opusInfo = Array.Empty<byte>();

	private int _opusCount;

	private readonly Dictionary<uint, bool> _sounds = new Dictionary<uint, bool>();

	public IReadOnlyList<GameSoundEvent> Events { get; private set; } = Array.Empty<GameSoundEvent>();

	public IReadOnlyList<string> Diagnostics => _hierarchy.Diagnostics;

	public int BankCount => _hierarchy.Banks;

	public IReadOnlyList<(string Name, RedBaseClass Entry)> Metadata()
	{
		if (_metadata != null)
		{
			return _metadata;
		}
		List<(string, RedBaseClass)> list = new List<(string, RedBaseClass)>();
		byte[] array = Read("base\\sound\\metadata\\cooked_metadata.audio_metadata");
		if (array != null)
		{
			using MemoryStream input = new MemoryStream(array);
			using CR2WReader cR2WReader = new CR2WReader(input);
			if (cR2WReader.ReadFile(out CR2WFile file) == EFileReadErrorCodes.NoError)
			{
				RedBaseClass redBaseClass = file?.RootChunk;
				if (redBaseClass != null && redBaseClass.GetType().GetProperty("Entries")?.GetValue(redBaseClass) is IEnumerable enumerable)
				{
					foreach (object item2 in enumerable)
					{
						RedBaseClass redBaseClass2 = (item2?.GetType().GetProperty("Chunk")?.GetValue(item2) as RedBaseClass) ?? (item2 as RedBaseClass);
						if (redBaseClass2 != null)
						{
							string item = redBaseClass2.GetType().GetProperty("Name")?.GetValue(redBaseClass2)?.ToString() ?? "";
							list.Add((item, redBaseClass2));
						}
					}
				}
			}
		}
		return _metadata = list;
	}

	private GameSounds()
	{
	}

	public static string[] ArchivePaths(string gameDirectory)
	{
		string[] array = new string[2];
		InlineArray5<string> buffer = default;
		buffer[0] = gameDirectory;
		buffer[1] = "archive";
		buffer[2] = "pc";
		buffer[3] = "content";
		buffer[4] = "audio_1_general.archive";
		array[0] = Path.Combine(buffer);
		InlineArray5<string> buffer2 = default;
		buffer2[0] = gameDirectory;
		buffer2[1] = "archive";
		buffer2[2] = "pc";
		buffer2[3] = "content";
		buffer2[4] = "audio_2_soundbanks.archive";
		array[1] = Path.Combine(buffer2);
		return array;
	}

	public static bool Installed(string gameDirectory)
	{
		return ArchivePaths(gameDirectory).All(File.Exists);
	}

	public static GameSounds Open(string gameDirectory, IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken))
	{
		GameSounds gameSounds = new GameSounds();
		try
		{
			OodleBootstrap.LoadFromGame(gameDirectory);
			HashService hashService = new HashService(autoLoad: false);
			string[] array = ArchivePaths(gameDirectory);
			foreach (string text in array)
			{
				if (!File.Exists(text))
				{
					throw new FileNotFoundException("The game's audio archive is missing: " + Path.GetFileName(text), text);
				}
				cancellation.ThrowIfCancellationRequested();
				EFileReadErrorCodes eFileReadErrorCodes = new ArchiveReader().ReadArchive(text, hashService, out Archive ar);
				if (eFileReadErrorCodes != EFileReadErrorCodes.NoError)
				{
					ar?.Dispose();
					throw new InvalidDataException($"Archive read failed: {text}: {eFileReadErrorCodes}");
				}
				gameSounds._archives.Add(ar);
				foreach (FileEntry item in ar.Files.Values.OfType<FileEntry>())
				{
					gameSounds._entries.TryAdd(item.Key, item);
				}
			}
			progress?.Report("Reading the game's sound events...");
			gameSounds.ReadEvents();
			gameSounds.ReadOpusIndex();
			progress?.Report("Reading the game's sound banks...");
			gameSounds.ReadBanks(cancellation);
			gameSounds.CountVariations();
			return gameSounds;
		}
		catch
		{
			gameSounds.Dispose();
			throw;
		}
	}

	private static ulong Key(string depotPath)
	{
		return FNV1A64HashAlgorithm.HashString(depotPath.ToLowerInvariant());
	}

	private bool Has(string depotPath)
	{
		return _entries.ContainsKey(Key(depotPath));
	}

	private byte[]? Read(string depotPath)
	{
		if (!_entries.TryGetValue(Key(depotPath), out FileEntry value))
		{
			return null;
		}
		Archive archive = (Archive)value.Archive;
		MemoryMappedFile value2;
		lock (_mappings)
		{
			if (!_mappings.TryGetValue(archive, out value2))
			{
				FileStream fileStream = new FileStream(archive.ArchiveAbsolutePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess);
				value2 = (_mappings[archive] = MemoryMappedFile.CreateFromFile(fileStream, null, 0L, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false));
			}
		}
		using MemoryStream memoryStream = new MemoryStream(checked((int)Math.Max(0u, value.Size)));
		archive.CopyFileToStream(memoryStream, value.Key, decompressBuffers: false, value2);
		return memoryStream.ToArray();
	}

	private void ReadEvents()
	{
		using MemoryStream input = new MemoryStream(Read("base\\sound\\event\\eventsmetadata.json") ?? throw new InvalidDataException("The game's sound event list is missing."));
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != EFileReadErrorCodes.NoError || !(file?.RootChunk is JsonResource { Root: { Chunk: audioAudioEventArray chunk } }))
		{
			throw new InvalidDataException("The game's sound event list could not be read.");
		}
		List<GameSoundEvent> list = new List<GameSoundEvent>(chunk.Events.Count);
		foreach (audioAudioEventMetadataArrayElement @event in chunk.Events)
		{
			string text = @event.RedId.ToString();
			if (!string.IsNullOrEmpty(text) && !(text == "None"))
			{
				GameSoundEvent gameSoundEvent = new GameSoundEvent(text, @event.WwiseId, @event.MinDuration, @event.MaxDuration, @event.MaxAttenuation, @event.IsLooping, (from t in @event.Tags
					select t.ToString() ?? "" into t
					where t.Length > 0
					select t).ToArray());
				if (_byName.TryAdd(text, gameSoundEvent))
				{
					list.Add(gameSoundEvent);
				}
			}
		}
		Events = list;
		byte[] array = Read("base\\sound\\event\\soundbanks.json");
		if (array != null)
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(array);
			foreach (JsonElement item in jsonDocument.RootElement.EnumerateArray())
			{
				if (item.TryGetProperty("ResourcePath", out var value))
				{
					string text2 = value.GetString();
					if (text2 != null && text2.Length > 0)
					{
						_bankPaths.Add(text2);
					}
				}
			}
		}
		string[] array2 = new string[3] { "base\\sound\\soundbanks\\sfx_container.bnk", "base\\sound\\soundbanks\\init.bnk", "base\\sound\\no_spatial\\init.bnk" };
		foreach (string text3 in array2)
		{
			if (!_bankPaths.Contains(text3, StringComparer.OrdinalIgnoreCase))
			{
				_bankPaths.Add(text3);
			}
		}
	}

	private void ReadOpusIndex()
	{
		byte[] array = Read("base\\sound\\soundbanks\\sfx_container.opusinfo");
		if (array == null || array.Length <= 20 || array[0] != 83 || array[1] != 78 || array[2] != 68)
		{
			return;
		}
		int num = BinaryPrimitives.ReadInt32LittleEndian(array.AsSpan(12));
		if (num > 0 && 20 + (long)num * 20L <= array.Length)
		{
			_opusInfo = array;
			_opusCount = num;
			for (int i = 0; i < num; i++)
			{
				_opus.TryAdd(BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(20 + 4 * i)), i);
			}
		}
	}

	private void ReadBanks(CancellationToken cancellation)
	{
		foreach (string bankPath in _bankPaths)
		{
			cancellation.ThrowIfCancellationRequested();
			byte[] array = Read(bankPath);
			if (array != null)
			{
				_hierarchy.Add(Path.GetFileName(bankPath), array);
				_loadedBanks.Add(bankPath);
			}
		}
		_hierarchy.Link();
	}

	private void CountVariations()
	{
		List<GameSoundEvent> list = new List<GameSoundEvent>(Events.Count);
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (GameSoundEvent @event in Events)
		{
			hashSet.Clear();
			foreach (uint item in Targets(@event))
			{
				Leaves(item, hashSet, 0);
			}
			GameSoundEvent gameSoundEvent = @event with
			{
				Variations = hashSet.Count
			};
			list.Add(gameSoundEvent);
			_byName[@event.Name] = gameSoundEvent;
		}
		Events = list;
	}

	private IEnumerable<uint> Targets(GameSoundEvent e)
	{
		if (!_hierarchy.Events.TryGetValue(e.Id, out uint[] value))
		{
			yield break;
		}
		uint[] array = value;
		foreach (uint key in array)
		{
			if (_hierarchy.Actions.TryGetValue(key, out var value2) && value2.Plays)
			{
				yield return value2.Target;
			}
		}
	}

	private void Leaves(uint id, HashSet<uint> media, int depth)
	{
		if (depth > 32 || !_hierarchy.Nodes.TryGetValue(id, out WwiseNode value))
		{
			return;
		}
		WwiseSource[] sources = value.Sources;
		for (int i = 0; i < sources.Length; i++)
		{
			WwiseSource wwiseSource = sources[i];
			if (wwiseSource.IsMedia && HasMedia(wwiseSource.Media))
			{
				media.Add(wwiseSource.Media);
			}
		}
		uint[] children = value.Children;
		foreach (uint id2 in children)
		{
			Leaves(id2, media, depth + 1);
		}
	}

	public bool HasMedia(uint media)
	{
		if (!_opus.ContainsKey(media) && !_hierarchy.Embedded.ContainsKey(media))
		{
			return Has($"{"base\\sound\\soundbanks\\"}media\\{media}.wem");
		}
		return true;
	}

	public GameSoundEvent? Find(string name)
	{
		return _byName.GetValueOrDefault(name);
	}

	public GameSoundPlan? Plan(string eventName, Random random)
	{
		GameSoundEvent gameSoundEvent = Find(eventName);
		if ((object)gameSoundEvent == null)
		{
			return null;
		}
		List<GameSoundClip> list = new List<GameSoundClip>();
		bool rerolls = false;
		foreach (uint item in Targets(gameSoundEvent))
		{
			float num = 0f;
			uint num2 = _hierarchy.Nodes.GetValueOrDefault(item)?.Parent ?? 0;
			for (int i = 0; i < 32; i++)
			{
				if (num2 == 0)
				{
					break;
				}
				if (!_hierarchy.Nodes.TryGetValue(num2, out WwiseNode value))
				{
					break;
				}
				num += value.Volume;
				num2 = value.Parent;
			}
			Collect(item, num, list, random, ref rerolls, 0);
		}
		if (list.Count == 0)
		{
			return null;
		}
		return new GameSoundPlan(gameSoundEvent, list.ToArray(), gameSoundEvent.Looping || list.Any((GameSoundClip c) => c.Loop), rerolls);
	}

	private void Collect(uint id, float volume, List<GameSoundClip> clips, Random random, ref bool rerolls, int depth)
	{
		if (depth > 32 || clips.Count >= 24 || !_hierarchy.Nodes.TryGetValue(id, out WwiseNode node))
		{
			return;
		}
		volume += node.Volume;
		float gain = MathF.Pow(10f, Math.Clamp(volume, -48f, 12f) / 20f);
		switch (node.Kind)
		{
		case WwiseKind.Sound:
		{
			WwiseSource[] sources = node.Sources;
			if (sources != null && sources.Length == 1)
			{
				WwiseSource wwiseSource = sources[0];
				if (wwiseSource.IsMedia && HasMedia(wwiseSource.Media))
				{
					clips.Add(new GameSoundClip(wwiseSource.Media, gain, 0.0, 0.0, 0.0, node.Loop == 0));
				}
			}
			break;
		}
		case WwiseKind.MusicTrack:
		{
			WwiseSource[] array3 = node.Sources.Where((WwiseSource s) => s.IsMedia && HasMedia(s.Media)).ToArray();
			if (array3.Length == 0)
			{
				break;
			}
			int subTrack = array3.Min((WwiseSource s) => s.SubTrack);
			rerolls |= array3.Any((WwiseSource s) => s.SubTrack != subTrack);
			{
				foreach (WwiseSource item in array3.Where((WwiseSource s) => s.SubTrack == subTrack))
				{
					clips.Add(new GameSoundClip(item.Media, gain, Math.Max(0.0, item.PlayAt + item.TrimStart), Math.Max(0.0, item.TrimStart), Math.Max(0.0, 0.0 - item.TrimEnd)));
				}
				break;
			}
		}
		case WwiseKind.Random:
		case WwiseKind.MusicRandom:
		{
			uint[] array = node.Children.Where(Sounds).ToArray();
			if (array.Length != 0)
			{
				rerolls |= array.Length > 1;
				Collect(node.Sequence ? array[0] : array[random.Next(array.Length)], volume, clips, random, ref rerolls, depth + 1);
			}
			break;
		}
		case WwiseKind.Switch:
		{
			(uint, uint[]) tuple = node.Switches.FirstOrDefault(((uint Value, uint[] Nodes) s) => s.Value == node.DefaultSwitch && s.Nodes.Any(Sounds));
			if (tuple.Item2 == null)
			{
				tuple = node.Switches.FirstOrDefault(((uint Value, uint[] Nodes) s) => s.Nodes.Any(Sounds));
			}
			rerolls |= node.Switches.Count(((uint Value, uint[] Nodes) s) => s.Nodes.Any(Sounds)) > 1;
			uint[] children = tuple.Item2 ?? node.Children.Where(Sounds).Take(1).ToArray();
			foreach (uint id3 in children)
			{
				Collect(id3, volume, clips, random, ref rerolls, depth + 1);
			}
			break;
		}
		case WwiseKind.MusicSwitch:
		{
			uint[] array2 = node.Children.Where(Sounds).ToArray();
			rerolls |= array2.Length > 1;
			if (array2.Length != 0)
			{
				Collect(array2[0], volume, clips, random, ref rerolls, depth + 1);
			}
			break;
		}
		default:
		{
			uint[] children = node.Children;
			foreach (uint id2 in children)
			{
				Collect(id2, volume, clips, random, ref rerolls, depth + 1);
			}
			break;
		}
		}
	}

	private bool Sounds(uint id)
	{
		lock (_sounds)
		{
			if (_sounds.TryGetValue(id, out var value))
			{
				return value;
			}
			HashSet<uint> hashSet = new HashSet<uint>();
			Leaves(id, hashSet, 0);
			return _sounds[id] = hashSet.Count > 0;
		}
	}

	public GamePcm Decode(uint media, double maxSeconds = 600.0)
	{
		if (_opus.TryGetValue(media, out var value))
		{
			Span<byte> span = _opusInfo.AsSpan();
			int opusCount = _opusCount;
			int value2 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(20 + 4 * opusCount + 2 * value));
			int num = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(20 + 6 * opusCount + 4 * value));
			int num2 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(20 + 10 * opusCount + 2 * value));
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(20 + 12 * opusCount + 4 * value));
			byte[] array = Read($"{"base\\sound\\soundbanks\\"}sfx_container_{value2}.opuspak") ?? throw new FileNotFoundException($"Sound pack {value2} is missing.");
			if (num < 0 || num2 < 0 || num3 <= num2 || (long)num + (long)num3 > array.Length)
			{
				throw new InvalidDataException($"Sound {media} lies outside its pack.");
			}
			return OggOpus.Decode(array.AsMemory(num + num2, num3 - num2), maxSeconds);
		}
		byte[] array2 = Read($"{"base\\sound\\soundbanks\\"}media\\{media}.wem");
		if (array2 != null)
		{
			return DecodeWem(array2, maxSeconds);
		}
		if (_hierarchy.Embedded.TryGetValue(media, out (int, int, int) value3) && value3.Item1 < _loadedBanks.Count)
		{
			byte[] array3 = Read(_loadedBanks[value3.Item1]);
			if (array3 != null && value3.Item2 >= 0 && (long)value3.Item2 + (long)value3.Item3 <= array3.Length)
			{
				return DecodeWem(array3.AsSpan(value3.Item2, value3.Item3).ToArray(), maxSeconds);
			}
		}
		throw new FileNotFoundException($"Sound {media} is not in the game's audio archives.");
	}

	public static GamePcm DecodeWem(byte[] wem, double maxSeconds = 600.0)
	{
		Span<byte> span = wem.AsSpan();
		if (span.Length < 20 || span[0] != 82 || span[1] != 73 || span[2] != 70)
		{
			throw new InvalidDataException("Not a Wwise media file.");
		}
		int num = 12;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 16;
		int num6 = -1;
		int num7 = 0;
		while (num + 8 <= span.Length)
		{
			uint num8 = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num));
			int num9 = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(num + 4));
			int num10 = num + 8;
			if (num9 < 0)
			{
				break;
			}
			if (num8 == 544501094 && num10 + 16 <= span.Length)
			{
				num2 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num10));
				num3 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num10 + 2));
				num4 = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(num10 + 4));
				num5 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(num10 + 14));
			}
			else if (num8 == 1635017060)
			{
				num6 = num10;
				num7 = Math.Min(num9, span.Length - num10);
				break;
			}
			num = num10 + num9 + (num9 & 1);
		}
		bool flag = num6 < 0;
		if (!flag)
		{
			bool flag2 = ((num3 < 1 || num3 > 8) ? true : false);
			flag = flag2;
		}
		if (flag || num4 <= 0)
		{
			throw new InvalidDataException("Unreadable Wwise media header.");
		}
		long num11 = ((maxSeconds >= (double)(long.MaxValue / num4)) ? long.MaxValue : ((long)(maxSeconds * (double)num4)));
		switch (num2)
		{
		case 65535:
		{
			if (!Wem.TryConvert(wem, out byte[] outBuffer) || outBuffer == null)
			{
				throw new InvalidDataException("Wwise Vorbis media could not be converted.");
			}
			using VorbisReader vorbisReader = new VorbisReader(new MemoryStream(outBuffer));
			List<float> list = new List<float>((int)Math.Min(Math.Min(Math.Max(vorbisReader.TotalSamples, 0L), num11) * vorbisReader.Channels, 268435456L));
			float[] array2 = new float[vorbisReader.SampleRate * vorbisReader.Channels];
			long num13 = num11 * vorbisReader.Channels;
			int num14;
			while (num13 > 0 && (num14 = vorbisReader.ReadSamples(array2, 0, (int)Math.Min(array2.Length, num13))) > 0)
			{
				list.AddRange(array2.AsSpan(0, num14));
				num13 -= num14;
			}
			return new GamePcm(list.ToArray(), vorbisReader.Channels, vorbisReader.SampleRate);
		}
		case 1:
		case 65534:
			if ((num5 == 0 || num5 == 16) ? true : false)
			{
				int num12 = (int)Math.Min(num7 / (2 * num3), num11);
				float[] array = new float[num12 * num3];
				Span<byte> span2 = span.Slice(num6, num12 * num3 * 2);
				for (int i = 0; i < array.Length; i++)
				{
					array[i] = (float)BinaryPrimitives.ReadInt16LittleEndian(span2.Slice(2 * i)) / 32768f;
				}
				return new GamePcm(array, num3, num4);
			}
			break;
		}
		if (OggOpus.IsOpus(span.Slice(num6, num7)))
		{
			return OggOpus.Decode(wem.AsMemory(num6, num7), maxSeconds);
		}
		throw new NotSupportedException($"Wwise media format 0x{num2:X4} is not decoded.");
	}

	public void Dispose()
	{
		lock (_mappings)
		{
			foreach (MemoryMappedFile value in _mappings.Values)
			{
				value.Dispose();
			}
			_mappings.Clear();
		}
		foreach (Archive archive in _archives)
		{
			archive.Dispose();
		}
		_archives.Clear();
		_entries.Clear();
	}
}
