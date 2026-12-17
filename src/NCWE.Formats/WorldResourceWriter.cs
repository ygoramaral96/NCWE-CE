// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NCWE.Core;
using NCWE.Core.MeshEditing;
using NCWE.Formats.CustomMeshes;
using WolvenKit.Common;
using WolvenKit.Common.FNV1A;
using WolvenKit.Common.Services;
using WolvenKit.Core.Interfaces;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class WorldResourceWriter
{
	private sealed record Entry(string Id, System.Numerics.Vector3 Position, AuthoredPlacement? Object, AuthoredRoadSegment? Road, AuthoredElement? Element = null, worldNode? Template = null, entEntityTemplate? DoorTemplate = null, AuthoredCollision? Collision = null, PreparedNode? Prepared = null);

	private sealed class ExportLogger : ILoggerService
	{
		public List<string> Messages { get; } = new List<string>();

		public LoggerVerbosity LoggerVerbosity { get; private set; }

		public void SetLoggerVerbosity(LoggerVerbosity verbosity)
		{
			LoggerVerbosity = verbosity;
		}

		public void Info(string s)
		{
			Messages.Add(s);
		}

		public void Warning(string s)
		{
			Messages.Add("Warning: " + s);
		}

		public void Error(string s)
		{
			throw new InvalidDataException(s);
		}

		public void Error(Exception exception)
		{
			throw new InvalidDataException("WolvenKit export failed.", exception);
		}

		public void Success(string s)
		{
			Messages.Add(s);
		}

		public void Debug(string s)
		{
		}
	}

	public static string Namespace(Guid project)
	{
		return $"ncwe\\{project:N}";
	}

	public static string BlockPath(Guid project)
	{
		return Namespace(project) + "\\world.streamingblock";
	}

	public static GeneratedWorld Build(Guid project, IEnumerable<AuthoredPlacement> objects, IReadOnlyDictionary<ulong, ExportMeshInfo> meshes, IEnumerable<AuthoredRoadSegment>? roads = null, IEnumerable<(AuthoredElement Element, worldNode? Template, entEntityTemplate? DoorTemplate)>? elements = null, IEnumerable<AuthoredCollision>? collisions = null, IReadOnlyDictionary<string, worldNode>? objectTemplates = null, IEnumerable<PreparedNode>? prepared = null, IEnumerable<GeneratedResource>? extraResources = null)
	{
		Entry[] array = (from o in objects.OrderBy((AuthoredPlacement o) => o.Id, StringComparer.Ordinal)
			select new Entry(o.Id, o.Transform.Position, o, null, null, objectTemplates?.GetValueOrDefault(o.Id))).Concat(from c in (collisions ?? Array.Empty<AuthoredCollision>()).OrderBy((AuthoredCollision c) => c.Id, StringComparer.Ordinal)
			select new Entry(c.Id, c.Transform.Position, null, null, null, null, null, c)).Concat(from r in (roads ?? Array.Empty<AuthoredRoadSegment>()).OrderBy((AuthoredRoadSegment r) => r.Id, StringComparer.Ordinal)
			select new Entry(r.Id, r.Origin, null, r)).Concat(from e in (elements ?? Array.Empty<(AuthoredElement, worldNode, entEntityTemplate)>()).Where(((AuthoredElement Element, worldNode Template, entEntityTemplate DoorTemplate) e) =>
			{
				bool flag2 = e.Element.Properties.Kind != ElementKind.Occluder || !(e.Element.Properties.OccluderType == "None");
				if (flag2)
				{
					ElementKind kind2 = e.Element.Properties.Kind;
					bool flag3 = (uint)(kind2 - 9) <= 2u;
					flag2 = !flag3;
				}
				return flag2 && !PopulationRules.IsPopulation(e.Element.Properties.Kind);
			}).OrderBy(((AuthoredElement Element, worldNode Template, entEntityTemplate DoorTemplate) e) => e.Element.Id, StringComparer.Ordinal)
			select new Entry(e.Element.Id, e.Element.Transform.Position, null, null, e.Element, e.Template, e.DoorTemplate))
			.Concat(from p in (elements ?? Array.Empty<(AuthoredElement, worldNode, entEntityTemplate)>()).Where(((AuthoredElement Element, worldNode Template, entEntityTemplate DoorTemplate) e) => e.Element.Properties.Kind == ElementKind.Interior).OrderBy(((AuthoredElement Element, worldNode Template, entEntityTemplate DoorTemplate) e) => e.Element.Id, StringComparer.Ordinal).SelectMany(((AuthoredElement Element, worldNode Template, entEntityTemplate DoorTemplate) e) => InteriorNodes.Create(e.Element))
				select new Entry(p.Id, p.Transform.Position, null, null, null, null, null, null, p))
			.Concat((prepared ?? Array.Empty<PreparedNode>()).Select((PreparedNode p) => new Entry(p.Id, p.Transform.Position, null, null, null, null, null, null, p)))
			.ToArray();
		if (project == Guid.Empty || array.Length == 0)
		{
			throw new InvalidDataException("A custom world requires a project identity and added objects.");
		}
		List<GeneratedResource> list = new List<GeneratedResource>();
		List<AuthoredResourceLocation> list2 = new List<AuthoredResourceLocation>();
		HashSet<ulong> hashSet = new HashSet<ulong>();
		worldStreamingBlock worldStreamingBlock2 = new worldStreamingBlock();
		int num = 0;
		foreach (IGrouping<(bool, bool, double, double), Entry> item2 in array.GroupBy((Entry o) =>
		{
			PreparedNode? prepared4 = o.Prepared;
			return (AlwaysLoaded: ((object)prepared4 != null && prepared4.AlwaysLoaded) || (o.Prepared?.PopulationRegistry ?? false), Registry: o.Prepared?.PopulationRegistry ?? false, X: Math.Floor((double)o.Position.X / 128.0), Y: Math.Floor((double)o.Position.Y / 128.0));
		}))
		{
			foreach (Entry[] item3 in item2.Chunk(65535))
			{
				string text = Namespace(project) + $"\\sectors\\added_{num++:D4}.streamingsector";
				worldStreamingSector worldStreamingSector2 = new worldStreamingSector
				{
					Version = 68,
					Level = (item2.Key.Item1 ? ((byte)1) : ((byte)0)),
					Category = (item2.Key.Item1 ? Enums.worldStreamingSectorCategory.AlwaysLoaded : Enums.worldStreamingSectorCategory.Exterior)
				};
				worldStreamingSector2.VariantIndices.Add(0);
				worldNodeDataBuffer worldNodeDataBuffer2 = new worldNodeDataBuffer();
				worldStreamingSector2.NodeData.Buffer.Data = worldNodeDataBuffer2;
				worldStreamingSector2.NodeData.Buffer.Parent = worldStreamingSector2;
				worldStreamingSector2.NodeData.Buffer.RootChunk = worldStreamingSector2;
				worldStreamingSector2.NodeData.Buffer.ParentTypes.Add("worldStreamingSector.transforms");
				System.Numerics.Vector3 vector = new System.Numerics.Vector3(float.PositiveInfinity);
				System.Numerics.Vector3 vector2 = new System.Numerics.Vector3(float.NegativeInfinity);
				Entry[] array2 = item3;
				foreach (Entry entry in array2)
				{
					PreparedNode prepared2 = entry.Prepared;
					PlacementTransform placementTransform;
					worldNode worldNode2;
					Bounds3 gameBounds;
					if ((object)prepared2 != null)
					{
						placementTransform = prepared2.Transform.Validated();
						worldNode2 = prepared2.Node;
						gameBounds = prepared2.Bounds;
					}
					else
					{
						AuthoredCollision collision = entry.Collision;
						if ((object)collision != null)
						{
							placementTransform = collision.Transform.Validated();
							worldNode2 = CollisionNode(project, collision, out var reach);
							gameBounds = new Bounds3(placementTransform.Position - new System.Numerics.Vector3(reach), placementTransform.Position + new System.Numerics.Vector3(reach));
						}
						else
						{
							AuthoredElement element = entry.Element;
							if ((object)element != null)
							{
								placementTransform = element.Transform.Validated();
								worldNode2 = ElementNodes.Create(element, entry.Template, entry.DoorTemplate);
								ElementKind kind = element.Properties.Kind;
								bool flag = ((kind == ElementKind.Light || kind == ElementKind.Sound) ? true : false);
								float value = (flag ? element.Properties.Radius : (2f * MathF.Max(placementTransform.Scale.X, MathF.Max(placementTransform.Scale.Y, placementTransform.Scale.Z))));
								gameBounds = new Bounds3(placementTransform.Position - new System.Numerics.Vector3(value), placementTransform.Position + new System.Numerics.Vector3(value));
							}
							else
							{
								MeshReference meshReference = entry.Object?.Mesh ?? entry.Road.Mesh;
								if (!meshes.TryGetValue(meshReference.Hash, out ExportMeshInfo mesh))
								{
									throw new InvalidDataException("Mesh was not resolved: " + meshReference.Path);
								}
								CResourceAsyncReference<CMesh> mesh2 = new CResourceAsyncReference<CMesh>(mesh.Reference.Path);
								if (mesh2.DepotPath.GetRedHash() != meshReference.Hash)
								{
									throw new InvalidDataException("Mesh path does not identify the expected resource: " + meshReference.Path);
								}
								AuthoredPlacement authoredPlacement = entry.Object;
								if ((object)authoredPlacement != null)
								{
									placementTransform = authoredPlacement.Transform.Validated();
									worldNode2 = ((entry.Template is worldMeshNode worldMeshNode2) ? worldMeshNode2 : new worldStaticMeshNode
									{
										Mesh = mesh2,
										MeshAppearance = authoredPlacement.Mesh.Appearance
									});
									if (entry.Template is worldMeshNode worldMeshNode3 && (MaterialPaths.IsMaterialPath(authoredPlacement.Mesh.Path) || MeshEdits.IsEditedPath(authoredPlacement.Mesh.Path)))
									{
										worldMeshNode3.Mesh = mesh2;
									}
									worldNode2.DebugName = authoredPlacement.Name;
									if (worldNode2 is worldMeshNode worldMeshNode4)
									{
										MeshOccluder occluder = authoredPlacement.Occluder;
										if ((object)occluder != null)
										{
											worldMeshNode4.OccluderType = Enum.Parse<Enums.visWorldOccluderType>(occluder.Type);
											worldMeshNode4.OccluderAutohideDistanceScale = (byte)occluder.AutohideScale;
										}
									}
									PlacementTransform transform = placementTransform;
									gameBounds = Bounds3.From(Enumerable.Range(0, 8).Select((int i) =>
									{
										Bounds3 viewBounds = mesh.ViewBounds;
										return System.Numerics.Vector3.Transform(Coordinates.ViewToGame(new System.Numerics.Vector3(((i & 1) == 0) ? viewBounds.Min.X : viewBounds.Max.X, ((i & 2) == 0) ? viewBounds.Min.Y : viewBounds.Max.Y, ((i & 4) == 0) ? viewBounds.Min.Z : viewBounds.Max.Z)), transform.GameMatrix);
									}));
								}
								else
								{
									AuthoredRoadSegment road = entry.Road;
									PlacementTransform placementTransform2 = PlacementTransform.Identity with
									{
										Position = road.Origin
									};
									placementTransform = placementTransform2.Validated();
									worldNode2 = BendedRoad(road, mesh2);
									gameBounds = new Bounds3(road.DeformedBox.Min + road.Origin, road.DeformedBox.Max + road.Origin);
								}
							}
						}
					}
					float num3 = StreamingRange(gameBounds, placementTransform.Position, entry.Object?.StreamingDistance ?? entry.Road?.StreamingDistance ?? entry.Prepared?.StreamingDistance);
					vector = System.Numerics.Vector3.Min(vector, gameBounds.Min - new System.Numerics.Vector3(num3));
					vector2 = System.Numerics.Vector3.Max(vector2, gameBounds.Max + new System.Numerics.Vector3(num3));
					ulong placementId = FNV1A64HashAlgorithm.HashString($"ncwe:{project:N}:{entry.Id}");
					int count = worldNodeDataBuffer2.Count;
					string text2 = entry.Object?.NodeReference ?? entry.Element?.NodeReference;
					PreparedNode prepared3 = entry.Prepared;
					string text3;
					if ((object)prepared3 != null)
					{
						text3 = prepared3.GlobalReference;
					}
					else if (string.IsNullOrEmpty(text2))
					{
						text3 = ((worldNode2 is worldEntityNode) ? NodeReferencePath(project, entry.Id, entry.Element?.Name ?? entry.Id) : null);
					}
					else
					{
						text3 = NodeReferences.Validate(text2);
					}
					NodeRef nodeRef = ((text3 == null) ? default(NodeRef) : PopulationNodes.Ref(text3));
					if (text3 != null && !hashSet.Add(nodeRef))
					{
						throw new InvalidDataException("Duplicate global NodeRef: " + text3);
					}
					if (text3 != null)
					{
						worldStreamingSector2.NodeRefs.Add(nodeRef);
					}
					worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = NodeSetups.Authored(worldNode2, placementTransform, placementId, nodeRef, num3, item2.Key.Item2, (object)entry.Collision != null);
					worldCompiledNodeInstanceSetupInfo2.NodeIdx = checked((ushort)worldStreamingSector2.Nodes.Count);
					worldNodeDataBuffer2.Add(worldCompiledNodeInstanceSetupInfo2);
					worldStreamingSector2.Nodes.Add(new CHandle<worldNode>(worldNode2));
					list2.Add(new AuthoredResourceLocation(entry.Id, text, count, placementId));
				}
				NodeRef[] array3 = ((IEnumerable<NodeRef>)worldStreamingSector2.NodeRefs).OrderBy((Func<NodeRef, ulong>)((NodeRef r) => r)).ToArray();
				worldStreamingSector2.NodeRefs.Clear();
				NodeRef[] array4 = array3;
				foreach (NodeRef item in array4)
				{
					worldStreamingSector2.NodeRefs.Add(item);
				}
				if (item2.Key.Item2)
				{
					vector = new System.Numerics.Vector3(-99999f);
					vector2 = new System.Numerics.Vector3(99999f);
				}
				worldStreamingBlock2.Descriptors.Add(new worldStreamingSectorDescriptor
				{
					Data = new CResourceAsyncReference<worldStreamingSector>(text),
					Level = worldStreamingSector2.Level,
					Category = worldStreamingSector2.Category,
					NumNodeRanges = 1u,
					StreamingBox = new Box
					{
						Min = V4(vector),
						Max = V4(vector2)
					}
				});
				list.Add(new GeneratedResource(text, new CR2WFile
				{
					RootChunk = worldStreamingSector2
				}));
			}
		}
		list.Add(new GeneratedResource(BlockPath(project), new CR2WFile
		{
			RootChunk = worldStreamingBlock2
		}));
		list.AddRange(extraResources ?? Array.Empty<GeneratedResource>());
		return new GeneratedWorld(BlockPath(project), list.ToArray(), list2.ToArray());
	}

	public static float StreamingRange(Bounds3 gameBounds, System.Numerics.Vector3 position, float? chosen)
	{
		if (chosen.HasValue)
		{
			float valueOrDefault = chosen.GetValueOrDefault();
			if (valueOrDefault > 0f)
			{
				return valueOrDefault;
			}
		}
		return Math.Max(120f, gameBounds.Radius * 2f) + System.Numerics.Vector3.Distance(position, gameBounds.Center);
	}

	public static string NodeReferencePath(Guid project, string elementId, string name)
	{
		return NodeReferences.Generated(project, elementId, name);
	}

	public static worldCollisionNode CollisionNode(Guid project, AuthoredCollision collision, out float reach)
	{
		AuthoredCollision authoredCollision = collision.Validated();
		PlacementTransform transform = authoredCollision.Transform;
		CollisionActor collisionActor = new CollisionActor
		{
			Position = new WorldPosition(),
			Orientation = new WolvenKit.RED4.Types.Quaternion
			{
				I = transform.Rotation.X,
				J = transform.Rotation.Y,
				K = transform.Rotation.Z,
				R = transform.Rotation.W
			},
			Scale = V3(transform.Scale)
		};
		collisionActor.Position.X = transform.Position.X;
		collisionActor.Position.Y = transform.Position.Y;
		collisionActor.Position.Z = transform.Position.Z;
		int[] array = new int[6];
		System.Numerics.Vector3 value = System.Numerics.Vector3.Zero;
		foreach (NCWE.Core.CollisionShape shape in authoredCollision.Shapes)
		{
			WolvenKit.RED4.Archive.Buffer.CollisionShape collisionShape = (shape.IsMesh ? ((WolvenKit.RED4.Archive.Buffer.CollisionShape)new CollisionShapeMesh
			{
				Hash = shape.MeshHash
			}) : ((WolvenKit.RED4.Archive.Buffer.CollisionShape)new CollisionShapeSimple
			{
				Size = V3(shape.Size)
			}));
			WolvenKit.RED4.Archive.Buffer.CollisionShape collisionShape2 = collisionShape;
			collisionShape2.ShapeType = shape.Kind switch
			{
				CollisionShapeKind.Box => Enums.physicsShapeType.Box, 
				CollisionShapeKind.Sphere => Enums.physicsShapeType.Sphere, 
				CollisionShapeKind.Capsule => Enums.physicsShapeType.Capsule, 
				CollisionShapeKind.ConvexMesh => Enums.physicsShapeType.ConvexMesh, 
				_ => Enums.physicsShapeType.TriangleMesh, 
			};
			collisionShape.Position = V3(shape.Position);
			collisionShape.Rotation = new WolvenKit.RED4.Types.Quaternion
			{
				I = shape.Rotation.X,
				J = shape.Rotation.Y,
				K = shape.Rotation.Z,
				R = shape.Rotation.W
			};
			collisionShape.Preset = shape.Preset;
			collisionShape.ProxyType = Enums.physicsProxyType.CharacterObstacle;
			collisionShape.Materials.Add((shape.Material.Length > 0) ? shape.Material : "default_material.physmat");
			collisionActor.Shapes.Add(collisionShape);
			array[(int)shape.Kind]++;
			System.Numerics.Vector3 vector = (shape.IsMesh ? new System.Numerics.Vector3(1f) : shape.HalfExtents);
			value = System.Numerics.Vector3.Max(value, (System.Numerics.Vector3.Abs(shape.Position) + new System.Numerics.Vector3(vector.Length())) * System.Numerics.Vector3.Abs(transform.Scale));
		}
		CollisionBuffer collisionBuffer = new CollisionBuffer();
		collisionBuffer.Actors.Add(collisionActor);
		worldCollisionNode worldCollisionNode2 = new worldCollisionNode
		{
			CompiledData = new DataBuffer
			{
				Data = collisionBuffer
			},
			DebugName = authoredCollision.Name,
			Lod = (byte)1,
			ResourceVersion = (byte)2,
			SectorHash = ((authoredCollision.CookedSector != 0L) ? authoredCollision.CookedSector : FNV1A64HashAlgorithm.HashString($"ncwe:{project:N}:collision:{authoredCollision.Id}")),
			Extents = V4(value.X, value.Y, value.Z, 0f),
			StaticCollisionShapeCategories = new worldStaticCollisionShapeCategories_CollisionNode()
		};
		worldCollisionNode2.CompiledData.Buffer.Parent = worldCollisionNode2;
		int[] array2 = new int[2] { 0, 3 };
		foreach (int index in array2)
		{
			for (int j = 0; j < array.Length && j < worldCollisionNode2.StaticCollisionShapeCategories.Arr[index].Count; j++)
			{
				worldCollisionNode2.StaticCollisionShapeCategories.Arr[index][j] = (ushort)array[j];
			}
		}
		reach = MathF.Max(2f, value.Length());
		return worldCollisionNode2;
	}

	private static worldBendedMeshNode BendedRoad(AuthoredRoadSegment road, CResourceAsyncReference<CMesh> mesh)
	{
		CArray<CMatrix> cArray = new CArray<CMatrix>();
		foreach (Matrix4x4 frame in road.Frames)
		{
			cArray.Add(new CMatrix
			{
				X = V4(frame.M11, frame.M12, frame.M13, frame.M14),
				Y = V4(frame.M21, frame.M22, frame.M23, frame.M24),
				Z = V4(frame.M31, frame.M32, frame.M33, frame.M34),
				W = V4(frame.M41, frame.M42, frame.M43, frame.M44)
			});
		}
		if (road.Cable)
		{
			return new worldCableMeshNode
			{
				Mesh = mesh,
				MeshAppearance = road.Mesh.Appearance,
				DebugName = road.Name,
				DeformationData = cArray,
				DeformedBox = new Box
				{
					Min = V4(road.DeformedBox.Min.X, road.DeformedBox.Min.Y, road.DeformedBox.Min.Z, 1f),
					Max = V4(road.DeformedBox.Max.X, road.DeformedBox.Max.Y, road.DeformedBox.Max.Z, 1f)
				},
				IsBendedRoad = false,
				CastShadows = Enums.shadowsShadowCastingMode.Always,
				CastLocalShadows = Enums.shadowsShadowCastingMode.Always,
				NavigationSetting = new NavGenNavigationSetting
				{
					NavmeshImpact = Enums.NavGenNavmeshImpact.Blocking
				},
				Version = (byte)1,
				CableLength = road.Length,
				CableRadius = CableBending.RadiusOf(road.Mesh.Path)
			};
		}
		return new worldBendedMeshNode
		{
			Mesh = mesh,
			MeshAppearance = road.Mesh.Appearance,
			DebugName = road.Name,
			DeformationData = cArray,
			DeformedBox = new Box
			{
				Min = V4(road.DeformedBox.Min),
				Max = V4(road.DeformedBox.Max)
			},
			IsBendedRoad = true,
			CastShadows = Enums.shadowsShadowCastingMode.Always,
			CastLocalShadows = Enums.shadowsShadowCastingMode.Always,
			NavigationSetting = new NavGenNavigationSetting
			{
				NavmeshImpact = Enums.NavGenNavmeshImpact.Road
			},
			Version = (byte)1
		};
	}

	internal static PackedWorld Pack(string gameDirectory, GeneratedWorld world, string rawDirectory, string archivePath, CancellationToken cancellation, IReadOnlyCollection<CookedFile>? extraFiles = null)
	{
		OodleBootstrap.LoadFromGame(gameDirectory);
		ExportLogger exportLogger = new ExportLogger();
		Dictionary<ulong, (GeneratedResource, byte[])> dictionary = new Dictionary<ulong, (GeneratedResource, byte[])>();
		foreach (CookedFile item in extraFiles ?? Array.Empty<CookedFile>())
		{
			cancellation.ThrowIfCancellationRequested();
			ulong key = FNV1A64HashAlgorithm.HashString(item.Path);
			if (dictionary.ContainsKey(key))
			{
				continue;
			}
			using (MemoryStream input = new MemoryStream(item.Bytes))
			{
				using CR2WReader cR2WReader = new CR2WReader(input);
				bool flag = cR2WReader.ReadFile(out CR2WFile file) != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError;
				if (!flag)
				{
					RedBaseClass redBaseClass = file?.RootChunk;
					bool flag2 = ((redBaseClass is CMesh || redBaseClass is CBitmapTexture || redBaseClass is CMaterialInstance || redBaseClass is CParticleSystem || redBaseClass is worldEffect || redBaseClass is worldTrafficPersistentResource || redBaseClass is worldTrafficPersistentLanePolygonResource || redBaseClass is worldTrafficPersistentLaneConnectionsResource || redBaseClass is worldTrafficPersistentSpatialResource || redBaseClass is worldFoliageCompiledResource || redBaseClass is worldStreamingSector || redBaseClass is animAnimSet || redBaseClass is animAnimGraph || redBaseClass is entEntityTemplate) ? true : false);
					flag = !flag2;
				}
				if (flag || (file.RootChunk is worldStreamingSector worldStreamingSector2 && !item.Path.StartsWith("base\\worlds\\03_night_city\\_compiled\\default\\navigation_", StringComparison.OrdinalIgnoreCase) && (!item.Path.Equals("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector", StringComparison.OrdinalIgnoreCase) || !worldStreamingSector2.Nodes.Any((CHandle<worldNode> n) => n.Chunk is worldCommunityRegistryNode))))
				{
					throw new InvalidDataException("A generated resource is invalid: " + item.Path);
				}
				file.Dispose();
			}
			string path = Path.Combine(rawDirectory, item.Path);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, item.Bytes);
			dictionary.Add(key, (new GeneratedResource(item.Path, new CR2WFile()), item.Bytes));
		}
		GeneratedResource[] resources = world.Resources;
		foreach (GeneratedResource generatedResource in resources)
		{
			cancellation.ThrowIfCancellationRequested();
			using MemoryStream memoryStream = new MemoryStream();
			using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true)
			{
				LoggerService = exportLogger
			})
			{
				cR2WWriter.WriteFile(generatedResource.File);
			}
			byte[] array = memoryStream.ToArray();
			VerifyResource(generatedResource, array);
			string path2 = Path.Combine(rawDirectory, generatedResource.Path);
			Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllBytes(path2, array);
			dictionary.Add(FNV1A64HashAlgorithm.HashString(generatedResource.Path), (generatedResource, array));
		}
		cancellation.ThrowIfCancellationRequested();
		using (FileStream fileStream = new FileStream(archivePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
		{
			if (!new ArchiveWriter(new HashService(autoLoad: false), exportLogger).WriteArchive(new DirectoryInfo(rawDirectory), fileStream))
			{
				throw new InvalidDataException("WolvenKit could not pack the generated world archive.");
			}
			fileStream.Flush(flushToDisk: true);
		}
		WolvenKit.RED4.Archive.IO.EFileReadErrorCodes eFileReadErrorCodes = new ArchiveReader().ReadArchive(archivePath, new HashService(autoLoad: false), out Archive ar);
		if (eFileReadErrorCodes != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError)
		{
			ar?.Dispose();
			throw new InvalidDataException($"Generated archive could not be read: {eFileReadErrorCodes}");
		}
		using (ar)
		{
			if (!ar.Files.Keys.Order().SequenceEqual(dictionary.Keys.Order()))
			{
				throw new InvalidDataException("Generated archive contains missing or unexpected resources.");
			}
			foreach (var (key2, gameFile2) in ar.Files)
			{
				cancellation.ThrowIfCancellationRequested();
				using MemoryStream memoryStream2 = new MemoryStream();
				gameFile2.Extract(memoryStream2);
				if (!((ReadOnlySpan<byte>)memoryStream2.ToArray().AsSpan()).SequenceEqual((ReadOnlySpan<byte>)dictionary[key2].Item2))
				{
					throw new InvalidDataException("Packed resource differs: " + dictionary[key2].Item1.Path);
				}
			}
		}
		return new PackedWorld(dictionary.Select((KeyValuePair<ulong, (GeneratedResource Resource, byte[] Bytes)> e) => new PackedResource(e.Value.Resource.Path, e.Key, Convert.ToHexString(SHA256.HashData(e.Value.Bytes)), e.Value.Bytes.Length)).ToArray(), world.Objects, exportLogger.Messages.ToArray());
	}

	private static void VerifyResource(GeneratedResource original, byte[] bytes)
	{
		using MemoryStream input = new MemoryStream(bytes);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		WolvenKit.RED4.Archive.IO.EFileReadErrorCodes eFileReadErrorCodes = cR2WReader.ReadFile(out CR2WFile file);
		if (eFileReadErrorCodes != WolvenKit.RED4.Archive.IO.EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException($"Generated CR2W read failed: {eFileReadErrorCodes}");
		}
		using (file)
		{
			if (original.File.RootChunk is worldStreamingSector worldStreamingSector2)
			{
				if (!(file.RootChunk is worldStreamingSector worldStreamingSector3) || (int)worldStreamingSector3.Version != (int)worldStreamingSector2.Version || worldStreamingSector3.Nodes.Count != worldStreamingSector2.Nodes.Count || !(worldStreamingSector3.NodeData.Buffer.Data is worldNodeDataBuffer worldNodeDataBuffer2) || worldNodeDataBuffer2.Count != ((worldNodeDataBuffer)worldStreamingSector2.NodeData.Buffer.Data).Count)
				{
					throw new InvalidDataException("Generated sector lost node definitions or placement data.");
				}
				ResourceIdentity source = new ResourceIdentity(1uL, original.Path, "roundtrip");
				SectorSnapshot sectorSnapshot = SectorReader.Convert(worldStreamingSector2, source, (ulong _) => (ArchiveResource?)null);
				SectorSnapshot sectorSnapshot2 = SectorReader.Convert(worldStreamingSector3, source, (ulong _) => (ArchiveResource?)null);
				if (!sectorSnapshot.Placements.SequenceEqual(sectorSnapshot2.Placements))
				{
					throw new InvalidDataException("Generated sector placements changed during serialization.");
				}
				if (sectorSnapshot.CollisionActors.Length != sectorSnapshot2.CollisionActors.Length || sectorSnapshot.CollisionActors.Zip(sectorSnapshot2.CollisionActors).Any(((CollisionActorRecord First, CollisionActorRecord Second) p) => p.First.Shapes.Length != p.Second.Shapes.Length || System.Numerics.Vector3.Distance(p.First.Transform.Position, p.Second.Transform.Position) > 0.01f))
				{
					throw new InvalidDataException("Generated collision changed during serialization.");
				}
				return;
			}
			if (original.File.RootChunk is worldStreamingBlock worldStreamingBlock2)
			{
				if (!(file.RootChunk is worldStreamingBlock worldStreamingBlock3) || worldStreamingBlock3.Descriptors.Count != worldStreamingBlock2.Descriptors.Count)
				{
					throw new InvalidDataException("Generated block lost its sector descriptors.");
				}
				for (int num = 0; num < worldStreamingBlock2.Descriptors.Count; num++)
				{
					worldStreamingSectorDescriptor worldStreamingSectorDescriptor2 = worldStreamingBlock3.Descriptors[num];
					worldStreamingSectorDescriptor worldStreamingSectorDescriptor3 = worldStreamingBlock2.Descriptors[num];
					if (!worldStreamingSectorDescriptor2.Data.Equals(worldStreamingSectorDescriptor3.Data) || !worldStreamingSectorDescriptor2.StreamingBox.Equals(worldStreamingSectorDescriptor3.StreamingBox) || (uint)worldStreamingSectorDescriptor2.NumNodeRanges != (uint)worldStreamingSectorDescriptor3.NumNodeRanges || (byte)worldStreamingSectorDescriptor2.Level != (byte)worldStreamingSectorDescriptor3.Level || !worldStreamingSectorDescriptor2.Category.Equals(worldStreamingSectorDescriptor3.Category))
					{
						throw new InvalidDataException("Generated streaming descriptor changed during serialization.");
					}
				}
				return;
			}
			if (original.File.RootChunk is gameDeviceResource gameDeviceResource2)
			{
				if (file.RootChunk is gameDeviceResource gameDeviceResource3)
				{
					gameDeviceResourceData chunk = gameDeviceResource3.Data.Chunk;
					if (chunk != null)
					{
						gameDeviceResourceData chunk2 = gameDeviceResource2.Data.Chunk;
						if (chunk2 != null && chunk.Unk1.Count == chunk2.Unk1.Count && !chunk.Unk1.Zip(chunk2.Unk1).Any(((gameDeviceResourceData_Cls1 First, gameDeviceResourceData_Cls1 Second) p) => (ulong)p.First.Hash != (ulong)p.Second.Hash || p.First.ClassName != p.Second.ClassName || p.First.Children.Count != p.Second.Children.Count || p.First.Parents.Count != p.Second.Parents.Count))
						{
							return;
						}
					}
				}
				throw new InvalidDataException("Generated device graph changed during serialization.");
			}
			if (original.File.RootChunk is gamePersistentStateDataResource gamePersistentStateDataResource2)
			{
				if (!(file.RootChunk is gamePersistentStateDataResource gamePersistentStateDataResource3) || !(gamePersistentStateDataResource3.Buffer.Data is RedPackage redPackage) || !(gamePersistentStateDataResource2.Buffer.Data is RedPackage redPackage2) || redPackage.Chunks.Count != redPackage2.Chunks.Count || redPackage.Chunks.Zip(redPackage2.Chunks).Any(((RedBaseClass First, RedBaseClass Second) p) => p.First.GetType() != p.Second.GetType()))
				{
					throw new InvalidDataException("Generated persistent states changed during serialization.");
				}
				return;
			}
			if (original.File.RootChunk is JsonResource { Root: { Chunk: localizationPersistenceOnScreenEntries chunk3 } })
			{
				if (!(file.RootChunk is JsonResource { Root: { Chunk: localizationPersistenceOnScreenEntries chunk4 } }) || chunk4.Entries.Count != chunk3.Entries.Count || chunk4.Entries.Zip(chunk3.Entries).Any(((localizationPersistenceOnScreenEntry First, localizationPersistenceOnScreenEntry Second) p) => p.First.SecondaryKey != p.Second.SecondaryKey || p.First.FemaleVariant != p.Second.FemaleVariant))
				{
					throw new InvalidDataException("Generated floor names changed during serialization.");
				}
				return;
			}
			throw new NotSupportedException("Only authored sectors, their block and the elevators' device patches may enter this package.");
		}
	}

	private static WolvenKit.RED4.Types.Vector3 V3(System.Numerics.Vector3 v)
	{
		return new WolvenKit.RED4.Types.Vector3
		{
			X = v.X,
			Y = v.Y,
			Z = v.Z
		};
	}

	private static WolvenKit.RED4.Types.Vector4 V4(System.Numerics.Vector3 v)
	{
		return new WolvenKit.RED4.Types.Vector4
		{
			X = v.X,
			Y = v.Y,
			Z = v.Z,
			W = 0f
		};
	}

	private static WolvenKit.RED4.Types.Vector4 V4(float x, float y, float z, float w)
	{
		return new WolvenKit.RED4.Types.Vector4
		{
			X = x,
			Y = y,
			Z = z,
			W = w
		};
	}
}
