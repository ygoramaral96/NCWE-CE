// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Frozen;

namespace NCWE.Core;

public static class NodeFamilies
{
	public static readonly FrozenSet<string> WholeNode = new _003C_003Ez__ReadOnlyArray<string>(new string[35]
	{
		"worldPhysicalDestructionNode", "worldInstancedDestructibleMeshNode", "worldMeshNode", "worldRotatingMeshNode", "worldDynamicMeshNode", "worldWaterPatchNode", "worldAdvertisementNode", "worldStaticLightNode", "worldReflectionProbeNode", "worldStaticSoundEmitterNode",
		"worldStaticParticleNode", "worldEffectNode", "worldStaticDecalNode", "worldCookedStaticDecalNode", "worldEntityNode", "worldDeviceNode", "worldEntityProxyMeshNode", "worldStaticOccluderMeshNode", "worldInstancedOccluderNode", "worldPrefabProxyMeshNode",
		"worldGenericProxyMeshNode", "worldCookedGenericProxyMeshNode", "worldTerrainProxyMeshNode", "worldRoadProxyMeshNode", "worldInteriorAreaNode", "worldTriggerAreaNode", "worldVehicleForbiddenAreaNode", "worldLocationAreaNode", "worldSaveSanitizationForbiddenAreaNode", "worldPreventionFreeAreaNode",
		"worldPopulationSpawnerNode", "worldAISpotNode", "worldCompiledCommunityAreaNode", "worldCompiledCommunityAreaNode_Streamable", "worldCrowdNullAreaNode"
	}).ToFrozenSet(StringComparer.Ordinal);

	public const string CollisionNode = "worldCollisionNode";

	public const string CookedCollisionNode = "worldCookedCollisionNode";

	public static bool IsCollision(string type)
	{
		if (type == "worldCollisionNode" || type == "worldCookedCollisionNode")
		{
			return true;
		}
		return false;
	}

	public static bool IsStaticMesh(string type)
	{
		if (type == "worldStaticMeshNode" || type == "worldCookedStaticMeshNode")
		{
			return true;
		}
		return false;
	}

	public static bool IsProxy(string? type)
	{
		switch (type)
		{
		case "worldEntityProxyMeshNode":
		case "worldPrefabProxyMeshNode":
		case "worldGenericProxyMeshNode":
		case "worldCookedGenericProxyMeshNode":
		case "worldTerrainProxyMeshNode":
		case "worldRoadProxyMeshNode":
			return true;
		default:
			return false;
		}
	}

	public static bool IsCookedNode(string type)
	{
		if (!type.StartsWith("worldCooked", StringComparison.Ordinal))
		{
			return type == "worldInstancedMeshNode";
		}
		return true;
	}
}
