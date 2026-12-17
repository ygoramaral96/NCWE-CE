// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class ElevatorTypes
{
	public const string Panel = "base\\gameplay\\devices\\elevators\\terminals\\elevator_floor_terminal_1.ent";

	public const string CommonLift = "base\\gameplay\\devices\\elevators\\common_elevator\\common_lift.ent";

	public const string CommonDoor = "base\\gameplay\\devices\\doors\\elevator\\common_lift_door.ent";

	public static readonly ImmutableArray<ElevatorType> All = ImmutableCollectionsMarshal.AsImmutableArray(new ElevatorType[6]
	{
		new ElevatorType("common", "Elevator", "base\\gameplay\\devices\\elevators\\common_elevator\\common_lift.ent", "Common", "The city's everyday elevator, in many looks: kitsch, neomilitary, hotel, Arasaka, Japantown, dirty or neat.")
		{
			DefaultAppearance = "common_lift_appearances_kitsch_a_jt_1_door",
			LandingDoor = "base\\gameplay\\devices\\doors\\elevator\\common_lift_door.ent",
			LandingDoorPivot = new Vector3(0f, -1.9f, 0f),
			LandingDoorYaw = 180f
		},
		new ElevatorType("neomilitary", "Neomilitary elevator", "base\\gameplay\\devices\\elevators\\neomilitary_elevator\\neomilitary_lift.ent", "Neomilitary", "A plain corporate cabin.")
		{
			DefaultAppearance = "neomilitary_elevator_a_appearances_1_enterance",
			LandingDoor = "base\\gameplay\\devices\\doors\\elevator\\common_lift_door.ent",
			LandingDoorPivot = new Vector3(0f, -1.9f, 0f),
			LandingDoorYaw = 180f,
			Hidden = true
		},
		new ElevatorType("industrial", "Industrial lift", "base\\gameplay\\devices\\elevators\\industrial_elevator\\industrial_lift_1.ent", "Industrial", "A freight cage with folding gates, for warehouses and garages.")
		{
			DefaultAppearance = "industrial_lift_appearances_industrial_default",
			Min = new Vector2(-2.39f, -2.22f),
			Max = new Vector2(2.39f, 2.22f),
			Below = 0.8f,
			Above = 4.3f,
			DoorWidth = 3f,
			DoorHeight = 3.8f,
			LandingDoor = "base\\gameplay\\devices\\doors\\final\\double_door.ent",
			LandingDoorPivot = new Vector3(0f, -2.24f, 0f),
			LandingDoorYaw = 180f,
			LandingDoorAppearance = "doors_double_entropy_a",
			CabinDoors = (First: false, Second: true, Third: false)
		},
		new ElevatorType("megabuilding", "Megabuilding elevator", "base\\gameplay\\devices\\elevators\\megabuilding_elevator\\megabuilding_lift_1.ent", "Megabuilding", "The large cabin of the megabuildings' lobbies.")
		{
			Min = new Vector2(-3.41f, -2.3f),
			Max = new Vector2(2.77f, 2.3f),
			Below = 5.1f,
			Above = 7.95f,
			DoorWidth = 3f,
			DoorHeight = 2.5f,
			DoorCenter = -1.32f,
			LandingDoor = "base\\gameplay\\devices\\doors\\elevator\\megabuilding_elevator_double_door.ent",
			LandingDoorPivot = new Vector3(0.075f, -3.21f, 0f),
			LandingDoorYaw = -90f,
			LandingDoorAppearance = "default",
			CabinDoors = (First: false, Second: true, Third: false)
		},
		new ElevatorType("construction", "Construction lift", "base\\gameplay\\devices\\elevators\\construction_elevator\\construction_lift.ent", "Construction", "An open site cage on a mast.")
		{
			DefaultAppearance = "construction_elevator_cabin_appearance_1_default",
			Min = new Vector2(-1.04f, -1.98f),
			Max = new Vector2(2.98f, 1.98f),
			Below = 0.1f,
			Above = 4.9f,
			DoorWidth = 3.4f,
			DoorHeight = 2.6f,
			Enclosed = false,
			Hidden = true
		},
		new ElevatorType("platform", "Platform lift", "base\\gameplay\\devices\\elevators\\platform_elevator\\platform_lift.ent", "Platform", "A bare platform, open on every side.")
		{
			Min = new Vector2(-1.5f, -1.5f),
			Max = new Vector2(1.5f, 1.5f),
			Below = 0.1f,
			Above = 2.2f,
			DoorWidth = 2.6f,
			DoorHeight = 2.2f,
			Enclosed = false,
			Hidden = true
		}
	});

	public static ElevatorType Default => All[0];

	public static IEnumerable<ElevatorType> Offered => All.Where((ElevatorType t) => !t.Hidden);

	public static string LandingDoorLook(ElevatorType type, string style)
	{
		if (type.LandingDoorAppearance.Length <= 0)
		{
			return DoorAppearance(style);
		}
		return type.LandingDoorAppearance;
	}

	public static ElevatorType? Find(string key)
	{
		return All.FirstOrDefault((ElevatorType t) => t.Key == key);
	}

	public static ElevatorType? FindByTemplate(string? path)
	{
		if (path != null)
		{
			return All.FirstOrDefault((ElevatorType t) => string.Equals(t.Template, path.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase));
		}
		return null;
	}

	public static ElevatorDefinition FromCabin(string id, string name, ElevatorType type, PlacementTransform cabin, string appearance)
	{
		Vector3 vector = Vector3.Transform(Vector3.UnitY, cabin.Rotation);
		float yaw = MathF.Atan2(0f - vector.X, vector.Y) * 180f / (float)Math.PI - type.CabinYaw;
		return new ElevatorDefinition(id, name, type.Key, cabin.Position, yaw, ImmutableCollectionsMarshal.AsImmutableArray(new ElevatorFloor[2]
		{
			new ElevatorFloor(0f, ElevatorDefinition.DefaultFloorName(0)),
			new ElevatorFloor(4f, ElevatorDefinition.DefaultFloorName(1))
		}))
		{
			Appearance = ((appearance == type.DefaultAppearance) ? "" : appearance)
		}.Validated();
	}

	public static string AppearanceLabel(string appearance)
	{
		string text = appearance;
		string[] array = new string[5] { "common_lift_appearances_", "common_elevator_a_appearances_", "neomilitary_elevator_a_appearances_", "industrial_lift_appearances_", "construction_elevator_cabin_appearance_" };
		foreach (string text2 in array)
		{
			if (text.StartsWith(text2, StringComparison.Ordinal))
			{
				text = text.Substring(text2.Length);
				break;
			}
		}
		List<string> list = new List<string>();
		array = text.Split('_', StringSplitOptions.RemoveEmptyEntries);
		int i = 0;
		while (i < array.Length)
		{
			string text3 = array[i];
			if (text3 == null)
			{
				goto IL_0477;
			}
			switch (text3.Length)
			{
			case 2:
				break;
			case 1:
				goto IL_00f2;
			case 9:
				goto IL_011b;
			case 8:
				goto IL_0145;
			case 4:
				goto IL_0166;
			case 5:
				goto IL_0190;
			case 10:
				goto IL_01ba;
			case 6:
				goto IL_01db;
			case 7:
				goto IL_01fc;
			case 11:
				goto IL_0367;
			default:
				goto IL_0477;
			}
			char c = text3[0];
			string text4;
			if (c != 'j')
			{
				if (c != 't' || !(text3 == "tv"))
				{
					goto IL_0477;
				}
				text4 = "TV";
			}
			else
			{
				if (!(text3 == "jt"))
				{
					goto IL_0477;
				}
				text4 = "Japantown";
			}
			goto IL_047b;
			IL_0166:
			c = text3[0];
			if (c != 'c')
			{
				if (c != 'd')
				{
					if (c == 'q' && text3 == "q000")
					{
						text4 = "";
						goto IL_047b;
					}
				}
				else if (text3 == "door")
				{
					goto IL_03ed;
				}
			}
			else if (text3 == "claw")
			{
				text4 = "Claws";
				goto IL_047b;
			}
			goto IL_0477;
			IL_0477:
			text4 = text3;
			goto IL_047b;
			IL_0367:
			if (!(text3 == "neomilitary"))
			{
				goto IL_0477;
			}
			text4 = "Neomilitary";
			goto IL_047b;
			IL_0190:
			c = text3[0];
			if (c != 'd')
			{
				if (c != 's')
				{
					if (c != 't' || !(text3 == "tyger"))
					{
						goto IL_0477;
					}
					text4 = "Tyger";
				}
				else
				{
					if (!(text3 == "sq017"))
					{
						goto IL_0477;
					}
					text4 = "nightclub";
				}
				goto IL_047b;
			}
			if (text3 == "doors")
			{
				goto IL_03f9;
			}
			goto IL_0477;
			IL_01fc:
			c = text3[0];
			if (c != 'a')
			{
				if (c != 'e' || !(text3 == "entropy"))
				{
					goto IL_0477;
				}
				text4 = "Entropy";
			}
			else
			{
				if (!(text3 == "arasaka"))
				{
					goto IL_0477;
				}
				text4 = "Arasaka";
			}
			goto IL_047b;
			IL_01ba:
			c = text3[0];
			if (c != 'e')
			{
				if (c == 'v' && text3 == "valentinos")
				{
					text4 = "Valentinos";
					goto IL_047b;
				}
			}
			else if (text3 == "enterances")
			{
				goto IL_03f9;
			}
			goto IL_0477;
			IL_047b:
			string text5 = text4;
			if (text5.Length > 0)
			{
				list.Add(text5);
			}
			i++;
			continue;
			IL_00f2:
			switch (text3[0])
			{
			case 'a':
			case 'b':
			case 'c':
			case 'd':
				break;
			default:
				goto IL_0477;
			}
			text4 = "";
			goto IL_047b;
			IL_0145:
			c = text3[0];
			if (c != 'a')
			{
				if (c == 'e' && text3 == "entrance")
				{
					goto IL_03ed;
				}
			}
			else if (text3 == "atlantis")
			{
				text4 = "Atlantis";
				goto IL_047b;
			}
			goto IL_0477;
			IL_03ed:
			text4 = "door";
			goto IL_047b;
			IL_01db:
			c = text3[0];
			if (c != 'c')
			{
				if (c != 'k' || !(text3 == "kitsch"))
				{
					goto IL_0477;
				}
				text4 = "Kitsch";
			}
			else
			{
				if (!(text3 == "common"))
				{
					goto IL_0477;
				}
				text4 = "Common";
			}
			goto IL_047b;
			IL_011b:
			c = text3[5];
			if (c != 'a')
			{
				if (c != 'n')
				{
					if (c == 't' && text3 == "maelstrom")
					{
						text4 = "Maelstrom";
						goto IL_047b;
					}
				}
				else if (text3 == "enternace")
				{
					goto IL_03ed;
				}
			}
			else if (text3 == "enterance")
			{
				goto IL_03ed;
			}
			goto IL_0477;
			IL_03f9:
			text4 = "doors";
			goto IL_047b;
		}
		new List<string>();
		List<string> list2 = new List<string>();
		for (int j = 0; j < list.Count; j++)
		{
			if (int.TryParse(list[j], out i) && j + 1 < list.Count && list[j + 1].StartsWith("door", StringComparison.Ordinal))
			{
				list2.Add(list[j] + " " + list[j + 1]);
				j++;
			}
			else
			{
				list2.Add(list[j]);
			}
		}
		string text6 = string.Join(" ", list2).Trim();
		if (text6.Length != 0)
		{
			return char.ToUpperInvariant(text6[0]) + text6.Substring(1);
		}
		return appearance;
	}

	public static string Style(ElevatorType type, string appearance)
	{
		string text = appearance.ToLowerInvariant();
		if (text.Contains("kitsch"))
		{
			return "kitsch";
		}
		if (text.Contains("arasaka"))
		{
			return "arasaka";
		}
		if (text.Contains("entropy"))
		{
			return "entropy";
		}
		bool flag = text.Contains("neomilitary") || text.Contains("hotel");
		if (!flag)
		{
			string family = type.Family;
			bool flag2 = ((family == "Neomilitary" || family == "Megabuilding") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return "neomilitary";
		}
		return "common";
	}

	public static string PanelAppearance(string style)
	{
		switch (style)
		{
		case "kitsch":
			return "elevator_terminal_appearances_kitsch_c";
		case "neomilitary":
		case "arasaka":
			return "elevator_terminal_appearances_neomilitary_c";
		default:
			return "elevator_terminal_appearances_entropy_c";
		}
	}

	public static string DoorAppearance(string style)
	{
		switch (style)
		{
		case "kitsch":
			return "lift_door_single_d_kitsch_a";
		case "arasaka":
			return "lift_door_single_b_arasaka";
		case "neomilitary":
		case "entropy":
			return "lift_door_single_c_neomilitary";
		default:
			return "lift_door_single_a";
		}
	}
}
