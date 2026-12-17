// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Formats.CustomMeshes;
using WolvenKit.RED4.Types;

namespace NCWE.Export;

public static class JunctionExport
{
	public static async Task<JunctionExportResult> BuildAsync(ProjectData project, GameArchiveIndex index, ExportTracker tracker, CancellationToken cancellation)
	{
		IProgress<string> progress = tracker.Text;
		List<JunctionRoad> inputs = new List<JunctionRoad>();
		Dictionary<ulong, RoadProfile> profiles = new Dictionary<ulong, RoadProfile>();
		List<RoadDefinition> joining = project.Changes.Roads.Values.Where((RoadDefinition r) => r.Joins).OrderBy((RoadDefinition r) => r.Id, StringComparer.Ordinal).ToList();
		foreach (RoadDefinition road in joining)
		{
			List<JunctionRoad> list = inputs;
			string id = road.Id;
			ImmutableArray<System.Numerics.Vector3> points = road.Points;
			RoadProfile? roadProfile = await ProfileOf(road.Template);
			string id2 = id;
			if (!roadProfile.HasValue)
			{
				throw new FileNotFoundException("Road type is not present in this archive profile: " + road.Template.Path);
			}
			list.Add(new JunctionRoad(id2, points, roadProfile.GetValueOrDefault())
			{
				Style = await Task.Run(() => JunctionStyle.Of(index.StreetLayers(road.Template.Hash)), cancellation)
			});
		}
		if (joining.Count > 0)
		{
			progress?.Report("Finding the game's roads the project's roads meet...");
			List<SourcePlacement> placements = await GamePlacementsNear(index, joining, tracker, cancellation);
			HashSet<string> excluded = project.Changes.Roads.Values.SelectMany((RoadDefinition r) => r.Replaces).Concat(from e in project.Changes.Modified
				where e.Value.Deleted || e.Value.Transform.HasValue
				select e.Key).ToHashSet(StringComparer.Ordinal);
			foreach (MeshReference item in (from p in placements.Where((SourcePlacement p) =>
				{
					if (!p.Deformation.IsDefaultOrEmpty)
					{
						MeshReference mesh2 = p.Mesh;
						if ((object)mesh2 != null)
						{
							return RoadBending.IsRoadPiece(mesh2.Path);
						}
					}
					return false;
				})
				select p.Mesh).DistinctBy((MeshReference m) => m.Hash))
			{
				await ProfileOf(item);
			}
			inputs.AddRange(GameRoadPieces.Near(placements, joining, excluded, (MeshReference type) => (!profiles.TryGetValue(type.Hash, out var value)) ? ((RoadProfile?)null) : new RoadProfile?(value)));
		}
		JunctionPlan plan = ((inputs.Count == 0) ? JunctionPlan.Empty : RoadJunctions.Find(inputs));
		List<CookedFile> files = new List<CookedFile>();
		List<PreparedNode> nodes = new List<PreparedNode>();
		List<AuthoredCollision> collisions = new List<AuthoredCollision>();
		if (plan.Junctions.Length == 0)
		{
			return new JunctionExportResult(plan, files, nodes, collisions);
		}
		string work = Path.Combine(Path.GetTempPath(), "ncwe-junctions", Guid.NewGuid().ToString("N"));
		tracker.More(plan.Junctions.Length);
		try
		{
			int n = 0;
			foreach (Junction junction in plan.Junctions)
			{
				cancellation.ThrowIfCancellationRequested();
				n++;
				tracker.Item(string.Join(" × ", junction.Arms.Select((JunctionArm a) => (!project.Changes.Roads.TryGetValue(a.RoadId, out RoadDefinition value)) ? null : value.Name).OfType<string>().Distinct()), $"Building junction {n} of {plan.Junctions.Length}...");
				RoadJunctions.JunctionMesh mesh = RoadJunctions.Mesh(junction);
				string id3 = Id(project.Id, junction.Key);
				string id = $"Junction {n}";
				CustomGeometry geometry = Geometry(mesh, junction.Center);
				CustomMeshInfo info = new CustomMeshInfo(id3, id)
				{
					Materials = ImmutableCollectionsMarshal.AsImmutableArray(RoadJunctions.Materials.Select(((string Name, string Setup, string Mask) m, int part) => new CustomMaterial(m.Name)
					{
						Kind = CustomMaterialKind.Multilayer,
						MultilayerSetup = junction.Style[part].Setup,
						MultilayerMask = junction.Style[part].Mask
					}).ToArray()),
					Bounds = geometry.Bounds,
					Vertices = geometry.Submeshes.Sum((CustomSubmesh s) => s.Positions.Length),
					Triangles = geometry.Submeshes.Sum((CustomSubmesh s) => s.TriangleCount),
					Submeshes = geometry.Submeshes.Length
				};
				List<CookedFile> list2 = files;
				list2.AddRange(await Task.Run(() => CustomMeshCooker.Cook(info, geometry, work, index, Path.Combine(work, id3), null, cancellation), cancellation));
				PlacementTransform transform = PlacementTransform.Identity with
				{
					Position = junction.Center
				};
				worldStaticMeshNode node = new worldStaticMeshNode
				{
					Mesh = new CResourceAsyncReference<CMesh>(info.MeshPath),
					MeshAppearance = "default",
					DebugName = id
				};
				nodes.Add(new PreparedNode("junction-" + id3, node, transform, null, mesh.Bounds));
				int num = 0;
				foreach (CollisionShape[] item2 in mesh.Collision.Select((CollisionShape s) => s with
				{
					Position = s.Position - junction.Center
				}).Chunk(64))
				{
					collisions.Add(new AuthoredCollision($"c:junction-{id3}-{num++:D2}", id + " collision", transform, ImmutableCollectionsMarshal.AsImmutableArray(item2.ToArray())));
				}
			}
		}
		finally
		{
			try
			{
				if (Directory.Exists(work))
				{
					Directory.Delete(work, recursive: true);
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
		return new JunctionExportResult(plan, files, nodes, collisions);
		async Task<RoadProfile?> ProfileOf(MeshReference type)
		{
			if (profiles.TryGetValue(type.Hash, out var value))
			{
				return value;
			}
			ArchiveResource resource = index.Find(type.Hash);
			if ((object)resource == null)
			{
				return null;
			}
			MeshAsset template = await index.ReadMeshConcurrentAsync(resource.Hash, cancellation, long.MaxValue, 268435456L);
			return profiles[type.Hash] = RoadProfile.Of(template, RoadBending.AxisOf(resource.Path));
		}
	}

	private static async Task<List<SourcePlacement>> GamePlacementsNear(GameArchiveIndex index, IReadOnlyList<RoadDefinition> roads, ExportTracker tracker, CancellationToken cancellation)
	{
		ArchiveResource archiveResource = index.Worlds.FirstOrDefault((ArchiveResource w) => w.Path.EndsWith("\\03_night_city.streamingworld", StringComparison.OrdinalIgnoreCase));
		if ((object)archiveResource == null)
		{
			return new List<SourcePlacement>();
		}
		SectorSpatialIndex sectorSpatialIndex = new SectorSpatialIndex((await index.LoadWorldCatalogAsync(archiveResource.Hash, null, cancellation)).Descriptors);
		HashSet<ulong> hashSet = new HashSet<ulong>();
		foreach (RoadDefinition road in roads)
		{
			System.Numerics.Vector3[] array = RoadSpline.Sample(road.Points, 30f);
			foreach (System.Numerics.Vector3 gamePosition in array)
			{
				foreach (StreamingDescriptor candidate in sectorSpatialIndex.Query(gamePosition, 60f, 4000).Candidates)
				{
					if (candidate.Level <= 1)
					{
						hashSet.Add(candidate.Sector.Hash);
					}
				}
			}
		}
		List<SourcePlacement> placements = new List<SourcePlacement>();
		tracker.More(hashSet.Count);
		foreach (ulong item in hashSet.Order())
		{
			tracker.Item(Path.GetFileNameWithoutExtension(index.Find(item)?.Path ?? item.ToString("x16")));
			List<SourcePlacement> list = placements;
			list.AddRange((await index.LoadSectorAsync(item, cancellation, 268435456L)).Placements);
		}
		return placements;
	}

	internal static string Id(Guid project, string key)
	{
		ulong value = CustomMeshInfo.Fnv1a64($"{project:N}:{key}");
		return $"j_{value:x16}";
	}

	internal static CustomGeometry Geometry(RoadJunctions.JunctionMesh mesh, System.Numerics.Vector3 center)
	{
		ImmutableArray<CustomSubmesh>.Builder builder = ImmutableArray.CreateBuilder<CustomSubmesh>();
		List<uint>[] array = new List<uint>[3] { mesh.Asphalt, mesh.Sidewalk, mesh.Curb };
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i].Count == 0)
			{
				continue;
			}
			Dictionary<uint, uint> dictionary = new Dictionary<uint, uint>();
			List<System.Numerics.Vector3> list = new List<System.Numerics.Vector3>();
			List<System.Numerics.Vector3> list2 = new List<System.Numerics.Vector3>();
			List<System.Numerics.Vector2> list3 = new List<System.Numerics.Vector2>();
			uint[] array2 = new uint[array[i].Count];
			for (int j = 0; j < array2.Length; j++)
			{
				uint num = array[i][j];
				if (!dictionary.TryGetValue(num, out var value))
				{
					value = (dictionary[num] = (uint)list.Count);
					list.Add(Coordinates.GameToView(mesh.Positions[(int)num] - center));
					list2.Add(System.Numerics.Vector3.Normalize(Coordinates.GameToView(mesh.Normals[(int)num])));
					list3.Add(mesh.Uv[(int)num]);
				}
				array2[j] = value;
			}
			builder.Add(new CustomSubmesh(i, list.ToArray(), list2.ToArray(), Tangents(list, list2, list3, array2), list3.ToArray(), array2));
		}
		return new CustomGeometry(builder.ToImmutable());
	}

