// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Animation;

public sealed record Open77Target
{
	public string ExportFolder { get; init; } = "";

	public bool AutoExport { get; init; }

	public bool WriteExample { get; init; } = true;

	public DateTimeOffset? LastExport { get; init; }

	public string LastStamp { get; init; } = "";

	public string LastResourceDirectory { get; init; } = "";

	public string LastRevision { get; init; } = "";
}
