// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Export;

public sealed class ExportTracker(IProgress<ExportProgress>? stages, IProgress<string>? text)
{
	private sealed class Progress(ExportTracker tracker) : IProgress<string>
	{
		public void Report(string value)
		{
			lock (tracker)
			{
				tracker.Item("", value);
			}
		}
	}

	private readonly List<ExportStage> _stages = new List<ExportStage>();

	private int _current = -1;

	private int _done;

	private int _total;

	private bool _estimated;

	private string _detail = "";

	public IReadOnlyList<ExportStage> Stages => _stages;

	public IProgress<string>? Text => text;

	public ExportTracker Plan(string key, string title, double weight)
	{
		if (weight > 0.0)
		{
			_stages.Add(new ExportStage(key, title, weight));
		}
		return this;
	}

	public void Append(string key, string title, double weight)
	{
		Plan(key, title, weight);
	}

	public void Begin(string key, int total = 0, string detail = "", bool estimated = false)
	{
		int num = _stages.FindIndex((ExportStage s) => s.Key == key);
		if (num >= 0)
		{
			_current = num;
			_done = 0;
			_total = Math.Max(0, total);
			_estimated = estimated;
			_detail = detail;
			Send(null);
		}
	}

	public void Item(string detail, string? message = null)
	{
		_detail = detail;
		if (_total > 0)
		{
			_done = Math.Min(_total, _done + 1);
			if (_estimated && _done >= _total)
			{
				_total = _done + Math.Max(1, _done / 4);
			}
		}
		Send(message);
	}

	public void Detail(string detail, string? message = null)
	{
		_detail = detail;
		Send(message);
	}

	public void More(int items)
	{
		_total += Math.Max(0, items);
		Send(null);
	}

	public IProgress<string> Messages()
	{
		return new Progress(this);
	}

	public void Next(string? message = null)
	{
		_current = Math.Min(_stages.Count, _current + 1);
		_done = (_total = 0);
		_estimated = false;
		_detail = "";
		if (message != null)
		{
			text?.Report(message);
		}
		if (stages != null && _stages.Count != 0)
		{
			double num = _stages.Sum((ExportStage s) => s.Weight);
			stages.Report(new ExportProgress(_stages.ToArray(), _current, "", 0, 0, Math.Clamp(_stages.Take(_current).Sum((ExportStage s) => s.Weight) / num, 0.0, 1.0)));
		}
	}

	private void Send(string? message)
	{
		if (message != null)
		{
			text?.Report(message);
		}
		if (stages != null && _stages.Count != 0 && _current >= 0)
		{
			double num = _stages.Sum((ExportStage s) => s.Weight);
			double num2 = _stages.Take(_current).Sum((ExportStage s) => s.Weight);
			double num3 = ((_total > 0) ? ((double)_done / (double)_total) : 0.0);
			stages.Report(new ExportProgress(_stages.ToArray(), _current, _detail, _done, _total, Math.Clamp((num2 + _stages[_current].Weight * num3) / num, 0.0, 1.0)));
		}
	}
}
