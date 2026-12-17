// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record OutlinerEntry
{
	public string? Folder { get; init; }

	public string? Color { get; init; }

	public double Order { get; init; }

	public string? Label { get; init; }

	public bool Hidden { get; init; }

	public bool Locked { get; init; }

	public bool IsEmpty
	{
		get
		{
			if (Folder == null && Color == null && Label == null && Order == 0.0 && !Hidden)
			{
				return !Locked;
			}
			return false;
		}
	}
}
