using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using NCWE.Core;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class ZoneNodes
{
	public static bool IsSecurityArea(string template)
	{
		return template.Contains("\\security_area\\", StringComparison.OrdinalIgnoreCase);
	}

	public static ZoneSettings? Read(worldNode node)
	{
		if (!(node is worldPreventionFreeAreaNode worldPreventionFreeAreaNode2))
		{
			ZoneSettings zoneSettings3;
			ZoneSettings zoneSettings2;
			if (!(node is worldTriggerAreaNode worldTriggerAreaNode2))
			{
				if (node is worldEntityNode { EntityTemplate: { DepotPath: var depotPath } } worldEntityNode2 && IsSecurityArea(depotPath.GetResolvedText() ?? ""))
				{
					ZoneSettings zoneSettings = new ZoneSettings
					{
						Kind = ZoneKind.Security,
						Security = SecurityAreaKind.Dangerous,
						AccessLevel = 2,
						Outline = ImmutableCollectionsMarshal.AsImmutableArray(new System.Numerics.Vector3[4]
						{
							new System.Numerics.Vector3(-4f, -4f, 0f),
							new System.Numerics.Vector3(4f, -4f, 0f),
							new System.Numerics.Vector3(4f, 4f, 0f),
							new System.Numerics.Vector3(-4f, 4f, 0f)
						}),
						Height = 3f
					};
					if (!(worldEntityNode2.InstanceData?.Chunk?.Buffer.Data is RedPackage redPackage))
					{
						return zoneSettings;
					}
					{
						foreach (RedBaseClass chunk3 in redPackage.Chunks)
						{
							if (!(chunk3 is gameStaticAreaShapeComponent gameStaticAreaShapeComponent2))
							{
								if (chunk3 is SecurityAreaController { PersistentState: { Chunk: SecurityAreaControllerPS chunk } })
								{
									zoneSettings2 = zoneSettings with { };
									zoneSettings3 = zoneSettings2;
									zoneSettings3.Security = ((Enums.ESecurityAreaType)chunk.SecurityAreaType) switch
									{
										Enums.ESecurityAreaType.SAFE => SecurityAreaKind.Safe, 
										Enums.ESecurityAreaType.RESTRICTED => SecurityAreaKind.Restricted, 
										Enums.ESecurityAreaType.DANGEROUS => SecurityAreaKind.Dangerous, 
										_ => SecurityAreaKind.Disabled, 
									};
									zoneSettings2.AccessLevel = Math.Clamp(ZoneSettings.AccessLevels.IndexOf(((Enums.ESecurityAccessLevel)chunk.SecurityAccessLevel/*cast due to constrained. prefix*/).ToString()), 0, ZoneSettings.AccessLevels.Length - 1);
									zoneSettings = zoneSettings2;
								}
							}
							else
							{
								ZoneSettings zone = zoneSettings;
								AreaShapeOutline? outline = gameStaticAreaShapeComponent2.Outline?.Chunk;
								zoneSettings = Shaped(zone, outline, placeholder: false) with
								{
									Enabled = gameStaticAreaShapeComponent2.IsEnabled
								};
							}
						}
						return zoneSettings;
					}
				}
				return null;
			}
			worldInteriorAreaNotifier worldInteriorAreaNotifier2 = null;
			worldVehicleForbiddenAreaNotifier worldVehicleForbiddenAreaNotifier2 = null;
			worldQuestPreventionNotifier worldQuestPreventionNotifier2 = null;
			foreach (CHandle<worldITriggerAreaNotifer> notifier in worldTriggerAreaNode2.Notifiers)
			{
				worldITriggerAreaNotifer chunk2 = notifier.Chunk;
				if (!(chunk2 is worldInteriorAreaNotifier worldInteriorAreaNotifier3))
				{
					if (!(chunk2 is worldVehicleForbiddenAreaNotifier worldVehicleForbiddenAreaNotifier3))
					{
						if (chunk2 is worldQuestPreventionNotifier worldQuestPreventionNotifier3 && worldQuestPreventionNotifier2 == null)
						{
							worldQuestPreventionNotifier2 = worldQuestPreventionNotifier3;
						}
					}
					else if (worldVehicleForbiddenAreaNotifier2 == null)
					{
						worldVehicleForbiddenAreaNotifier2 = worldVehicleForbiddenAreaNotifier3;
					}
				}
				else if (worldInteriorAreaNotifier2 == null)
				{
					worldInteriorAreaNotifier2 = worldInteriorAreaNotifier3;
				}
			}
			if (worldInteriorAreaNotifier2 == null && worldVehicleForbiddenAreaNotifier2 == null && worldQuestPreventionNotifier2 == null)
			{
				return null;
			}
			zoneSettings3 = new ZoneSettings
			{
				Kind = ZoneKind.Rules,
				Restrictions = ((worldInteriorAreaNotifier2 == null) ? ImmutableArray<string>.Empty : ImmutableCollectionsMarshal.AsImmutableArray((from n in worldInteriorAreaNotifier2.GameRestrictionIDs.Select(RecordName)
					where n.Length > 0
					select n).Distinct(StringComparer.Ordinal).Take(32).ToArray())),
				ForceWalk = (worldInteriorAreaNotifier2 != null && (bool)worldInteriorAreaNotifier2.SetTier2),
				Interior = (worldInteriorAreaNotifier2 != null && (bool)worldInteriorAreaNotifier2.TreatAsInterior),
				Vehicles = ((worldVehicleForbiddenAreaNotifier2 == null) ? null : new ZoneVehicles
				{
					SpeedLimit = (float.IsFinite(worldVehicleForbiddenAreaNotifier2.AreaSpeedLimit) ? Math.Clamp(worldVehicleForbiddenAreaNotifier2.AreaSpeedLimit, 0f, 500f) : 0f),
					Dismount = worldVehicleForbiddenAreaNotifier2.Dismount,
					Summoning = worldVehicleForbiddenAreaNotifier2.EnableSummoning,
					NoTraffic = worldVehicleForbiddenAreaNotifier2.EnableNullArea
				}),
				Police = ((worldQuestPreventionNotifier2 != null) ? (((Enums.worldQuestPreventionNotifierType)worldQuestPreventionNotifier2.Type != Enums.worldQuestPreventionNotifierType.Clear) ? ZonePolice.Deescalate : ZonePolice.Clear) : ZonePolice.None)
			};
			zoneSettings2 = zoneSettings3;
			ZonePoliceWhen policeWhen = ((worldQuestPreventionNotifier2 != null) ? (((Enums.worldQuestPreventionNotifierActivation)worldQuestPreventionNotifier2.Activation) switch
			{
				Enums.worldQuestPreventionNotifierActivation.OnFootOnly => ZonePoliceWhen.OnFoot, 
				Enums.worldQuestPreventionNotifierActivation.InVehicleOnly => ZonePoliceWhen.InVehicle, 
				_ => ZonePoliceWhen.Always, 
			}) : ZonePoliceWhen.Always);
			zoneSettings2.PoliceWhen = policeWhen;
			zoneSettings3.Enabled = (bool)(worldInteriorAreaNotifier2?.IsEnabled ?? ((CBool)true)) && (bool)(worldVehicleForbiddenAreaNotifier2?.IsEnabled ?? ((CBool)true)) && (bool)(worldQuestPreventionNotifier2?.IsEnabled ?? ((CBool)true));
			return Shaped(zoneSettings3, worldTriggerAreaNode2.Outline?.Chunk);
		}
		return Shaped(new ZoneSettings
		{
			Kind = ZoneKind.PoliceFree
		}, worldPreventionFreeAreaNode2.Outline?.Chunk);
	}

	private static string RecordName(TweakDBID id)
	{
		ulong num = id;
		if (num == 0L)
		{
			return "";
		}
		string resolvedText = id.GetResolvedText();
		if (resolvedText == null || resolvedText.Length <= 0 || !ZoneSettings.IsRecord(resolvedText))
		{
			return $"TweakDBID.x{num:X}";
		}
		return resolvedText;
	}

	private static TweakDBID Record(string name)
	{
		if (!name.StartsWith("TweakDBID.x", StringComparison.Ordinal) || !ulong.TryParse(name.AsSpan(11), NumberStyles.HexNumber, null, out var result))
		{
			return name;
		}
		return result;
	}

	private static ZoneSettings Shaped(ZoneSettings zone, AreaShapeOutline? outline, bool placeholder = true)
	{
		(ImmutableArray<System.Numerics.Vector3>, float)? tuple = ReadOutline(outline, placeholder);
		if (tuple.HasValue)
		{
			(ImmutableArray<System.Numerics.Vector3>, float) valueOrDefault = tuple.GetValueOrDefault();
			ZoneSettings zoneSettings = zone with { };
			(zoneSettings.Outline, zoneSettings.Height) = valueOrDefault;
			return zoneSettings;
		}
		return zone;
	}

	public static (ImmutableArray<System.Numerics.Vector3> Points, float Height)? ReadOutline(AreaShapeOutline? outline, bool cookedFirst = true)
	{
		if (outline == null)
		{
			return null;
		}
		(ImmutableArray<System.Numerics.Vector3>, float)? tuple = null;
		byte[] array = outline.Buffer;
		if (array != null && array.Length >= 56)
		{
			int num = BinaryPrimitives.ReadInt32LittleEndian(array);
			if (num >= 3 && num <= 4096 && array.Length >= 4 + num * 16 + 4)
			{
				ImmutableArray<System.Numerics.Vector3>.Builder builder = ImmutableArray.CreateBuilder<System.Numerics.Vector3>(num);
				for (int i = 0; i < num; i++)
				{
					int num2 = 4 + i * 16;
					builder.Add(new System.Numerics.Vector3(BinaryPrimitives.ReadSingleLittleEndian(array.AsSpan(num2)), BinaryPrimitives.ReadSingleLittleEndian(array.AsSpan(num2 + 4)), BinaryPrimitives.ReadSingleLittleEndian(array.AsSpan(num2 + 8))));
				}
				float num3 = BinaryPrimitives.ReadSingleLittleEndian(array.AsSpan(4 + num * 16));
				if (Usable(builder, num3))
				{
					tuple = (Simplified(builder), num3);
				}
			}
		}
		(ImmutableArray<System.Numerics.Vector3>, float)? tuple2 = null;
		if (outline.Points.Count >= 3)
		{
			ImmutableArray<System.Numerics.Vector3>.Builder builder2 = ImmutableArray.CreateBuilder<System.Numerics.Vector3>(outline.Points.Count);
			foreach (WolvenKit.RED4.Types.Vector3 point in outline.Points)
			{
				builder2.Add(new System.Numerics.Vector3(point.X, point.Y, point.Z));
			}
			if (Usable(builder2, outline.Height))
			{
				tuple2 = (Simplified(builder2), outline.Height);
			}
		}
		if (!cookedFirst)
		{
			return tuple2 ?? tuple;
		}
		return tuple ?? tuple2;
	}

	private static bool Usable(ImmutableArray<System.Numerics.Vector3>.Builder points, float height)
	{
		if (!float.IsFinite(height) || height <= 0f)
		{
			return false;
		}
		foreach (System.Numerics.Vector3 point in points)
		{
			if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
			{
				return false;
			}
		}
		return true;
	}

	private static ImmutableArray<System.Numerics.Vector3> Simplified(ImmutableArray<System.Numerics.Vector3>.Builder points)
	{
		if (points.Count <= 64)
		{
			return points.ToImmutable();
		}
		ImmutableArray<System.Numerics.Vector3>.Builder builder = ImmutableArray.CreateBuilder<System.Numerics.Vector3>(64);
		for (int i = 0; i < 64; i++)
		{
			builder.Add(points[(int)((long)i * (long)points.Count / 64)]);
		}
		return builder.ToImmutable();
	}

	public static string Reference(Guid project, AuthoredElement element, string part)
	{
		return WorldResourceWriter.NodeReferencePath(project, element.Id, element.Name) + "_" + part;
	}

	private static (IReadOnlyList<System.Numerics.Vector3> Points, float Height, PlacementTransform Node) Shape(AuthoredElement element, ZoneSettings zone)
	{
		PlacementTransform placementTransform = element.Transform.Validated();
		if (zone.IsBox)
		{
			return (Points: new _003C_003Ez__ReadOnlyArray<System.Numerics.Vector3>(new System.Numerics.Vector3[4]
			{
				new System.Numerics.Vector3(-1f, -1f, 0f),
				new System.Numerics.Vector3(1f, -1f, 0f),
				new System.Numerics.Vector3(1f, 1f, 0f),
				new System.Numerics.Vector3(-1f, 1f, 0f)
			}), Height: 2f, Node: placementTransform with
			{
				Scale = System.Numerics.Vector3.Abs(placementTransform.Scale) / 2f
			});
		}
		float low = zone.BaseZ;
		List<System.Numerics.Vector3> list = new List<System.Numerics.Vector3>();
		list.AddRange(zone.Outline.Select((System.Numerics.Vector3 p) => new System.Numerics.Vector3(p.X, p.Y, low)));
		return (Points: new _003C_003Ez__ReadOnlyList<System.Numerics.Vector3>(list), Height: zone.Height, Node: placementTransform);
	}

	private static Bounds3 Bounds(AuthoredElement element, ZoneSettings zone)
	{
		return Bounds3.From(zone.Corners(element.Transform.Validated()));
	}

	public static ZoneExport Build(Guid project, AuthoredElement element, worldNode? template, ulong replaced, Func<string, entEntityTemplate?> templates, Func<ulong, DeviceEntry?> device, string? reference = null)
	{
		if (reference != null && (replaced == 0L || ElevatorNodes.ReferenceHash(reference) != replaced))
		{
			reference = null;
		}
		ZoneSettings zoneSettings = element.Properties.Zone ?? throw new InvalidDataException(element.Name + " is not a zone.");
		Bounds3 bounds = Bounds(element, zoneSettings);
		switch (zoneSettings.Kind)
		{
		case ZoneKind.PoliceFree:
		{
			if (template != null && !(template is worldPreventionFreeAreaNode))
			{
				throw new InvalidDataException("Zone \"" + element.Name + "\": its game node is not a police-free area.");
			}
			(IReadOnlyList<System.Numerics.Vector3> Points, float Height, PlacementTransform Node) tuple2 = Shape(element, zoneSettings);
			IReadOnlyList<System.Numerics.Vector3> item = tuple2.Points;
			float item2 = tuple2.Height;
			PlacementTransform item3 = tuple2.Node;
			worldPreventionFreeAreaNode worldPreventionFreeAreaNode2 = (template as worldPreventionFreeAreaNode) ?? new worldPreventionFreeAreaNode
			{
				IsVisibleInGame = true
			};
			worldPreventionFreeAreaNode2.DebugName = element.Name;
			worldPreventionFreeAreaNode2.Outline = new CHandle<AreaShapeOutline>(InteriorNodes.Outline(item, item2));
			return new ZoneExport(ImmutableCollectionsMarshal.AsImmutableArray(new PreparedNode[1]
			{
				new PreparedNode(element.Id, worldPreventionFreeAreaNode2, item3, reference, bounds)
			}), ImmutableArray<DeviceEntry>.Empty, ImmutableArray<PersistentEntry>.Empty);
		}
		case ZoneKind.Rules:
			if (template != null && !(template is worldTriggerAreaNode))
			{
				throw new InvalidDataException("Zone \"" + element.Name + "\": its game node holds no rules.");
			}
			var (points, height, transform) = Shape(element, zoneSettings);
			return new ZoneExport(ImmutableCollectionsMarshal.AsImmutableArray(new PreparedNode[1]
			{
				new PreparedNode(element.Id, Rules(element.Name, zoneSettings, template as worldTriggerAreaNode, points, height), transform, reference, bounds)
			}), ImmutableArray<DeviceEntry>.Empty, ImmutableArray<PersistentEntry>.Empty);
		default:
			return Security(project, element, zoneSettings, template as worldEntityNode, replaced, templates, device, bounds);
		}
	}

	public static worldTriggerAreaNode Rules(string name, ZoneSettings zone, worldTriggerAreaNode? template, IReadOnlyList<System.Numerics.Vector3> points, float height)
	{
		worldTriggerAreaNode node = template ?? new worldInteriorAreaNode
		{
			IsVisibleInGame = true
		};
		node.DebugName = name;
		node.Outline = new CHandle<AreaShapeOutline>(InteriorNodes.Outline(points, height));
		if (zone.Restrictions.Length > 0 || zone.ForceWalk || zone.Interior)
		{
			worldInteriorAreaNotifier worldInteriorAreaNotifier2 = Ensure<worldInteriorAreaNotifier>(() => new worldInteriorAreaNotifier
			{
				IncludeChannels = Enums.TriggerChannel.TC_Player
			});
			worldInteriorAreaNotifier2.GameRestrictionIDs.Clear();
			foreach (string restriction in zone.Restrictions)
			{
				worldInteriorAreaNotifier2.GameRestrictionIDs.Add(Record(restriction));
			}
			worldInteriorAreaNotifier2.SetTier2 = zone.ForceWalk;
			worldInteriorAreaNotifier2.TreatAsInterior = zone.Interior;
			worldInteriorAreaNotifier2.IsEnabled = zone.Enabled;
		}
		else
		{
			Remove<worldInteriorAreaNotifier>();
		}
		ZoneVehicles vehicles = zone.Vehicles;
		if ((object)vehicles != null)
		{
			worldVehicleForbiddenAreaNotifier worldVehicleForbiddenAreaNotifier2 = Ensure<worldVehicleForbiddenAreaNotifier>(() => new worldVehicleForbiddenAreaNotifier
			{
				IncludeChannels = (Enums.TriggerChannel.TC_Player | Enums.TriggerChannel.TC_Vehicle),
				InnerAreaBoundToOuterArea = true
			});
			worldVehicleForbiddenAreaNotifier2.AreaSpeedLimit = vehicles.SpeedLimit;
			worldVehicleForbiddenAreaNotifier2.Dismount = vehicles.Dismount;
			worldVehicleForbiddenAreaNotifier2.EnableSummoning = vehicles.Summoning;
			worldVehicleForbiddenAreaNotifier2.EnableNullArea = vehicles.NoTraffic;
			worldVehicleForbiddenAreaNotifier2.IsEnabled = zone.Enabled;
			if ((bool)worldVehicleForbiddenAreaNotifier2.InnerAreaBoundToOuterArea || worldVehicleForbiddenAreaNotifier2.InnerAreaOutline?.Chunk == null)
			{
				worldVehicleForbiddenAreaNotifier2.InnerAreaOutline = new CHandle<AreaShapeOutline>(InteriorNodes.Outline(points, height));
			}
		}
		else
		{
			Remove<worldVehicleForbiddenAreaNotifier>();
		}
		if (zone.Police != ZonePolice.None)
		{
			worldQuestPreventionNotifier worldQuestPreventionNotifier2 = Ensure<worldQuestPreventionNotifier>(() => new worldQuestPreventionNotifier
			{
				IncludeChannels = Enums.TriggerChannel.TC_Player
			});
			worldQuestPreventionNotifier2.Type = ((zone.Police == ZonePolice.Clear) ? Enums.worldQuestPreventionNotifierType.Clear : Enums.worldQuestPreventionNotifierType.Deescalation);
			worldQuestPreventionNotifier worldQuestPreventionNotifier3 = worldQuestPreventionNotifier2;
			worldQuestPreventionNotifier3.Activation = zone.PoliceWhen switch
			{
				ZonePoliceWhen.OnFoot => Enums.worldQuestPreventionNotifierActivation.OnFootOnly, 
				ZonePoliceWhen.InVehicle => Enums.worldQuestPreventionNotifierActivation.InVehicleOnly, 
				_ => Enums.worldQuestPreventionNotifierActivation.Always, 
			};
			worldQuestPreventionNotifier2.IsEnabled = zone.Enabled;
		}
		else
		{
			Remove<worldQuestPreventionNotifier>();
		}
		return node;
		T Ensure<T>(Func<T> create) where T : notnull, worldITriggerAreaNotifer
		{
			T val = Find<T>();
			if (val != null)
			{
				return val;
			}
			T val2 = create();
			node.Notifiers.Add(new CHandle<worldITriggerAreaNotifer>(val2));
			return val2;
		}
		T? Find<T>() where T : worldITriggerAreaNotifer
		{
			return node.Notifiers.Select((CHandle<worldITriggerAreaNotifer> h) => h.Chunk).OfType<T>().FirstOrDefault();
		}
		void Remove<T>() where T : worldITriggerAreaNotifer
		{
			for (int num = node.Notifiers.Count - 1; num >= 0; num--)
			{
				if (node.Notifiers[num].Chunk is T)
				{
					node.Notifiers.RemoveAt(num);
				}
			}
		}
	}

	private static ZoneExport Security(Guid project, AuthoredElement element, ZoneSettings zone, worldEntityNode? template, ulong replaced, Func<string, entEntityTemplate?> templates, Func<ulong, DeviceEntry?> device, Bounds3 bounds)
	{
		entEntityTemplate template2 = templates("base\\gameplay\\devices\\security_systems\\security_area\\security_area_1.ent") ?? throw new FileNotFoundException("Zone \"" + element.Name + "\": the game's security area is missing: base\\gameplay\\devices\\security_systems\\security_area\\security_area_1.ent");
		SecurityAreaController securityAreaController = Components(template2).OfType<SecurityAreaController>().FirstOrDefault() ?? throw new InvalidDataException("The security area has no controller.");
		gameStaticTriggerAreaComponent gameStaticTriggerAreaComponent2 = Components(template2).OfType<gameStaticTriggerAreaComponent>().FirstOrDefault() ?? throw new InvalidDataException("The security area has no area component.");
		PlacementTransform placementTransform = element.Transform.Validated();
		System.Numerics.Vector3 scale = System.Numerics.Vector3.Abs(placementTransform.Scale);
		float low = zone.BaseZ;
		System.Numerics.Vector3[] points = zone.Outline.Select((System.Numerics.Vector3 p) => new System.Numerics.Vector3(p.X * scale.X, p.Y * scale.Y, low * scale.Z)).ToArray();
		float height = zone.Height * scale.Z;
		PlacementTransform transform = placementTransform with
		{
			Scale = System.Numerics.Vector3.One
		};
		worldDeviceNode worldDeviceNode2 = (template as worldDeviceNode) ?? new worldDeviceNode
		{
			IoPriority = Enums.entEntitySpawnPriority.Immediate,
			IsVisibleInGame = true
		};
		worldDeviceNode2.EntityTemplate = new CResourceAsyncReference<entEntityTemplate>("base\\gameplay\\devices\\security_systems\\security_area\\security_area_1.ent");
		if (template == null)
		{
			worldDeviceNode2.AppearanceName = "default";
		}
		worldDeviceNode2.DebugName = element.Name;
		RedPackage obj = worldDeviceNode2.InstanceData?.Chunk?.Buffer.Data as RedPackage;
		gameStaticTriggerAreaComponent gameStaticTriggerAreaComponent3 = ((obj != null) ? obj.Chunks.OfType<gameStaticTriggerAreaComponent>().FirstOrDefault() : null) ?? ((gameStaticTriggerAreaComponent)gameStaticTriggerAreaComponent2.DeepCopy());
		SecurityAreaController securityAreaController2 = ((obj != null) ? obj.Chunks.OfType<SecurityAreaController>().FirstOrDefault() : null) ?? ((SecurityAreaController)securityAreaController.DeepCopy());
		SecurityAreaControllerPS securityAreaControllerPS = (securityAreaController2.PersistentState?.Chunk as SecurityAreaControllerPS) ?? throw new InvalidDataException("The security area has no persistent state.");
		gameStaticTriggerAreaComponent3.Outline = new CHandle<AreaShapeOutline>(InteriorNodes.Outline(points, height));
		gameStaticTriggerAreaComponent3.IsEnabled = zone.Enabled;
		SecurityAreaControllerPS securityAreaControllerPS2 = securityAreaControllerPS;
		securityAreaControllerPS2.SecurityAreaType = zone.Security switch
		{
			SecurityAreaKind.Safe => Enums.ESecurityAreaType.SAFE, 
			SecurityAreaKind.Restricted => Enums.ESecurityAreaType.RESTRICTED, 
			SecurityAreaKind.Dangerous => Enums.ESecurityAreaType.DANGEROUS, 
			_ => Enums.ESecurityAreaType.DISABLED, 
		};
		securityAreaControllerPS.SecurityAccessLevel = Enum.Parse<Enums.ESecurityAccessLevel>(ZoneSettings.AccessLevels[zone.AccessLevel]);
		RedPackage redPackage = new RedPackage();
		redPackage.Chunks.Add(gameStaticTriggerAreaComponent3);
		redPackage.Chunks.Add(securityAreaController2);
		worldDeviceNode2.InstanceData = new CHandle<entEntityInstanceData>(new entEntityInstanceData
		{
			Buffer = new DataBuffer
			{
				Data = redPackage
			}
		});
		string text = Reference(project, element, "area");
		ulong num = ElevatorNodes.ReferenceHash(text);
		string component = securityAreaController.Name.GetResolvedText() ?? "controller";
		ImmutableArray<PreparedNode>.Builder builder = ImmutableArray.CreateBuilder<PreparedNode>();
		ImmutableArray<DeviceEntry>.Builder builder2 = ImmutableArray.CreateBuilder<DeviceEntry>();
		ImmutableArray<PersistentEntry>.Builder builder3 = ImmutableArray.CreateBuilder<PersistentEntry>();
		builder.Add(new PreparedNode(element.Id, worldDeviceNode2, transform, text, bounds));
		builder3.Add(new PersistentEntry(ElevatorNodes.PersistentId(num, component), (IRedType)securityAreaControllerPS.DeepCopy()));
		if (replaced != 0L)
		{
			DeviceEntry deviceEntry = device(replaced);
			if ((object)deviceEntry != null)
			{
				builder2.Add(new DeviceEntry(num, "SecurityAreaControllerPS", transform.Position, deviceEntry.Parents, deviceEntry.Children));
				return new ZoneExport(builder.ToImmutable(), builder2.ToImmutable(), builder3.ToImmutable())
				{
					Replaces = (replaced, num)
				};
			}
		}
		worldDeviceNode2.DeviceConnections.Clear();
		SecuritySystemController securitySystemController = Components(templates("base\\gameplay\\devices\\security_systems\\security_system.ent") ?? throw new FileNotFoundException("Zone \"" + element.Name + "\": the game's security system is missing: base\\gameplay\\devices\\security_systems\\security_system.ent")).OfType<SecuritySystemController>().FirstOrDefault() ?? throw new InvalidDataException("The security system has no controller.");
		SecuritySystemController securitySystemController2 = (SecuritySystemController)securitySystemController.DeepCopy();
		SecuritySystemControllerPS securitySystemControllerPS = (securitySystemController2.PersistentState?.Chunk as SecuritySystemControllerPS) ?? throw new InvalidDataException("The security system has no persistent state.");
		RedPackage redPackage2 = new RedPackage();
		redPackage2.Chunks.Add(securitySystemController2);
		string text2 = Reference(project, element, "system");
		ulong num2 = ElevatorNodes.ReferenceHash(text2);
		worldDeviceNode worldDeviceNode3 = new worldDeviceNode
		{
			EntityTemplate = new CResourceAsyncReference<entEntityTemplate>("base\\gameplay\\devices\\security_systems\\security_system.ent"),
			AppearanceName = "default",
			DebugName = element.Name + " · system",
			IoPriority = Enums.entEntitySpawnPriority.Immediate,
			IsVisibleInGame = true,
			InstanceData = new CHandle<entEntityInstanceData>(new entEntityInstanceData
			{
				Buffer = new DataBuffer
				{
					Data = redPackage2
				}
			})
		};
		worldDeviceConnections worldDeviceConnections2 = new worldDeviceConnections
		{
			DeviceClassName = "SecurityAreaControllerPS"
		};
		worldDeviceConnections2.NodeRefs.Add(text);
		worldDeviceNode3.DeviceConnections.Add(worldDeviceConnections2);
		builder.Add(new PreparedNode(element.Id + ":system", worldDeviceNode3, transform, text2, bounds));
		builder2.Add(new DeviceEntry(num2, "SecuritySystemControllerPS", transform.Position, ImmutableArray<ulong>.Empty, ImmutableCollectionsMarshal.AsImmutableArray(new ulong[1] { num })));
		builder2.Add(new DeviceEntry(num, "SecurityAreaControllerPS", transform.Position, ImmutableCollectionsMarshal.AsImmutableArray(new ulong[1] { num2 }), ImmutableArray<ulong>.Empty));
		builder3.Add(new PersistentEntry(ElevatorNodes.PersistentId(num2, securitySystemController.Name.GetResolvedText() ?? "controller"), (IRedType)securitySystemControllerPS.DeepCopy()));
		return new ZoneExport(builder.ToImmutable(), builder2.ToImmutable(), builder3.ToImmutable());
	}

	private static IEnumerable<IRedType> Components(entEntityTemplate template)
	{
		CArray<entIComponent> components = template.Components;
		if (components != null && components.Count > 0)
		{
			return components;
		}
		if (!(template.CompiledData?.Data is RedPackage redPackage))
		{
			return new List<RedBaseClass>();
		}
		return redPackage.Chunks;
	}

	public static IEnumerable<DeviceEntry> Rewire(IReadOnlyDictionary<ulong, ulong> replacements, Func<ulong, DeviceEntry?> device)
	{
		HashSet<ulong> hashSet = new HashSet<ulong>();
		foreach (ulong key in replacements.Keys)
		{
			DeviceEntry deviceEntry = device(key);
			if ((object)deviceEntry != null)
			{
				foreach (ulong parent in deviceEntry.Parents)
				{
					hashSet.Add(parent);
				}
				foreach (ulong child in deviceEntry.Children)
				{
					hashSet.Add(child);
				}
			}
		}
		foreach (ulong item in hashSet.Order())
		{
			if (replacements.ContainsKey(item))
			{
				continue;
			}
			DeviceEntry deviceEntry2 = device(item);
			if ((object)deviceEntry2 != null)
			{
				yield return deviceEntry2 with
				{
					Parents = ImmutableCollectionsMarshal.AsImmutableArray(deviceEntry2.Parents.Select((ulong p) => replacements.GetValueOrDefault(p, p)).ToArray()),
					Children = ImmutableCollectionsMarshal.AsImmutableArray(deviceEntry2.Children.Select((ulong c) => replacements.GetValueOrDefault(c, c)).ToArray())
				};
			}
		}
	}

	public static Dictionary<ulong, DeviceEntry> Graph(gameDeviceResource resource)
	{
		Dictionary<ulong, DeviceEntry> dictionary = new Dictionary<ulong, DeviceEntry>();
		gameDeviceResourceData gameDeviceResourceData2 = resource.Data?.Chunk;
		if (gameDeviceResourceData2 == null)
		{
			return dictionary;
		}
		foreach (gameDeviceResourceData_Cls1 item in gameDeviceResourceData2.Unk1)
		{
			dictionary[item.Hash] = new DeviceEntry(item.Hash, item.ClassName.ToString() ?? "", new System.Numerics.Vector3(item.NodePosition.X, item.NodePosition.Y, item.NodePosition.Z), ImmutableCollectionsMarshal.AsImmutableArray(((IEnumerable<CUInt64>)item.Parents).Select((Func<CUInt64, ulong>)((CUInt64 p) => p)).ToArray()), ImmutableCollectionsMarshal.AsImmutableArray(((IEnumerable<CUInt64>)item.Children).Select((Func<CUInt64, ulong>)((CUInt64 c) => c)).ToArray()));
		}
		return dictionary;
	}
}
