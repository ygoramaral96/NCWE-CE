using System;

namespace NCWE.Core.Animation;

public sealed record AnimSource(string File, string Format, SourceSkeleton Skeleton, SourceClip[] Clips)
{
	public string[] Notes { get; init; } = Array.Empty<string>();
}
