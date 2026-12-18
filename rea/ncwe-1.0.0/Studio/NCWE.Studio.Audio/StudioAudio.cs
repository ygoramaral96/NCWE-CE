using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NCWE.Core;
using NCWE.Formats.CustomSounds;
using NCWE.Formats.GameAudio;

namespace NCWE.Studio.Audio;

internal sealed class StudioAudio(bool silent = false) : IDisposable
{
	public sealed record Source(string Id, string Path, Vector3 Position, SoundSettings Settings, float MaxDistance);

	public sealed record GameSource(string Id, string Event, Vector3 Position, float MaxDistance);

	private sealed record Clip(float[] Samples, int Channels);

	private sealed class EventPlayback(StudioAudio audio, GameSounds sounds, string eventName, bool stereo)
	{
		private readonly List<Voice> _voices = new List<Voice>();

		private bool _loop;

		private bool _rerolls;

		private bool _stopped;

		public float Left;

		public float Right;

		public string Event { get; } = eventName;

		public bool Repeat { get; init; }

		public bool Once { get; init; }

		public bool Finished
		{
			get
			{
				if (!_stopped)
				{
					if (!Continuing)
					{
						return _voices.TrueForAll((Voice v) => v.Finished);
					}
					return false;
				}
				return true;
			}
		}

		private bool Continuing
		{
			get
			{
				if (!Once)
				{
					if (!_loop)
					{
						return Repeat;
					}
					return true;
				}
				return false;
			}
		}

		public double Seconds
		{
			get
			{
				if (_voices.Count <= 0)
				{
					return 0.0;
				}
				return _voices[0].Seconds;
			}
		}

		public bool Begin(float delay = 0f)
		{
			GameSoundPlan gameSoundPlan = sounds.Plan(Event, Random.Shared);
			if ((object)gameSoundPlan == null)
			{
				return false;
			}
			_loop = gameSoundPlan.Loop;
			_rerolls = gameSoundPlan.Rerolls;
			bool flag = !Once && gameSoundPlan.Loop && (!gameSoundPlan.Rerolls || gameSoundPlan.Clips.Any((GameSoundClip c) => c.Loop));
			GameSoundClip[] clips = gameSoundPlan.Clips;
			foreach (GameSoundClip gameSoundClip in clips)
			{
				Voice voice = new Voice(audio.GameClip(sounds, gameSoundClip.Media, stereo), SoundPlayback.Loop, 0f, 0f, !flag, (float)gameSoundClip.PlayAt + delay)
				{
					Gain = gameSoundClip.Gain,
					TrimStart = (int)(gameSoundClip.TrimStart * 48000.0),
					TrimEnd = (int)(gameSoundClip.TrimEnd * 48000.0)
				};
				voice.TargetLeft = Left * voice.Gain;
				voice.TargetRight = Right * voice.Gain;
				voice.Snap();
				_voices.Add(voice);
				audio._mixer.AddMixerInput(voice);
			}
			return _voices.Count > 0;
		}

		public void Apply()
		{
			foreach (Voice voice in _voices)
			{
				voice.TargetLeft = Left * voice.Gain;
				voice.TargetRight = Right * voice.Gain;
			}
		}

		public void Continue()
		{
			if (_stopped || !Continuing || _voices.Count == 0 || !_voices.TrueForAll((Voice v) => v.Finished))
			{
				return;
			}
			foreach (Voice voice in _voices)
			{
				audio._mixer.RemoveMixerInput(voice);
			}
			_voices.Clear();
			if (!Begin(_loop ? 0f : (1.5f + Random.Shared.NextSingle() * 4f)))
			{
				_stopped = true;
			}
		}

		public void Stop()
		{
			_stopped = true;
			foreach (Voice voice in _voices)
			{
				audio._mixer.RemoveMixerInput(voice);
			}
			_voices.Clear();
		}
	}

	private sealed class Voice(Task<Clip?> load, SoundPlayback playback, float pauseMin, float pauseMax, bool once, float startDelay) : ISampleProvider
	{
		private float[]? _clip;

		private int _channels = 1;

