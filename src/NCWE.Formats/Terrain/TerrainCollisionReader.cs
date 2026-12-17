// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NCWE.Core.Terrain;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Terrain;

public static class TerrainCollisionReader
{
	public static TerrainCollision? FromNode(ulong sectorHash, string sectorPath, int placement, worldCompiledNodeInstanceSetupInfo setup, worldTerrainCollisionNode node)
	{
		byte[] bytes = node.HeightfieldGeometry.Buffer.GetBytes();
		if (bytes.Length == 0)
		{
			return null;
		}
		WorldTransform actorTransform = node.ActorTransform;
		return new TerrainCollision(sectorHash, sectorPath, placement, setup.NodeIndex(), setup.Position(), new System.Numerics.Vector3(actorTransform.Position.X, actorTransform.Position.Y, actorTransform.Position.Z), new System.Numerics.Quaternion(actorTransform.Orientation.I, actorTransform.Orientation.J, actorTransform.Orientation.K, actorTransform.Orientation.R), node.RowScale, node.ColumnScale, node.HeightScale, node.Materials.Select((CName m) => m.ToString() ?? "").ToArray(), ((IEnumerable<CUInt8>)node.MaterialIndices).Select((Func<CUInt8, byte>)((CUInt8 i) => i)).ToArray(), PhysxHeightField.Parse(bytes));
	}
}
