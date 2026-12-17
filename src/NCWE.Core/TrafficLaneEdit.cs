// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record TrafficLaneEdit(string Key, TrafficLaneState State)
{
	public TrafficLaneId? Game { get; init; }

	public bool Deleted { get; init; }

	public string Name { get; init; } = "";

	public string? Twin { get; init; }

	[JsonIgnore]
	public bool IsCreated => TrafficKeys.IsCreated(Key);

	public TrafficLaneEdit Validated()
	{
		if (!TrafficKeys.IsValid(Key))
		{
			throw new InvalidDataException("Invalid traffic lane key: " + Key);
		}
		if (TrafficKeys.IsCreated(Key) == Game.HasValue)
		{
			throw new InvalidDataException("A game lane keeps its game identity; a drawn lane has none.");
		}
		if (Twin != null && (!TrafficKeys.IsCreated(Twin) || Twin == Key))
		{
			throw new InvalidDataException("Invalid twin lane: " + Twin);
		}
		return this with
		{
			State = State.Validated()
		};
	}
}