	private static System.Numerics.Vector4[] Tangents(List<System.Numerics.Vector3> positions, List<System.Numerics.Vector3> normals, List<System.Numerics.Vector2> uvs, uint[] indices)
	{
		System.Numerics.Vector3[] array = new System.Numerics.Vector3[positions.Count];
		System.Numerics.Vector3[] array2 = new System.Numerics.Vector3[positions.Count];
		for (int i = 0; i + 2 < indices.Length; i += 3)
		{
			int num = (int)indices[i];
			int num2 = (int)indices[i + 1];
			int num3 = (int)indices[i + 2];
			System.Numerics.Vector3 vector = positions[num2] - positions[num];
			System.Numerics.Vector3 vector2 = positions[num3] - positions[num];
			System.Numerics.Vector2 vector3 = uvs[num2] - uvs[num];
			System.Numerics.Vector2 vector4 = uvs[num3] - uvs[num];
			float num4 = vector3.X * vector4.Y - vector4.X * vector3.Y;
			if (!(MathF.Abs(num4) < 1E-12f))
			{
				float num5 = 1f / num4;
				System.Numerics.Vector3 vector5 = (vector * vector4.Y - vector2 * vector3.Y) * num5;
				System.Numerics.Vector3 vector6 = (vector2 * vector3.X - vector * vector4.X) * num5;
				InlineArray3<int> buffer = default;
				buffer[0] = num;
				buffer[1] = num2;
				buffer[2] = num3;
				ReadOnlySpan<int> readOnlySpan = buffer;
				for (int j = 0; j < readOnlySpan.Length; j++)
				{
					int num6 = readOnlySpan[j];
					array[num6] += vector5;
					array2[num6] += vector6;
				}
			}
		}
		System.Numerics.Vector4[] array3 = new System.Numerics.Vector4[positions.Count];
		for (int k = 0; k < array3.Length; k++)
		{
			System.Numerics.Vector3 vector7 = normals[k];
			System.Numerics.Vector3 value = array[k] - vector7 * System.Numerics.Vector3.Dot(vector7, array[k]);
			if (value.LengthSquared() < 1E-12f)
			{
				value = System.Numerics.Vector3.Cross(vector7, (MathF.Abs(vector7.Y) < 0.9f) ? System.Numerics.Vector3.UnitY : System.Numerics.Vector3.UnitX);
			}
			value = System.Numerics.Vector3.Normalize(value);
			float w = ((!(System.Numerics.Vector3.Dot(System.Numerics.Vector3.Cross(vector7, value), array2[k]) < 0f)) ? 1 : (-1));
			array3[k] = new System.Numerics.Vector4(value, w);
		}
		return array3;
	}
}
