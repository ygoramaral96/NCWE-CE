// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NCWE.Export;

public sealed record ExportProgress(IReadOnlyList<ExportStage> Stages, int Current, string Detail, int Done, int Total, double Fraction)
{
	public bool Indeterminate => Total <= 0;

	public double StageFraction
	{
		get
		{
			if (Total > 0)
			{
				return Math.Clamp((double)Done / (double)Total, 0.0, 1.0);
			}
			return 0.0;
		}
	}

	public ExportStage? Stage
	{
		get
		{
			if (Current < 0 || Current >= Stages.Count)
			{
				return null;
			}
			return Stages[Current];
		}
	}
}
