namespace NCWE.Core.Animation;

public sealed record RetargetOptions
{
	public float HeadingDegrees { get; init; }

	public bool Ground { get; init; } = true;

	public bool HipTravel { get; init; } = true;
}
