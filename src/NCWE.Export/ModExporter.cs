// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Core.MeshEditing;
using NCWE.Core.Navigation;
using NCWE.Core.Terrain;
using NCWE.Formats;
using NCWE.Formats.CustomDecals;
using NCWE.Formats.CustomMeshes;
using NCWE.Formats.Fx;
using NCWE.Formats.MeshEditing;
using NCWE.Formats.Navigation;
using NCWE.Formats.Terrain;
using NCWE.Formats.Traffic;
using WolvenKit.Common.FNV1A;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Export;

public static class ModExporter
{
	internal static IEnumerable<AuthoredCollision> RoadCollisionActors(RoadDefinition road, int segment, System.Numerics.Vector3 origin, ImmutableArray<CollisionShape> shapes)
	{
		string id = (road.Id.StartsWith("r:", StringComparison.Ordinal) ? road.Id.Substring(2) : road.Id);
		int n = 0;
		foreach (CollisionShape[] item in shapes.Chunk(64))
		{
			yield return new AuthoredCollision($"c:road-{id}-{segment:D4}-{n++:D2}", $"{road.Name} {segment + 1} collision", PlacementTransform.Identity with
			{
				Position = origin
			}, ImmutableCollectionsMarshal.AsImmutableArray(item.ToArray()));
		}
	}

	public static ExportTracker Plan(ProjectData project, GameArchiveIndex index, IProgress<ExportProgress>? stages, IProgress<string>? text)
	{
		ulong[] array = project.Changes.Added.Values.Select((AuthoredPlacement a) => a.Mesh.Hash).Distinct().ToArray();
		int num = array.Count(index.IsCustom);
		int count = project.Changes.Roads.Count;
		int num2 = project.Changes.Terrain?.Count ?? 0;
		int num3 = project.Changes.Roads.Values.Count((RoadDefinition r) => (object)r.Ground != null);
		int num4 = project.Changes.Elevators?.Count ?? 0;
		int num5 = project.Changes.Elements.Values.Count((AuthoredElement e) => e.Properties.Kind != ElementKind.CustomSound);
		int num6 = project.Changes.NavTiles?.Count ?? 0;
		bool flag = project.Changes.Added.Count + count + num5 + project.Changes.Collisions.Count + num4 + num2 + (project.Changes.Traffic?.Count ?? 0) + project.Changes.CrowdProfiles.Count + num6 > 0;
		return new ExportTracker(stages, text).Plan("sources", "Checking the edited game sectors", 0.3 * (double)project.Sources.Count).Plan("junctions", "Building the road junctions", project.Changes.Roads.Values.Any((RoadDefinition r) => r.Joins) ? 10 : 0).Plan("terrain", "Shaping the terrain", (num2 + num3 > 0) ? (3.0 + 1.5 * (double)(num2 + num3)) : 0.0)
			.Plan("roads", "Bending the roads", 0.6 * (double)count)
			.Plan("elements", "Preparing lights, effects and other elements", 0.05 * (double)num5)
			.Plan("elevators", "Building the elevators", 0.6 * (double)num4)
			.Plan("zones", "Building the gameplay zones", 0.2 * (double)project.Changes.Elements.Values.Count((AuthoredElement e) => e.Properties.Kind == ElementKind.Zone))
			.Plan("meshes", "Checking the added meshes", 0.15 * (double)(array.Length - num))
			.Plan("custom", "Cooking the custom meshes", 4 * num)
			.Plan("decals", "Cooking your decals", 0.6 * (double)DecalsUsed(project).Count)
			.Plan("vfx", "Cooking your effects", 1.5 * (double)VfxUsed(project).Count)
			.Plan("meshedit", "Cooking the edited meshes", 3 * project.Changes.Added.Values.Count((AuthoredPlacement a) => (object)a.MeshEdit != null))
			.Plan("materials", "Writing the materials and the meshes wearing them", (double)project.Changes.Added.Values.Count((AuthoredPlacement a) => !a.Materials.IsDefaultOrEmpty) * 0.5 + (double)(project.Changes.Materials?.Count ?? 0) * 0.5)
			.Plan("traffic", "Writing the traffic lanes", ((project.Changes.Traffic?.Count ?? 0) > 0) ? 8 : 0)
			.Plan("navigation", "Writing the navigation", (num6 > 0) ? (2.0 + 0.3 * (double)num6) : 0.0)
			.Plan("archive", "Writing and checking the archive", flag ? (3.0 + 0.01 * (double)(project.Changes.Added.Count + num5 + 5 * count)) : 0.0)
			.Plan("finish", "Writing the manifest", 0.5);
	}

