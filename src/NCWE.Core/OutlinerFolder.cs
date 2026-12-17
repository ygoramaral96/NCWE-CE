// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record OutlinerFolder(string Id, string Name)
{
	public string? Parent { get; init; }

	public string? Color { get; init; }

	public double Order { get; init; }

	public bool Hidden { get; init; }

	public bool Locked { get; init; }
}
