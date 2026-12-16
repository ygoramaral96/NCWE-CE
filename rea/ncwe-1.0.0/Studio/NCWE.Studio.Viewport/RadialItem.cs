using System;
using System.Collections.Generic;

namespace NCWE.Studio.Viewport;

internal sealed record RadialItem(string Label, string Glyph)
{
	public Action? Run { get; init; }

	public IReadOnlyList<RadialItem> Children { get; init; } = Array.Empty<RadialItem>();

	public string Shortcut { get; init; } = "";

	public Func<bool>? Checked { get; init; }

	public Func<bool>? Enabled { get; init; }

	public bool HasChildren => Children.Count > 0;

	public bool IsEnabled => Enabled?.Invoke() ?? true;
}
