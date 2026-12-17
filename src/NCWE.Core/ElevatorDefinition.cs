// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public sealed record ElevatorDefinition(string Id, string Name, string Type, Vector3 Position, float Yaw, ImmutableArray<ElevatorFloor> Floors)
{
	public string Appearance { get; init; } = "";

	public float Speed { get; init; } = 3f;

	public int StartFloor { get; init; }

	public bool PanelOnLeft { get; init; } = true;

	public bool Shaft { get; init; } = true;

	public ElevatorType TypeInfo => ElevatorTypes.Find(Type) ?? ElevatorTypes.Default;

	public string CabinAppearance
	{
		get
		{
			if (Appearance.Length <= 0)
			{
				return TypeInfo.DefaultAppearance;
			}
			return Appearance;
		}
	}

	public const int MaxFloors = 40;

	public const float MinFloorGap = 2.5f;

	public const float MaxHeight = 600f;

	public ElevatorDefinition Validated()
	{
		if (string.IsNullOrWhiteSpace(Id) || !Id.StartsWith("l:", StringComparison.Ordinal) || Id.Length < 4)
		{
			throw new InvalidDataException("An elevator needs an l: identity.");
		}
		if (string.IsNullOrWhiteSpace(Name))
		{
			throw new InvalidDataException("An elevator needs a name.");
		}
		if ((object)ElevatorTypes.Find(Type) == null)
		{
			throw new InvalidDataException("Unknown elevator type \"" + Type + "\".");
		}
		if (!float.IsFinite(Position.X) || !float.IsFinite(Position.Y) || !float.IsFinite(Position.Z) || Position.Length() > 100000f)
		{
			throw new InvalidDataException("An elevator needs a finite world position.");
		}
		if (!float.IsFinite(Yaw))
		{
			throw new InvalidDataException("Elevator rotation must be finite.");
		}
		if (Floors.IsDefault || Floors.Length < 2)
		{
			throw new InvalidDataException("An elevator needs at least two floors.");
		}
		if (Floors.Length > 40)
		{
			throw new InvalidDataException($"An elevator serves {40} floors at most.");
		}
		for (int i = 0; i < Floors.Length; i++)
		{
			ElevatorFloor elevatorFloor = Floors[i];
			if (!float.IsFinite(elevatorFloor.Height) || Math.Abs(elevatorFloor.Height) > 600f)
			{
				throw new InvalidDataException("Floor heights must be finite and within 600 m.");
			}
			if (string.IsNullOrWhiteSpace(elevatorFloor.Name) || elevatorFloor.Name.Length > 40)
			{
				throw new InvalidDataException("Each floor needs a name (40 characters at most).");
			}
			if (i > 0 && elevatorFloor.Height - Floors[i - 1].Height < 2.499f)
			{
				throw new InvalidDataException($"Floors must be at least {2.5f:0.#} m apart, lowest first.");
			}
		}
		if (!float.IsFinite(Speed) || Speed < 0.5f || Speed > 30f)
		{
			throw new InvalidDataException("Elevator speed must be between 0.5 and 30 m/s.");
		}
		if (StartFloor < 0 || StartFloor >= Floors.Length)
		{
			throw new InvalidDataException("The starting floor must be one of the floors.");
		}
		ImmutableArray<ElevatorFloor> floors = Floors.Select((ElevatorFloor f) => f with
		{
			Name = f.Name.Trim()
		}).ToImmutableArray();
		return this with
		{
			Name = Name.Trim(),
			Floors = floors,
			Yaw = Normalize(Yaw)
		};
	}

	private static float Normalize(float yaw)
	{
		yaw %= 360f;
		if (!(yaw <= -180f))
		{
			if (!(yaw > 180f))
			{
				return yaw;
			}
			return yaw - 360f;
		}
		return yaw + 360f;
	}

	public ElevatorDefinition WithFloors(IReadOnlyList<ElevatorFloor> floors, int start, out int[] order)
	{
		(ElevatorFloor, int)[] array = (from p in floors.Select((ElevatorFloor f, int i) => (Floor: f, Slot: i))
			orderby p.Floor.Height, p.Slot
			select p).ToArray();
		order = new int[floors.Count];
		for (int num = 0; num < array.Length; num++)
		{
			order[array[num].Item2] = num;
		}
		float lowest = ((array.Length == 0) ? 0f : array[0].Item1.Height);
		ImmutableArray<ElevatorFloor> floors2 = array.Select(((ElevatorFloor Floor, int Slot) p, int i) => p.Floor with
		{
			Height = p.Floor.Height - lowest,
			Name = (IsDefaultName(p.Floor.Name) ? DefaultFloorName(i) : p.Floor.Name)
		}).ToImmutableArray();
		int startFloor = ((start >= 0 && start < order.Length) ? order[start] : 0);
		return this with
		{
			Position = Position + new Vector3(0f, 0f, lowest),
			Floors = floors2,
			StartFloor = startFloor
		};
	}

	public ElevatorDefinition WithFloors(IReadOnlyList<ElevatorFloor> floors, int start = -1)
	{
		int[] order;
		return WithFloors(floors, (start < 0) ? Math.Min(StartFloor, floors.Count - 1) : start, out order);
	}

	public static string DefaultFloorName(int index)
	{
		if (index != 0)
		{
			return $"Floor {index}";
		}
		return "Ground floor";
	}

	public static bool IsDefaultName(string name)
	{
		if (!(name == "Ground floor"))
		{
			if (name.StartsWith("Floor ", StringComparison.Ordinal) && int.TryParse(name.AsSpan(6), out var result) && result > 0)
			{
				return name == $"Floor {result}";
			}
			return false;
		}
		return true;
	}
}