	internal static IReadOnlyList<string> DecalsUsed(ProjectData project)
	{
		return (from e in project.Changes.Elements.Values
			where e.Properties.Kind == ElementKind.Decal && CustomDecalPaths.IsCustom(e.Properties.Resource)
			select e.Properties.Resource.ToLowerInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
	}

	internal static IReadOnlyList<string> VfxUsed(ProjectData project)
	{
		return (from e in project.Changes.Elements.Values.Where((AuthoredElement e) =>
			{
				ElementKind kind = e.Properties.Kind;
				return (uint)(kind - 1) <= 1u && VfxPaths.IsCustom(e.Properties.Resource);
			})
			select VfxPaths.IdOf(e.Properties.Resource)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
	}

	public static async Task<ExportResult> ExportAsync(ProjectData project, GameArchiveIndex index, string outputDirectory, IProgress<string>? progress = null, CancellationToken cancellation = default(CancellationToken), ExportTracker? tracker = null, IReadOnlyCollection<string>? libraryEffects = null)
	{
		EditorDocument.ValidateProject(project);
		bool hasNif = project.Changes.Elements.Values.Any((AuthoredElement e) => e.Properties.Kind == ElementKind.NativeInteraction);
		if (hasNif)
		{
			NifProjectFormat.Export(project);
		}
		string root = Path.GetFullPath(outputDirectory);
		if (IsWithin(root, index.GameDirectory))
		{
			throw new InvalidOperationException("Choose an export folder outside the game installation.");
		}
		if (tracker == null)
		{
			tracker = Plan(project, index, null, progress);
		}
		progress = tracker.Text;
		Dictionary<ulong, SectorSnapshot> current = new Dictionary<ulong, SectorSnapshot>();
		tracker.Begin("sources", project.Sources.Count);
		foreach (ResourceIdentity item3 in project.Sources.Values.OrderBy((ResourceIdentity s) => s.Hash))
		{
			tracker.Item(Path.GetFileNameWithoutExtension(item3.Path), "Validating source: " + item3.Path);
			Dictionary<ulong, SectorSnapshot> dictionary = current;
			ulong hash = item3.Hash;
			dictionary.Add(hash, await index.LoadSectorAsync(item3.Hash, cancellation, 268435456L));
		}
		AuthoredElement[] gameElements = project.Changes.Elements.Values.Where((AuthoredElement e) =>
		{
			ElementKind kind = e.Properties.Kind;
			bool flag3 = ((kind == ElementKind.CustomSound || kind == ElementKind.NativeInteraction) ? true : false);
			return !flag3;
		}).OrderBy((AuthoredElement e) => e.Id, StringComparer.Ordinal).ToArray();
		ElevatorDefinition[] elevators = (project.Changes.Elevators ?? ImmutableDictionary<string, ElevatorDefinition>.Empty).Values.OrderBy((ElevatorDefinition e) => e.Id, StringComparer.Ordinal).ToArray();
		TerrainExport terrain = null;
		tracker.Begin("junctions");
		JunctionExportResult junctions = await JunctionExport.BuildAsync(project, index, tracker, cancellation);
		List<TerrainShape> shapes = new List<TerrainShape>();
		foreach (RoadDefinition road in project.Changes.Roads.Values.Where((RoadDefinition r) => (object)r.Ground != null && !r.IsCable).OrderBy((RoadDefinition r) => r.Id, StringComparer.Ordinal))
		{
			ArchiveResource resource = index.Find(road.Template.Hash) ?? throw new FileNotFoundException("Road type is not present in this archive profile: " + road.Template.Path);
			TerrainShape terrainShape = RoadGround.Of(road, RoadBending.HalfWidth(await index.ReadMeshConcurrentAsync(resource.Hash, cancellation, long.MaxValue, 268435456L), RoadBending.AxisOf(resource.Path)));
			if (terrainShape != null)
			{
				shapes.Add(terrainShape);
			}
		}
		shapes.AddRange(RoadJunctions.Grounds(junctions.Plan, project.Changes.Roads));
		ImmutableDictionary<string, TerrainCellData> immutableDictionary = project.Changes.Terrain ?? ImmutableDictionary<string, TerrainCellData>.Empty;
		if (immutableDictionary.Count > 0 || shapes.Count > 0)
		{
			int num = immutableDictionary.Keys.Concat(from p in shapes.SelectMany((TerrainShape s) => s.Line)
				select TerrainCell.At(p.X, p.Y).ToString()).Distinct().Count();
			tracker.Begin("terrain", 2 * num + 4, "", estimated: true);
			progress?.Report($"Building the terrain ({immutableDictionary.Count} cells, {shapes.Count} roads shaping it)...");
			terrain = await TerrainExporter.BuildAsync(index, project.Id, immutableDictionary, tracker.Messages(), cancellation, shapes);
		}
		int num2 = terrain?.Nodes.Count ?? 0;
		string block = ((project.Changes.Added.Count == 0 && project.Changes.Roads.Count == 0 && gameElements.Length == 0 && project.Changes.Collisions.Count == 0 && elevators.Length == 0 && num2 == 0) ? null : WorldResourceWriter.BlockPath(project.Id));
		string texts = ((elevators.Length == 0) ? null : ElevatorNodes.TextsPath(project.Id));
		bool flag = gameElements.Any((AuthoredElement e) =>
		{
			ZoneSettings zone = e.Properties.Zone;
			return (object)zone != null && zone.Kind == ZoneKind.Security;
		});
		Dictionary<string, string> patches = ((elevators.Length == 0 && !flag) ? null : new Dictionary<string, string>
		{
			[ElevatorNodes.DevicesPath(project.Id)] = "base\\worlds\\03_night_city\\_compiled\\default\\03_night_city.devices",
			[ElevatorNodes.StatesPath(project.Id)] = "base\\worlds\\03_night_city\\_compiled\\default\\03_night_city.psrep"
		});
		string configuration = null;
		List<string> configurationWarnings = new List<string>();
		bool flag2 = libraryEffects != null && libraryEffects.Count > 0 && block == null && project.Changes.Modified.Count == 0 && (object)terrain == null && (project.Changes.Traffic?.Count ?? 0) == 0 && (project.Changes.NavTiles?.Count ?? 0) == 0 && !hasNif;
		if (block != null || project.Changes.Modified.Count > 0 || (terrain?.Deletions.Count ?? 0) > 0 || (!hasNif && !flag2 && (project.Changes.Traffic?.Count ?? 0) == 0 && (project.Changes.NavTiles?.Count ?? 0) == 0 && (object)terrain == null))
		{
			ImmutableArray<ProxyCorrection> immutableArray = await ProxyCorrections.ComputeAsync(project, index, cancellation);
			configuration = ArchiveXlConfiguration.Build(project, current, block, patches, texts, terrain?.Deletions, immutableArray, configurationWarnings);
		}
		Dictionary<ulong, ExportMeshInfo> meshes = new Dictionary<ulong, ExportMeshInfo>();
		List<AuthoredRoadSegment> segments = new List<AuthoredRoadSegment>();
		List<AuthoredCollision> collisions = project.Changes.Collisions.Values.OrderBy((AuthoredCollision c) => c.Id, StringComparer.Ordinal).ToList();
		collisions.AddRange(junctions.Collisions);
		tracker.Begin("roads", project.Changes.Roads.Count);
		foreach (RoadDefinition road in project.Changes.Roads.Values.OrderBy((RoadDefinition r) => r.Id, StringComparer.Ordinal))
		{
			tracker.Item(road.Name, (road.IsCable ? "Hanging cable: " : "Bending road: ") + road.Name);
			ArchiveResource resource = index.Find(road.Template.Hash) ?? throw new FileNotFoundException("Road type is not present in this archive profile: " + road.Template.Path);
			RoadRig rig = index.ReadRoadRig(resource.Hash) ?? throw new NotSupportedException(road.IsCable ? $"Cable \"{road.Name}\": {Path.GetFileName(resource.Path)} is not a tube the game can hang." : $"Road \"{road.Name}\": {Path.GetFileName(resource.Path)} is not rigged for bending. Choose a road type with game textures.");
			MeshAsset meshAsset = await index.ReadMeshConcurrentAsync(resource.Hash, cancellation, long.MaxValue, 268435456L);
			if (road.IsCable)
			{
				if (!rig.Cable)
				{
					throw new NotSupportedException($"Cable \"{road.Name}\": {Path.GetFileName(resource.Path)} is not a tube the game can hang.");
				}
				List<AuthoredRoadSegment> list = new List<AuthoredRoadSegment>();
				foreach (RoadSegment item4 in RoadBuilder.Build(road, rig.Length, rig.Bones))
				{
					ImmutableArray<Matrix4x4> immutableArray2 = CableBending.Frames(item4.Frames);
					Bounds3 deformedBox = Bounds3.From(from v in CableBending.Deform(meshAsset, immutableArray2, road.Name, rig.Thickness).Parts.SelectMany((MeshPart p) => p.Vertices.ToArray())
						select Coordinates.ViewToGame(v.Position));
					list.Add(new AuthoredRoadSegment($"{road.Id}:{item4.Index:D4}", $"{road.Name} {item4.Index + 1}", road.Template with
					{
						Path = resource.Path
					}, item4.Origin, immutableArray2, deformedBox)
					{
						Cable = true,
						Length = item4.Length
					});
				}
				if (list.Count > 0)
				{
					Bounds3 whole = Bounds3.From(list.SelectMany((AuthoredRoadSegment s) => new System.Numerics.Vector3[2]
					{
						s.Origin + s.DeformedBox.Min,
						s.Origin + s.DeformedBox.Max
					}));
					float reach = MathF.Max(120f, (float)Math.PI * whole.Size.Length());
					segments.AddRange(list.Select((AuthoredRoadSegment s) => s with
					{
						StreamingDistance = MathF.Min(10000f, reach + System.Numerics.Vector3.Distance(s.Origin, whole.Center))
					}));
				}
				meshes.TryAdd(road.Template.Hash, new ExportMeshInfo(road.Template with
				{
					Path = resource.Path
				}, meshAsset.Bounds, meshAsset.SourceHash, meshAsset.SourceArchive));
				continue;
			}
			RoadBending.Axis axis = RoadBending.AxisOf(resource.Path);
			foreach (RoadSegment item5 in RoadBuilder.Build(road, rig.Length, rig.Bones, junctions.Plan.GapsOf(road.Id)))
			{
				MeshAsset meshAsset2 = RoadBending.Deform(meshAsset, item5.Frames, road.Name, axis);
				Bounds3 deformedBox2 = Bounds3.From(from v in meshAsset2.Parts.SelectMany((MeshPart p) => p.Vertices.ToArray())
					select Coordinates.ViewToGame(v.Position));
				segments.Add(new AuthoredRoadSegment($"{road.Id}:{item5.Index:D4}", $"{road.Name} {item5.Index + 1}", road.Template with
				{
					Path = resource.Path
				}, item5.Origin, item5.Frames, deformedBox2));
				collisions.AddRange(RoadCollisionActors(road, item5.Index, item5.Origin, RoadCollision.Shapes(meshAsset2, item5.Frames)));
			}
			meshes.TryAdd(road.Template.Hash, new ExportMeshInfo(road.Template with
			{
				Path = resource.Path
			}, meshAsset.Bounds, meshAsset.SourceHash, meshAsset.SourceArchive));
		}
		List<(AuthoredElement, worldNode?, entEntityTemplate?)> elements = new List<(AuthoredElement, worldNode, entEntityTemplate)>();
		tracker.Begin("elements", gameElements.Length);
		AuthoredElement[] array = gameElements;
		foreach (AuthoredElement authoredElement in array)
		{
			tracker.Item(authoredElement.Name, "Preparing element: " + authoredElement.Name);
			if (authoredElement.Properties.Resource.Length > 0 && (object)index.Find(FNV1A64HashAlgorithm.HashString(authoredElement.Properties.Resource.ToLowerInvariant())) == null)
			{
				ICustomVfxSource? vfx = index.Vfx;
				if (vfx == null || !vfx.Has(authoredElement.Properties.Resource))
				{
					string message = (CustomDecalPaths.IsCustom(authoredElement.Properties.Resource) ? ("Decal \"" + authoredElement.Name + "\": its picture is no longer in your decal bank. Give it another decal, or delete it.") : (VfxPaths.IsCustom(authoredElement.Properties.Resource) ? ("Effect \"" + authoredElement.Name + "\": it is no longer in your VFX library. Give it another effect, or delete it.") : $"Element \"{authoredElement.Name}\": {authoredElement.Properties.Resource} is not in this archive profile."));
					throw new FileNotFoundException(message);
				}
			}
			List<(AuthoredElement, worldNode?, entEntityTemplate?)> list2 = elements;
			SourceAnchor template = authoredElement.Template;
			list2.Add((authoredElement, ((object)template != null) ? index.ReadTemplateNode(template) : null, (authoredElement.Properties.Kind == ElementKind.Door) ? index.ReadEntityTemplate(FNV1A64HashAlgorithm.HashString(authoredElement.Properties.Resource)) : null));
		}
		List<ElevatorExport> elevatorExports = new List<ElevatorExport>();
		tracker.Begin("elevators", elevators.Length);
		ElevatorDefinition[] array2 = elevators;
		foreach (ElevatorDefinition elevatorDefinition in array2)
		{
			tracker.Item(elevatorDefinition.Name, "Building elevator: " + elevatorDefinition.Name);
			elevatorExports.Add(ElevatorNodes.Build(project.Id, elevatorDefinition, (string value6) => index.ReadEntityTemplate(FNV1A64HashAlgorithm.HashString(value6))));
		}
		collisions.AddRange(elevatorExports.Select((ElevatorExport x) => x.Shaft).OfType<AuthoredCollision>());
		List<ZoneExport> zoneExports = new List<ZoneExport>();
		(AuthoredElement, worldNode, entEntityTemplate)[] array3 = elements.Where(((AuthoredElement, worldNode, entEntityTemplate) e) => e.Item1.Properties.Kind == ElementKind.Zone).ToArray();
		tracker.Begin("zones", array3.Length);
		Dictionary<ulong, DeviceEntry> graph;
		if (array3.Length != 0)
		{
			graph = null;
			(AuthoredElement, worldNode, entEntityTemplate)[] array4 = array3;
			for (int num3 = 0; num3 < array4.Length; num3++)
			{
				var (element, template2, _) = array4[num3];
				tracker.Item(element.Name, "Building zone: " + element.Name);
				SourceAnchor template3 = element.Template;
				ulong num4 = (((object)template3 != null && !element.Replaces.IsDefaultOrEmpty && element.Replaces.Contains(template3.ObjectId) && current.TryGetValue(element.Template.Sector.Hash, out SectorSnapshot value)) ? (value.Placements.FirstOrDefault((SourcePlacement p) => p.Source.PlacementIndex == element.Template.PlacementIndex && p.Source.NodeIndex == element.Template.NodeIndex)?.QuestPrefabRef ?? 0) : 0);
				zoneExports.Add(ZoneNodes.Build(project.Id, element, template2, num4, (string value6) => index.ReadEntityTemplate(FNV1A64HashAlgorithm.HashString(value6)), Device, (num4 != 0L) ? index.ReadNodeReference(element.Template) : null));
			}
			Dictionary<ulong, ulong> dictionary2 = (from z in zoneExports
				where z.Replaces.HasValue
				group z by z.Replaces.Value.Old).ToDictionary((IGrouping<ulong, ZoneExport> g) => g.Key, (IGrouping<ulong, ZoneExport> g) => g.First().Replaces.Value.New);
			if (dictionary2.Count > 0)
			{
				zoneExports.Add(new ZoneExport(ImmutableArray<PreparedNode>.Empty, ImmutableCollectionsMarshal.AsImmutableArray(ZoneNodes.Rewire(dictionary2, Device).ToArray()), ImmutableArray<PersistentEntry>.Empty));
			}
		}
		PopulationExport population = await Task.Run(() => PopulationRegistryExport.Build(index, project, current, elements.Where(((AuthoredElement, worldNode, entEntityTemplate) e) => e.Item2 != null).ToDictionary(((AuthoredElement, worldNode, entEntityTemplate) e) => e.Item1.Id, ((AuthoredElement, worldNode, entEntityTemplate) e) => e.Item2)), cancellation);
		PreparedNode[] prepared = elevatorExports.SelectMany((ElevatorExport x) => x.Nodes).Concat(zoneExports.SelectMany((ZoneExport z) => z.Nodes)).Concat(population.Nodes)
			.Concat(terrain?.Nodes ?? Array.Empty<PreparedNode>())
			.Concat(junctions.Nodes)
			.ToArray();
		DeviceEntry[] array5 = zoneExports.SelectMany((ZoneExport z) => z.Devices).ToArray();
		GeneratedResource[] array6;
		if (elevatorExports.Count != 0 || array5.Length != 0)
		{
			List<GeneratedResource> first = new List<GeneratedResource>
			{
				new GeneratedResource(ElevatorNodes.DevicesPath(project.Id), ElevatorNodes.DeviceResource(elevatorExports.SelectMany((ElevatorExport x) => x.Devices).Concat(array5))),
				new GeneratedResource(ElevatorNodes.StatesPath(project.Id), ElevatorNodes.StateResource(elevatorExports.SelectMany((ElevatorExport x) => x.States).Concat(zoneExports.SelectMany((ZoneExport z) => z.States))))
			};
			IEnumerable<GeneratedResource> second;
			if (elevatorExports.Count != 0)
			{
				IEnumerable<GeneratedResource> enumerable = new _003C_003Ez__ReadOnlySingleElementList<GeneratedResource>(new GeneratedResource(ElevatorNodes.TextsPath(project.Id), ElevatorNodes.TextResource(elevatorExports.SelectMany((ElevatorExport x) => x.Texts))));
				second = enumerable;
			}
			else
			{
				IEnumerable<GeneratedResource> enumerable = Array.Empty<GeneratedResource>();
				second = enumerable;
			}
			array6 = first.Concat(second).ToArray();
		}
		else
		{
			array6 = Array.Empty<GeneratedResource>();
		}
		GeneratedResource[] deviceResources = array6;
		Dictionary<string, worldNode> objectTemplates = new Dictionary<string, worldNode>(StringComparer.Ordinal);
		foreach (AuthoredPlacement item6 in project.Changes.Added.Values.Where((AuthoredPlacement a) => (object)a.Template != null))
		{
			objectTemplates[item6.Id] = index.ReadTemplateNode(item6.Template);
		}
		tracker.Begin("meshes", (from a in project.Changes.Added.Values
			select a.Mesh.Hash into h
			where !meshes.ContainsKey(h) && !index.IsCustom(h)
			select h).Distinct().Count());
		foreach (AuthoredPlacement item in project.Changes.Added.Values.OrderBy((AuthoredPlacement o) => o.Id, StringComparer.Ordinal))
		{
			if (!meshes.ContainsKey(item.Mesh.Hash))
			{
				if (!index.IsCustom(item.Mesh.Hash))
				{
					tracker.Item(Path.GetFileNameWithoutExtension(item.Mesh.Path), "Validating added mesh: " + item.Mesh.Path);
				}
				ArchiveResource resource = index.Find(item.Mesh.Hash) ?? throw new FileNotFoundException("Added mesh is not present in this archive profile: " + item.Mesh.Path);
				MeshAsset meshAsset3 = await index.LoadMeshAsync(resource.Hash, cancellation, long.MaxValue, 268435456L, allowSkinned: true);
				meshes.Add(item.Mesh.Hash, new ExportMeshInfo(item.Mesh with
				{
					Path = resource.Path
				}, meshAsset3.Bounds, meshAsset3.SourceHash, meshAsset3.SourceArchive));
			}
		}
		List<CookedFile> customFiles = new List<CookedFile>();
		ulong[] array7 = project.Changes.Added.Values.Select((AuthoredPlacement a) => a.Mesh.Hash).Distinct().Order()
			.Where(index.IsCustom)
			.ToArray();
		tracker.Begin("custom", array7.Length);
		ulong[] array8 = array7;
		for (int num5 = 0; num5 < array8.Length; num5++)
		{
			ulong hash2 = array8[num5];
			string text = index.Find(hash2)?.Path;
			tracker.Item(project.Changes.Added.Values.FirstOrDefault((AuthoredPlacement a) => a.Mesh.Hash == hash2)?.Name ?? Path.GetFileNameWithoutExtension(text ?? hash2.ToString()), "Building custom mesh: " + (text ?? hash2.ToString()));
			List<CookedFile> list3 = customFiles;
			list3.AddRange(await Task.Run(() => index.Custom.Cook(hash2, index, progress, cancellation), cancellation));
		}
		IReadOnlyList<string> decalPaths = DecalsUsed(project);
		tracker.Begin("decals", decalPaths.Count);
		foreach (string path in decalPaths)
		{
			tracker.Item(Path.GetFileNameWithoutExtension(path), "Cooking decal: " + path);
			ICustomDecalSource decals = index.Decals ?? throw new FileNotFoundException("The decal bank is not available: " + path);
			List<CookedFile> list3 = customFiles;
			list3.AddRange(await Task.Run(() => decals.Cook(path, cancellation), cancellation));
		}
		string[] array9 = VfxUsed(project).Concat(libraryEffects ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
			.ToArray();
		tracker.Begin("vfx", array9.Length);
		HashSet<string> vfxTextures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] array10 = array9;
		foreach (string id in array10)
		{
			tracker.Item(id, "Cooking effect: " + id);
			ICustomVfxSource vfx2 = index.Vfx ?? throw new FileNotFoundException("The VFX library is not available: " + id);
			List<string> notes = new List<string>();
			IReadOnlyList<CookedFile> source = await Task.Run(() => vfx2.Cook(VfxPaths.Effect(id), notes), cancellation);
			customFiles.AddRange(source.Where((CookedFile f) => !f.Path.EndsWith(".xbm", StringComparison.OrdinalIgnoreCase) || vfxTextures.Add(f.Path)));
			foreach (string item7 in notes)
			{
				progress?.Report("Effect " + id + ": " + item7);
			}
		}
		AuthoredPlacement[] exported = project.Changes.Added.Values.ToArray();
		Dictionary<string, (MeshReference Reference, byte[] Bytes)> editedFiles = new Dictionary<string, (MeshReference, byte[])>(StringComparer.OrdinalIgnoreCase);
		tracker.Begin("meshedit", exported.Count((AuthoredPlacement a) => (object)a.MeshEdit != null));
		for (int num5 = 0; num5 < exported.Length; num5++)
		{
			AuthoredPlacement item2 = exported[num5];
			MeshEditDefinition edit = item2.MeshEdit;
			if ((object)edit == null)
			{
				continue;
			}
			tracker.Item(item2.Name, "Cooking edited mesh: " + item2.Name);
			string sourcePath = index.Find(item2.Mesh.Hash)?.Path ?? throw new FileNotFoundException("Edited mesh is not present in this archive profile: " + item2.Mesh.Path);
			string path2 = MeshEdits.ExportPath(project.Id, edit, sourcePath);
			if (!editedFiles.TryGetValue(path2, out (MeshReference, byte[]) value2))
			{
				EditableSource source2 = await Task.Run(() => index.ReadEditableMesh(item2.Mesh.Hash, allLods: false, cancellation), cancellation);
				string sourceFingerprint = edit.SourceFingerprint;
				if (sourceFingerprint != null && sourceFingerprint.Length > 0 && !string.Equals(sourceFingerprint, source2.Fingerprint, StringComparison.OrdinalIgnoreCase))
				{
					progress?.Report("\"" + item2.Name + "\": the game's mesh changed since it was edited (a game update): check the edit in the editor.");
				}
				EditableMesh result = MeshEditor.Apply(source2.Mesh, MeshEdits.Ops(edit));
				string identity = edit.Id + ":" + MeshEdits.Signature(edit);
				byte[] array11 = await Task.Run(() => EditedMeshCooker.Cook(index, source2.Path, result, Path.Combine(Path.GetTempPath(), "ncwe-meshedit"), identity), cancellation);
				MeshReference meshReference = new MeshReference(CustomMeshInfo.Fnv1a64(path2), path2);
				value2 = (meshReference, array11);
				editedFiles[path2] = value2;
				customFiles.Add(new CookedFile(path2, array11));
				if (!meshes.TryGetValue(item2.Mesh.Hash, out ExportMeshInfo value3))
				{
					throw new InvalidDataException("Mesh was not resolved: " + item2.Mesh.Path);
				}
				meshes[meshReference.Hash] = value3 with
				{
					Reference = meshReference,
					ViewBounds = result.Bounds
				};
			}
			exported[num5] = item2 with
			{
				Mesh = value2.Item1 with
				{
					Appearance = item2.Mesh.Appearance
				}
			};
		}
		AuthoredPlacement[] array12 = exported.Where((AuthoredPlacement a) => !a.Materials.IsDefaultOrEmpty).ToArray();
		ProjectMaterial[] array13 = (from key3 in (from s in array12.SelectMany((AuthoredPlacement a) => a.Materials)
				select s.Material).Distinct(StringComparer.Ordinal)
			select project.Changes.Materials[key3]).ToArray();
		tracker.Begin("materials", array13.Length + array12.Length);
		ProjectMaterial[] array14 = array13;
		foreach (ProjectMaterial material in array14)
		{
			tracker.Item(material.Name, "Writing material: " + material.Name);
			List<CookedFile> list3 = customFiles;
			list3.AddRange(await Task.Run(() => ProjectMaterialCooker.Cook(project.Id, material, index.MaterialStore, cancellation), cancellation));
		}
		Dictionary<string, MeshReference> variants = new Dictionary<string, MeshReference>(StringComparer.OrdinalIgnoreCase);
		for (int num5 = 0; num5 < exported.Length; num5++)
		{
			AuthoredPlacement item = exported[num5];
			if (item.Materials.IsDefaultOrEmpty)
			{
				continue;
			}
			tracker.Item(item.Name, "Dressing mesh: " + item.Name);
			string path2 = MaterialPaths.Variant(project.Id, item.Mesh, item.Materials);
			if (!variants.TryGetValue(path2, out MeshReference value4))
			{
				Dictionary<string, string> slots = item.Materials.ToDictionary((SlotMaterial s) => s.Slot, (SlotMaterial s) => MaterialPaths.Instance(project.Id, project.Changes.Materials[s.Material]), StringComparer.Ordinal);
				MeshReference baseMesh = item.Mesh;
				byte[] array15 = ((!index.IsCustom(baseMesh.Hash) && !MeshEdits.IsEditedPath(baseMesh.Path)) ? (await Task.Run(() => index.MeshVariant(baseMesh.Hash, slots), cancellation)) : MaterialVariants.Write(customFiles.FirstOrDefault((CookedFile f) => string.Equals(f.Path, baseMesh.Path, StringComparison.OrdinalIgnoreCase))?.Bytes ?? throw new InvalidDataException("The custom or edited mesh of \"" + item.Name + "\" was not cooked."), slots));
				byte[] bytes = array15;
				customFiles.Add(new CookedFile(path2, bytes));
				value4 = (variants[path2] = new MeshReference(CustomMeshInfo.Fnv1a64(path2), path2));
				if (!meshes.TryGetValue(baseMesh.Hash, out ExportMeshInfo value5))
				{
					throw new InvalidDataException("Mesh was not resolved: " + baseMesh.Path);
				}
				meshes[value4.Hash] = value5 with
				{
					Reference = value4
				};
			}
			exported[num5] = item with
			{
				Mesh = value4 with
				{
					Appearance = item.Mesh.Appearance
				}
			};
		}
		if ((object)terrain != null)
		{
			customFiles.AddRange(terrain.Files);
		}
		customFiles.AddRange(junctions.Files);
		TrafficExportSummary traffic = null;
		customFiles.AddRange(population.Files);
		ImmutableDictionary<string, TrafficLaneEdit> traffic2 = project.Changes.Traffic;
		if (traffic2 != null && traffic2.Count > 0)
		{
			tracker.Begin("traffic");
			progress?.Report($"Writing traffic lanes ({traffic2.Count} changed)...");
			IReadOnlyDictionary<string, TrafficLaneEdit> resolvedLanes = CrowdProfiles.ResolveRoutes(traffic2, population.CrowdIndices);
			var (collection, trafficExportSummary) = await Task.Run(() => TrafficExporter.Build(index, resolvedLanes), cancellation);
			customFiles.AddRange(collection);
			traffic = trafficExportSummary;
		}
		NavigationExport navigation = null;
		ImmutableDictionary<string, NavTileData> navTiles = project.Changes.NavTiles;
		if (navTiles != null && navTiles.Count > 0)
		{
			tracker.Begin("navigation");
			progress?.Report($"Writing the navigation ({navTiles.Count} tiles)...");
			navigation = await Task.Run(() => NavigationExporter.Build(index, navTiles, cancellation), cancellation);
			customFiles.AddRange(navigation.Files);
			foreach (string item8 in navigation.Skipped)
			{
				progress?.Report("Navigation: " + item8);
			}
		}
		cancellation.ThrowIfCancellationRequested();
		Directory.CreateDirectory(root);
		string text2 = $"ncwe-{project.Id:N}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 8)}";
		string working = Path.Combine(root, text2 + ".partial");
		string destination = Path.Combine(root, text2);
		try
		{
			return await Write();
		}
		catch (OperationCanceledException)
		{
			try
			{
				if (Directory.Exists(working))
				{
					Directory.Delete(working, recursive: true);
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
			throw;
		}
		DeviceEntry? Device(ulong key3)
		{
			if (graph == null)
			{
				using CR2WFile cR2WFile = index.ReadFile("base\\worlds\\03_night_city\\_compiled\\default\\03_night_city.devices") ?? throw new FileNotFoundException("The world's device graph is missing: base\\worlds\\03_night_city\\_compiled\\default\\03_night_city.devices");
				graph = ZoneNodes.Graph((gameDeviceResource)cR2WFile.RootChunk);
			}
			return graph.GetValueOrDefault(key3);
		}
		async Task<ExportResult> Write()
		{
			string modDirectory = Path.Combine(working, "archive", "pc", "mod");
			Directory.CreateDirectory(modDirectory);
			string modName = $"ncwe_{project.Id:N}";
			PackedWorld packedWorld = null;
			tracker.Begin("archive");
			if (block != null)
			{
				progress?.Report("Writing and checking custom sectors and archive...");
				packedWorld = await index.PackAuthoredWorldAsync(project.Id, exported, meshes, Path.Combine(working, "generated"), Path.Combine(modDirectory, modName + ".archive"), cancellation, segments, elements, collisions.ToArray(), objectTemplates, customFiles, prepared, deviceResources);
			}
			else if (customFiles.Count > 0)
			{
				progress?.Report("Writing and checking the archive...");
				packedWorld = await index.PackFilesAsync(customFiles, Path.Combine(working, "generated"), Path.Combine(modDirectory, modName + ".archive"), cancellation);
			}
			tracker.Begin("finish");
			if (configuration != null)
			{
				File.WriteAllText(Path.Combine(modDirectory, modName + ".archive.xl"), configuration);
			}
			ProjectStorage.WriteAtomic(Path.Combine(working, "project.ncwe.json"), project);
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(Path.Combine(index.GameDirectory, "bin", "x64", "Cyberpunk2077.exe"));
			InlineArray5<string> buffer = default;
			buffer[0] = index.GameDirectory;
			buffer[1] = "red4ext";
			buffer[2] = "plugins";
			buffer[3] = "ArchiveXL";
			buffer[4] = "ArchiveXL.dll";
			string text3 = Path.Combine(buffer);
			string text4 = NifExporter.WritePackage(project, working);
			PackageFile[] files = (from text5 in Directory.EnumerateFiles(modDirectory).Concat((text4 == null) ? Array.Empty<string>() : new string[1] { text4 }).Order(StringComparer.Ordinal)
				select new PackageFile(Path.GetRelativePath(working, text5).Replace('\\', '/'), HashFile(text5), new FileInfo(text5).Length)).ToArray();
			Guid id2 = project.Id;
			string name = project.Name;
			DateTimeOffset utcNow = DateTimeOffset.UtcNow;
			string? gameFileVersion = versionInfo.FileVersion ?? "unknown";
			string? gameProductVersion = versionInfo.ProductVersion ?? "unknown";
			string archiveProfile = project.ArchiveProfile;
			string? installedArchiveXlVersion = (File.Exists(text3) ? FileVersionInfo.GetVersionInfo(text3).FileVersion : null);
			ResourceIdentity[] sourceBaselines = project.Sources.Values.OrderBy((ResourceIdentity s) => s.Hash).ToArray();
			ExportMeshInfo[] meshDependencies = (from m in meshes.Values
				where !MaterialPaths.IsMaterialPath(m.Reference.Path) && !MeshEdits.IsEditedPath(m.Reference.Path)
				orderby m.Reference.Hash
				select m).ToArray();
			int transformed = project.Changes.Modified.Values.Count((PlacementEdit e) => !e.Deleted && e.Transform.HasValue);
			int deleted = project.Changes.Modified.Values.Count((PlacementEdit e) => e.Deleted);
			int count = project.Changes.Added.Count;
			PackedWorld generatedWorld = packedWorld;
			List<string> list4 = new List<string>();
			list4.Add(hasNif ? "NIF interactions require Native Interactions Framework and its dependencies (CET, RED4ext, redscript, Codeware and ArchiveXL). Install the included bin/x64/plugins/cyber_engine_tweaks/mods/nativeInteractions/projects JSON as well as archive/pc/mod. Prop NodeRefs resolve after native export and game restart. Runtime interaction playback has not been verified by this export." : "No Native Interactions Framework project.");
			list4.Add("Only static visual meshes and the supported instanced mesh subset are patched. Collision, navigation, entities, quests and distant proxy representations are separate.");
			list4.Add("Archive profile: vanilla content. Expansion and mod overrides are excluded.");
			list4.Add("Revalidate this project against the current installation after a game update. ArchiveXL does not check NCWE source fingerprints.");
			list4.Add("Cyberpunk 2.5 sectors (version 68) cook their static meshes, decals, roads, cables and collision into one node per kind: an edit of a game object addresses its own placement in it. It needs the Open77 build of ArchiveXL 1.28.0 (https://github.com/Open2077/archive-xl/releases): the official one crashes on a deleted cooked placement and cannot edit cooked collision actors. A game collision shape is switched off only where its collision lists a No Collision preset.");
			list4.AddRange(configurationWarnings);
			list4.Add("CR2W and archive round trips passed; in-game appearance, streaming, travel and restart acceptance remain separate runtime checks.");
			list4.Add("Lights, particles, effects, sounds and decals are new nodes in the authored sectors; an edited game element is a copy of its node (all other properties kept) that replaces it.");
			list4.Add("Roads are bended road pieces (worldBendedMeshNode) with the game's own materials; the game road pieces they replace are removed. Where roads cross or one ends on another, they stop at a junction: a generated mesh (the game's asphalt, sidewalk and curb materials) with box collision. Traffic, navigation and road markings across junctions are not regenerated. Cables are the game's cable nodes (worldCableMeshNode), their tube hung along the curve in stretches of its length: no collision, no junctions, the game cables they replace removed.");
			list4.Add("Custom sounds are played by Open77 only: they are not in this archive (an Open77 export adds them to its resource).");
			list4.Add((decalPaths.Count == 0) ? "No custom decal." : $"Custom decals ({decalPaths.Count}): each is a material instance of the game's decal template (base\\materials\\decal.remt, or decal_emissive_color.mt for glowing ones) with its own texture, at ncwe\\decals\\.");
			list4.Add("Project materials are material instances (.mi) of this archive; a mesh wearing one is a copy of its mesh file (a variant) whose slots refer to it: the game's own meshes and materials are not changed.");
			list4.Add((editedFiles.Count == 0) ? "No mesh is edited in place." : $"Meshes edited in place ({editedFiles.Count}): each is a copy of the game's mesh file with the edited geometry (one level of detail, its materials and slots kept) at ncwe\\meshedit\\; the node drawing it is a copy of the game's node that replaces it. The game's cooked collision of that node stays (openings cut in a mesh are not opened in its collision: remove or replace it in the editor). In-game check pending.");
			list4.Add((elevators.Length == 0) ? "No elevator." : $"Elevators ({elevators.Length}): a lift (LiftDevice) per elevator, a call panel and a landing door per floor, floor markers and invisible shaft walls; their device graph and the lift's and call panels' states are merged into the world's .devices and .psrep (ArchiveXL resource patches, 1.20 or later); floor names are localization entries (every language). In-game check pending.");
			list4.Add(((object)terrain == null) ? "The terrain is the game's." : $"Terrain: {terrain.Summary.Cells} cells edited ({terrain.Summary.SculptedCells} sculpted, {terrain.Summary.PaintedCells} painted, {terrain.Summary.CutCells} cut open). Each edited cell's mesh replaces the game's own file (another mod replacing the same cells conflicts); {terrain.Summary.Collisions} collision height fields are replaced (deleted from their sector, an edited copy added){((terrain.Summary.CellsWithoutCollision > 0) ? $", {terrain.Summary.CellsWithoutCollision} cells had none to replace" : "")}; {terrain.Summary.Proxies} distant terrain meshes (seen beyond ~360 m) follow the heights and paint (holes stay closed there); {terrain.Summary.PlantsMoved} plants follow the ground and {terrain.Summary.PlantsRemoved} are removed (in holes or cleared) ({terrain.Summary.PlantNodes} plant nodes replaced). Objects on the ground follow it when you sculpt (they are edits of the project). Navigation (NPC and vehicle paths) is not regenerated.");
			list4.Add(((object)traffic == null) ? "Traffic lanes are the game's." : $"Traffic lanes: {traffic.Edited} edited, {traffic.Deleted} disabled, {traffic.Created} drawn ({traffic.Total} in all). The archive replaces the game's traffic files (all.traffic_persistent, all.lane_polygons, all.lane_connections, all.spatial_representation): another mod replacing them conflicts. Traffic collisions are not regenerated.");
			list4.Add(((object)navigation == null) ? "Navigation (where characters and vehicles find their way) is the game's: nothing is rebuilt around what the project adds, moves or removes." : $"Navigation: {navigation.Tiles + navigation.Added} tiles of the game's navigation mesh follow the project's navigation zones ({navigation.Added} new, {navigation.Removed} emptied), in {navigation.Files.Count} navigation sectors written whole at their own depot paths (another mod replacing the same sectors conflicts). Outside the zones the mesh is the game's. Links between two places (doors, ladders, jumps) are the game's own.{((navigation.Skipped.Count == 0) ? "" : (" Left out: " + string.Join("; ", navigation.Skipped) + "."))}");
			ExportManifest exportManifest = new ExportManifest(1, id2, name, utcNow, gameFileVersion, gameProductVersion, archiveProfile, "1.28.0", installedArchiveXlVersion, sourceBaselines, meshDependencies, transformed, deleted, count, files, generatedWorld, VerifiedInGame: false, list4.ToArray(), project.Changes.Roads.Count, segments.Count, project.Changes.Roads.Values.Sum((RoadDefinition r) => r.Replaces.Length), gameElements.Length, gameElements.Sum((AuthoredElement e) => e.Replaces.Length), junctions.Plan.Junctions.Length);
			File.WriteAllText(Path.Combine(working, "manifest.json"), JsonSerializer.Serialize(exportManifest, ProjectStorage.JsonOptions));
			File.WriteAllText(Path.Combine(working, "README.txt"), $"NCWE project: {project.Name}\nTarget: Cyberpunk 2077 {versionInfo.ProductVersion} / ArchiveXL {"1.28.0"} or later\n\n" + "Copy the exported archive and bin folders, when present, into the game directory. Keep the manifest and project for revalidation.\nNever replace another mod's files. Remove only the files listed in manifest.json to uninstall this export.\n\n" + string.Join("\n", exportManifest.Limitations));
			cancellation.ThrowIfCancellationRequested();
			Directory.Move(working, destination);
			tracker.Next("Export ready: " + destination);
			return new ExportResult(destination, Path.Combine(destination, "manifest.json"), exportManifest);
		}
	}

	public static string HashFile(string path)
	{
		using FileStream source = File.OpenRead(path);
		return Convert.ToHexString(SHA256.HashData(source));
	}

	internal static bool IsWithin(string path, string parent)
	{
		string relativePath = Path.GetRelativePath(Path.GetFullPath(parent), Path.GetFullPath(path));
		if (relativePath != ".." && !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
		{
			return !Path.IsPathRooted(relativePath);
		}
		return false;
	}
}
