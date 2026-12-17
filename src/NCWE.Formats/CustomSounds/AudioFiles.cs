// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NCWE.Core;

namespace NCWE.Formats.CustomSounds;

public static class AudioFiles
{
	public static readonly string[] Extensions = new string[7] { ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".wma" };

	public static bool IsAudio(string path)
	{
		return Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());
	}

	public static WaveStream Open(string path)
	{
		if (!(Path.GetExtension(path).ToLowerInvariant() == ".ogg"))
		{
			return new MediaFoundationReader(path);
		}
		return new VorbisWaveReader(path);
	}

	public static AudioProbe Probe(string path)
	{
		string text = Path.GetExtension(path).ToLowerInvariant();
		long length = new FileInfo(path).Length;
		try
		{
			if (text == ".wav")
			{
				using (WaveFileReader waveFileReader = new WaveFileReader(path))
				{
					WaveFormat waveFormat = waveFileReader.WaveFormat;
					return new AudioProbe(text, waveFileReader.TotalTime.TotalSeconds, waveFormat.SampleRate, waveFormat.Channels, length, waveFormat.Encoding == WaveFormatEncoding.Pcm && waveFormat.BitsPerSample == 16);
				}
			}
			using WaveStream waveStream = Open(path);
			return new AudioProbe(text, waveStream.TotalTime.TotalSeconds, waveStream.WaveFormat.SampleRate, waveStream.WaveFormat.Channels, length, PcmWav: false);
		}
		catch (Exception ex) when ((ex is FormatException || ex is InvalidDataException || ex is COMException || ex is ArgumentException || ex is InvalidOperationException) ? true : false)
		{
			throw new InvalidDataException(Path.GetFileName(path) + " could not be read as audio (" + ex.Message.Trim() + ").", ex);
		}
	}

	public static string? Open77Problem(AudioProbe p)
	{
		string extension = p.Extension;
		if ((!(extension == ".mp3") && !(extension == ".wav")) || 1 == 0)
		{
			return p.Extension.TrimStart('.').ToUpperInvariant() + " is not played by Open77 (MP3 and WAV are)";
		}
		if (p.Extension == ".wav" && !p.PcmWav)
		{
			return "this WAV is not 16-bit PCM";
		}
		if (p.Bytes > 16777216)
		{
			return $"the file is {(double)p.Bytes / 1048576.0:0.#} MiB (16 MiB at most)";
		}
		int channels = p.Channels;
		if ((channels < 1 || channels > 2) ? true : false)
		{
			return $"{p.Channels} channels (mono or stereo only)";
		}
		channels = p.SampleRate;
		if ((channels < 8000 || channels > 96000) ? true : false)
		{
			return $"{p.SampleRate} Hz (8 to 96 kHz)";
		}
		if (p.Duration > 600.0)
		{
			return $"{p.Duration:0} s long (10 minutes at most)";
		}
		if (Open77Audio.PcmBytes(p.Duration, p.SampleRate, p.Channels) > 33554432)
		{
			return "too long once decoded at this quality (32 MiB of sound per clip)";
		}
		return null;
	}

	public static string ConvertForOpen77(string source, string destinationStem, IList<string> notes)
	{
		double seconds;
		int sourceRate;
		using (WaveStream waveStream = Open(source))
		{
			seconds = waveStream.TotalTime.TotalSeconds;
			sourceRate = waveStream.WaveFormat.SampleRate;
		}
		if (seconds <= 0.0)
		{
			throw new InvalidDataException(Path.GetFileName(source) + " holds no sound.");
		}
		if (seconds > 600.0)
		{
			throw new InvalidDataException($"{Path.GetFileName(source)} lasts {seconds / 60.0:0.#} minutes: Open77 plays clips of 10 minutes at most.");
		}
		int[] source2 = new int[7] { 48000, 44100, 32000, 22050, 16000, 11025, 8000 };
		int best = source2.FirstOrDefault((int r) => r <= Math.Max(sourceRate, 8000), 8000);
		if (Fits(best))
		{
			return Wav(best, "");
		}
		int[] array = new int[2] { 44100, 32000 };
		foreach (int num2 in array)
		{
			if (Open77Audio.PcmBytes(seconds, num2, 1) > 33554432)
			{
				continue;
			}
			string text = destinationStem + ".mp3";
			try
			{
				using WaveStream reader = Open(source);
				MediaFoundationEncoder.EncodeToMp3(new SampleToWaveProvider16(Mono(reader, num2)), text, 160000);
				notes.Add($"converted to mono MP3 ({(double)num2 / 1000.0:0.#} kHz)");
				return text;
			}
			catch (Exception ex) when ((ex is InvalidOperationException || ex is COMException || ex is ArgumentException) ? true : false)
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			break;
		}
		using (IEnumerator<int> enumerator = source2.Where((int r) => r < best && Fits(r)).GetEnumerator())
		{
			if (enumerator.MoveNext())
			{
				int current = enumerator.Current;
				return Wav(current, (current < 22050) ? ", reduced quality to fit Open77's 16 MiB" : "");
			}
		}
		throw new InvalidDataException(Path.GetFileName(source) + " is too long for Open77, even at reduced quality.");
		bool Fits(int rate)
		{
			long num3 = Open77Audio.PcmBytes(seconds, rate, 1);
			if (num3 + 44 <= 16777216)
			{
				return num3 <= 33554432;
			}
			return false;
		}
		string Wav(int rate, string note)
		{
			string text2 = destinationStem + ".wav";
			using WaveStream reader2 = Open(source);
			WaveFileWriter.CreateWaveFile16(text2, Mono(reader2, rate));
			notes.Add($"converted to mono 16-bit WAV ({(double)rate / 1000.0:0.#} kHz){note}");
			return text2;
		}
	}

	public static ISampleProvider Mono(WaveStream reader, int rate)
	{
		ISampleProvider sampleProvider = reader.ToSampleProvider();
		if (sampleProvider.WaveFormat.Channels == 2)
		{
			sampleProvider = new StereoToMonoSampleProvider(sampleProvider)
			{
				LeftVolume = 0.5f,
				RightVolume = 0.5f
			};
		}
		else if (sampleProvider.WaveFormat.Channels > 2)
		{
			sampleProvider = new MultiplexingSampleProvider(new _003C_003Ez__ReadOnlySingleElementList<ISampleProvider>(sampleProvider), 1);
		}
		if (sampleProvider.WaveFormat.SampleRate != rate)
		{
			return new WdlResamplingSampleProvider(sampleProvider, rate);
		}
		return sampleProvider;
	}
}
