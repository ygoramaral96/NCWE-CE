// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class NodeSetups
{
	public const int SectorVersion = 68;

	public const uint NoEntry = uint.MaxValue;

	public static int NodeIndex(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return checked((int)(ulong)setup.NodeIdx);
	}

	public static int Entry(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return checked((int)(uint)setup.InstanceIndex);
	}

	public static ulong PlacementId(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return setup.PatchedNode;
	}

	public static ulong GlobalRef(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return setup.GlobalNodeId?.Hash ?? ((CUInt64)0uL);
	}

	public static ulong ProxyRef(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return setup.ProxyMeshId?.Hash ?? ((CUInt64)0uL);
	}

	public static float Streaming(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return setup.StreamingDistance;
	}

	public static System.Numerics.Vector3 Position(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return new System.Numerics.Vector3(setup.Transform.Position.X, setup.Transform.Position.Y, setup.Transform.Position.Z);
	}

	public static PlacementTransform Placement(this worldCompiledNodeInstanceSetupInfo setup)
	{
		return new PlacementTransform(setup.Position(), new System.Numerics.Quaternion(setup.Transform.Orientation.I, setup.Transform.Orientation.J, setup.Transform.Orientation.K, setup.Transform.Orientation.R), new System.Numerics.Vector3(setup.Scale.X, setup.Scale.Y, setup.Scale.Z));
	}

	public static worldCompiledNodeInstanceSetupInfo Authored(worldNode node, PlacementTransform t, ulong placementId, ulong globalRef, float range, bool alwaysStreamed, bool unrotated = false)
	{
		(Enums.ENodeFlags Flags, ulong Priority) tuple = Streaming(node);
		Enums.ENodeFlags item = tuple.Flags;
		ulong item2 = tuple.Priority;
		WolvenKit.RED4.Types.Vector4 position = new WolvenKit.RED4.Types.Vector4
		{
			X = t.Position.X,
			Y = t.Position.Y,
			Z = t.Position.Z,
			W = 0f
		};
		WolvenKit.RED4.Types.Vector3 vector = new WolvenKit.RED4.Types.Vector3
		{
			X = t.Position.X,
			Y = t.Position.Y,
			Z = t.Position.Z
		};
		return new worldCompiledNodeInstanceSetupInfo
		{
			Transform = new Transform
			{
				Position = position,
				Orientation = (unrotated ? new WolvenKit.RED4.Types.Quaternion
				{
					R = 1f
				} : new WolvenKit.RED4.Types.Quaternion
				{
					I = t.Rotation.X,
					J = t.Rotation.Y,
					K = t.Rotation.Z,
					R = t.Rotation.W
				})
			},
			Scale = (unrotated ? new WolvenKit.RED4.Types.Vector3
			{
				X = 1f,
				Y = 1f,
				Z = 1f
			} : new WolvenKit.RED4.Types.Vector3
			{
				X = t.Scale.X,
				Y = t.Scale.Y,
				Z = t.Scale.Z
			}),
			SecondaryRefPointPosition = vector,
			StreamingRefPoint = new WolvenKit.RED4.Types.Vector3
			{
				X = vector.X,
				Y = vector.Y,
				Z = vector.Z
			},
			PreboostStreamingRefPoint = new WolvenKit.RED4.Types.Vector3
			{
				X = vector.X,
				Y = vector.Y,
				Z = vector.Z
			},
			PatchedNode = placementId,
			GlobalNodeId = new worldGlobalNodeID
			{
				Hash = globalRef
			},
			ProxyMeshId = new worldGlobalNodeID(),
			StreamingDistance = range,
			SecondaryRefPointDistance = (alwaysStreamed ? 100000000f : range),
			NodeFlags = item,
			StreamingPriority = item2,
			TodvisMask = 0uL,
			InstanceIndex = uint.MaxValue,
			DataGroup = Enums.worldStreamingDataGroup.Base
		};
	}

	private static (Enums.ENodeFlags Flags, ulong Priority) Streaming(worldNode node)
	{
		if (!(node is worldEntityNode))
		{
			if (!(node is worldStaticLightNode))
			{
				if (!(node is worldCollisionNode))
				{
					if (!(node is worldStaticDecalNode))
					{
						if (!(node is worldCableMeshNode))
						{
							if (!(node is worldBendedMeshNode))
							{
								if (!(node is worldStaticOccluderMeshNode))
								{
									if (!(node is worldMeshNode))
									{
										if (!(node is worldFoliageNode))
										{
											if (!(node is worldAISpotNode))
											{
												if (!(node is worldCompiledCommunityAreaNode))
												{
													if (node is worldTriggerAreaNode)
													{
														return (Flags: Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Building, Priority: 255uL);
													}
													return (Flags: Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Building, Priority: 1uL);
												}
												return (Flags: Enums.ENodeFlags.FLAG_AllowForceStreamIn, Priority: 1uL);
											}
											return (Flags: Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Building | Enums.ENodeFlags.FLAG_Culling_IsCullable | Enums.ENodeFlags.FLAG_Culling_IsForceCulledNearPeripheral | Enums.ENodeFlags.FLAG_FallbackDrop, Priority: 1uL);
										}
										return (Flags: Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Culling_IsCullable, Priority: 1uL);
									}
									return (Flags: Enums.ENodeFlags.FLAG_Building | Enums.ENodeFlags.FLAG_Culling_IsCullable | Enums.ENodeFlags.FLAG_AllowDistanceBoosting, Priority: 1uL);
								}
								return (Flags: Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Building | Enums.ENodeFlags.FLAG_AllowDistanceBoosting, Priority: 1uL);
							}
							return (Flags: Enums.ENodeFlags.FLAG_Road | Enums.ENodeFlags.FLAG_Culling_IsCullable | Enums.ENodeFlags.FLAG_AllowDistanceBoosting, Priority: 70uL);
						}
						return (Flags: Enums.ENodeFlags.FLAG_Building | Enums.ENodeFlags.FLAG_Culling_IsCullable | Enums.ENodeFlags.FLAG_AllowDistanceBoosting, Priority: 70uL);
					}
					return (Flags: Enums.ENodeFlags.FLAG_Building | Enums.ENodeFlags.FLAG_Culling_IsCullable | Enums.ENodeFlags.FLAG_Culling_IsForceCulledAlways, Priority: 1uL);
				}
				return (Flags: Enums.ENodeFlags.FLAG_Building, Priority: 1uL);
			}
			return (Flags: Enums.ENodeFlags.FLAG_Building, Priority: 1uL);
		}
		return (Flags: Enums.ENodeFlags.FLAG_AllowForceStreamIn | Enums.ENodeFlags.FLAG_Building | Enums.ENodeFlags.FLAG_Culling_IsCullable | Enums.ENodeFlags.FLAG_Culling_IsForceCulledNearPeripheral, Priority: 21uL);
	}
}
