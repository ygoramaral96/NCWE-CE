// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Formats.GameAudio;

public sealed record GamePcm(float[] Samples, int Channels, int Rate)
{
	public int Frames
	{
		get
		{
			if (Channels <= 0)
			{
				return 0;
			}
			return Samples.Length / Channels;
		}
	}

	public double Duration
	{
		get
		{
			if (Rate <= 0)
			{
				return 0.0;
			}
			return (double)Frames / (double)Rate;
		}
	}

	public GamePcm ToStereo()
	{
		if (Channels == 2)
		{
			return this;
		}
		int frames = Frames;
		float[] array = new float[frames * 2];
		for (int i = 0; i < frames; i++)
		{
			int num = i * Channels;
			int channels = Channels;
			float num2;
			float num3;
			if (channels < 6)
			{
				switch (channels)
				{
				case 1:
					num2 = (num3 = Samples[num] * 0.7071f);
					break;
				case 4:
					num2 = (Samples[num] + Samples[num + 2] * 0.7071f) * 0.7071f;
					num3 = (Samples[num + 1] + Samples[num + 3] * 0.7071f) * 0.7071f;
					break;
				default:
					num2 = Samples[num];
					num3 = Samples[num + 1];
					break;
				}
			}
			else
			{
				float num4 = Samples[num + 2] * 0.7071f;
				num2 = (Samples[num] + num4 + Samples[num + 4] * 0.7071f) * 0.6f;
				num3 = (Samples[num + 1] + num4 + Samples[num + 5] * 0.7071f) * 0.6f;
			}
			array[2 * i] = num2;
			array[2 * i + 1] = num3;
		}
		return new GamePcm(array, 2, Rate);
	}

	public GamePcm ToMono()
	{
		if (Channels == 1)
		{
			return this;
		}
		int frames = Frames;
		float[] array = new float[frames];
		for (int i = 0; i < frames; i++)
		{
			float num = 0f;
			for (int j = 0; j < Channels; j++)
			{
				num += Samples[i * Channels + j];
			}
			array[i] = num / MathF.Sqrt(Channels);
		}
		return new GamePcm(array, 1, Rate);
	}
}
