// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record TrafficLaneState(ImmutableArray<Vector3> Outline, float Width, byte MaxSpeed, TrafficLaneFlags Flags)
{
	public ImmutableArray<TrafficLink> Out { get; init; } = ImmutableArray<TrafficLink>.Empty;

	public ImmutableArray<string> In { get; init; } = ImmutableArray<string>.Empty;

	public CrowdLaneSettings? Crowd { get; init; }

	[JsonIgnore]
	public float Length => TrafficGeometry.Length(Outline);

	[JsonIgnore]
	public bool IsRoad => (Flags & TrafficLaneFlags.Road) != 0;

	[JsonIgnore]
	public bool IsPavement => (Flags & TrafficLaneFlags.Pavement) != 0;

	public TrafficLaneState Validated()
	{
		if (Outline.IsDefault || Outline.Length < 2)
		{
			throw new InvalidDataException("A traffic lane needs at least two points.");
		}
		foreach (Vector3 item in Outline)
		{
			if (!float.IsFinite(item.X) || !float.IsFinite(item.Y) || !float.IsFinite(item.Z))
			{
				throw new InvalidDataException("Traffic lane points must be finite.");
			}
		}
		if (TrafficGeometry.Length(Outline) < 0.05f)
		{
			throw new InvalidDataException("A traffic lane must be at least 5 cm long.");
		}
		if (!float.IsFinite(Width) || Width < 0.2f || Width > 40f)
		{
			throw new InvalidDataException("Traffic lane width must be between 0.2 and 40 m.");
		}
		if (MaxSpeed == 0)
		{
			throw new InvalidDataException("A traffic lane needs a speed.");
		}
		ImmutableArray<TrafficLink> immutableArray = (Out.IsDefault ? ImmutableArray<TrafficLink>.Empty : Out);
		ImmutableArray<string> immutableArray2 = (In.IsDefault ? ImmutableArray<string>.Empty : In);
		foreach (TrafficLink item2 in immutableArray)
		{
			if (!TrafficKeys.IsValid(item2.Lane))
			{
				throw new InvalidDataException("Invalid traffic link: " + item2.Lane);
			}
		}
		foreach (string item3 in immutableArray2)
		{
			if (!TrafficKeys.IsValid(item3))
			{
				throw new InvalidDataException("Invalid traffic link: " + item3);
			}
		}
		return this with
		{
			Out = immutableArray,
			In = immutableArray2,
			Crowd = Crowd?.Validated()
		};
	}
}
