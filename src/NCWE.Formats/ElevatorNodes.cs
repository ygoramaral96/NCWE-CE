// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using NCWE.Core;
using WolvenKit.Common.FNV1A;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class ElevatorNodes
{
	public const string WorldDevices = "base\\worlds\\03_night_city\\_compiled\\default\\03_night_city.devices";

	public const string WorldStates = "base\\worlds\\03_night_city\\_compiled\\default\\03_night_city.psrep";

	public static readonly ImmutableArray<string> Languages = ImmutableCollectionsMarshal.AsImmutableArray(new string[19]
	{
		"en-us", "fr-fr", "de-de", "es-es", "es-mx", "it-it", "pl-pl", "pt-br", "ru-ru", "zh-cn",
		"zh-tw", "jp-jp", "kr-kr", "ar-ar", "cz-cz", "hu-hu", "th-th", "tr-tr", "ua-ua"
	});

	public static string DevicesPath(Guid project)
	{
		return WorldResourceWriter.Namespace(project) + "\\elevators.devices";
	}

	public static string StatesPath(Guid project)
	{
		return WorldResourceWriter.Namespace(project) + "\\elevators.psrep";
	}

	public static string TextsPath(Guid project)
	{
		return WorldResourceWriter.Namespace(project) + "\\elevators.json";
	}

	public static string FloorTextKey(Guid project, ElevatorDefinition e, int floor)
	{
		return $"ncwe-{project:N}-{(e.Id.StartsWith("l:", StringComparison.Ordinal) ? e.Id.Substring(2) : e.Id)}-floor-{floor}";
	}

	public static ulong FloorTextId(string key)
	{
		return 1500000000 + FNV1A64HashAlgorithm.HashString(key) % 600000000;
	}

	public static ulong PersistentId(ulong entity, string component)
	{
		ulong num = FNV1A64HashAlgorithm.HashString(component);
		ulong num2 = 14313749767032793493uL * num;
		return 14313749767032793493uL * (entity ^ (ulong)(-4132994306676758123L * (long)(num2 ^ (num2 >> 47))));
	}

	public static ulong ReferenceHash(string path)
	{
		return (NodeRef)path;
	}

	public static string Reference(Guid project, ElevatorDefinition e, string part)
	{
		return WorldResourceWriter.NodeReferencePath(project, e.Id.StartsWith("l:", StringComparison.Ordinal) ? e.Id.Substring(2) : e.Id, e.Name) + "_" + part;
	}

	public static ElevatorExport Build(Guid project, ElevatorDefinition elevator, Func<string, entEntityTemplate?> templates)
	{
		ElevatorDefinition e = elevator.Validated();
		ElevatorType typeInfo = e.TypeInfo;
		string style = ElevatorTypes.Style(typeInfo, e.CabinAppearance);
		entEntityTemplate entEntityTemplate2 = templates(typeInfo.Template) ?? throw new FileNotFoundException("Elevator \"" + e.Name + "\": its cabin template is missing: " + typeInfo.Template);
		entEntityTemplate entEntityTemplate3 = templates("base\\gameplay\\devices\\elevators\\terminals\\elevator_floor_terminal_1.ent") ?? throw new FileNotFoundException("Elevator \"" + e.Name + "\": the call panel template is missing.");
		LiftController liftController = entEntityTemplate2.Components.OfType<LiftController>().FirstOrDefault() ?? throw new InvalidDataException(typeInfo.Template + " has no LiftController.");
		ElevatorFloorTerminalController elevatorFloorTerminalController = entEntityTemplate3.Components.OfType<ElevatorFloorTerminalController>().FirstOrDefault() ?? throw new InvalidDataException("The call panel has no ElevatorFloorTerminalController.");
		Bounds3 bounds = ElevatorLayout.Bounds(e);
		int length = e.Floors.Length;
		string text = Reference(project, e, "lift");
		string[] array = (from i in Enumerable.Range(0, length)
			select Reference(project, e, $"marker_{i}")).ToArray();
		string[] array2 = (from i in Enumerable.Range(0, length)
			select Reference(project, e, $"floor_{i}")).ToArray();
		string[] array3 = (from i in Enumerable.Range(0, length)
			select ElevatorLayout.LandingDoor(e, i).HasValue ? Reference(project, e, $"door_{i}") : null).ToArray();
		string text2 = e.Id.Substring(2);
		ImmutableArray<PreparedNode>.Builder builder = ImmutableArray.CreateBuilder<PreparedNode>();
		ImmutableArray<DeviceEntry>.Builder builder2 = ImmutableArray.CreateBuilder<DeviceEntry>();
		ImmutableArray<PersistentEntry>.Builder builder3 = ImmutableArray.CreateBuilder<PersistentEntry>();
		ImmutableArray<(string, string)>.Builder builder4 = ImmutableArray.CreateBuilder<(string, string)>();
		LiftController liftController2 = (LiftController)liftController.DeepCopy();
		if (liftController2.PersistentState?.Chunk is LiftControllerPS liftControllerPS)
		{
			LiftControllerPS liftControllerPS2 = liftControllerPS;
			if (liftControllerPS2.LiftSetup == null)
			{
				LiftSetup liftSetup = (liftControllerPS2.LiftSetup = new LiftSetup());
			}
			liftControllerPS.LiftSetup.StartingFloorTerminal = e.StartFloor;
			liftControllerPS.LiftSetup.LiftSpeed = e.Speed;
		}
		worldDeviceNode worldDeviceNode2 = new worldDeviceNode
		{
			EntityTemplate = new CResourceAsyncReference<entEntityTemplate>(typeInfo.Template),
			AppearanceName = ((e.CabinAppearance.Length > 0) ? e.CabinAppearance : "default"),
			DebugName = e.Name,
			InstanceData = Instance(liftController2)
		};
		worldDeviceNode2.DeviceConnections.Add(Connections("ElevatorFloorTerminalControllerPS", array2));
		PlacementTransform transform = ElevatorLayout.Cabin(e, e.StartFloor);
		builder.Add(new PreparedNode(e.Id + ":lift", worldDeviceNode2, transform, text, bounds));
		ulong num = ReferenceHash(text);
		builder2.Add(new DeviceEntry(num, "LiftControllerPS", transform.Position, ImmutableArray<ulong>.Empty, ImmutableCollectionsMarshal.AsImmutableArray(array2.Select(ReferenceHash).ToArray())));
		if (liftController2.PersistentState?.Chunk is LiftControllerPS liftControllerPS3)
		{
			builder3.Add(new PersistentEntry(PersistentId(num, liftController.Name.GetResolvedText() ?? "controller"), (IRedType)liftControllerPS3.DeepCopy()));
		}
		for (int num2 = 0; num2 < length; num2++)
		{
			ElevatorFloor elevatorFloor = e.Floors[num2];
			worldStaticMarkerNode node = new worldStaticMarkerNode
			{
				DebugName = e.Name + " · " + elevatorFloor.Name
			};
			builder.Add(new PreparedNode($"{e.Id}:marker:{num2}", node, ElevatorLayout.Marker(e, num2), array[num2], bounds));
			ElevatorFloorTerminalController elevatorFloorTerminalController2 = (ElevatorFloorTerminalController)elevatorFloorTerminalController.DeepCopy();
			ElevatorFloorTerminalControllerPS elevatorFloorTerminalControllerPS = (elevatorFloorTerminalController2.PersistentState?.Chunk as ElevatorFloorTerminalControllerPS) ?? throw new InvalidDataException("The call panel has no persistent state.");
			string text3 = FloorTextKey(project, e, num2);
			builder4.Add((text3, elevatorFloor.Name));
			elevatorFloorTerminalControllerPS.ElevatorFloorSetup = FloorSetup(array[num2], elevatorFloor.Name, text3, typeInfo.CabinDoors);
			worldDeviceNode worldDeviceNode3 = new worldDeviceNode
			{
				EntityTemplate = new CResourceAsyncReference<entEntityTemplate>("base\\gameplay\\devices\\elevators\\terminals\\elevator_floor_terminal_1.ent"),
				AppearanceName = ElevatorTypes.PanelAppearance(style),
				DebugName = e.Name + " · " + elevatorFloor.Name + " · panel",
				InstanceData = Instance(elevatorFloorTerminalController2)
			};
			string text4 = array3[num2];
			if (text4 != null)
			{
				worldDeviceNode3.DeviceConnections.Add(Connections("DoorControllerPS", new _003C_003Ez__ReadOnlySingleElementList<string>(text4)));
			}
			PlacementTransform transform2 = ElevatorLayout.Panel(e, num2);
			builder.Add(new PreparedNode($"{e.Id}:panel:{num2}", worldDeviceNode3, transform2, array2[num2], bounds));
			ulong num3 = ReferenceHash(array2[num2]);
			System.Numerics.Vector3 position = transform2.Position;
			ImmutableArray<ulong> parents = ImmutableCollectionsMarshal.AsImmutableArray(new ulong[1] { num });
			string text5 = array3[num2];
			builder2.Add(new DeviceEntry(num3, "ElevatorFloorTerminalControllerPS", position, parents, (text5 != null) ? ImmutableCollectionsMarshal.AsImmutableArray(new ulong[1] { ReferenceHash(text5) }) : ImmutableArray<ulong>.Empty));
			builder3.Add(new PersistentEntry(PersistentId(num3, elevatorFloorTerminalController.Name.GetResolvedText() ?? "controller"), (IRedType)elevatorFloorTerminalControllerPS.DeepCopy()));
			string text6 = array3[num2];
			if (text6 != null)
			{
				PlacementTransform? placementTransform = ElevatorLayout.LandingDoor(e, num2);
				if (placementTransform.HasValue)
				{
					PlacementTransform valueOrDefault = placementTransform.GetValueOrDefault();
					worldEntityNode node2 = new worldEntityNode
					{
						EntityTemplate = new CResourceAsyncReference<entEntityTemplate>(typeInfo.LandingDoor),
						AppearanceName = ElevatorTypes.LandingDoorLook(typeInfo, style),
						DebugName = e.Name + " · " + elevatorFloor.Name + " · door"
					};
					builder.Add(new PreparedNode($"{e.Id}:door:{num2}", node2, valueOrDefault, text6, bounds));
					builder2.Add(new DeviceEntry(ReferenceHash(text6), "DoorControllerPS", valueOrDefault.Position, ImmutableCollectionsMarshal.AsImmutableArray(new ulong[1] { num3 }), ImmutableArray<ulong>.Empty));
				}
			}
		}
		AuthoredCollision shaft = (e.Shaft ? new AuthoredCollision("c:elevator-" + text2 + "-shaft", e.Name + " shaft", new PlacementTransform(e.Position, ElevatorLayout.Rotation(e), System.Numerics.Vector3.One), ElevatorLayout.ShaftShapes(e)).Validated() : null);
		return new ElevatorExport(builder.ToImmutable(), builder2.ToImmutable(), builder3.ToImmutable(), shaft, builder4.ToImmutable());
	}

	private static ElevatorFloorSetup FloorSetup(string marker, string name, string textKey, (bool First, bool Second, bool Third) cabinDoors)
	{
		return new ElevatorFloorSetup
		{
			FloorMarker = marker,
			FloorName = name,
			FloorDisplayName = "LocKey#" + FloorTextId(textKey),
			DoorShouldOpenFrontLeftRight = 
			{
				(CBool)cabinDoors.First,
				(CBool)cabinDoors.Second,
				(CBool)cabinDoors.Third
			}
		};
	}

	private static worldDeviceConnections Connections(string className, IEnumerable<string> references)
	{
		worldDeviceConnections worldDeviceConnections2 = new worldDeviceConnections
		{
			DeviceClassName = className
		};
		foreach (string reference in references)
		{
			worldDeviceConnections2.NodeRefs.Add(reference);
		}
		return worldDeviceConnections2;
	}

	private static CHandle<entEntityInstanceData> Instance(entIComponent controller)
	{
		RedPackage redPackage = new RedPackage();
		redPackage.Chunks.Add(controller);
		return new CHandle<entEntityInstanceData>(new entEntityInstanceData
		{
			Buffer = new DataBuffer
			{
				Data = redPackage
			}
		});
	}

	public static CR2WFile DeviceResource(IEnumerable<DeviceEntry> devices)
	{
		gameDeviceResourceData gameDeviceResourceData2 = new gameDeviceResourceData
		{
			Version = 2u
		};
		foreach (DeviceEntry device in devices)
		{
			gameDeviceResourceData_Cls1 gameDeviceResourceData_Cls2 = new gameDeviceResourceData_Cls1
			{
				Hash = device.Hash,
				ClassName = device.ClassName,
				NodePosition = new WolvenKit.RED4.Types.Vector3
				{
					X = device.Position.X,
					Y = device.Position.Y,
					Z = device.Position.Z
				}
			};
			foreach (ulong parent in device.Parents)
			{
				gameDeviceResourceData_Cls2.Parents.Add(parent);
			}
			foreach (ulong child in device.Children)
			{
				gameDeviceResourceData_Cls2.Children.Add(child);
			}
			gameDeviceResourceData2.Unk1.Add(gameDeviceResourceData_Cls2);
		}
		return new CR2WFile
		{
			RootChunk = new gameDeviceResource
			{
				Data = new CHandle<gameDeviceResourceData>(gameDeviceResourceData2)
			}
		};
	}

	public static CR2WFile TextResource(IEnumerable<(string Key, string Text)> texts)
	{
		localizationPersistenceOnScreenEntries localizationPersistenceOnScreenEntries2 = new localizationPersistenceOnScreenEntries();
		foreach (var (text, text2) in texts)
		{
			localizationPersistenceOnScreenEntries2.Entries.Add(new localizationPersistenceOnScreenEntry
			{
				PrimaryKey = FloorTextId(text),
				SecondaryKey = text,
				FemaleVariant = text2,
				MaleVariant = text2
			});
		}
		return new CR2WFile
		{
			RootChunk = new JsonResource
			{
				Root = new CHandle<ISerializable>(localizationPersistenceOnScreenEntries2)
			}
		};
	}

	public static CR2WFile StateResource(IEnumerable<PersistentEntry> states)
	{
		RedPackage redPackage = new RedPackage();
		foreach (PersistentEntry state in states)
		{
			RedBaseClass redBaseClass = (RedBaseClass)state.State;
			redPackage.Chunks.Add(redBaseClass);
			redPackage.ChunkDictionary[redBaseClass] = state.Id;
		}
		return new CR2WFile
		{
			RootChunk = new gamePersistentStateDataResource
			{
				Buffer = new DataBuffer
				{
					Data = redPackage
				}
			}
		};
	}
}
