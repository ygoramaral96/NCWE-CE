// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class CookedNodes
{
	public static T? Entry<T>(IList<T>? entries, worldCompiledNodeInstanceSetupInfo setup) where T : class
	{
		int num = setup.Entry();
		if (entries == null || num >= entries.Count)
		{
			return null;
		}
		return entries[num];
	}

	public static (worldInstancedMeshInnerNode Entry, IReadOnlyList<RenderProxyTransform> Transforms)? Instances(worldInstancedMeshNode node, worldCompiledNodeInstanceSetupInfo setup)
	{
		int num = setup.Entry();
		if (!(node.Buffer.Data is worldInstancedMeshNodeBuffer worldInstancedMeshNodeBuffer2) || num >= worldInstancedMeshNodeBuffer2.InnerNodes.Count || num >= worldInstancedMeshNodeBuffer2.TransformRanges.Count || !(node.CookedWorldTransformsBuffer?.Data is WorldTransformsBuffer worldTransformsBuffer))
		{
			return null;
		}
		int num2 = (ushort)worldInstancedMeshNodeBuffer2.TransformRanges[num].TransformIndex;
		int num3 = (ushort)worldInstancedMeshNodeBuffer2.TransformRanges[num].TransformCount;
		if (num2 + num3 <= worldTransformsBuffer.Transforms.Count)
		{
			return (worldInstancedMeshNodeBuffer2.InnerNodes[num], worldTransformsBuffer.Transforms.Skip(num2).Take(num3).ToArray());
		}
		return null;
	}

	public static string Appearance(CName name)
	{
		string text = name.ToString();
		if (text == null || text.Length <= 0 || !(text != "None"))
		{
			return "default";
		}
		return text;
	}

	public static Matrix4x4 Frame(CMatrix m)
	{
		return new Matrix4x4(m.X.X, m.X.Y, m.X.Z, m.X.W, m.Y.X, m.Y.Y, m.Y.Z, m.Y.W, m.Z.X, m.Z.Y, m.Z.Z, m.Z.W, m.W.X, m.W.Y, m.W.Z, m.W.W);
	}

	public static worldNode Uncook(worldNode node, worldCompiledNodeInstanceSetupInfo setup)
	{
		return TryUncook(node, setup) ?? throw new NotSupportedException(node.GetType().Name + " cannot be copied yet.");
	}

	public static worldNode? TryUncook(worldNode node, worldCompiledNodeInstanceSetupInfo setup)
	{
		if (!(node is worldCookedStaticMeshNode worldCookedStaticMeshNode2))
		{
			if (!(node is worldCookedGenericProxyMeshNode worldCookedGenericProxyMeshNode2))
			{
				if (!(node is worldCookedStaticDecalNode worldCookedStaticDecalNode2))
				{
					if (!(node is worldCookedBendedMeshNode worldCookedBendedMeshNode2))
					{
						if (node is worldCookedCollisionNode node2)
						{
							return Collision(node2, setup);
						}
						if (!(node is worldCookedNode))
						{
							return node;
						}
					}
					else if (worldCookedBendedMeshNode2.Buffer.Data is worldCookedBendedMeshNodeBuffer worldCookedBendedMeshNodeBuffer2)
					{
						worldCookedBendedMeshInnerNode worldCookedBendedMeshNode_Class2 = Entry(worldCookedBendedMeshNodeBuffer2.InnerNodes, setup);
						if (worldCookedBendedMeshNode_Class2 != null)
						{
							return Bended(worldCookedBendedMeshNode2, worldCookedBendedMeshNode_Class2, worldCookedBendedMeshNodeBuffer2, setup);
						}
					}
				}
				else if (worldCookedStaticDecalNode2.Buffer.Data is worldCookedStaticDecalNodeBuffer worldCookedStaticDecalNodeBuffer2)
				{
					worldCookedStaticDecalInnerNode worldCookedStaticDecalNode_Class2 = Entry(worldCookedStaticDecalNodeBuffer2.InnerNodes, setup);
					if (worldCookedStaticDecalNode_Class2 != null)
					{
						return Decal(worldCookedStaticDecalNode2, worldCookedStaticDecalNode_Class2, worldCookedStaticDecalNodeBuffer2);
					}
				}
			}
			else
			{
				WorldCookedGenericProxyMeshInnerNode worldCookedGenericProxyMeshNode_Class2 = Entry((worldCookedGenericProxyMeshNode2.Buffer.Data is worldCookedGenericProxyMeshNode_Buffer worldCookedGenericProxyMeshNode_Buffer2) ? worldCookedGenericProxyMeshNode_Buffer2.InnerNodes : null, setup);
				if (worldCookedGenericProxyMeshNode_Class2 != null)
				{
					return Mesh(new worldStaticMeshNode(), worldCookedGenericProxyMeshNode2, worldCookedGenericProxyMeshNode_Class2);
				}
			}
		}
		else
		{
			worldCookedMeshInnerNode worldCookedMeshNode_Class2 = Entry((worldCookedStaticMeshNode2.Buffer.Data is worldCookedStaticMeshNodeBuffer worldCookedStaticMeshNodeBuffer2) ? worldCookedStaticMeshNodeBuffer2.InnerNodes : null, setup);
			if (worldCookedMeshNode_Class2 != null)
			{
				return Mesh(new worldStaticMeshNode(), worldCookedStaticMeshNode2, worldCookedMeshNode_Class2);
			}
		}
		return null;
	}

	public static worldCollisionNode? Collision(worldCookedCollisionNode node, worldCompiledNodeInstanceSetupInfo setup)
	{
		if (node.Buffer.Data is worldCookedCollisionInfoBuffer worldCookedCollisionInfoBuffer2)
		{
			worldCookedCollisionNodeInfo info = Entry(worldCookedCollisionInfoBuffer2.CollisionNodeInfos, setup);
			if (info != null)
			{
				byte[] array = node.CompiledData?.Buffer.GetBytes() ?? Array.Empty<byte>();
				long num = (uint)info.DataOffset;
				long num2 = array.Length;
				foreach (worldCookedCollisionNodeInfo item in worldCookedCollisionInfoBuffer2.CollisionNodeInfos)
				{
					if ((uint)item.DataOffset > num && (uint)item.DataOffset < num2)
					{
						num2 = (uint)item.DataOffset;
					}
				}
				if (num >= num2)
				{
					return null;
				}
				worldCollisionNode worldCollisionNode2 = new worldCollisionNode
				{
					DebugName = node.DebugName,
					IsVisibleInGame = node.IsVisibleInGame,
					NumActors = info.NumActors,
					NumShapeInfos = info.NumShapeInfos,
					NumShapePositions = info.NumShapePositions,
					NumShapeRotations = info.NumShapeRotations,
					NumScales = info.NumScales,
					NumMaterials = info.NumMaterials,
					NumPresets = info.NumPresets,
					NumShapeIndices = info.NumShapeIndices,
					NumMaterialIndices = info.NumMaterialIndices,
					SectorHash = info.SectorHash,
					Lod = info.Lod,
					Extents = new WolvenKit.RED4.Types.Vector4
					{
						X = info.Extents[0],
						Y = info.Extents[1],
						Z = info.Extents[2],
						W = info.Extents[3]
					}
				};
				byte[] array2 = array.AsSpan((int)num, (int)(num2 - num)).ToArray();
				RedBuffer redBuffer = RedBuffer.CreateBuffer(0u, array2);
				redBuffer.Parent = worldCollisionNode2;
				using (CollisionReader collisionReader = new CollisionReader(new MemoryStream(array2)))
				{
					if (collisionReader.ReadBuffer(redBuffer) != EFileReadErrorCodes.NoError)
					{
						return null;
					}
				}
				worldCollisionNode2.CompiledData = new DataBuffer
				{
					Buffer = redBuffer
				};
				return worldCollisionNode2;
			}
		}
		return null;
	}

	private static worldStaticMeshNode Mesh(worldStaticMeshNode target, worldNode source, worldCookedMeshInnerNode e)
	{
		target.DebugName = source.DebugName;
		target.IsVisibleInGame = source.IsVisibleInGame;
		target.IsHostOnly = source.IsHostOnly;
		target.Mesh = e.Mesh;
		target.MeshAppearance = Appearance(e.MeshAppearance);
		target.ForceAutoHideDistance = e.ForcedAutoHideDistance;
		target.LodLevelScales = e.LodLevelScales;
		target.OccluderType = e.OccluderType;
		target.OccluderAutohideDistanceScale = e.OccluderAutohideDistanceScale;
		target.RenderSceneLayerMask = e.RenderSceneLayerMask;
		target.CastShadows = e.CastShadows;
		target.CastLocalShadows = e.CastLocalShadows;
		target.CastRayTracedGlobalShadows = e.CastRayTracedGlobalShadows;
		target.CastRayTracedLocalShadows = e.CastRayTracedLocalShadows;
		target.WindImpulseEnabled = e.WindImpulseEnabled;
		target.RemoveFromRainMap = e.RemoveFromRainMap;
		return target;
	}

	public static worldStaticDecalNode Decal(worldNode source, worldCookedStaticDecalInnerNode e, worldCookedStaticDecalNodeBuffer data)
	{
		Enums.CookedStaticDecalNodeEntryData_EMiscFlags cookedStaticDecalNodeEntryData_EMiscFlags = e.Flags;
		int num = (ushort)e.DiffuseColorScaleIndex;
		return new worldStaticDecalNode
		{
			DebugName = source.DebugName,
			IsVisibleInGame = source.IsVisibleInGame,
			Material = e.Material,
			AutoHideDistance = e.AutoHideDistance,
			ForcedAutoHideDistance = e.ForcedAutoHideDistance,
			Alpha = e.Alpha,
			NormalThreshold = e.NormalThreshold,
			RoughnessScale = e.RoughnessScale,
			OrderNo = (byte)(ushort)e.OrderNo,
			SurfaceType = e.SurfaceType,
			DecalRenderMode = e.DecalRenderMode,
			NormalsBlendingMode = e.NormalsBlendingMode,
			DiffuseColorScale = ((num < data.DiffuseColorScales.Count) ? data.DiffuseColorScales[num] : new HDRColor
			{
				Red = 1f,
				Green = 1f,
				Blue = 1f,
				Alpha = 1f
			}),
			IsStretchingEnabled = cookedStaticDecalNodeEntryData_EMiscFlags.HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.IsStretchingEnabled),
			VerticalFlip = cookedStaticDecalNodeEntryData_EMiscFlags.HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.VerticalFlip),
			HorizontalFlip = cookedStaticDecalNodeEntryData_EMiscFlags.HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.HorizontalFlip),
			EnableNormalTreshold = cookedStaticDecalNodeEntryData_EMiscFlags.HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.EnableNormalTreshold),
			ShouldCollectWithRayTracing = cookedStaticDecalNodeEntryData_EMiscFlags.HasFlag(Enums.CookedStaticDecalNodeEntryData_EMiscFlags.ShouldCollectWithRayTracing)
		};
	}

	private static worldBendedMeshNode Bended(worldCookedBendedMeshNode source, worldCookedBendedMeshInnerNode e, worldCookedBendedMeshNodeBuffer data, worldCompiledNodeInstanceSetupInfo setup)
	{
		worldBendedMeshNode worldBendedMeshNode2 = ((source is worldCookedCableMeshNode) ? new worldCableMeshNode() : new worldBendedMeshNode());
		worldBendedMeshNode2.DebugName = source.DebugName;
		worldBendedMeshNode2.IsVisibleInGame = source.IsVisibleInGame;
		worldBendedMeshNode2.Mesh = e.Mesh;
		worldBendedMeshNode2.MeshAppearance = Appearance(e.MeshAppearance);
		foreach (CMatrix item in data.DeformationData.Skip((int)(uint)e.DeformationDataStartIndex).Take((int)(uint)e.DeformationDataCount))
		{
			worldBendedMeshNode2.DeformationData.Add(item);
		}
		if (setup.Entry() < data.DeformedBoxes.Count)
		{
			worldBendedMeshNode2.DeformedBox = data.DeformedBoxes[setup.Entry()];
		}
		worldBendedMeshNode2.CastShadows = e.CastShadows;
		worldBendedMeshNode2.CastLocalShadows = e.CastLocalShadows;
		// The 1.0 reader names the two cooked bytes after the entry's Unknown8/Unknown9 as IsBendedRoad/RemoveFromRainMap;
		// the official WolvenKit reads them in the opposite order. Keep the 1.0 assignment (see the porting notes).
		worldBendedMeshNode2.IsBendedRoad = e.RemoveFromRainMap;
		worldBendedMeshNode2.RemoveFromRainMap = e.IsBendedRoad;
		if (worldBendedMeshNode2 is worldCableMeshNode worldCableMeshNode2 && e is WorldCookedCableMeshInnerNode cableEntry)
		{
			worldCableMeshNode2.DestructionHashes[0] = (ulong)cableEntry.DestructionHashes[0];
			worldCableMeshNode2.DestructionHashes[1] = (ulong)cableEntry.DestructionHashes[1];
		}
		return worldBendedMeshNode2;
	}
}
