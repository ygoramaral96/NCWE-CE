// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Puppets;

public sealed class PuppetPlayback
{
	private double _speed = 1.0;

	public bool Playing { get; set; } = true;

	public bool Loop { get; set; } = true;

	public double Time { get; private set; }

	public double Speed
	{
		get
		{
			return _speed;
		}
		set
		{
			if (!double.IsFinite(value) || !(value >= 0.05) || !(value <= 4.0))
			{
				throw new ArgumentOutOfRangeException("value");
			}
			_speed = value;
		}
	}

	public void Seek(double time, double duration)
	{
		if (!double.IsFinite(time) || !double.IsFinite(duration) || duration < 0.0)
		{
			throw new ArgumentOutOfRangeException("time");
		}
		Time = Math.Clamp(time, 0.0, duration);
	}

	public void Advance(double elapsed, double duration)
	{
		if (!double.IsFinite(elapsed) || elapsed < 0.0 || !double.IsFinite(duration) || duration < 0.0)
		{
			throw new ArgumentOutOfRangeException("elapsed");
		}
		if (!Playing || duration == 0.0)
		{
			return;
		}
		Time += elapsed * Speed;
		if (!(Time < duration))
		{
			if (Loop)
			{
				Time %= duration;
				return;
			}
			Time = duration;
			Playing = false;
		}
	}
}
