// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public sealed record ElevatorType(string Key, string Name, string Template, string Family, string Description)
{
	public string DefaultAppearance { get; init; } = "";

	public float CabinYaw { get; init; }

	public Vector2 Min { get; init; } = new Vector2(-1.85f, -1.88f);

	public Vector2 Max { get; init; } = new Vector2(1.85f, 1.85f);

	public float Below { get; init; } = 2.2f;

	public float Above { get; init; } = 5.7f;

	public float DoorWidth { get; init; } = 1.9f;

	public float DoorHeight { get; init; } = 2.55f;

	public float DoorCenter { get; init; }

	public string LandingDoor { get; init; } = "";

	public Vector3 LandingDoorPivot { get; init; }

	public float LandingDoorYaw { get; init; }

	public string LandingDoorAppearance { get; init; } = "";

	public bool Hidden { get; init; }

	public bool Enclosed { get; init; } = true;

	public (bool First, bool Second, bool Third) CabinDoors { get; init; } = (First: true, Second: true, Third: true);

	public bool HasLandingDoor => LandingDoor.Length > 0;

	public float FrontY => Min.Y;

	public float WallY => MathF.Min(FrontY - 0.06f - 0.2f, HasLandingDoor ? (LandingDoorPivot.Y - 0.2f) : float.MaxValue);
}
