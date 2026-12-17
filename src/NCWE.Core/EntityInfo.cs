// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record EntityInfo(string Template, string Appearance)
{
	public string EntityClass { get; init; } = "";

	public DoorSettings? Door { get; init; }

	public bool IsDoor => (object)Door != null;
}