		private int _position;

		private int _end;

		private int _silence = (int)(startDelay * 48000f);

		private float _left;

		private float _right;

		public volatile float TargetLeft;

		public volatile float TargetRight;

		public volatile bool Finished;

		public float Gain = 1f;

		public int TrimStart;

		public int TrimEnd;

		public WaveFormat WaveFormat { get; } = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);

		public double Seconds
		{
			get
			{
				if (_clip != null)
				{
					return (double)(_end - TrimStart) / 48000.0;
				}
				return 0.0;
			}
		}

		public void Snap()
		{
			_left = TargetLeft;
			_right = TargetRight;
		}

		public int Read(float[] buffer, int offset, int count)
		{
			if (Finished)
			{
				return 0;
			}
			if (_clip == null)
			{
				if (load.IsCompletedSuccessfully)
				{
					Clip result = load.Result;
					if ((object)result != null)
					{
						_clip = result.Samples;
						_channels = result.Channels;
						int num = result.Samples.Length / result.Channels;
						_end = Math.Max(0, num - Math.Max(0, TrimEnd));
						_position = Math.Clamp(TrimStart, 0, _end);
						goto IL_00b9;
					}
				}
				if (load.IsCompleted)
				{
					Finished = true;
					return 0;
				}
				Array.Clear(buffer, offset, count);
				return count;
			}
			goto IL_00b9;
			IL_00b9:
			int num2 = count / 2;
			float targetLeft = TargetLeft;
			float targetRight = TargetRight;
			bool flag = _channels == 2;
			float num3;
			float num4;
			for (int i = 0; i < num2; buffer[offset + 2 * i] = num3 * _left, buffer[offset + 2 * i + 1] = num4 * _right, i++)
			{
				_left += (targetLeft - _left) * 0.001f;
				_right += (targetRight - _right) * 0.001f;
				num3 = 0f;
				num4 = 0f;
				if (_silence > 0)
				{
					_silence--;
					continue;
				}
				if (_position >= _end)
				{
					if (once || _end <= TrimStart)
					{
						Finished = true;
						return i * 2;
					}
					_position = Math.Clamp(TrimStart, 0, _end);
					if (playback == SoundPlayback.Interval)
					{
						_silence = (int)((pauseMin + Random.Shared.NextSingle() * (pauseMax - pauseMin)) * 48000f);
						continue;
					}
				}
				if (flag)
				{
					num3 = _clip[2 * _position];
					num4 = _clip[2 * _position + 1];
				}
				else
				{
					num3 = (num4 = _clip[_position]);
				}
				_position++;
			}
			return count;
		}
	}

	public const int Rate = 48000;

	public const int MaxVoices = 16;

	public const int MaxGameSources = 12;

	private const long CacheBudget = 402653184L;

	private readonly MixingSampleProvider _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2))
	{
		ReadFully = true
	};

	private readonly ConcurrentDictionary<string, Task<Clip?>> _clips = new ConcurrentDictionary<string, Task<Clip>>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, (string Key, Voice Voice)> _spatial = new Dictionary<string, (string, Voice)>(StringComparer.Ordinal);

	private readonly Dictionary<string, EventPlayback> _gameSpatial = new Dictionary<string, EventPlayback>(StringComparer.Ordinal);

	private Task<WasapiOut?>? _output;

	private Task? _pump;

	private Voice? _preview;

	private string? _previewPath;

	private EventPlayback? _previewEvent;

	private bool _disposed;

	private readonly List<EventPlayback> _oneShots = new List<EventPlayback>();

	public string Error { get; private set; } = "";

	public string? Previewing
	{
		get
		{
			Voice preview = _preview;
			if (preview == null || preview.Finished)
			{
				return null;
			}
			return _previewPath;
		}
	}

	public string? PreviewingEvent
	{
		get
		{
			EventPlayback previewEvent = _previewEvent;
			if (previewEvent == null || previewEvent.Finished)
			{
				return null;
			}
			return previewEvent.Event;
		}
	}

	public int SpatialVoices => _spatial.Count;

	public int GameVoices => _gameSpatial.Count;

	public double PreviewEventSeconds => _previewEvent?.Seconds ?? 0.0;

	public int OneShotVoices => Enumerable.Count(_oneShots, (EventPlayback p) => !p.Finished);

	public void Preview(string path, float volume = 1f)
	{
		StopPreview();
		if (Start())
		{
			float num = Math.Clamp(volume, 0f, 1f) * MathF.Sqrt(0.5f);
			Voice voice = new Voice(FileClip(path), SoundPlayback.Loop, 0f, 0f, once: true, 0f)
			{
				TargetLeft = num,
				TargetRight = num
			};
			voice.Snap();
			_preview = voice;
			_previewPath = path;
			_mixer.AddMixerInput(voice);
		}
	}

	public bool PreviewEvent(GameSounds sounds, string eventName, float volume = 1f)
	{
		StopPreview();
		GameSoundEvent gameSoundEvent = sounds.Find(eventName);
		if ((object)gameSoundEvent == null || !gameSoundEvent.Playable)
		{
			Error = Loc.F("{0} plays no recording.", eventName);
			return false;
		}
		if (!Start())
		{
			return false;
		}
		float num = Math.Clamp(volume, 0f, 1f);
		EventPlayback eventPlayback = new EventPlayback(this, sounds, eventName, stereo: true)
		{
			Left = num,
			Right = num
		};
		if (!eventPlayback.Begin())
		{
			Error = Loc.F("{0} plays no recording.", eventName);
			return false;
		}
		_previewEvent = eventPlayback;
		return true;
	}

	public void StopPreview()
	{
		Voice preview = _preview;
		if (preview != null)
		{
			_mixer.RemoveMixerInput(preview);
		}
		_preview = null;
		_previewPath = null;
		_previewEvent?.Stop();
		_previewEvent = null;
	}

	public void UpdateSpatial(IReadOnlyList<Source> sources, Vector3 listener, Vector3 listenerRight)
	{
		Dictionary<string, Source> wanted = (from s in sources
			select (Source: s, Distance: Vector3.Distance(s.Position, listener)) into x
			where x.Distance <= x.Source.MaxDistance + (float)(_spatial.ContainsKey(x.Source.Id) ? 10 : 2)
			orderby x.Distance
			select x).Take(16).ToDictionary(((Source Source, float Distance) x) => x.Source.Id, ((Source Source, float Distance) x) => x.Source, StringComparer.Ordinal);
		foreach (string item in _spatial.Keys.Where((string id) => !wanted.ContainsKey(id)).ToList())
		{
			Remove(item);
		}
		if (wanted.Count == 0 || !Start())
		{
			return;
		}
		foreach (Source value2 in wanted.Values)
		{
			SoundSettings settings = value2.Settings;
			string text = $"{value2.Path}|{settings.Playback}|{settings.IntervalMin}|{settings.IntervalMax}";
			if (_spatial.TryGetValue(value2.Id, out (string, Voice) value) && value.Item1 != text)
			{
				Remove(value2.Id);
				value = default;
			}
			var (targetLeft, targetRight, _) = Open77Audio.Spatial(value2.Position, listener, listenerRight, settings.Volume, settings.MinDistance, value2.MaxDistance);
			if (value.Item2 == null)
			{
				float startDelay = ((settings.Playback == SoundPlayback.Interval) ? (Random.Shared.NextSingle() * settings.IntervalMax) : 0f);
				Voice voice = new Voice(FileClip(value2.Path), settings.Playback, settings.IntervalMin, settings.IntervalMax, once: false, startDelay)
				{
					TargetLeft = targetLeft,
					TargetRight = targetRight
				};
				voice.Snap();
				_spatial[value2.Id] = (text, voice);
				_mixer.AddMixerInput(voice);
			}
			else
			{
				value.Item2.TargetLeft = targetLeft;
				value.Item2.TargetRight = targetRight;
			}
		}
	}

	public void StopSpatial()
	{
		foreach (string item in _spatial.Keys.ToList())
		{
			Remove(item);
		}
	}

	private void Remove(string id)
	{
		if (_spatial.Remove(id, out (string, Voice) value))
		{
			_mixer.RemoveMixerInput(value.Item2);
		}
	}

	public void UpdateGameSpatial(GameSounds sounds, IReadOnlyList<GameSource> sources, Vector3 listener, Vector3 listenerRight)
	{
		Dictionary<string, GameSource> wanted = (from s in sources
			select (Source: s, Distance: Vector3.Distance(s.Position, listener)) into x
			where x.Distance <= x.Source.MaxDistance + (float)(_gameSpatial.ContainsKey(x.Source.Id) ? 4 : 0)
			orderby x.Distance / Math.Max(1f, x.Source.MaxDistance)
			select x).Take(12).ToDictionary(((GameSource Source, float Distance) x) => x.Source.Id, ((GameSource Source, float Distance) x) => x.Source, StringComparer.Ordinal);
		foreach (string item in _gameSpatial.Keys.Where((string id) => !wanted.TryGetValue(id, out var value2) || value2.Event != _gameSpatial[id].Event).ToList())
		{
			_gameSpatial[item].Stop();
			_gameSpatial.Remove(item);
		}
		if (wanted.Count == 0 || !Start())
		{
			return;
		}
		foreach (GameSource value3 in wanted.Values)
		{
			var (left, right, _) = Open77Audio.Spatial(value3.Position, listener, listenerRight, 1f, Math.Min(1f, value3.MaxDistance * 0.1f), value3.MaxDistance);
			if (_gameSpatial.TryGetValue(value3.Id, out EventPlayback value))
			{
				value.Left = left;
				value.Right = right;
				value.Apply();
				continue;
			}
			value = new EventPlayback(this, sounds, value3.Event, stereo: false)
			{
				Left = left,
				Right = right,
				Repeat = true
			};
			if (value.Begin())
			{
				_gameSpatial[value3.Id] = value;
			}
		}
	}

	public void StopGameSpatial()
	{
		foreach (EventPlayback value in _gameSpatial.Values)
		{
			value.Stop();
		}
		_gameSpatial.Clear();
		foreach (EventPlayback oneShot in _oneShots)
		{
			oneShot.Stop();
		}
		_oneShots.Clear();
	}

	public void PlayAt(GameSounds sounds, string eventName, Vector3 position, Vector3 listener, Vector3 listenerRight, float maxDistance)
	{
		_oneShots.RemoveAll((EventPlayback p) => p.Finished);
		if (_oneShots.Count >= 8)
		{
			return;
		}
		(float Left, float Right, float Gain) tuple = Open77Audio.Spatial(position, listener, listenerRight, 1f, Math.Min(2f, maxDistance * 0.1f), maxDistance);
		var (left, right, _) = tuple;
		if (!(tuple.Gain <= 0.002f) && Start())
		{
			EventPlayback eventPlayback = new EventPlayback(this, sounds, eventName, stereo: false)
			{
				Left = left,
				Right = right,
				Once = true
			};
			if (eventPlayback.Begin())
			{
				_oneShots.Add(eventPlayback);
			}
		}
	}

	public void Tick()
	{
		_previewEvent?.Continue();
		foreach (EventPlayback value in _gameSpatial.Values)
		{
			value.Continue();
		}
		if (_oneShots.Count <= 0)
		{
			return;
		}
		_oneShots.RemoveAll((EventPlayback p) =>
		{
			if (!p.Finished)
			{
				return false;
			}
			p.Stop();
			return true;
		});
	}

	private Task<Clip?> FileClip(string path)
	{
		FileInfo fileInfo = new FileInfo(path);
		string key = $"{fileInfo.FullName}|{(fileInfo.Exists ? fileInfo.Length : 0)}|{(fileInfo.Exists ? fileInfo.LastWriteTimeUtc.Ticks : 0)}";
		return Cached(key, () => DecodeFile(path));
	}

	private Task<Clip?> GameClip(GameSounds sounds, uint media, bool stereo)
	{
		return Cached($"game:{media}:{((!stereo) ? 1 : 2)}", () =>
		{
			try
			{
				GamePcm gamePcm = sounds.Decode(media, 300.0);
				gamePcm = (stereo ? gamePcm.ToStereo() : gamePcm.ToMono());
				return new Clip(Resample(gamePcm.Samples, gamePcm.Channels, gamePcm.Rate), gamePcm.Channels);
			}
			catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is NotSupportedException || ex is ArgumentException || ex is DllNotFoundException || ex is InvalidOperationException) ? true : false)
			{
				Error = Loc.F("Game sound {0}: {1}", media, ex.Message);
				return (Clip?)null;
			}
		});
	}

	private Task<Clip?> Cached(string key, Func<Clip?> decode)
	{
		if (_clips.Count > 0 && _clips.Values.Where((Task<Clip> t) => t.IsCompletedSuccessfully).Sum((Task<Clip> t) => (long)(t.Result?.Samples.Length ?? 0) * 4L) > 402653184)
		{
			foreach (string item in _clips.Keys.Where((string k) => k != key).ToList())
			{
				_clips.TryRemove(item, out Task<Clip> _);
			}
		}
		return _clips.GetOrAdd(key, (string _) => Task.Run(decode));
	}

	private Clip? DecodeFile(string path)
	{
		try
		{
			using WaveStream waveStream = AudioFiles.Open(path);
			ISampleProvider sampleProvider = AudioFiles.Mono(waveStream, 48000);
			List<float> list = new List<float>((int)Math.Min(1073741823.0, waveStream.TotalTime.TotalSeconds * 48000.0 + 48000.0));
			float[] array = new float[48000];
			int length;
			while ((length = sampleProvider.Read(array, 0, array.Length)) > 0)
			{
				list.AddRange(array.AsSpan(0, length));
			}
			return new Clip(list.ToArray(), 1);
		}
		catch (Exception ex)
		{
			Error = Path.GetFileName(path) + ": " + ex.Message;
			return null;
		}
	}

	private static float[] Resample(float[] samples, int channels, int rate)
	{
		if (rate == 48000 || rate <= 0 || samples.Length == 0)
		{
			return samples;
		}
		int num = samples.Length / channels;
		int num2 = (int)((long)num * 48000L / rate);
		float[] array = new float[num2 * channels];
		double num3 = (double)rate / 48000.0;
		for (int i = 0; i < num2; i++)
		{
			double num4 = (double)i * num3;
			int num5 = Math.Min((int)num4, num - 1);
			int num6 = Math.Min(num5 + 1, num - 1);
			float num7 = (float)(num4 - (double)num5);
			for (int j = 0; j < channels; j++)
			{
				array[i * channels + j] = samples[num5 * channels + j] + (samples[num6 * channels + j] - samples[num5 * channels + j]) * num7;
			}
		}
		return array;
	}

	private bool Start()
	{
		if (_disposed)
		{
			return false;
		}
		if (silent)
		{
			if (_pump == null)
			{
				_pump = Task.Run((Func<Task?>)Pump);
			}
			return true;
		}
		if (_output == null)
		{
			_output = Task.Run(() =>
			{
				try
				{
					WasapiOut wasapiOut = new WasapiOut(AudioClientShareMode.Shared, useEventSync: true, 80);
					wasapiOut.Init(_mixer);
					wasapiOut.Play();
					return wasapiOut;
				}
				catch (Exception ex)
				{
					Error = Loc.F("No audio output: {0}", ex.Message);
					return (WasapiOut)null;
				}
			});
		}
		if (_output.IsCompleted)
		{
			return _output.Result != null;
		}
		return true;
	}

	private async Task Pump()
	{
		float[] buffer = new float[9600];
		while (!_disposed)
		{
			_mixer.Read(buffer, 0, buffer.Length);
			await Task.Delay(100);
		}
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		StopPreview();
		StopSpatial();
		StopGameSpatial();
		_output?.ContinueWith((Task<WasapiOut?> t) =>
		{
			try
			{
				t.Result?.Dispose();
			}
			catch (Exception)
			{
			}
		}, TaskScheduler.Default);
	}
}
