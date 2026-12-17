// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record ZoneSettings
{
	public ZoneKind Kind { get; init; }

	public ImmutableArray<string> Restrictions { get; init; } = ImmutableArray<string>.Empty;

	public bool ForceWalk { get; init; }

	public bool Interior { get; init; }

	public ZoneVehicles? Vehicles { get; init; }

	public ZonePolice Police { get; init; }

	public ZonePoliceWhen PoliceWhen { get; init; } = ZonePoliceWhen.Always;

	public SecurityAreaKind Security { get; init; } = SecurityAreaKind.Safe;

	public int AccessLevel { get; init; }

	public ImmutableArray<Vector3> Outline { get; init; } = Box;

	public float Height { get; init; } = 1f;

	public bool Enabled { get; init; } = true;

	[JsonIgnore]
	public Vector4 Color => Kind switch
	{
		ZoneKind.PoliceFree => new Vector4(0.35f, 0.62f, 1f, 1f), 
		ZoneKind.Security => Security switch
		{
			SecurityAreaKind.Safe => new Vector4(0.35f, 0.9f, 0.5f, 1f), 
			SecurityAreaKind.Restricted => new Vector4(1f, 0.68f, 0.2f, 1f), 
			SecurityAreaKind.Dangerous => new Vector4(1f, 0.32f, 0.3f, 1f), 
			_ => new Vector4(0.6f, 0.62f, 0.68f, 1f), 
		}, 
		_ => new Vector4(0.74f, 0.56f, 1f, 1f), 
	};

	[JsonIgnore]
	public bool IsBox
	{
		get
		{
			if (Outline.AsSpan().SequenceEqual(Box.AsSpan()))
			{
				return Height == 1f;
			}
			return false;
		}
	}

	[JsonIgnore]
	public float BaseZ
	{
		get
		{
			float num = float.PositiveInfinity;
			foreach (Vector3 item in Outline)
			{
				num = MathF.Min(num, item.Z);
			}
			return num;
		}
	}

	[JsonIgnore]
	public Vector3 Centre
	{
		get
		{
			Vector2 value = new Vector2(float.PositiveInfinity);
			Vector2 value2 = new Vector2(float.NegativeInfinity);
			foreach (Vector3 item in Outline)
			{
				value = Vector2.Min(value, new Vector2(item.X, item.Y));
				value2 = Vector2.Max(value2, new Vector2(item.X, item.Y));
			}
			return new Vector3((value.X + value2.X) / 2f, (value.Y + value2.Y) / 2f, BaseZ + Height / 2f);
		}
	}

	public static readonly ImmutableArray<Vector3> Box = ImmutableCollectionsMarshal.AsImmutableArray(new Vector3[4]
	{
		new Vector3(-0.5f, -0.5f, 0f),
		new Vector3(0.5f, -0.5f, 0f),
		new Vector3(0.5f, 0.5f, 0f),
		new Vector3(-0.5f, 0.5f, 0f)
	});

	public const int MaxPoints = 64;

	public const int MaxRestrictions = 32;

	public const float MinSize = 0.2f;

	public const float MaxSize = 4000f;

	public const string SecurityAreaTemplate = "base\\gameplay\\devices\\security_systems\\security_area\\security_area_1.ent";

	public const string SecuritySystemTemplate = "base\\gameplay\\devices\\security_systems\\security_system.ent";

	public static readonly ImmutableArray<string> AccessLevels = ImmutableCollectionsMarshal.AsImmutableArray(new string[7] { "ESL_NONE", "ESL_LOCAL", "ESL_0", "ESL_1", "ESL_2", "ESL_3", "ESL_4" });

	public static readonly FrozenSet<string> NodeTypes = new _003C_003Ez__ReadOnlyArray<string>(new string[8] { "worldInteriorAreaNode", "worldTriggerAreaNode", "worldVehicleForbiddenAreaNode", "worldLocationAreaNode", "worldSaveSanitizationForbiddenAreaNode", "worldPreventionFreeAreaNode", "worldDeviceNode", "worldEntityNode" }).ToFrozenSet(StringComparer.Ordinal);

	public static readonly ImmutableArray<(string Id, string Group, string Label)> KnownRestrictions = ImmutableCollectionsMarshal.AsImmutableArray(new (string, string, string)[32]
	{
		("GameplayRestriction.NoCombat", "Weapons", "No combat: weapons put away, no attack, quickhack or grenade"),
		("GameplayRestriction.NoWeapons", "Weapons", "No weapons"),
		("GameplayRestriction.Firearms", "Weapons", "Firearms only"),
		("GameplayRestriction.Melee", "Weapons", "Melee weapons only"),
		("GameplayRestriction.FistFight", "Weapons", "Fists only"),
		("GameplayRestriction.NoQuickMelee", "Weapons", "No quick melee attack"),
		("GameplayRestriction.NoGrenadeOrGadget", "Weapons", "No grenades or gadgets"),
		("GameplayRestriction.NoCyberware", "Weapons", "No combat cyberware (Sandevistan, Kerenzikov)"),
		("GameplayRestriction.NoDangerousCyberware", "Weapons", "No arm cyberware (blades, launcher)"),
		("GameplayRestriction.NoHealing", "Weapons", "No healing items"),
		("GameplayRestriction.InfiniteAmmo", "Weapons", "Infinite ammunition"),
		("GameplayRestriction.NoSprint", "Movement", "No sprinting"),
		("GameplayRestriction.NoJump", "Movement", "No jumping"),
		("GameplayRestriction.InDaClub", "Movement", "Club manners (no sprinting, no double jump)"),
		("GameplayRestriction.Tier2Locomotion", "Movement", "Walking pace of scenes (no dodge, no ladder)"),
		("GameplayRestriction.Tier2LocomotionSlow", "Movement", "Slow walking pace"),
		("GameplayRestriction.Tier2LocomotionFast", "Movement", "Brisk walking pace"),
		("GameplayRestriction.ForceCrouch", "Movement", "Always crouched"),
		("GameplayRestriction.ForceStand", "Movement", "No crouching"),
		("GameplayRestriction.NoMovement", "Movement", "No movement at all"),
		("GameplayRestriction.VehicleNoSummoning", "Vehicles", "No calling of the player's vehicle"),
		("GameplayRestriction.NoDriving", "Vehicles", "No driving"),
		("GameplayRestriction.NoPhone", "Interface", "No phone"),
		("GameplayRestriction.NoPhotoMode", "Interface", "No photo mode"),
		("GameplayRestriction.BlockFastTravel", "Interface", "No fast travel"),
		("GameplayRestriction.NoTimeSkip", "Interface", "No skipping of time"),
		("GameplayRestriction.NoRadialMenus", "Interface", "No weapon wheel or quick menus"),
		("GameplayRestriction.BlockAllHubMenu", "Interface", "No inventory, map or journal"),
		("GameplayRestriction.NoWorldInteractions", "Interface", "No use of objects"),
		("GameplayRestriction.NoCrafting", "Interface", "No crafting"),
		("GameplayRestriction.NoEncumbrance", "Interface", "No weight limit"),
		("GameplayRestriction.BodyCarryingForceDrop", "Interface", "A carried body is dropped")
	});

	public bool Equals(ZoneSettings? other)
	{
		if ((object)other != null && Kind == other.Kind && ForceWalk == other.ForceWalk && Interior == other.Interior && Vehicles == other.Vehicles && Police == other.Police && PoliceWhen == other.PoliceWhen && Security == other.Security && AccessLevel == other.AccessLevel && Height == other.Height && Enabled == other.Enabled)
		{
			ImmutableArray<string> restrictions = Restrictions;
			ReadOnlySpan<string> span = restrictions.AsSpan();
			restrictions = other.Restrictions;
			if (span.SequenceEqual(restrictions.AsSpan()))
			{
				ImmutableArray<Vector3> outline = Outline;
				ReadOnlySpan<Vector3> span2 = outline.AsSpan();
				outline = other.Outline;
				return span2.SequenceEqual(outline.AsSpan());
			}
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Kind, Security, AccessLevel, Height, ForceWalk, Police, (!Restrictions.IsDefault) ? Restrictions.Length : 0, (!Outline.IsDefault) ? Outline.Length : 0);
	}

	public ZoneSettings Validated()
	{
		if (!Enum.IsDefined(Kind) || !Enum.IsDefined(Security) || !Enum.IsDefined(Police) || !Enum.IsDefined(PoliceWhen))
		{
			throw new InvalidDataException("Unknown kind of zone.");
		}
		if (Outline.IsDefault || Outline.Length < 3 || Outline.Length > 64)
		{
			throw new InvalidDataException($"A zone's outline has 3 to {64} points.");
		}
		foreach (Vector3 item in Outline)
		{
			if (!float.IsFinite(item.X) || !float.IsFinite(item.Y) || !float.IsFinite(item.Z) || MathF.Abs(item.X) > 4000f || MathF.Abs(item.Y) > 4000f || MathF.Abs(item.Z) > 4000f)
			{
				throw new InvalidDataException("A zone's outline lies within 4,000 m of its origin.");
			}
		}
		if (MathF.Abs(Area(Outline)) < 1E-06f)
		{
			throw new InvalidDataException("A zone's outline must enclose a surface.");
		}
		if (!float.IsFinite(Height) || Height <= 0f || Height > 4000f)
		{
			throw new InvalidDataException("A zone's height is positive, 4,000 m at most.");
		}
		if (AccessLevel < 0 || AccessLevel >= AccessLevels.Length)
		{
			throw new InvalidDataException("A security area's access level goes from 0 (none) to 6.");
		}
		ImmutableArray<string> restrictions = (from r in Restrictions.IsDefault ? ImmutableArray<string>.Empty : Restrictions
			select (r ?? "").Trim() into r
			where r.Length > 0
			select r).Distinct(StringComparer.Ordinal).ToImmutableArray();
		if (restrictions.Length > 32)
		{
			throw new InvalidDataException($"A zone holds {32} restrictions at most.");
		}
		foreach (string item2 in restrictions)
		{
			if (!IsRecord(item2))
			{
				throw new InvalidDataException("\"" + item2 + "\" is not a TweakDB record name (as GameplayRestriction.NoCombat).");
			}
		}
		ZoneVehicles vehicles = Vehicles;
		if ((object)vehicles != null && (!float.IsFinite(vehicles.SpeedLimit) || vehicles.SpeedLimit < 0f || vehicles.SpeedLimit > 500f))
		{
			throw new InvalidDataException("A zone's speed limit goes from 0 to 500.");
		}
		if (Kind != ZoneKind.Rules)
		{
			return this with
			{
				Restrictions = ImmutableArray<string>.Empty,
				ForceWalk = false,
				Interior = false,
				Vehicles = null,
				Police = ZonePolice.None
			};
		}
		return this with
		{
			Restrictions = restrictions
		};
	}

	public static bool IsRecord(string name)
	{
		int num = name.IndexOf('.');
		if (num <= 0 || num == name.Length - 1 || name.Length > 96 || name.IndexOf('.', num + 1) >= 0)
		{
			return false;
		}
		for (int i = 0; i < name.Length; i++)
		{
			bool flag;
			switch (name[i])
			{
			case '.':
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case 'A':
			case 'B':
			case 'C':
			case 'D':
			case 'E':
			case 'F':
			case 'G':
			case 'H':
			case 'I':
			case 'J':
			case 'K':
			case 'L':
			case 'M':
			case 'N':
			case 'O':
			case 'P':
			case 'Q':
			case 'R':
			case 'S':
			case 'T':
			case 'U':
			case 'V':
			case 'W':
			case 'X':
			case 'Y':
			case 'Z':
			case '_':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return false;
			}
		}
		return true;
	}

	public static string RestrictionId(string text)
	{
		string text2 = text.Trim();
		if (text2.Contains('.'))
		{
			return text2;
		}
		foreach (var knownRestriction in KnownRestrictions)
		{
			if (knownRestriction.Id.EndsWith("." + text2, StringComparison.OrdinalIgnoreCase))
			{
				return knownRestriction.Id;
			}
		}
		return "GameplayRestriction." + text2;
	}

	public static float Area(ImmutableArray<Vector3> outline)
	{
		float num = 0f;
		for (int i = 0; i < outline.Length; i++)
		{
			Vector3 vector = outline[i];
			Vector3 vector2 = outline[(i + 1) % outline.Length];
			num += vector.X * vector2.Y - vector2.X * vector.Y;
		}
		return num;
	}

	public bool Contains(Vector3 local)
	{
		float baseZ = BaseZ;
		if (local.Z < baseZ || local.Z > baseZ + Height)
		{
			return false;
		}
		bool flag = false;
		int num = 0;
		int index = Outline.Length - 1;
		while (num < Outline.Length)
		{
			Vector3 vector = Outline[num];
			Vector3 vector2 = Outline[index];
			if (vector.Y > local.Y != vector2.Y > local.Y && local.X < (vector2.X - vector.X) * (local.Y - vector.Y) / (vector2.Y - vector.Y) + vector.X)
			{
				flag = !flag;
			}
			index = num++;
		}
		return flag;
	}

	public IEnumerable<Vector3> Corners(PlacementTransform transform)
	{
		Matrix4x4 matrix = transform.GameMatrix;
		float low = BaseZ;
		foreach (Vector3 item in Outline)
		{
			yield return Vector3.Transform(new Vector3(item.X, item.Y, low), matrix);
		}
		foreach (Vector3 item2 in Outline)
		{
			yield return Vector3.Transform(new Vector3(item2.X, item2.Y, low + Height), matrix);
		}
	}

	public Vector3 Size(Vector3 scale)
	{
		Vector2 value = new Vector2(float.PositiveInfinity);
		Vector2 value2 = new Vector2(float.NegativeInfinity);
		foreach (Vector3 item in Outline)
		{
			value = Vector2.Min(value, new Vector2(item.X, item.Y));
			value2 = Vector2.Max(value2, new Vector2(item.X, item.Y));
		}
		return Vector3.Abs(new Vector3((value2.X - value.X) * scale.X, (value2.Y - value.Y) * scale.Y, Height * scale.Z));
	}

	public (ZoneSettings Settings, PlacementTransform Transform) AsBox(PlacementTransform transform)
	{
		Vector2 value = new Vector2(float.PositiveInfinity);
		Vector2 value2 = new Vector2(float.NegativeInfinity);
		foreach (Vector3 item in Outline)
		{
			value = Vector2.Min(value, new Vector2(item.X, item.Y));
			value2 = Vector2.Max(value2, new Vector2(item.X, item.Y));
		}
		Vector3 position = Vector3.Transform(new Vector3((value.X + value2.X) / 2f, (value.Y + value2.Y) / 2f, BaseZ), transform.GameMatrix);
		Vector3 scale = Vector3.Max(Size(transform.Scale), new Vector3(0.2f));
		return (Settings: this with
		{
			Outline = Box,
			Height = 1f
		}, Transform: transform with
		{
			Position = position,
			Scale = scale
		});
	}
}
