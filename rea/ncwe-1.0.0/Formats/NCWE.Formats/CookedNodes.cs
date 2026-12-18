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

	public static (worldInstancedMeshNode_Class1 Entry, IReadOnlyList<RenderProxyTransform> Transforms)? Instances(worldInstancedMeshNode node, worldCompiledNodeInstanceSetupInfo setup)
	{
		int num = setup.Entry();
		if (!(node.Buffer.Data is worldInstancedMeshNode_Buffer worldInstancedMeshNode_Buffer2) || num >= worldInstancedMeshNode_Buffer2.Unknown1.Count || num >= worldInstancedMeshNode_Buffer2.Unknown2.Count || !(node.CookedWorldTransformsBuffer?.Data is WorldTransformsBuffer worldTransformsBuffer))
		{
			return null;
		}
		int num2 = (ushort)worldInstancedMeshNode_Buffer2.Unknown2[num].Unknown1;
		int num3 = (ushort)worldInstancedMeshNode_Buffer2.Unknown2[num].Unknown2;
		if (num2 + num3 <= worldTransformsBuffer.Transforms.Count)
		{
			return (worldInstancedMeshNode_Buffer2.Unknown1[num], worldTransformsBuffer.Transforms.Skip(num2).Take(num3).ToArray());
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
					else if (worldCookedBendedMeshNode2.Buffer.Data is worldCookedBendedMeshNode_Buffer worldCookedBendedMeshNode_Buffer2)
					{
						worldCookedBendedMeshNode_Class1 worldCookedBendedMeshNode_Class2 = Entry(worldCookedBendedMeshNode_Buffer2.Unknown1, setup);
						if (worldCookedBendedMeshNode_Class2 != null)
						{
							return Bended(worldCookedBendedMeshNode2, worldCookedBendedMeshNode_Class2, worldCookedBendedMeshNode_Buffer2, setup);
						}
					}
				}
				else if (worldCookedStaticDecalNode2.Buffer.Data is worldCookedStaticDecalNode_Buffer worldCookedStaticDecalNode_Buffer2)
				{
					worldCookedStaticDecalNode_Class1 worldCookedStaticDecalNode_Class2 = Entry(worldCookedStaticDecalNode_Buffer2.Unknown1, setup);
					if (worldCookedStaticDecalNode_Class2 != null)
					{
						return Decal(worldCookedStaticDecalNode2, worldCookedStaticDecalNode_Class2, worldCookedStaticDecalNode_Buffer2);
					}
				}
			}
			else
			{
				worldCookedGenericProxyMeshNode_Class1 worldCookedGenericProxyMeshNode_Class2 = Entry((worldCookedGenericProxyMeshNode2.Buffer.Data is worldCookedGenericProxyMeshNode_Buffer worldCookedGenericProxyMeshNode_Buffer2) ? worldCookedGenericProxyMeshNode_Buffer2.Unknown1 : null, setup);
				if (worldCookedGenericProxyMeshNode_Class2 != null)
				{
					return Mesh(new worldStaticMeshNode(), worldCookedGenericProxyMeshNode2, worldCookedGenericProxyMeshNode_Class2);
				}
			}
		}
		else
		{
			worldCookedMeshNode_Class1 worldCookedMeshNode_Class2 = Entry((worldCookedStaticMeshNode2.Buffer.Data is worldCookedStaticMeshNode_Buffer worldCookedStaticMeshNode_Buffer2) ? worldCookedStaticMeshNode_Buffer2.Unknown1 : null, setup);
			if (worldCookedMeshNode_Class2 != null)
			{
				return Mesh(new worldStaticMeshNode(), worldCookedStaticMeshNode2, worldCookedMeshNode_Class2);
			}
		}
		return null;
	}

	public static worldCollisionNode? Collision(worldCookedCollisionNode node, worldCompiledNodeInstanceSetupInfo setup)
	{
		if (node.Buffer.Data is worldCookedCollisionNode_Buffer worldCookedCollisionNode_Buffer2)
		{
			worldCookedCollisionNode_Class1 worldCookedCollisionNode_Class6 = Entry(worldCookedCollisionNode_Buffer2.Unknown1, setup);
			if (worldCookedCollisionNode_Class6 != null)
			{
				byte[] array = node.CompiledData?.Buffer.GetBytes() ?? Array.Empty<byte>();
				long num = (uint)worldCookedCollisionNode_Class6.Unknown3;
				long num2 = array.Length;
				foreach (worldCookedCollisionNode_Class1 item in worldCookedCollisionNode_Buffer2.Unknown1)
				{
					if ((uint)item.Unknown3 > num && (uint)item.Unknown3 < num2)
					{
						num2 = (uint)item.Unknown3;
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
					NumActors = worldCookedCollisionNode_Class6.Unknown4,
					NumShapeInfos = worldCookedCollisionNode_Class6.Unknown5,
					NumShapePositions = worldCookedCollisionNode_Class6.Unknown6,
					NumShapeRotations = worldCookedCollisionNode_Class6.Unknown7,
					NumScales = worldCookedCollisionNode_Class6.Unknown8,
					NumMaterials = worldCookedCollisionNode_Class6.Unknown9,
					NumPresets = worldCookedCollisionNode_Class6.Unknown10,
					NumShapeIndices = worldCookedCollisionNode_Class6.Unknown11,
					NumMaterialIndices = worldCookedCollisionNode_Class6.Unknown12,
					SectorHash = worldCookedCollisionNode_Class6.Unknown2,
					Lod = worldCookedCollisionNode_Class6.Unknown13,
					Extents = new WolvenKit.RED4.Types.Vector4
					{
						X = worldCookedCollisionNode_Class6.Unknown1[0],
						Y = worldCookedCollisionNode_Class6.Unknown1[1],
						Z = worldCookedCollisionNode_Class6.Unknown1[2],
						W = worldCookedCollisionNode_Class6.Unknown1[3]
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

	private static worldStaticMeshNode Mesh(worldStaticMeshNode target, worldNode source, worldCookedMeshNode_Class1 e)
	{
		target.DebugName = source.DebugName;
		target.IsVisibleInGame = source.IsVisibleInGame;
		target.IsHostOnly = source.IsHostOnly;
		target.Mesh = e.Unknown1;
		target.MeshAppearance = Appearance(e.Unknown2);
		target.ForceAutoHideDistance = e.Unknown3;
		target.LodLevelScales = e.Unknown4;
		target.OccluderType = e.Unknown5;
		target.OccluderAutohideDistanceScale = e.Unknown6;
		target.RenderSceneLayerMask = e.Unknown7;
		target.CastShadows = e.Unknown8;
		target.CastLocalShadows = e.Unknown9;
		target.CastRayTracedGlobalShadows = e.Unknown10;
		target.CastRayTracedLocalShadows = e.Unknown11;
		target.WindImpulseEnabled = e.Unknown12;
		target.RemoveFromRainMap = e.Unknown13;
		return target;
	}

	public static worldStaticDecalNode Decal(worldNode source, worldCookedStaticDecalNode_Class1 e, worldCookedStaticDecalNode_Buffer data)
	{
		Enums.CookedStaticDecalNodeEntryData_EMiscFlags cookedStaticDecalNodeEntryData_EMiscFlags = e.Unknown12;
		int num = (ushort)e.Unknown8;
		return new worldStaticDecalNode
		{
			DebugName = source.DebugName,
			IsVisibleInGame = source.IsVisibleInGame,
			Material = e.Unknown1,
			AutoHideDistance = e.Unknown2,
			ForcedAutoHideDistance = e.Unknown3,
			Alpha = e.Unknown4,
			NormalThreshold = e.Unknown5,
			RoughnessScale = e.Unknown6,
			OrderNo = (byte)(ushort)e.Unknown7,
			SurfaceType = e.Unknown9,
			DecalRenderMode = e.Unknown10,
			NormalsBlendingMode = e.Unknown11,
			DiffuseColorScale = ((num < data.Unknown2.Count) ? data.Unknown2[num] : new HDRColor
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

	private static worldBendedMeshNode Bended(worldCookedBendedMeshNode source, worldCookedBendedMeshNode_Class1 e, worldCookedBendedMeshNode_Buffer data, worldCompiledNodeInstanceSetupInfo setup)
	{
		worldBendedMeshNode worldBendedMeshNode2 = ((source is worldCookedCableMeshNode) ? new worldCableMeshNode() : new worldBendedMeshNode());
		worldBendedMeshNode2.DebugName = source.DebugName;
		worldBendedMeshNode2.IsVisibleInGame = source.IsVisibleInGame;
		worldBendedMeshNode2.Mesh = e.Unknown1;
		worldBendedMeshNode2.MeshAppearance = Appearance(e.Unknown2);
		foreach (CMatrix item in data.Unknown2.Skip((int)(uint)e.Unknown3).Take((int)(uint)e.Unknown4))
		{
			worldBendedMeshNode2.DeformationData.Add(item);
		}
		if (setup.Entry() < data.Unknown3.Count)
		{
			worldBendedMeshNode2.DeformedBox = data.Unknown3[setup.Entry()];
		}
		worldBendedMeshNode2.CastShadows = e.Unknown6;
		worldBendedMeshNode2.CastLocalShadows = e.Unknown7;
		worldBendedMeshNode2.IsBendedRoad = e.Unknown8;
		worldBendedMeshNode2.RemoveFromRainMap = e.Unknown9;
		if (worldBendedMeshNode2 is worldCableMeshNode worldCableMeshNode2 && e is worldCookedCableMeshNode_Class1 worldCookedCableMeshNode_Class2)
		{
			worldCableMeshNode2.DestructionHashes[0] = (ulong)worldCookedCableMeshNode_Class2.Unknown10[0];
			worldCableMeshNode2.DestructionHashes[1] = (ulong)worldCookedCableMeshNode_Class2.Unknown10[1];
		}
		return worldBendedMeshNode2;
	}
}
