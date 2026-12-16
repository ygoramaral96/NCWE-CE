using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using NCWE.Core.MeshEditing;
using NCWE.Core.Navigation;
using NCWE.Core.Terrain;

namespace NCWE.Core;

public sealed class EditorDocument
{
	private sealed record EditCommand(string Name, ChangeSet Before, ChangeSet After, ImmutableDictionary<ulong, ResourceIdentity> SourcesBefore, ImmutableDictionary<ulong, ResourceIdentity> SourcesAfter)
	{
		public ImmutableArray<string> SelectionBefore { get; init; } = ImmutableArray<string>.Empty;

		public ImmutableArray<string> SelectionAfter { get; init; } = ImmutableArray<string>.Empty;

		public bool SelectionOnly { get; init; }

		public EditCommand Rebased(ProjectDelta remote)
		{
			ProjectDelta skip = ProjectDelta.Between(new ProjectData(1, Guid.Empty, "", "", SourcesBefore, Before), new ProjectData(1, Guid.Empty, "", "", SourcesAfter, After));
			return this with
			{
				Before = remote.ApplyTo(Before, skip),
				After = remote.ApplyTo(After, skip),
				SourcesBefore = SourcesBefore.SetItems(remote.Sources),
				SourcesAfter = SourcesAfter.SetItems(remote.Sources)
			};
		}
	}

	private readonly Dictionary<ulong, SectorSnapshot> _resident = new Dictionary<ulong, SectorSnapshot>();

	private readonly Stack<EditCommand> _undo = new Stack<EditCommand>();

	private readonly Stack<EditCommand> _redo = new Stack<EditCommand>();

	private ChangeSet _savedChanges;

	private ImmutableDictionary<ulong, ResourceIdentity> _savedSources;

	private string _savedName;

	private ImmutableDictionary<ulong, ResourceIdentity> _explicitSources;

	private ChangeSet? _contentChanges;

	private string? _contentName;

	private long _content;

	private long _residency;

	private ProjectOutliner? _outlinerSectorsOf;

	private HashSet<ulong> _outlinerSectors = new HashSet<ulong>();

	private Dictionary<string, string[]>? _links;

	private object? _linksElements;

	private const float CollisionCell = 0.5f;

	private readonly Dictionary<(int, int, int), List<(ulong Sector, int Index)>> _actorCells = new Dictionary<(int, int, int), List<(ulong, int)>>();

	private readonly Dictionary<(int, int, int), List<(ulong Sector, int Index)>> _meshCells = new Dictionary<(int, int, int), List<(ulong, int)>>();

	private readonly Dictionary<(int, int, int), List<(ulong Sector, int Index)>> _occluderCells = new Dictionary<(int, int, int), List<(ulong, int)>>();

	private readonly Dictionary<ulong, ((int, int, int)[] Actors, (int, int, int)[] Meshes, (int, int, int)[] Occluders)> _sectorCells = new Dictionary<ulong, ((int, int, int)[], (int, int, int)[], (int, int, int)[])>();

	private readonly Dictionary<ulong, (SectorSnapshot Sector, Dictionary<string, SourcePlacement> Placements)> _placementIndex = new Dictionary<ulong, (SectorSnapshot, Dictionary<string, SourcePlacement>)>();

	private readonly Dictionary<ulong, (SectorSnapshot Sector, Dictionary<string, CollisionActorRecord> Actors)> _actorIndex = new Dictionary<ulong, (SectorSnapshot, Dictionary<string, CollisionActorRecord>)>();

	public const string NoCollisionPreset = "No Collision";

	public ProjectData Project { get; private set; }

	public ImmutableArray<string> Selection { get; private set; } = ImmutableArray<string>.Empty;

	public bool ReadOnly { get; set; }

	public IReadOnlyDictionary<ulong, SectorSnapshot> ResidentSectors => _resident;

	public bool IsDirty
	{
		get
		{
			if (!(Project.Changes != _savedChanges) && Project.Sources == _savedSources)
			{
				return Project.Name != _savedName;
			}
			return true;
		}
	}

	public bool CanUndo => _undo.Count > 0;

	public bool CanRedo => _redo.Count > 0;

	public string UndoName
	{
		get
		{
			if (!_undo.TryPeek(out EditCommand result))
			{
				return "";
			}
			return result.Name;
		}
	}

	public string RedoName
	{
		get
		{
			if (!_redo.TryPeek(out EditCommand result))
			{
				return "";
			}
			return result.Name;
		}
	}

	public long Revision { get; private set; }

	public long ContentRevision
	{
		get
		{
			if ((object)_contentChanges != Project.Changes || (object)_contentName != Project.Name)
			{
				_contentChanges = Project.Changes;
				_contentName = Project.Name;
				_content++;
			}
			return _content + _residency;
		}
	}

	public ImmutableDictionary<string, ElevatorDefinition> Elevators => Project.Changes.Elevators ?? ImmutableDictionary<string, ElevatorDefinition>.Empty;

	public ImmutableDictionary<string, TerrainCellData> Terrain => Project.Changes.Terrain ?? ImmutableDictionary<string, TerrainCellData>.Empty;

	public string? DefaultFolder { get; set; }

	public ImmutableDictionary<string, ProjectMaterial> Materials => Project.Changes.Materials ?? ImmutableDictionary<string, ProjectMaterial>.Empty;

	public IEnumerable<AuthoredPlacement> EditedMeshes => Project.Changes.Added.Values.Where((AuthoredPlacement a) => (object)a.MeshEdit != null);

	public ImmutableDictionary<string, NavZone> NavZones => Project.Changes.NavZones ?? ImmutableDictionary<string, NavZone>.Empty;

	public ImmutableDictionary<string, NavTileData> NavTiles => Project.Changes.NavTiles ?? ImmutableDictionary<string, NavTileData>.Empty;

	public ImmutableDictionary<string, ProjectNote> Notes => Project.Changes.Notes ?? ImmutableDictionary<string, ProjectNote>.Empty;

	public event Action<ProjectData, ProjectData, string>? Edited;

	public void UpdateCrowdProfile(CrowdProfile profile)
	{
		profile.Validated();
		Execute("Edit crowd profile", Project.Changes with
		{
			CrowdProfiles = Project.Changes.CrowdProfiles.SetItem(profile.Id, profile)
		});
	}

	public void RemoveCrowdProfile(string id)
	{
		if (Project.Changes.Traffic.Values.Any((TrafficLaneEdit e) => !e.Deleted && (e.State.Crowd?.Fragments.Any((CrowdLaneFragment f) => f.ProfileId == id) ?? false)))
		{
			throw new InvalidOperationException("This profile is assigned to a route. Assign another profile first.");
		}
		Execute("Remove crowd profile", Project.Changes with
		{
			CrowdProfiles = Project.Changes.CrowdProfiles.Remove(id)
		});
	}

	public void Select(IEnumerable<string> ids, bool recordHistory = true)
	{
		ImmutableArray<string> immutableArray = ids.Where((string id) => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToImmutableArray();
		if (!Selection.SequenceEqual(immutableArray))
		{
			EditCommand result;
			if (recordHistory)
			{
				_undo.Push(new EditCommand("Selection", Project.Changes, Project.Changes, Project.Sources, Project.Sources)
				{
					SelectionBefore = Selection,
					SelectionAfter = immutableArray,
					SelectionOnly = true
				});
				_redo.Clear();
			}
			else if (_undo.TryPeek(out result) && !result.SelectionOnly && _redo.Count == 0)
			{
				_undo.Pop();
				_undo.Push(result with
				{
					SelectionAfter = immutableArray
				});
			}
			Selection = immutableArray;
		}
	}

	private void RefuseWhenReadOnly()
	{
		if (ReadOnly)
		{
			throw new InvalidOperationException("You are a viewer in this collaboration session: you cannot edit.");
		}
	}

	private bool IsProjectSector(ulong hash)
	{
		if (Project.Sources.ContainsKey(hash))
		{
			return true;
		}
		ProjectOutliner outliner = Project.Changes.Outliner;
		if ((object)outliner != _outlinerSectorsOf)
		{
			_outlinerSectorsOf = outliner;
			_outlinerSectors = new HashSet<ulong>();
			if ((object)outliner != null)
			{
				foreach (string key in outliner.Entries.Keys)
				{
					if (key.Length > 19 && key[0] == 's' && key[1] == ':' && ulong.TryParse(key.AsSpan(2, 16), NumberStyles.HexNumber, null, out var result))
					{
						_outlinerSectors.Add(result);
					}
				}
			}
		}
		return _outlinerSectors.Contains(hash);
	}

	public EditorDocument(ProjectData project)
	{
		if (project.SchemaVersion != 1)
		{
			throw new InvalidDataException($"Unsupported NCWE project schema {project.SchemaVersion}.");
		}
		Project = project;
		_savedChanges = project.Changes;
		_savedSources = project.Sources;
		_savedName = project.Name;
		_explicitSources = project.Sources;
		ValidateProject(project);
	}

	public void Attach(SectorSnapshot sector, bool remember = true)
	{
		if (remember && !Project.Sources.ContainsKey(sector.Resource.Hash))
		{
			Project = Project with
			{
				Sources = Project.Sources.Add(sector.Resource.Hash, sector.Resource)
			};
		}
		if (remember)
		{
			_explicitSources = _explicitSources.SetItem(sector.Resource.Hash, Project.Sources[sector.Resource.Hash]);
		}
		RemoveCells(sector.Resource.Hash);
		_resident[sector.Resource.Hash] = sector;
		AddCells(sector);
		Revision++;
		_links = null;
		if (IsProjectSector(sector.Resource.Hash))
		{
			_residency++;
		}
	}

	public void Evict(ulong sectorHash)
	{
		RemoveCells(sectorHash);
		_resident.Remove(sectorHash);
		_placementIndex.Remove(sectorHash);
		_actorIndex.Remove(sectorHash);
		Revision++;
		_links = null;
		if (IsProjectSector(sectorHash))
		{
			_residency++;
		}
	}

	public IReadOnlyList<string> LinkedTo(string id)
	{
		EnsureLinks();
		if (!_links.TryGetValue(id, out string[] value))
		{
			return Array.Empty<string>();
		}
		return value;
	}

	private void EnsureLinks()
	{
		if (_links == null || _linksElements != Project.Changes.Elements)
		{
			_links = BuildLinks();
			_linksElements = Project.Changes.Elements;
		}
	}

	private static (int, int, int) Cell(Vector3 p)
	{
		return ((int)MathF.Floor(p.X / 0.5f), (int)MathF.Floor(p.Y / 0.5f), (int)MathF.Floor(p.Z / 0.5f));
	}

	private void AddCells(SectorSnapshot sector)
	{
		ulong hash = sector.Resource.Hash;
		HashSet<(int, int, int)> hashSet = new HashSet<(int, int, int)>();
		HashSet<(int, int, int)> hashSet2 = new HashSet<(int, int, int)>();
		HashSet<(int, int, int)> hashSet3 = new HashSet<(int, int, int)>();
		for (int i = 0; i < sector.CollisionActors.Length; i++)
		{
			(int, int, int) tuple = Cell(sector.CollisionActors[i].Transform.Position);
			hashSet.Add(tuple);
			List<(ulong, int)> list3;
			if (!_actorCells.TryGetValue(tuple, out List<(ulong, int)> value))
			{
				List<(ulong, int)> list = (_actorCells[tuple] = new List<(ulong, int)>());
				list3 = list;
			}
			else
			{
				list3 = value;
			}
			list3.Add((hash, i));
		}
		for (int j = 0; j < sector.Placements.Length; j++)
		{
			SourcePlacement sourcePlacement = sector.Placements[j];
			if ((object)sourcePlacement.Mesh == null || sourcePlacement.Support == PlacementSupport.Unsupported)
			{
				continue;
			}
			(int, int, int) tuple2 = Cell(sourcePlacement.Transform.Position);
			if (sourcePlacement.OccluderNode)
			{
				hashSet3.Add(tuple2);
				List<(ulong, int)> list5;
				if (!_occluderCells.TryGetValue(tuple2, out List<(ulong, int)> value2))
				{
					List<(ulong, int)> list = (_occluderCells[tuple2] = new List<(ulong, int)>());
					list5 = list;
				}
				else
				{
					list5 = value2;
				}
				list5.Add((hash, j));
			}
			else
			{
				hashSet2.Add(tuple2);
				List<(ulong, int)> list7;
				if (!_meshCells.TryGetValue(tuple2, out List<(ulong, int)> value3))
				{
					List<(ulong, int)> list = (_meshCells[tuple2] = new List<(ulong, int)>());
					list7 = list;
				}
				else
				{
					list7 = value3;
				}
				list7.Add((hash, j));
			}
		}
		_sectorCells[hash] = (hashSet.ToArray(), hashSet2.ToArray(), hashSet3.ToArray());
	}

	private void RemoveCells(ulong hash)
	{
		if (_sectorCells.Remove(hash, out ((int, int, int)[], (int, int, int)[], (int, int, int)[]) value))
		{
			Remove(_actorCells, value.Item1, hash);
			Remove(_meshCells, value.Item2, hash);
			Remove(_occluderCells, value.Item3, hash);
		}
		static void Remove(Dictionary<(int, int, int), List<(ulong Sector, int Index)>> cells, (int, int, int)[] used, ulong sector)
		{
			foreach ((int, int, int) key in used)
			{
				if (cells.TryGetValue(key, out List<(ulong, int)> value2) && value2.RemoveAll(((ulong Sector, int Index) e) => e.Sector == sector) > 0 && value2.Count == 0)
				{
					cells.Remove(key);
				}
			}
		}
	}

	private bool IsNodeCopy(string id, out ImmutableArray<string> replaced)
	{
		replaced = ImmutableArray<string>.Empty;
		if (!id.StartsWith("a:", StringComparison.Ordinal) || !Project.Changes.Added.TryGetValue(id, out AuthoredPlacement value) || (object)value.Template == null)
		{
			return false;
		}
		replaced = value.Replaces;
		return true;
	}

	private Dictionary<string, string> NodeCopies()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (AuthoredPlacement value in Project.Changes.Added.Values)
		{
			if ((object)value.Template != null)
			{
				foreach (string replace in value.Replaces)
				{
					dictionary[replace] = value.Id;
				}
			}
		}
		return dictionary;
	}

	public IReadOnlyList<string> OccludersOf(string id)
	{
		if (IsNodeCopy(id, out ImmutableArray<string> replaced))
		{
			return replaced.SelectMany(OccludersOf).Distinct().ToArray();
		}
		SourcePlacement sourcePlacement = TryGetObject(id)?.Original;
		if ((object)sourcePlacement == null || (object)sourcePlacement.Mesh == null || sourcePlacement.IsCollisionActor || sourcePlacement.OccluderNode || sourcePlacement.Support == PlacementSupport.Unsupported)
		{
			return Array.Empty<string>();
		}
		List<string> list = new List<string>();
		foreach (var (key, num) in Near(_occluderCells, sourcePlacement.Transform.Position))
		{
			if (_resident.TryGetValue(key, out SectorSnapshot value) && num < value.Placements.Length && SameTransform(value.Placements[num].Transform, sourcePlacement.Transform))
			{
				list.Add(value.Placements[num].Id);
			}
		}
		return list;
	}

	public IReadOnlyList<string> AttachedCollisions(string id)
	{
		return (from c in Project.Changes.Collisions.Values
			where c.AttachedTo == id
			select c.Id).ToArray();
	}

	public IReadOnlyList<string> CollisionOf(string id)
	{
		if (IsNodeCopy(id, out ImmutableArray<string> replaced))
		{
			return replaced.SelectMany(CollisionOf).Distinct().ToArray();
		}
		SourcePlacement sourcePlacement = TryGetObject(id)?.Original;
		if ((object)sourcePlacement == null || (object)sourcePlacement.Mesh == null || sourcePlacement.IsCollisionActor || sourcePlacement.OccluderNode || sourcePlacement.Support == PlacementSupport.Unsupported)
		{
			return Array.Empty<string>();
		}
		List<string> list = new List<string>();
		foreach (var (key, num) in Near(_actorCells, sourcePlacement.Transform.Position))
		{
			if (_resident.TryGetValue(key, out SectorSnapshot value) && num < value.CollisionActors.Length)
			{
				CollisionActorRecord collisionActorRecord = value.CollisionActors[num];
				if (SameTransform(collisionActorRecord.Transform, sourcePlacement.Transform))
				{
					list.Add(value.CollisionPlacement(collisionActorRecord).Id);
				}
			}
		}
		return list;
	}

	private List<string> CollisionOwners(SourcePlacement actor)
	{
		List<string> list = new List<string>();
		foreach (var (key, num) in Near(_meshCells, actor.Transform.Position))
		{
			if (_resident.TryGetValue(key, out SectorSnapshot value) && num < value.Placements.Length && SameTransform(actor.Transform, value.Placements[num].Transform))
			{
				list.Add(value.Placements[num].Id);
			}
		}
		return list;
	}

	private static IEnumerable<(ulong Sector, int Index)> Near(Dictionary<(int, int, int), List<(ulong Sector, int Index)>> cells, Vector3 position)
	{
		(int, int, int) tuple = Cell(position);
		int x = tuple.Item1;
		int y = tuple.Item2;
		int z = tuple.Item3;
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dy = -1; dy <= 1; dy++)
			{
				for (int dz = -1; dz <= 1; dz++)
				{
					if (!cells.TryGetValue((x + dx, y + dy, z + dz), out List<(ulong, int)> value))
					{
						continue;
					}
					foreach (var item in value)
					{
						yield return item;
					}
				}
			}
		}
	}

	private static bool SameTransform(PlacementTransform a, PlacementTransform b)
	{
		if (Vector3.DistanceSquared(a.Position, b.Position) < 0.0001f && MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a.Rotation), Quaternion.Normalize(b.Rotation))) > 0.9995f)
		{
			return Vector3.Distance(a.Scale, b.Scale) < 0.002f * MathF.Max(1f, b.Scale.Length());
		}
		return false;
	}

	public int DeleteOrphanCollision()
	{
		Dictionary<string, string> copies = NodeCopies();
		string[] deleting = (from e in Project.Changes.Modified
			where e.Value.Deleted && !copies.ContainsKey(e.Key)
			select e.Key).ToArray();
		string[] array = (from id in WithCollision(deleting)
			where id.StartsWith("s:", StringComparison.Ordinal)
			select id).ToArray();
		if (array.Length == 0)
		{
			return 0;
		}
		ChangeSet changeSet = Project.Changes;
		string[] array2 = array;
		foreach (string text in array2)
		{
			ScenePlacement scenePlacement = RequireEditable(text);
			changeSet = changeSet with
			{
				Modified = changeSet.Modified.SetItem(text, new PlacementEdit(scenePlacement.Original.Source, null, Deleted: true))
			};
		}
		Execute((array.Length == 1) ? "Delete the collision of a deleted mesh" : $"Delete the collision of deleted meshes ({array.Length})", changeSet);
		return array.Length;
	}

	private IEnumerable<string> WithCollision(IReadOnlyCollection<string> deleting)
	{
		HashSet<string> set = new HashSet<string>(deleting, StringComparer.Ordinal);
		Dictionary<string, string> copies = NodeCopies();
		foreach (string id in deleting)
		{
			foreach (string item in CollisionOf(id).Concat(OccludersOf(id)))
			{
				if (set.Contains(item))
				{
					continue;
				}
				ScenePlacement scenePlacement = TryGetObject(item);
				if ((object)scenePlacement != null && !scenePlacement.Deleted && scenePlacement.CanEdit)
				{
					SourcePlacement original = scenePlacement.Original;
					if ((object)original != null && !CollisionOwners(original).Any(Standing))
					{
						set.Add(item);
						yield return item;
					}
				}
			}
			foreach (string item2 in AttachedCollisions(id))
			{
				if (set.Add(item2))
				{
					yield return item2;
				}
			}
		}
		bool Standing(string owner)
		{
			if (!set.Contains(owner))
			{
				ScenePlacement scenePlacement2 = TryGetObject(owner);
				if ((object)scenePlacement2 == null || scenePlacement2.Deleted)
				{
					if (copies.TryGetValue(owner, out string value))
					{
						return !set.Contains(value);
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	private Dictionary<string, string[]> BuildLinks()
	{
		Dictionary<ulong, List<string>> dictionary = new Dictionary<ulong, List<string>>();
		foreach (SectorSnapshot value4 in _resident.Values)
		{
			foreach (SourcePlacement placement in value4.Placements)
			{
				if (placement.ProxyOwner != 0L && placement.CanEdit)
				{
					List<string> list3;
					if (!dictionary.TryGetValue(placement.ProxyOwner, out var value))
					{
						List<string> list = (dictionary[placement.ProxyOwner] = new List<string>());
						list3 = list;
					}
					else
					{
						list3 = value;
					}
					list3.Add(placement.Id);
				}
			}
		}
		Dictionary<string, string[]> dictionary2 = new Dictionary<string, string[]>(StringComparer.Ordinal);
		if (dictionary.Count == 0)
		{
			return dictionary2;
		}
		Dictionary<ulong, List<string>> dictionary3 = dictionary.ToDictionary((KeyValuePair<ulong, List<string>> e) => e.Key, (KeyValuePair<ulong, List<string>> e) => new List<string>(e.Value));
		foreach (SectorSnapshot value5 in _resident.Values)
		{
			foreach (SourcePlacement placement2 in value5.Placements)
			{
				if (placement2.ProxyOwner == 0L && placement2.QuestPrefabRef != 0L && placement2.Source.InstanceIndex < 0 && placement2.CanEdit && dictionary3.TryGetValue(placement2.QuestPrefabRef, out var value2))
				{
					value2.Add(placement2.Id);
				}
			}
		}
		Dictionary<string, List<string>> dictionary4 = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		foreach (List<string> value6 in dictionary3.Values)
		{
			foreach (string item in value6)
			{
				dictionary4.TryAdd(item, value6);
			}
		}
		foreach (AuthoredElement value7 in Project.Changes.Elements.Values)
		{
			foreach (string replace in value7.Replaces)
			{
				if (dictionary4.TryGetValue(replace, out var value3) && !value3.Contains(value7.Id))
				{
					value3.Add(value7.Id);
				}
			}
		}
		foreach (List<string> value8 in dictionary3.Values)
		{
			foreach (string id in value8)
			{
				dictionary2[id] = value8.Where((string other) => other != id).Distinct().ToArray();
			}
		}
		return dictionary2;
	}

	private IReadOnlyDictionary<string, PlacementTransform> WithLinked(IReadOnlyDictionary<string, PlacementTransform> transforms)
	{
		Dictionary<string, PlacementTransform> dictionary = null;
		foreach (KeyValuePair<string, PlacementTransform> transform in transforms)
		{
			transform.Deconstruct(out var key, out var value);
			string id = key;
			PlacementTransform placementTransform = value;
			string[] array = LinkedTo(id).Concat(CollisionOf(id)).Concat(OccludersOf(id)).Concat(AttachedCollisions(id))
				.ToArray();
			if (array.Length == 0)
			{
				continue;
			}
			ScenePlacement scenePlacement = TryGetObject(id);
			if ((object)scenePlacement == null)
			{
				continue;
			}
			value = scenePlacement.Transform;
			Matrix4x4.Invert(value.GameMatrix, out var result);
			Matrix4x4 matrix4x = result * placementTransform.GameMatrix;
			string[] array2 = array;
			foreach (string text in array2)
			{
				if (transforms.ContainsKey(text) || (dictionary != null && dictionary.ContainsKey(text)))
				{
					continue;
				}
				ScenePlacement scenePlacement2 = TryGetObject(text);
				if ((object)scenePlacement2 == null || scenePlacement2.Deleted || !scenePlacement2.CanEdit)
				{
					continue;
				}
				PlacementTransform placementTransform2;
				try
				{
					placementTransform2 = PlacementTransform.FromGameMatrix(scenePlacement2.Transform.GameMatrix * matrix4x);
				}
				catch (InvalidDataException)
				{
					placementTransform2 = placementTransform;
				}
				Vector3 scale = placementTransform.Scale;
				value = scenePlacement.Transform;
				if (!(scale == value.Scale))
				{
					SourcePlacement? original = scenePlacement2.Original;
					if ((object)original == null || !original.IsCollisionActor)
					{
						goto IL_016b;
					}
				}
				value = placementTransform2 with
				{
					Scale = scenePlacement2.Transform.Scale
				};
				placementTransform2 = value;
				goto IL_016b;
				IL_016b:
				(dictionary ?? (dictionary = new Dictionary<string, PlacementTransform>(transforms)))[text] = placementTransform2;
			}
		}
		IReadOnlyDictionary<string, PlacementTransform> readOnlyDictionary = dictionary;
		return readOnlyDictionary ?? transforms;
	}

	private IEnumerable<string> WithLinked(IEnumerable<string> ids)
	{
		List<string> list = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (string id in ids)
		{
			if (hashSet.Add(id))
			{
				list.Add(id);
			}
			foreach (string item in LinkedTo(id))
			{
				ScenePlacement scenePlacement = TryGetObject(item);
				if ((object)scenePlacement != null && !scenePlacement.Deleted && scenePlacement.CanEdit && hashSet.Add(item))
				{
					list.Add(item);
				}
			}
		}
		return list;
	}

	public void MarkSaved()
	{
		_savedChanges = Project.Changes;
		_savedSources = Project.Sources;
		_savedName = Project.Name;
	}

	public void MarkSaved(ProjectData saved)
	{
		_savedChanges = saved.Changes;
		_savedSources = saved.Sources;
		_savedName = saved.Name;
	}

	public IEnumerable<ScenePlacement> Objects(bool includeDeleted = false)
	{
		foreach (SectorSnapshot value3 in _resident.Values)
		{
			bool mismatch = Project.Sources.TryGetValue(value3.Resource.Hash, out ResourceIdentity value) && value.Fingerprint != value3.Resource.Fingerprint;
			foreach (SourcePlacement placement in value3.Placements)
			{
				Project.Changes.Modified.TryGetValue(placement.Id, out PlacementEdit value2);
				if (includeDeleted || (object)value2 == null || !value2.Deleted)
				{
					yield return new ScenePlacement(placement.Id, placement.Name, placement.Mesh, value2?.Transform ?? placement.Transform, placement, value2?.Deleted ?? false, mismatch, mismatch ? "Source fingerprint changed; editing and export blocked." : placement.Diagnostic);
				}
			}
		}
		foreach (AuthoredPlacement value4 in Project.Changes.Added.Values)
		{
			yield return AddedObject(value4);
		}
		foreach (AuthoredElement value5 in Project.Changes.Elements.Values)
		{
			yield return ElementObject(value5);
		}
		foreach (AuthoredCollision value6 in Project.Changes.Collisions.Values)
		{
			yield return CollisionObject(value6);
		}
	}

	private static ScenePlacement ElementObject(AuthoredElement element)
	{
		return new ScenePlacement(element.Id, element.Name, null, element.Transform, null, Deleted: false, SourceMismatch: false, null)
		{
			Element = element
		};
	}

	private static ScenePlacement AddedObject(AuthoredPlacement added)
	{
		return new ScenePlacement(added.Id, added.Name, added.Mesh, added.Transform, null, Deleted: false, SourceMismatch: false, null)
		{
			Added = added
		};
	}

	private static ScenePlacement CollisionObject(AuthoredCollision collision)
	{
		return new ScenePlacement(collision.Id, collision.Name, null, collision.Transform, null, Deleted: false, SourceMismatch: false, null)
		{
			AuthoredCollision = collision
		};
	}

	public ScenePlacement GetObject(string id)
	{
		return TryGetObject(id) ?? throw new InvalidOperationException("Object is not resident or no longer exists.");
	}

	public ScenePlacement? TryGetObject(string id)
	{
		if (id.StartsWith("a:", StringComparison.Ordinal))
		{
			if (!Project.Changes.Added.TryGetValue(id, out AuthoredPlacement value))
			{
				return null;
			}
			return AddedObject(value);
		}
		if (id.StartsWith("e:", StringComparison.Ordinal))
		{
			if (!Project.Changes.Elements.TryGetValue(id, out AuthoredElement value2))
			{
				return null;
			}
			return ElementObject(value2);
		}
		if (id.StartsWith("c:", StringComparison.Ordinal))
		{
			if (!Project.Changes.Collisions.TryGetValue(id, out AuthoredCollision value3))
			{
				return null;
			}
			return CollisionObject(value3);
		}
		if (id.Length < 19 || !id.StartsWith("s:", StringComparison.Ordinal) || !ulong.TryParse(id.AsSpan(2, 16), NumberStyles.HexNumber, null, out var result) || !_resident.TryGetValue(result, out SectorSnapshot value4))
		{
			return null;
		}
		if (!_placementIndex.TryGetValue(result, out (SectorSnapshot, Dictionary<string, SourcePlacement>) value5) || (object)value5.Item1 != value4)
		{
			value5 = (_placementIndex[result] = (value4, value4.Placements.GroupBy((SourcePlacement p) => p.Id, StringComparer.Ordinal).ToDictionary((IGrouping<string, SourcePlacement> g) => g.Key, (IGrouping<string, SourcePlacement> g) => g.First(), StringComparer.Ordinal)));
		}
		if (!value5.Item2.TryGetValue(id, out var value6) && (object)(value6 = CollisionActor(result, value4, id)) == null)
		{
			return null;
		}
		bool flag = Project.Sources.TryGetValue(result, out ResourceIdentity value7) && value7.Fingerprint != value4.Resource.Fingerprint;
		Project.Changes.Modified.TryGetValue(id, out PlacementEdit value8);
		return new ScenePlacement(value6.Id, value6.Name, value6.Mesh, value8?.Transform ?? value6.Transform, value6, value8?.Deleted ?? false, flag, flag ? "Source fingerprint changed; editing and export blocked." : value6.Diagnostic);
	}

	public SourcePlacement? PlacementOf(string id)
	{
		if (id.Length < 19 || !id.StartsWith("s:", StringComparison.Ordinal) || !ulong.TryParse(id.AsSpan(2, 16), NumberStyles.HexNumber, null, out var result) || !_resident.TryGetValue(result, out SectorSnapshot value))
		{
			return null;
		}
		if (!_placementIndex.TryGetValue(result, out (SectorSnapshot, Dictionary<string, SourcePlacement>) value2) || (object)value2.Item1 != value)
		{
			value2 = (_placementIndex[result] = (value, value.Placements.GroupBy((SourcePlacement p) => p.Id, StringComparer.Ordinal).ToDictionary((IGrouping<string, SourcePlacement> g) => g.Key, (IGrouping<string, SourcePlacement> g) => g.First(), StringComparer.Ordinal)));
		}
		return value2.Item2.GetValueOrDefault(id);
	}

	private SourcePlacement? CollisionActor(ulong hash, SectorSnapshot sector, string id)
	{
		if (sector.CollisionActors.IsDefaultOrEmpty)
		{
			return null;
		}
		if (!_actorIndex.TryGetValue(hash, out (SectorSnapshot, Dictionary<string, CollisionActorRecord>) value) || (object)value.Item1 != sector)
		{
			value = (_actorIndex[hash] = (sector, sector.CollisionActors.GroupBy((CollisionActorRecord a) => sector.CollisionPlacement(a).Id, StringComparer.Ordinal).ToDictionary((IGrouping<string, CollisionActorRecord> g) => g.Key, (IGrouping<string, CollisionActorRecord> g) => g.First(), StringComparer.Ordinal)));
		}
		if (!value.Item2.TryGetValue(id, out var value2))
		{
			return null;
		}
		return sector.CollisionPlacement(value2);
	}

	public void Transform(string id, PlacementTransform transform)
	{
		if (LinkedTo(id).Count <= 0 && CollisionOf(id).Count <= 0 && OccludersOf(id).Count <= 0 && AttachedCollisions(id).Count <= 0)
		{
			ScenePlacement scenePlacement = TryGetObject(id);
			if ((object)scenePlacement != null)
			{
				SourcePlacement original = scenePlacement.Original;
				if ((object)original != null && original.IsCollisionActor)
				{
					goto IL_005c;
				}
			}
			ScenePlacement scenePlacement2 = RequireEditable(id);
			PlacementTransform placementTransform = transform.Validated();
			ChangeSet changes = Project.Changes;
			if (!(scenePlacement2.Transform == placementTransform))
			{
				Execute("Transform object", WithTransform(changes, scenePlacement2, placementTransform));
			}
			return;
		}
		goto IL_005c;
		IL_005c:
		TransformMany(new Dictionary<string, PlacementTransform> { [id] = transform });
	}

	private static ChangeSet WithTransform(ChangeSet changes, ScenePlacement item, PlacementTransform transform)
	{
		ElementProperties elementProperties = item.ElementProperties;
		Vector3 vector;
		if ((object)elementProperties != null && (elementProperties.Kind == ElementKind.NativeInteraction || PopulationRules.Unscaled(elementProperties.Kind)))
		{
			AuthoredElement? element = item.Element;
			if ((object)element == null || element.NativePopulationId == 0)
			{
				SourcePlacement? original = item.Original;
				if ((object)original == null || original.PopulationId == 0)
				{
					vector = Vector3.One;
					goto IL_006c;
				}
			}
			vector = item.Transform.Scale;
			goto IL_006c;
		}
		goto IL_00aa;
		IL_006c:
		Vector3 vector2 = vector;
		if (Vector3.DistanceSquared(transform.Scale, vector2) > 1E-08f)
		{
			throw new InvalidOperationException((elementProperties.Kind == ElementKind.NativeInteraction) ? "Move or rotate NIF helpers as a group; animation workspots cannot be scaled." : "NPCs, workspots and communities can be moved and rotated, but cannot be scaled.");
		}
		transform = transform with
		{
			Scale = vector2
		};
		goto IL_00aa;
		IL_00aa:
		if ((object)item.Element != null)
		{
			return changes with
			{
				Elements = changes.Elements.SetItem(item.Id, changes.Elements[item.Id] with
				{
					Transform = transform
				})
			};
		}
		if ((object)item.AuthoredCollision != null)
		{
			return changes with
			{
				Collisions = changes.Collisions.SetItem(item.Id, changes.Collisions[item.Id] with
				{
					Transform = transform
				})
			};
		}
		if ((object)item.Original == null)
		{
			return changes with
			{
				Added = changes.Added.SetItem(item.Id, changes.Added[item.Id] with
				{
					Transform = transform
				})
			};
		}
		if (item.Original.Source.NodeType == "worldInstancedOccluderNode")
		{
			throw new InvalidOperationException("An instanced occluder can only be deleted, or turned into individual occluders (Collision tab).");
		}
		if (item.Original.IsCollisionActor && Vector3.Distance(transform.Scale, item.Original.Transform.Scale) > 0.0001f)
		{
			throw new InvalidOperationException("Game collision can be moved and turned, not scaled. Make an editable copy (Collision tab) to resize it.");
		}
		changes.Modified.TryGetValue(item.Id, out PlacementEdit value);
		return changes with
		{
			Modified = changes.Modified.SetItem(item.Id, new PlacementEdit(item.Original.Source, transform, item.Deleted)
			{
				DisabledShapes = (value?.DisabledShapes ?? ImmutableArray<int>.Empty)
			})
		};
	}

	public string Add(MeshReference mesh, PlacementTransform transform, string? name = null)
	{
		if (mesh.Hash == 0L || string.IsNullOrWhiteSpace(mesh.Path))
		{
			throw new InvalidDataException("An added object requires a resource reference.");
		}
		string text = "a:" + Guid.NewGuid().ToString("N");
		AuthoredPlacement value = new AuthoredPlacement(text, name ?? mesh.Path.Split('\\').Last(), mesh, transform.Validated());
		Execute("Add object", Project.Changes with
		{
			Added = Project.Changes.Added.Add(text, value)
		});
		return text;
	}

	public static string NewObjectId()
	{
		return "a:" + Guid.NewGuid().ToString("N");
	}

	public bool AmendAdded(string id, PlacementTransform transform)
	{
		if (ReadOnly || !_undo.TryPeek(out EditCommand result) || (object)result.After != Project.Changes || result.Before.Added.ContainsKey(id) || !result.After.Added.TryGetValue(id, out AuthoredPlacement value))
		{
			return false;
		}
		ChangeSet changeSet = result.After with
		{
			Added = result.After.Added.SetItem(id, value with
			{
				Transform = transform.Validated()
			})
		};
		ProjectData project = Project;
		_undo.Pop();
		_undo.Push(result with
		{
			After = changeSet
		});
		Project = Project with
		{
			Changes = changeSet
		};
		Revision++;
		Edited?.Invoke(project, Project, result.Name);
		return true;
	}

	public void Rename(string name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			throw new InvalidDataException("A project needs a name.");
		}
		RefuseWhenReadOnly();
		ProjectData project = Project;
		Project = Project with
		{
			Name = name.Trim()
		};
		Edited?.Invoke(project, Project, "Rename project");
	}

	public IReadOnlyList<string> AddBatch(IEnumerable<AuthoredPlacement> objects, IEnumerable<AuthoredElement> elements, IEnumerable<AuthoredCollision> collisions, string name, string? groupName = null)
	{
		ChangeSet changeSet = Project.Changes;
		List<string> list = new List<string>();
		foreach (AuthoredPlacement @object in objects)
		{
			if (@object.Mesh.Hash == 0L || string.IsNullOrWhiteSpace(@object.Mesh.Path))
			{
				throw new InvalidDataException("An added object requires a resource reference.");
			}
			if (!@object.Id.StartsWith("a:", StringComparison.Ordinal) || changeSet.Added.ContainsKey(@object.Id))
			{
				throw new InvalidOperationException("An added object needs a new a: identity.");
			}
			AuthoredPlacement authoredPlacement = @object with
			{
				Transform = @object.Transform.Validated(),
				Occluder = @object.Occluder?.Validated(),
				StreamingDistance = ValidStreamingDistance(@object.StreamingDistance)
			};
			changeSet = changeSet with
			{
				Added = changeSet.Added.Add(authoredPlacement.Id, authoredPlacement)
			};
			list.Add(authoredPlacement.Id);
		}
		foreach (AuthoredElement element in elements)
		{
			AuthoredElement authoredElement = element.Validated();
			if (changeSet.Elements.ContainsKey(authoredElement.Id))
			{
				throw new InvalidOperationException("An element with this identity already exists.");
			}
			changeSet = changeSet with
			{
				Elements = changeSet.Elements.Add(authoredElement.Id, authoredElement)
			};
			list.Add(authoredElement.Id);
		}
		foreach (AuthoredCollision collision in collisions)
		{
			AuthoredCollision authoredCollision = collision.Validated();
			if (changeSet.Collisions.ContainsKey(authoredCollision.Id))
			{
				throw new InvalidOperationException("A collision with this identity already exists.");
			}
			string attachedTo = authoredCollision.AttachedTo;
			if (attachedTo != null && (object)TryGetObject(attachedTo) == null && !changeSet.Added.ContainsKey(attachedTo))
			{
				throw new InvalidOperationException("The object to attach the collision to is not loaded.");
			}
			changeSet = changeSet with
			{
				Collisions = changeSet.Collisions.Add(authoredCollision.Id, authoredCollision)
			};
			list.Add(authoredCollision.Id);
		}
		if (list.Count != 0)
		{
			if (groupName != null)
			{
				string text = "f:" + Guid.NewGuid().ToString("N");
				ProjectOutliner projectOutliner = changeSet.Outliner ?? ProjectOutliner.Empty;
				changeSet = changeSet with
				{
					Outliner = projectOutliner.AddFolder(text, groupName, DefaultFolder).MoveObjects(list, text)
				};
			}
			Execute(name, changeSet);
		}
		return list;
	}

	public string Duplicate(string id)
	{
		ScenePlacement scenePlacement = RequireEditable(id);
		return Add(scenePlacement.Mesh ?? throw new InvalidOperationException("Object has no mesh."), scenePlacement.Transform, scenePlacement.Name + " copy");
	}

	public void Delete(string id)
	{
		if (LinkedTo(id).Count > 0 || CollisionOf(id).Count > 0 || OccludersOf(id).Count > 0 || AttachedCollisions(id).Count > 0)
		{
			DeleteMany(new _003C_003Ez__ReadOnlySingleElementList<string>(id));
			return;
		}
		ScenePlacement scenePlacement = RequireEditable(id);
		if (!scenePlacement.Deleted)
		{
			ChangeSet changes = Project.Changes;
			if ((object)scenePlacement.Element != null)
			{
				Execute("Delete element", changes with
				{
					Elements = changes.Elements.Remove(id)
				});
			}
			else if ((object)scenePlacement.AuthoredCollision != null)
			{
				Execute("Delete collision", changes with
				{
					Collisions = changes.Collisions.Remove(id)
				});
			}
			else if ((object)scenePlacement.Original == null)
			{
				Execute("Delete object", changes with
				{
					Added = changes.Added.Remove(id)
				});
			}
			else
			{
				changes.Modified.TryGetValue(id, out PlacementEdit value);
				Execute("Delete object", changes with
				{
					Modified = changes.Modified.SetItem(id, new PlacementEdit(scenePlacement.Original.Source, value?.Transform, Deleted: true))
				});
			}
		}
	}

	public void TransformMany(IReadOnlyDictionary<string, PlacementTransform> transforms)
	{
		int count = transforms.Count;
		transforms = WithLinked(transforms);
		ChangeSet changeSet = Project.Changes;
		foreach (var (id, placementTransform2) in transforms)
		{
			ScenePlacement scenePlacement = RequireEditable(id);
			PlacementTransform placementTransform3 = placementTransform2.Validated();
			if (!(scenePlacement.Transform == placementTransform3))
			{
				changeSet = WithTransform(changeSet, scenePlacement, placementTransform3);
			}
		}
		if (changeSet != Project.Changes)
		{
			Execute((count == 1) ? "Transform object" : $"Transform {count} objects", changeSet);
		}
	}

	public void DeleteMany(IEnumerable<string> ids)
	{
		string[] array = ids.Distinct().ToArray();
		List<string> list = WithLinked(array).ToList();
		string[] collection = WithCollision(list.ToArray()).ToArray();
		list.AddRange(collection);
		ScenePlacement[] array2 = (from i in list.Select(RequireEditable)
			where !i.Deleted
			select i).ToArray();
		if (array2.Length == 0)
		{
			return;
		}
		ChangeSet changeSet = Project.Changes;
		ScenePlacement[] array3 = array2;
		foreach (ScenePlacement scenePlacement in array3)
		{
			if ((object)scenePlacement.Element != null)
			{
				changeSet = changeSet with
				{
					Elements = changeSet.Elements.Remove(scenePlacement.Id)
				};
				continue;
			}
			if ((object)scenePlacement.AuthoredCollision != null)
			{
				changeSet = changeSet with
				{
					Collisions = changeSet.Collisions.Remove(scenePlacement.Id)
				};
				continue;
			}
			if ((object)scenePlacement.Original == null)
			{
				changeSet = changeSet with
				{
					Added = changeSet.Added.Remove(scenePlacement.Id)
				};
				continue;
			}
			changeSet.Modified.TryGetValue(scenePlacement.Id, out PlacementEdit value);
			changeSet = changeSet with
			{
				Modified = changeSet.Modified.SetItem(scenePlacement.Id, new PlacementEdit(scenePlacement.Original.Source, value?.Transform, Deleted: true)
				{
					DisabledShapes = (value?.DisabledShapes ?? ImmutableArray<int>.Empty)
				})
			};
		}
		Execute((array.Length == 1) ? "Delete object" : $"Delete {array.Length} objects", changeSet);
	}

	public void RestoreMany(IEnumerable<string> ids)
	{
		ChangeSet changeSet = Project.Changes;
		int num = 0;
		HashSet<string> hashSet = changeSet.Elements.Values.SelectMany((AuthoredElement e) => e.Replaces.IsDefault ? ImmutableArray<string>.Empty : e.Replaces).Concat(changeSet.Collisions.Values.SelectMany((AuthoredCollision c) => c.Replaces.IsDefault ? ImmutableArray<string>.Empty : c.Replaces)).Concat(changeSet.Roads.Values.SelectMany((RoadDefinition r) => r.Replaces.IsDefault ? ImmutableArray<string>.Empty : r.Replaces))
			.Concat(changeSet.Added.Values.SelectMany((AuthoredPlacement a) => a.Replaces.IsDefault ? ImmutableArray<string>.Empty : a.Replaces))
			.ToHashSet(StringComparer.Ordinal);
		foreach (string item in ids.Distinct())
		{
			if (changeSet.Modified.TryGetValue(item, out PlacementEdit value) && value.Deleted && !hashSet.Contains(item))
			{
				changeSet = ((!value.Transform.HasValue && value.DisabledShapes.IsDefaultOrEmpty) ? (changeSet with
				{
					Modified = changeSet.Modified.Remove(item)
				}) : (changeSet with
				{
					Modified = changeSet.Modified.SetItem(item, value with
					{
						Deleted = false
					})
				}));
				num++;
			}
		}
		if (num > 0)
		{
			Execute((num == 1) ? "Restore object" : $"Restore {num} objects", changeSet, placeNew: false);
		}
	}

	public IReadOnlyList<string> DuplicateMany(IEnumerable<string> ids)
	{
		ScenePlacement[] array = ids.Distinct().Select(RequireEditable).ToArray();
		ImmutableDictionary<string, AuthoredPlacement> immutableDictionary = Project.Changes.Added;
		ImmutableDictionary<string, AuthoredElement> immutableDictionary2 = Project.Changes.Elements;
		ImmutableDictionary<string, AuthoredCollision> immutableDictionary3 = Project.Changes.Collisions;
		List<string> list = new List<string>();
		ProjectOutliner projectOutliner = Project.Changes.Outliner ?? ProjectOutliner.Empty;
		Dictionary<string, string> copies = new Dictionary<string, string>(StringComparer.Ordinal);
		ScenePlacement[] array2 = array;
		foreach (ScenePlacement scenePlacement in array2)
		{
			string name = (projectOutliner.Entries.GetValueOrDefault(scenePlacement.Id)?.Label ?? scenePlacement.Name) + " copy";
			if (scenePlacement.IsCollision)
			{
				AuthoredCollision authoredCollision = CollisionCopy(scenePlacement, name) with
				{
					AttachedTo = null
				};
				immutableDictionary3 = immutableDictionary3.Add(authoredCollision.Id, authoredCollision);
				list.Add(authoredCollision.Id);
			}
			else
			{
				ElementProperties elementProperties = scenePlacement.ElementProperties;
				if ((object)elementProperties != null)
				{
					string id = AuthoredElement.NewId();
					AuthoredElement authoredElement = new AuthoredElement(id, name, elementProperties, scenePlacement.Transform)
					{
						Template = (scenePlacement.Element?.Template ?? scenePlacement.Original?.Source),
						NativePopulationId = (scenePlacement.Element?.NativePopulationId ?? scenePlacement.Original?.PopulationId ?? 0)
					};
					AuthoredElement? element = scenePlacement.Element;
					authoredElement.NodeReference = (((object)element != null && element.NodeReference.Length > 0) ? NodeReferences.Generated(Project.Id, id, name) : "");
					AuthoredElement authoredElement2 = authoredElement.Validated();
					immutableDictionary2 = immutableDictionary2.Add(authoredElement2.Id, authoredElement2);
					list.Add(authoredElement2.Id);
				}
				else
				{
					if ((object)scenePlacement.Mesh == null)
					{
						continue;
					}
					string text = "a:" + Guid.NewGuid().ToString("N");
					ImmutableDictionary<string, AuthoredPlacement> immutableDictionary4 = immutableDictionary;
					AuthoredPlacement authoredPlacement = new AuthoredPlacement(text, name, scenePlacement.Mesh, scenePlacement.Transform.Validated())
					{
						Materials = scenePlacement.Materials,
						StreamingDistance = scenePlacement.Added?.StreamingDistance,
						Occluder = scenePlacement.Occluder,
						MeshEdit = scenePlacement.Added?.MeshEdit
					};
					AuthoredPlacement? added = scenePlacement.Added;
					authoredPlacement.NodeReference = (((object)added != null && added.NodeReference.Length > 0) ? NodeReferences.Generated(Project.Id, text, name) : "");
					immutableDictionary = immutableDictionary4.Add(text, authoredPlacement);
					list.Add(text);
				}
			}
			copies[scenePlacement.Id] = list[list.Count - 1];
			OutlinerEntry entry = projectOutliner.Entries.GetValueOrDefault(scenePlacement.Id);
			if ((object)entry != null)
			{
				projectOutliner = projectOutliner.Update(new _003C_003Ez__ReadOnlySingleElementList<string>(list[list.Count - 1]), (OutlinerEntry _) => entry with
				{
					Label = null,
					Hidden = false,
					Locked = false
				});
			}
		}
		ProjectData project = Project with
		{
			Changes = Project.Changes with
			{
				Elements = immutableDictionary2,
				Added = immutableDictionary
			}
		};
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		array2 = array;
		foreach (ScenePlacement scenePlacement2 in array2)
		{
			if (copies.TryGetValue(scenePlacement2.Id, out string value))
			{
				ulong? num = scenePlacement2.Original?.PopulationId;
				string text2 = ((num.HasValue && num.GetValueOrDefault() != 0) ? $"NodeRef.x{scenePlacement2.Original.PopulationId:X}" : NodeReferences.Of(Project, scenePlacement2.Id));
				if (text2.Length > 0)
				{
					dictionary[text2] = NodeReferences.Of(project, value);
				}
			}
		}
		foreach (string item in list)
		{
			if (!immutableDictionary2.TryGetValue(item, out var value2))
			{
				continue;
			}
			ElementProperties elementProperties2 = PopulationRules.Remap(value2.Properties, copies, dictionary);
			NifInteraction interaction = elementProperties2.Interaction;
			if ((object)interaction != null)
			{
				elementProperties2 = elementProperties2 with
				{
					Interaction = interaction with
					{
						ObjectLinks = interaction.ObjectLinks.ToImmutableDictionary((KeyValuePair<string, string> p) => p.Key, (KeyValuePair<string, string> p) => copies.GetValueOrDefault(p.Value, p.Value))
					}
				};
			}
			immutableDictionary2 = immutableDictionary2.SetItem(item, value2 with
			{
				Properties = elementProperties2
			});
		}
		if (list.Count != 0)
		{
			Execute((list.Count == 1) ? "Duplicate" : $"Duplicate {list.Count} objects", Project.Changes with
			{
				Added = immutableDictionary,
				Elements = immutableDictionary2,
				Collisions = immutableDictionary3,
				Outliner = projectOutliner
			});
		}
		return list;
	}

	public string AddElement(AuthoredElement element)
	{
		AuthoredElement authoredElement = element.Validated();
		if (Project.Changes.Elements.ContainsKey(authoredElement.Id))
		{
			throw new InvalidOperationException("An element with this identity already exists.");
		}
		Execute("Add " + authoredElement.Properties.Kind.ToString().ToLowerInvariant(), Project.Changes with
		{
			Elements = Project.Changes.Elements.Add(authoredElement.Id, authoredElement)
		});
		return authoredElement.Id;
	}

	public void UpdateElement(AuthoredElement element, string name = "Edit element")
	{
		AuthoredElement authoredElement = element.Validated();
		if (!Project.Changes.Elements.TryGetValue(authoredElement.Id, out AuthoredElement value))
		{
			throw new InvalidOperationException("The element no longer exists.");
		}
		if (!value.Replaces.SequenceEqual(authoredElement.Replaces) || value.Template != authoredElement.Template || value.NativePopulationId != authoredElement.NativePopulationId)
		{
			throw new InvalidOperationException("An element keeps its template and the nodes it replaces.");
		}
		if (!(value == authoredElement))
		{
			Execute(name, Project.Changes with
			{
				Elements = Project.Changes.Elements.SetItem(authoredElement.Id, authoredElement)
			});
		}
	}

	public string ReplaceWithElement(string gameId, ElementProperties properties, string name = "Edit game element")
	{
		ScenePlacement scenePlacement = RequireEditable(gameId);
		SourcePlacement original = scenePlacement.Original;
		if ((object)original == null || (object)original.Element == null || scenePlacement.Deleted)
		{
			throw new InvalidOperationException("Only a game light, effect, sound or decal can be edited this way.");
		}
		AuthoredElement authoredElement = new AuthoredElement(AuthoredElement.NewId(), scenePlacement.Name, properties, scenePlacement.Transform)
		{
			Template = original.Source,
			Replaces = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { gameId }),
			NativePopulationId = original.PopulationId
		}.Validated();
		ChangeSet changes = Project.Changes;
		changes = changes with
		{
			Modified = changes.Modified.SetItem(gameId, new PlacementEdit(original.Source, changes.Modified.GetValueOrDefault(gameId)?.Transform, Deleted: true)),
			Elements = changes.Elements.Add(authoredElement.Id, authoredElement)
		};
		Execute(name, changes);
		return authoredElement.Id;
	}

	public IReadOnlyList<string> ReplaceWithElements(string gameId, IReadOnlyList<AuthoredElement> elements)
	{
		ScenePlacement scenePlacement = RequireEditable(gameId);
		SourcePlacement original = scenePlacement.Original;
		if ((object)original == null || scenePlacement.Deleted)
		{
			throw new InvalidOperationException("Only a game node can be replaced.");
		}
		if (elements.Count == 0)
		{
			throw new InvalidOperationException("Nothing to replace the node with.");
		}
		ChangeSet changes = Project.Changes;
		changes = changes with
		{
			Modified = changes.Modified.SetItem(gameId, new PlacementEdit(original.Source, changes.Modified.GetValueOrDefault(gameId)?.Transform, Deleted: true))
		};
		List<string> list = new List<string>();
		using (IEnumerator<AuthoredElement> enumerator = elements.GetEnumerator())
		{
			while (enumerator.MoveNext())
			{
				AuthoredElement authoredElement = (enumerator.Current with
				{
					Replaces = ((list.Count == 0) ? ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { gameId }) : ImmutableArray<string>.Empty)
				}).Validated();
				changes = changes with
				{
					Elements = changes.Elements.Add(authoredElement.Id, authoredElement)
				};
				list.Add(authoredElement.Id);
			}
		}
		Execute($"Replace {scenePlacement.Name} with {list.Count} elements", changes);
		return list;
	}

	public string AddCollision(AuthoredCollision collision, string name = "Add collision")
	{
		AuthoredCollision authoredCollision = collision.Validated();
		if (Project.Changes.Collisions.ContainsKey(authoredCollision.Id))
		{
			throw new InvalidOperationException("A collision with this identity already exists.");
		}
		string attachedTo = authoredCollision.AttachedTo;
		if (attachedTo != null && (object)TryGetObject(attachedTo) == null)
		{
			throw new InvalidOperationException("The object to attach the collision to is not loaded.");
		}
		Execute(name, Project.Changes with
		{
			Collisions = Project.Changes.Collisions.Add(authoredCollision.Id, authoredCollision)
		});
		return authoredCollision.Id;
	}

	public void UpdateCollision(AuthoredCollision collision, string name = "Edit collision")
	{
		AuthoredCollision authoredCollision = collision.Validated();
		if (!Project.Changes.Collisions.TryGetValue(authoredCollision.Id, out AuthoredCollision value))
		{
			throw new InvalidOperationException("The collision no longer exists.");
		}
		if (!value.Replaces.SequenceEqual(authoredCollision.Replaces))
		{
			throw new InvalidOperationException("A collision keeps the game collision it replaces.");
		}
		if (!(value == authoredCollision))
		{
			Execute(name, Project.Changes with
			{
				Collisions = Project.Changes.Collisions.SetItem(authoredCollision.Id, authoredCollision)
			});
		}
	}

	private static AuthoredCollision CollisionCopy(ScenePlacement item, string name)
	{
		AuthoredCollision authoredCollision = item.AuthoredCollision;
		if ((object)authoredCollision != null)
		{
			return authoredCollision with
			{
				Id = AuthoredCollision.NewId(),
				Name = name,
				Replaces = ImmutableArray<string>.Empty,
				Transform = item.Transform
			};
		}
		CollisionActorRecord collisionActorRecord = item.Original?.Collision ?? throw new InvalidOperationException("Only collision can be copied as collision.");
		if (collisionActorRecord.Shapes.IsDefaultOrEmpty)
		{
			throw new InvalidOperationException("This collision actor has no shape.");
		}
		return new AuthoredCollision(AuthoredCollision.NewId(), name, item.Transform, collisionActorRecord.Shapes)
		{
			CookedSector = (collisionActorRecord.Shapes.Any((CollisionShape s) => s.IsMesh) ? collisionActorRecord.CookedSector : 0)
		}.Validated();
	}

	public string ReplaceCollisionWithCopy(string actorId)
	{
		ScenePlacement scenePlacement = RequireEditable(actorId);
		SourcePlacement original = scenePlacement.Original;
		if ((object)original == null || !original.IsCollisionActor || scenePlacement.Deleted)
		{
			throw new InvalidOperationException("Only a game collision actor can be turned into a project collision.");
		}
		AuthoredCollision authoredCollision = CollisionCopy(scenePlacement, scenePlacement.Name.Replace(" / actor ", " #", StringComparison.Ordinal)) with
		{
			Replaces = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { actorId })
		};
		if (Project.Changes.Modified.TryGetValue(actorId, out PlacementEdit edit) && !edit.DisabledShapes.IsDefaultOrEmpty)
		{
			authoredCollision = authoredCollision with
			{
				Shapes = authoredCollision.Shapes.Where((CollisionShape _, int i) => !edit.DisabledShapes.Contains(i)).ToImmutableArray()
			};
		}
		if (authoredCollision.Shapes.IsEmpty)
		{
			throw new InvalidOperationException("Every shape of this actor is switched off.");
		}
		ChangeSet changes = Project.Changes;
		changes = changes with
		{
			Modified = changes.Modified.SetItem(actorId, new PlacementEdit(original.Source, edit?.Transform, Deleted: true)),
			Collisions = changes.Collisions.Add(authoredCollision.Id, authoredCollision.Validated())
		};
		Execute("Make collision editable", changes);
		return authoredCollision.Id;
	}

	public void SetDisabledShapes(string actorId, IEnumerable<int> shapes)
	{
		ScenePlacement scenePlacement = RequireEditable(actorId);
		SourcePlacement original = scenePlacement.Original;
		if ((object)original != null && original.IsCollisionActor)
		{
			CollisionActorRecord record = original.Collision;
			if ((object)record != null)
			{
				ImmutableArray<int> immutableArray = shapes.Distinct().Order().ToImmutableArray();
				if (immutableArray.Any((int i) => i < 0 || i >= record.Shapes.Length))
				{
					throw new InvalidDataException("No such collision shape.");
				}
				if (!immutableArray.IsEmpty && original.Source.NodeType == "worldCookedCollisionNode" && (!_resident.TryGetValue(original.Source.Sector.Hash, out SectorSnapshot value) || !value.CollisionActors.Where((CollisionActorRecord a) => a.PlacementIndex == original.Source.PlacementIndex).Any((CollisionActorRecord a) => a.Shapes.Any((CollisionShape s) => s.Preset == "No Collision"))))
				{
					throw new InvalidOperationException("This collision is cooked by Cyberpunk 2.5 without a \"No Collision\" shape: its shapes cannot be switched off. Delete the actor, or make it editable, instead.");
				}
				Project.Changes.Modified.TryGetValue(actorId, out PlacementEdit value2);
				if (!(value2?.DisabledShapes ?? ImmutableArray<int>.Empty).SequenceEqual(immutableArray))
				{
					ChangeSet changes = Project.Changes;
					PlacementEdit placementEdit = new PlacementEdit(original.Source, value2?.Transform, value2?.Deleted ?? false)
					{
						DisabledShapes = immutableArray
					};
					changes = ((!placementEdit.Transform.HasValue && !placementEdit.Deleted && immutableArray.IsEmpty) ? (changes with
					{
						Modified = changes.Modified.Remove(actorId)
					}) : (changes with
					{
						Modified = changes.Modified.SetItem(actorId, placementEdit)
					}));
					Execute(immutableArray.IsEmpty ? "Switch collision shapes back on" : "Switch collision shapes off", changes);
				}
				return;
			}
		}
		throw new InvalidOperationException("Only game collision has shapes to switch off.");
	}

	public string SetOccluder(string id, MeshOccluder occluder)
	{
		MeshOccluder meshOccluder = occluder.Validated();
		ScenePlacement scenePlacement = RequireEditable(id);
		AuthoredPlacement added = scenePlacement.Added;
		if ((object)added != null)
		{
			if (added.Occluder == meshOccluder)
			{
				return id;
			}
			Execute("Edit mesh occlusion", Project.Changes with
			{
				Added = Project.Changes.Added.SetItem(id, added with
				{
					Occluder = meshOccluder
				})
			});
			return id;
		}
		SourcePlacement original = scenePlacement.Original;
		if ((object)original != null)
		{
			MeshReference mesh = original.Mesh;
			if ((object)mesh != null && !original.OccluderNode && !original.IsCollisionActor && !scenePlacement.Deleted && (object)original.Occluder != null && original.Source.InstanceIndex < 0 && (NodeFamilies.IsStaticMesh(original.Source.NodeType) || NodeFamilies.WholeNode.Contains(original.Source.NodeType)))
			{
				string text = "a:" + Guid.NewGuid().ToString("N");
				AuthoredPlacement value = new AuthoredPlacement(text, scenePlacement.Name, mesh, scenePlacement.Transform.Validated())
				{
					Template = original.Source,
					Replaces = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { id }),
					Occluder = meshOccluder
				};
				ChangeSet changes = Project.Changes;
				changes.Modified.TryGetValue(id, out PlacementEdit value2);
				changes = changes with
				{
					Modified = changes.Modified.SetItem(id, new PlacementEdit(original.Source, value2?.Transform, Deleted: true)),
					Added = changes.Added.Add(text, value)
				};
				Execute("Edit mesh occlusion", changes);
				return text;
			}
		}
		throw new InvalidOperationException("Only a mesh node can have its occlusion settings changed.");
	}

	public static float? ValidStreamingDistance(float? distance)
	{
		float? num = distance;
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault != 0f)
			{
				if (float.IsFinite(valueOrDefault) && valueOrDefault > 0f && valueOrDefault <= 10000f)
				{
					return valueOrDefault;
				}
				throw new InvalidDataException($"The streaming distance is 1 to {10000f:0} m (0: automatic).");
			}
		}
		return null;
	}

	public int SetStreamingDistance(IEnumerable<string> ids, float? distance)
	{
		float? num = ValidStreamingDistance(distance);
		ImmutableDictionary<string, AuthoredPlacement> immutableDictionary = Project.Changes.Added;
		int num2 = 0;
		foreach (string item in ids.Distinct(StringComparer.Ordinal))
		{
			if (!immutableDictionary.TryGetValue(item, out var value))
			{
				throw new InvalidOperationException("Only meshes added to the project have a streaming distance: " + item);
			}
			if (value.StreamingDistance != num)
			{
				immutableDictionary = immutableDictionary.SetItem(item, value with
				{
					StreamingDistance = num
				});
				num2++;
			}
		}
		if (num2 > 0)
		{
			Execute("Edit streaming distance", Project.Changes with
			{
				Added = immutableDictionary
			});
		}
		return num2;
	}

	public void UpdateTraffic(IEnumerable<TrafficLaneEdit> lanes, IEnumerable<string> revert, string name)
	{
		ImmutableDictionary<string, TrafficLaneEdit> immutableDictionary = Project.Changes.Traffic ?? ImmutableDictionary<string, TrafficLaneEdit>.Empty;
		foreach (string item in revert)
		{
			immutableDictionary = immutableDictionary.Remove(item);
		}
		foreach (TrafficLaneEdit lane in lanes)
		{
			TrafficLaneEdit trafficLaneEdit = lane.Validated();
			immutableDictionary = immutableDictionary.SetItem(trafficLaneEdit.Key, trafficLaneEdit);
		}
		if (immutableDictionary != Project.Changes.Traffic)
		{
			Execute(name, Project.Changes with
			{
				Traffic = immutableDictionary
			});
		}
	}

	public static string NewRoadId()
	{
		return "r:" + Guid.NewGuid().ToString("N");
	}

	public string AddRoad(RoadDefinition road)
	{
		RoadDefinition roadDefinition = road.Validated();
		if (Project.Changes.Roads.ContainsKey(roadDefinition.Id))
		{
			throw new InvalidOperationException("A road with this identity already exists.");
		}
		Execute("Add road", Project.Changes with
		{
			Roads = Project.Changes.Roads.Add(roadDefinition.Id, roadDefinition)
		});
		return roadDefinition.Id;
	}

	public void UpdateRoad(RoadDefinition road, string name = "Edit road")
	{
		RoadDefinition roadDefinition = road.Validated();
		if (!Project.Changes.Roads.TryGetValue(roadDefinition.Id, out RoadDefinition value))
		{
			throw new InvalidOperationException("The road no longer exists.");
		}
		if (!value.Replaces.SequenceEqual(roadDefinition.Replaces))
		{
			throw new InvalidOperationException("A road keeps the placements it replaces.");
		}
		if (!(value == roadDefinition))
		{
			Execute(name, Project.Changes with
			{
				Roads = Project.Changes.Roads.SetItem(roadDefinition.Id, roadDefinition)
			});
		}
	}

	public void DeleteRoad(string id)
	{
		if (Project.Changes.Roads.ContainsKey(id))
		{
			Execute("Delete road", Project.Changes with
			{
				Roads = Project.Changes.Roads.Remove(id)
			});
		}
	}

	public string ReplaceWithRoad(IReadOnlyList<string> pieceIds, RoadDefinition road)
	{
		RoadDefinition roadDefinition = road.Validated() with
		{
			Replaces = pieceIds.Distinct().ToImmutableArray()
		};
		ChangeSet changeSet = Project.Changes;
		foreach (string id in roadDefinition.Replaces)
		{
			ScenePlacement scenePlacement = GetObject(id);
			SourcePlacement original = scenePlacement.Original;
			if ((object)original == null || original.Deformation.IsDefaultOrEmpty || scenePlacement.SourceMismatch)
			{
				throw new InvalidOperationException("Only resident vanilla bended placements can be rebuilt as a road.");
			}
			if (changeSet.Roads.Values.Any((RoadDefinition r) => r.Replaces.Contains(id)))
			{
				throw new InvalidOperationException("This road piece is already part of an edited road.");
			}
			changeSet.Modified.TryGetValue(id, out PlacementEdit value);
			changeSet = changeSet with
			{
				Modified = changeSet.Modified.SetItem(id, new PlacementEdit(original.Source, value?.Transform, Deleted: true))
			};
		}
		Execute("Edit existing road", changeSet with
		{
			Roads = changeSet.Roads.Add(roadDefinition.Id, roadDefinition)
		});
		return roadDefinition.Id;
	}

	public static string NewElevatorId()
	{
		return "l:" + Guid.NewGuid().ToString("N");
	}

	public string AddElevator(ElevatorDefinition elevator)
	{
		ElevatorDefinition elevatorDefinition = elevator.Validated();
		if (Elevators.ContainsKey(elevatorDefinition.Id))
		{
			throw new InvalidOperationException("An elevator with this identity already exists.");
		}
		Execute("Add elevator", Project.Changes with
		{
			Elevators = Elevators.Add(elevatorDefinition.Id, elevatorDefinition)
		});
		return elevatorDefinition.Id;
	}

	public void UpdateElevator(ElevatorDefinition elevator, string name = "Edit elevator")
	{
		ElevatorDefinition elevatorDefinition = elevator.Validated();
		if (!Elevators.TryGetValue(elevatorDefinition.Id, out ElevatorDefinition value))
		{
			throw new InvalidOperationException("The elevator no longer exists.");
		}
		if (!(value == elevatorDefinition))
		{
			Execute(name, Project.Changes with
			{
				Elevators = Elevators.SetItem(elevatorDefinition.Id, elevatorDefinition)
			});
		}
	}

	public string ReplaceElementWithElevator(string elementId, ElevatorDefinition elevator)
	{
		if (!Project.Changes.Elements.ContainsKey(elementId))
		{
			throw new InvalidOperationException("The element no longer exists.");
		}
		ElevatorDefinition elevatorDefinition = elevator.Validated();
		if (Elevators.ContainsKey(elevatorDefinition.Id))
		{
			throw new InvalidOperationException("An elevator with this identity already exists.");
		}
		ChangeSet changeSet = Project.Changes with
		{
			Elements = Project.Changes.Elements.Remove(elementId),
			Elevators = Elevators.Add(elevatorDefinition.Id, elevatorDefinition)
		};
		ProjectOutliner outliner = changeSet.Outliner;
		if ((object)outliner != null && outliner.Entries.TryGetValue(elementId, out OutlinerEntry entry))
		{
			changeSet = changeSet with
			{
				Outliner = outliner.Update(new _003C_003Ez__ReadOnlySingleElementList<string>(elevatorDefinition.Id), (OutlinerEntry _) => entry with
				{
					Label = null
				})
			};
		}
		Execute("Convert to elevator", changeSet, placeNew: false);
		return elevatorDefinition.Id;
	}

	public void DeleteElevator(string id)
	{
		if (Elevators.ContainsKey(id))
		{
			Execute("Delete elevator", Project.Changes with
			{
				Elevators = Elevators.Remove(id)
			});
		}
	}

	public void UpdateTerrain(IReadOnlyDictionary<string, TerrainCellData?> cells, string name)
	{
		ImmutableDictionary<string, TerrainCellData> immutableDictionary = Terrain;
		foreach (var (text2, terrainCellData2) in cells)
		{
			TerrainCell.Parse(text2);
			immutableDictionary = (((object)terrainCellData2 == null) ? immutableDictionary.Remove(text2) : immutableDictionary.SetItem(text2, terrainCellData2));
		}
		if (immutableDictionary != Terrain)
		{
			Execute(name, Project.Changes with
			{
				Terrain = immutableDictionary
			}, placeNew: false);
		}
	}

	public void UpdateTerrain(IReadOnlyDictionary<string, TerrainCellData?> cells, string name, IReadOnlyDictionary<string, PlacementTransform> moved)
	{
		if (moved.Count == 0)
		{
			UpdateTerrain(cells, name);
			return;
		}
		ImmutableDictionary<string, TerrainCellData> immutableDictionary = Terrain;
		string key;
		foreach (KeyValuePair<string, TerrainCellData> cell in cells)
		{
			cell.Deconstruct(out key, out var value);
			string text = key;
			TerrainCellData terrainCellData = value;
			TerrainCell.Parse(text);
			immutableDictionary = (((object)terrainCellData == null) ? immutableDictionary.Remove(text) : immutableDictionary.SetItem(text, terrainCellData));
		}
		ChangeSet changeSet = Project.Changes with
		{
			Terrain = immutableDictionary
		};
		foreach (KeyValuePair<string, PlacementTransform> item in WithLinked(moved))
		{
			item.Deconstruct(out key, out var value2);
			string id = key;
			PlacementTransform placementTransform = value2;
			ScenePlacement scenePlacement = RequireEditable(id);
			PlacementTransform placementTransform2 = placementTransform.Validated();
			if (!(scenePlacement.Transform == placementTransform2))
			{
				changeSet = WithTransform(changeSet, scenePlacement, placementTransform2);
			}
		}
		if (!(changeSet == Project.Changes))
		{
			Execute(name, changeSet, placeNew: false);
		}
	}

	public void Undo()
	{
		if (_undo.TryPeek(out EditCommand result) && (!ReadOnly || result.SelectionOnly))
		{
			_undo.Pop();
			Selection = result.SelectionBefore;
			if (result.SelectionOnly)
			{
				_redo.Push(result);
				return;
			}
			ProjectData project = Project;
			Project = Project with
			{
				Changes = result.Before,
				Sources = result.SourcesBefore.SetItems(_explicitSources)
			};
			_redo.Push(result);
			Revision++;
			Edited?.Invoke(project, Project, "Undo " + result.Name);
		}
	}

	public void Redo()
	{
		if (_redo.TryPeek(out EditCommand result) && (!ReadOnly || result.SelectionOnly))
		{
			_redo.Pop();
			Selection = result.SelectionAfter;
			if (result.SelectionOnly)
			{
				_undo.Push(result);
				return;
			}
			ProjectData project = Project;
			Project = Project with
			{
				Changes = result.After,
				Sources = result.SourcesAfter.SetItems(_explicitSources)
			};
			_undo.Push(result);
			Revision++;
			Edited?.Invoke(project, Project, "Redo " + result.Name);
		}
	}

	public void ApplyExternal(ProjectDelta delta)
	{
		if (!delta.IsEmpty)
		{
			Project = delta.ApplyTo(Project);
			if (!delta.Sources.IsEmpty)
			{
				_explicitSources = _explicitSources.SetItems(delta.Sources);
			}
			Rebase(_undo, delta);
			Rebase(_redo, delta);
			Revision++;
			_links = null;
		}
	}

	private static void Rebase(Stack<EditCommand> stack, ProjectDelta delta)
	{
		if (stack.Count != 0)
		{
			EditCommand[] array = stack.ToArray();
			stack.Clear();
			for (int num = array.Length - 1; num >= 0; num--)
			{
				stack.Push(array[num].Rebased(delta));
			}
		}
	}

	private ScenePlacement RequireEditable(string id)
	{
		ScenePlacement scenePlacement = GetObject(id);
		if (!scenePlacement.CanEdit)
		{
			throw new InvalidOperationException(scenePlacement.Diagnostic ?? "This node family is read-only.");
		}
		return scenePlacement;
	}

	public void UpdateOutliner(Func<ProjectOutliner, ProjectOutliner> change, string name)
	{
		ProjectOutliner projectOutliner = Project.Changes.Outliner ?? ProjectOutliner.Empty;
		ProjectOutliner projectOutliner2 = change(projectOutliner).Validated();
		if (!(projectOutliner2 == projectOutliner))
		{
			Execute(name, Project.Changes with
			{
				Outliner = projectOutliner2
			}, placeNew: false);
		}
	}

	public void RenameObject(string id, string name)
	{
		name = name.Trim();
		if (name.Length == 0)
		{
			throw new InvalidOperationException("A name cannot be empty.");
		}
		if (name.Length > 200)
		{
			name = name.Substring(0, 200);
		}
		ChangeSet changeSet = Project.Changes;
		AuthoredElement value2;
		AuthoredCollision value3;
		RoadDefinition value4;
		if (changeSet.Added.TryGetValue(id, out AuthoredPlacement value))
		{
			if (value.Name != name)
			{
				changeSet = changeSet with
				{
					Added = changeSet.Added.SetItem(id, value with
					{
						Name = name
					})
				};
			}
		}
		else if (changeSet.Elements.TryGetValue(id, out value2))
		{
			if (value2.Name != name)
			{
				changeSet = changeSet with
				{
					Elements = changeSet.Elements.SetItem(id, value2 with
					{
						Name = name
					})
				};
			}
		}
		else if (changeSet.Collisions.TryGetValue(id, out value3))
		{
			if (value3.Name != name)
			{
				changeSet = changeSet with
				{
					Collisions = changeSet.Collisions.SetItem(id, value3 with
					{
						Name = name
					})
				};
			}
		}
		else if (changeSet.Roads.TryGetValue(id, out value4))
		{
			if (value4.Name != name)
			{
				changeSet = changeSet with
				{
					Roads = changeSet.Roads.SetItem(id, value4 with
					{
						Name = name
					})
				};
			}
		}
		else
		{
			ImmutableDictionary<string, TrafficLaneEdit> traffic = changeSet.Traffic;
			if (traffic != null && traffic.TryGetValue(id, out TrafficLaneEdit value5))
			{
				if (value5.Name != name)
				{
					changeSet = changeSet with
					{
						Traffic = changeSet.Traffic.SetItem(id, value5 with
						{
							Name = name
						})
					};
				}
			}
			else
			{
				ImmutableDictionary<string, ElevatorDefinition> elevators = changeSet.Elevators;
				if (elevators != null && elevators.TryGetValue(id, out ElevatorDefinition value6))
				{
					if (value6.Name != name)
					{
						changeSet = changeSet with
						{
							Elevators = changeSet.Elevators.SetItem(id, value6 with
							{
								Name = name
							})
						};
					}
				}
				else
				{
					ScenePlacement scenePlacement = TryGetObject(id);
					string label = (((object)scenePlacement != null && scenePlacement.Name == name) ? null : name);
					changeSet = changeSet with
					{
						Outliner = (changeSet.Outliner ?? ProjectOutliner.Empty).Update(new _003C_003Ez__ReadOnlySingleElementList<string>(id), (OutlinerEntry e) => e with
						{
							Label = label
						})
					};
				}
			}
		}
		if (changeSet != Project.Changes)
		{
			Execute("Rename", changeSet, placeNew: false);
		}
	}

	private ChangeSet PlaceNewObjects(ChangeSet before, ChangeSet after)
	{
		string defaultFolder = DefaultFolder;
		if (defaultFolder != null)
		{
			ProjectOutliner outliner = after.Outliner;
			if ((object)outliner != null && outliner.Folders.ContainsKey(defaultFolder))
			{
				string[] array = (from k in after.Added.Keys.Where((string k) => !before.Added.ContainsKey(k)).Concat(after.Elements.Keys.Where((string k) => !before.Elements.ContainsKey(k))).Concat(after.Collisions.Keys.Where((string k) => !before.Collisions.ContainsKey(k)))
						.Concat(after.Roads.Keys.Where((string k) => !before.Roads.ContainsKey(k)))
						.Concat((after.Traffic ?? ImmutableDictionary<string, TrafficLaneEdit>.Empty).Keys.Where((string k) =>
						{
							if (TrafficKeys.IsCreated(k))
							{
								ImmutableDictionary<string, TrafficLaneEdit> traffic = before.Traffic;
								if (traffic == null)
								{
									return true;
								}
								return !traffic.ContainsKey(k);
							}
							return false;
						}))
						.Concat((after.Elevators ?? ImmutableDictionary<string, ElevatorDefinition>.Empty).Keys.Where((string k) =>
						{
							ImmutableDictionary<string, ElevatorDefinition> elevators = before.Elevators;
							return elevators == null || !elevators.ContainsKey(k);
						}))
					where !outliner.Entries.ContainsKey(k)
					select k).ToArray();
				if (array.Length != 0)
				{
					return after with
					{
						Outliner = outliner.MoveObjects(array, defaultFolder)
					};
				}
				return after;
			}
		}
		return after;
	}

	private void Execute(string name, ChangeSet after, bool placeNew = true)
	{
		RefuseWhenReadOnly();
		if (placeNew)
		{
			after = PlaceNewObjects(Project.Changes, after);
		}
		ImmutableDictionary<ulong, ResourceIdentity> immutableDictionary = Project.Sources;
		foreach (PlacementEdit value in after.Modified.Values)
		{
			if (!immutableDictionary.ContainsKey(value.Source.Sector.Hash))
			{
				immutableDictionary = immutableDictionary.Add(value.Source.Sector.Hash, value.Source.Sector);
			}
		}
		foreach (AuthoredElement value2 in after.Elements.Values)
		{
			SourceAnchor template = value2.Template;
			if ((object)template != null && !immutableDictionary.ContainsKey(template.Sector.Hash))
			{
				immutableDictionary = immutableDictionary.Add(template.Sector.Hash, template.Sector);
			}
		}
		foreach (AuthoredPlacement value3 in after.Added.Values)
		{
			SourceAnchor template2 = value3.Template;
			if ((object)template2 != null && !immutableDictionary.ContainsKey(template2.Sector.Hash))
			{
				immutableDictionary = immutableDictionary.Add(template2.Sector.Hash, template2.Sector);
			}
		}
		ProjectData project = Project;
		_undo.Push(new EditCommand(name, Project.Changes, after, Project.Sources, immutableDictionary)
		{
			SelectionBefore = Selection,
			SelectionAfter = Selection
		});
		_redo.Clear();
		Project = Project with
		{
			Changes = after,
			Sources = immutableDictionary
		};
		Revision++;
		Edited?.Invoke(project, Project, name);
	}

	public static void ValidateProject(ProjectData project)
	{
		if (project.SchemaVersion != 1 || project.Id == Guid.Empty || project.ArchiveProfile != "vanilla-content-v1")
		{
			throw new InvalidDataException("Unsupported project schema, identity, or archive profile.");
		}
		string key;
		foreach (KeyValuePair<string, PlacementEdit> item in project.Changes.Modified)
		{
			item.Deconstruct(out key, out var value);
			string text = key;
			PlacementEdit placementEdit = value;
			if (text != placementEdit.Source.ObjectId || !project.Sources.TryGetValue(placementEdit.Source.Sector.Hash, out ResourceIdentity value2) || value2 != placementEdit.Source.Sector)
			{
				throw new InvalidDataException("Edit has an invalid or missing source baseline.");
			}
			if (placementEdit.Source.NodeIndex < 0 || placementEdit.Source.PlacementIndex < 0 || placementEdit.Source.PlacementIndex >= placementEdit.Source.ExpectedNodes)
			{
				throw new InvalidDataException("Edit references an invalid source placement.");
			}
			if (placementEdit.Source.InstanceIndex < -1 || (placementEdit.Source.InstanceIndex >= 0 && placementEdit.Source.InstanceIndex >= placementEdit.Source.ExpectedInstances))
			{
				throw new InvalidDataException("Edit references an invalid source instance.");
			}
			placementEdit.Transform?.Validated();
			if (!placementEdit.DisabledShapes.IsDefaultOrEmpty && (!NodeFamilies.IsCollision(placementEdit.Source.NodeType) || placementEdit.DisabledShapes.Any((int i) => i < 0)))
			{
				throw new InvalidDataException("Only collision actors have shapes to switch off.");
			}
		}
		foreach (KeyValuePair<string, AuthoredPlacement> item2 in project.Changes.Added)
		{
			item2.Deconstruct(out key, out var value3);
			string text2 = key;
			AuthoredPlacement authoredPlacement = value3;
			if (text2 != authoredPlacement.Id || !text2.StartsWith("a:", StringComparison.Ordinal) || authoredPlacement.Mesh.Hash == 0L)
			{
				throw new InvalidDataException("Authored object has an invalid identity or mesh.");
			}
			authoredPlacement.Transform.Validated();
			authoredPlacement.Occluder?.Validated();
			SourceAnchor template = authoredPlacement.Template;
			if ((object)template != null && (!project.Sources.TryGetValue(template.Sector.Hash, out ResourceIdentity value4) || value4 != template.Sector))
			{
				throw new InvalidDataException("A copied mesh node has no source baseline.");
			}
			foreach (string item3 in authoredPlacement.Replaces.IsDefault ? ImmutableArray<string>.Empty : authoredPlacement.Replaces)
			{
				if (!project.Changes.Modified.TryGetValue(item3, out PlacementEdit value5) || !value5.Deleted)
				{
					throw new InvalidDataException("A mesh copy must delete the node it replaces.");
				}
			}
			MeshEditDefinition meshEdit = authoredPlacement.MeshEdit;
			if ((object)meshEdit != null)
			{
				MeshEdits.Validate(meshEdit, authoredPlacement.Mesh);
			}
		}
		foreach (KeyValuePair<string, AuthoredCollision> item4 in project.Changes.Collisions ?? ImmutableDictionary<string, AuthoredCollision>.Empty)
		{
			item4.Deconstruct(out key, out var value6);
			string text3 = key;
			AuthoredCollision authoredCollision = value6;
			if (text3 != authoredCollision.Id)
			{
				throw new InvalidDataException("Collision has an invalid identity.");
			}
			foreach (string replace in authoredCollision.Validated().Replaces)
			{
				if (!project.Changes.Modified.TryGetValue(replace, out PlacementEdit value7) || !value7.Deleted)
				{
					throw new InvalidDataException("A collision copy must delete the game collision it replaces.");
				}
			}
		}
		foreach (KeyValuePair<string, AuthoredElement> item5 in project.Changes.Elements ?? ImmutableDictionary<string, AuthoredElement>.Empty)
		{
			item5.Deconstruct(out key, out var value8);
			string text4 = key;
			AuthoredElement authoredElement = value8;
			if (text4 != authoredElement.Id)
			{
				throw new InvalidDataException("Element has an invalid identity.");
			}
			AuthoredElement authoredElement2 = authoredElement.Validated();
			SourceAnchor template2 = authoredElement2.Template;
			if ((object)template2 != null && (!project.Sources.TryGetValue(template2.Sector.Hash, out ResourceIdentity value9) || value9 != template2.Sector))
			{
				throw new InvalidDataException("An element template has no source baseline.");
			}
			foreach (string replace2 in authoredElement2.Replaces)
			{
				if (!project.Changes.Modified.TryGetValue(replace2, out PlacementEdit value10) || !value10.Deleted)
				{
					throw new InvalidDataException("An element must delete the game node it replaces.");
				}
			}
		}
		foreach (KeyValuePair<string, RoadDefinition> item6 in project.Changes.Roads ?? ImmutableDictionary<string, RoadDefinition>.Empty)
		{
			item6.Deconstruct(out key, out var value11);
			string text5 = key;
			RoadDefinition roadDefinition = value11;
			if (text5 != roadDefinition.Id)
			{
				throw new InvalidDataException("Road has an invalid identity.");
			}
			roadDefinition.Validated();
			foreach (string item7 in roadDefinition.Replaces.IsDefault ? ImmutableArray<string>.Empty : roadDefinition.Replaces)
			{
				if (!project.Changes.Modified.TryGetValue(item7, out PlacementEdit value12) || !value12.Deleted)
				{
					throw new InvalidDataException("A rebuilt road must delete every vanilla piece it replaces.");
				}
			}
		}
		foreach (KeyValuePair<string, ElevatorDefinition> item8 in project.Changes.Elevators ?? ImmutableDictionary<string, ElevatorDefinition>.Empty)
		{
			item8.Deconstruct(out key, out var value13);
			string text6 = key;
			ElevatorDefinition elevatorDefinition = value13;
			if (text6 != elevatorDefinition.Id)
			{
				throw new InvalidDataException("Elevator has an invalid identity.");
			}
			elevatorDefinition.Validated();
		}
		(project.Changes.Outliner ?? ProjectOutliner.Empty).Validated();
		foreach (KeyValuePair<string, TrafficLaneEdit> item9 in project.Changes.Traffic ?? ImmutableDictionary<string, TrafficLaneEdit>.Empty)
		{
			item9.Deconstruct(out key, out var value14);
			string text7 = key;
			TrafficLaneEdit trafficLaneEdit = value14;
			if (text7 != trafficLaneEdit.Key)
			{
				throw new InvalidDataException("Traffic lane has an invalid key.");
			}
			trafficLaneEdit.Validated();
			foreach (CrowdLaneFragment item10 in trafficLaneEdit.State.Crowd?.Fragments ?? ImmutableArray<CrowdLaneFragment>.Empty)
			{
				string profileId = item10.ProfileId;
				if (profileId != null && !project.Changes.CrowdProfiles.ContainsKey(profileId))
				{
					throw new InvalidDataException("A route refers to a missing crowd profile: " + profileId);
				}
			}
		}
		foreach (KeyValuePair<string, CrowdProfile> crowdProfile2 in project.Changes.CrowdProfiles)
		{
			crowdProfile2.Deconstruct(out key, out var value15);
			string text8 = key;
			CrowdProfile crowdProfile = value15;
			if (text8 != crowdProfile.Id)
			{
				throw new InvalidDataException("A crowd profile has an invalid identity.");
			}
			crowdProfile.Validated();
		}
		foreach (KeyValuePair<string, TerrainCellData> item11 in project.Changes.Terrain ?? ImmutableDictionary<string, TerrainCellData>.Empty)
		{
			item11.Deconstruct(out key, out var value16);
			string text9 = key;
			TerrainCellData terrainCellData = value16;
			byte[] array = terrainCellData?.Data;
			if (array == null || array.Length <= 0)
			{
				throw new InvalidDataException("A terrain cell has no data.");
			}
			TerrainCellEdit terrainCellEdit;
			try
			{
				terrainCellEdit = terrainCellData.Read();
			}
			catch (Exception ex) when ((ex is FormatException || ex is EndOfStreamException || ex is InvalidDataException) ? true : false)
			{
				throw new InvalidDataException("A terrain cell's data is unreadable: " + ex.Message, ex);
			}
			if (terrainCellEdit.Cell.ToString() != text9)
			{
				throw new InvalidDataException("A terrain cell's data belongs to another cell.");
			}
		}
		ValidateMaterials(project);
		ValidateNavigation(project);
		NodeReferences.ValidateProject(project);
	}

	public IReadOnlyList<string> Import(string name, string folder, IEnumerable<AuthoredPlacement> objects, IEnumerable<AuthoredElement> elements, IEnumerable<AuthoredCollision> collisions, IEnumerable<PlacementEdit> edits, IReadOnlyDictionary<string, ImmutableArray<string>> folders, IReadOnlySet<string> hidden)
	{
		ChangeSet changeSet = Project.Changes;
		List<string> list = new List<string>();
		foreach (AuthoredPlacement @object in objects)
		{
			if (@object.Mesh.Hash == 0L || string.IsNullOrWhiteSpace(@object.Mesh.Path))
			{
				throw new InvalidDataException("An added object requires a resource reference.");
			}
			if (!@object.Id.StartsWith("a:", StringComparison.Ordinal) || changeSet.Added.ContainsKey(@object.Id))
			{
				throw new InvalidOperationException("An added object needs a new a: identity.");
			}
			AuthoredPlacement authoredPlacement = @object with
			{
				Transform = @object.Transform.Validated(),
				Occluder = @object.Occluder?.Validated(),
				StreamingDistance = ValidStreamingDistance(@object.StreamingDistance)
			};
			changeSet = changeSet with
			{
				Added = changeSet.Added.Add(authoredPlacement.Id, authoredPlacement)
			};
			list.Add(authoredPlacement.Id);
		}
		foreach (AuthoredElement element in elements)
		{
			AuthoredElement authoredElement = element.Validated();
			if (changeSet.Elements.ContainsKey(authoredElement.Id))
			{
				throw new InvalidOperationException("An element with this identity already exists.");
			}
			changeSet = changeSet with
			{
				Elements = changeSet.Elements.Add(authoredElement.Id, authoredElement)
			};
			list.Add(authoredElement.Id);
		}
		foreach (AuthoredCollision collision in collisions)
		{
			AuthoredCollision authoredCollision = collision.Validated();
			if (changeSet.Collisions.ContainsKey(authoredCollision.Id))
			{
				throw new InvalidOperationException("A collision with this identity already exists.");
			}
			changeSet = changeSet with
			{
				Collisions = changeSet.Collisions.Add(authoredCollision.Id, authoredCollision)
			};
			list.Add(authoredCollision.Id);
		}
		int num = 0;
		foreach (PlacementEdit edit in edits)
		{
			string objectId = edit.Source.ObjectId;
			changeSet.Modified.TryGetValue(objectId, out PlacementEdit value);
			ImmutableArray<int> disabledShapes = (((object)value != null && !value.DisabledShapes.IsDefault) ? value.DisabledShapes : ImmutableArray<int>.Empty).Union(edit.DisabledShapes.IsDefault ? ImmutableArray<int>.Empty : edit.DisabledShapes).Order().ToImmutableArray();
			SourceAnchor source = value?.Source ?? edit.Source;
			PlacementTransform? transform = edit.Transform;
			PlacementEdit placementEdit = new PlacementEdit(source, transform.HasValue ? new PlacementTransform?(transform.GetValueOrDefault().Validated()) : value?.Transform, edit.Deleted || (value?.Deleted ?? false))
			{
				DisabledShapes = disabledShapes
			};
			if (!(value == placementEdit))
			{
				changeSet = changeSet with
				{
					Modified = changeSet.Modified.SetItem(objectId, placementEdit)
				};
				num++;
			}
		}
		if (list.Count == 0 && num == 0)
		{
			return list;
		}
		ProjectOutliner outliner;
		string root;
		Dictionary<string, string> made;
		if (list.Count != 0)
		{
			outliner = changeSet.Outliner ?? ProjectOutliner.Empty;
			string defaultFolder = DefaultFolder;
			string parent = ((defaultFolder != null && outliner.Folders.ContainsKey(defaultFolder)) ? defaultFolder : null);
			root = ProjectOutliner.NewFolderId();
			outliner = outliner.AddFolder(root, string.IsNullOrWhiteSpace(folder) ? "Import" : folder, parent);
			made = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (IGrouping<string, string> item in from id in list
				group id by FolderOf(folders.GetValueOrDefault(id)))
			{
				outliner = outliner.MoveObjects(item, item.Key);
			}
			string[] array = list.Where(hidden.Contains).ToArray();
			if (array.Length != 0)
			{
				outliner = outliner.SetHidden(array, Array.Empty<string>(), hidden: true);
			}
			changeSet = changeSet with
			{
				Outliner = outliner.Validated()
			};
		}
		NodeReferences.ValidateProject(Project with
		{
			Changes = changeSet
		});
		Execute(name, changeSet, placeNew: false);
		return list;
		string FolderOf(ImmutableArray<string> path)
		{
			string text = root;
			string text2 = "";
			foreach (string item2 in path.IsDefault ? ImmutableArray<string>.Empty : path)
			{
				text2 = text2 + "\u001f" + item2;
				if (!made.TryGetValue(text2, out string value2))
				{
					value2 = ProjectOutliner.NewFolderId();
					outliner = outliner.AddFolder(value2, string.IsNullOrWhiteSpace(item2) ? "Group" : item2, text);
					made[text2] = value2;
				}
				text = value2;
			}
			return text;
		}
	}

	public void SetMaterials(IEnumerable<ProjectMaterial> materials, string name)
	{
		ImmutableDictionary<string, ProjectMaterial> immutableDictionary = Materials;
		foreach (ProjectMaterial item in materials.Select((ProjectMaterial m) => m.Validated()))
		{
			immutableDictionary = immutableDictionary.SetItem(item.Id, item);
		}
		if (immutableDictionary != Materials)
		{
			Execute(name, Project.Changes with
			{
				Materials = immutableDictionary
			}, placeNew: false);
		}
	}

	public void UpdateMaterial(ProjectMaterial material)
	{
		if (!Materials.TryGetValue(material.Id, out ProjectMaterial value))
		{
			throw new InvalidOperationException("Unknown project material: " + material.Id);
		}
		if (!(value == material))
		{
			SetMaterials(new _003C_003Ez__ReadOnlySingleElementList<ProjectMaterial>(material), "Edit material");
		}
	}

	public void RemoveMaterial(string id)
	{
		if (!Materials.ContainsKey(id))
		{
			return;
		}
		ImmutableDictionary<string, AuthoredPlacement> immutableDictionary = Project.Changes.Added;
		foreach (var (key, authoredPlacement2) in immutableDictionary)
		{
			if (!authoredPlacement2.Materials.IsDefaultOrEmpty && authoredPlacement2.Materials.Any((SlotMaterial s) => s.Material == id))
			{
				immutableDictionary = immutableDictionary.SetItem(key, authoredPlacement2 with
				{
					Materials = ImmutableCollectionsMarshal.AsImmutableArray(authoredPlacement2.Materials.Where((SlotMaterial s) => s.Material != id).ToArray())
				});
			}
		}
		Execute("Delete material", Project.Changes with
		{
			Materials = Materials.Remove(id),
			Added = immutableDictionary
		}, placeNew: false);
	}

	public IEnumerable<string> ObjectsWearing(string materialId)
	{
		return from a in Project.Changes.Added.Values
			where !a.Materials.IsDefaultOrEmpty && a.Materials.Any((SlotMaterial s) => s.Material == materialId)
			select a.Id;
	}

	public bool CanWearMaterials(string id, out string reason)
	{
		reason = "";
		ScenePlacement scenePlacement = TryGetObject(id);
		if ((object)scenePlacement == null)
		{
			reason = "Unknown object.";
			return false;
		}
		if ((object)scenePlacement.Added != null)
		{
			return true;
		}
		if ((object)scenePlacement.Element != null || (object)scenePlacement.ElementProperties != null)
		{
			reason = "Lights, effects, sounds and decals have no mesh slots.";
			return false;
		}
		SourcePlacement original = scenePlacement.Original;
		if ((object)original == null || (object)original.Mesh == null || scenePlacement.Deleted || scenePlacement.IsCollision)
		{
			reason = "Only meshes have material slots.";
			return false;
		}
		if (!scenePlacement.CanEdit)
		{
			reason = scenePlacement.Diagnostic ?? "This node family is read-only.";
			return false;
		}
		if (original.OccluderNode)
		{
			reason = "Occluders are not drawn.";
			return false;
		}
		if (!original.Deformation.IsDefaultOrEmpty)
		{
			reason = "Road pieces are bent from their template: rebuild the road as a project road and change its type instead.";
			return false;
		}
		if (!original.EntityParts.IsDefaultOrEmpty || (object)original.Entity != null)
		{
			reason = "Entities (doors, devices) take their meshes from their template.";
			return false;
		}
		if (!original.InstanceOffsets.IsDefaultOrEmpty)
		{
			reason = "This node draws its mesh several times: it cannot be copied.";
			return false;
		}
		bool num;
		if (original.Source.InstanceIndex < 0)
		{
			if (NodeFamilies.IsStaticMesh(original.Source.NodeType))
			{
				goto IL_013d;
			}
			num = !NodeFamilies.WholeNode.Contains(original.Source.NodeType);
		}
		else
		{
			num = original.Support != PlacementSupport.InstancedMesh;
		}
		if (num)
		{
			reason = "This node family cannot be copied into the project.";
			return false;
		}
		goto IL_013d;
		IL_013d:
		return true;
	}

	public IReadOnlyList<string> AssignMaterial(IEnumerable<string> ids, string slot, string? materialId, IEnumerable<ProjectMaterial>? add = null)
	{
		return AssignMaterial(ids, new _003C_003Ez__ReadOnlySingleElementList<string>(slot), materialId, add);
	}

	public IReadOnlyList<string> AssignMaterial(IEnumerable<string> ids, IReadOnlyCollection<string> slotNames, string? materialId, IEnumerable<ProjectMaterial>? add = null)
	{
		if (slotNames.Count == 0 || slotNames.Any((string slot) => string.IsNullOrWhiteSpace(slot) || slot.Length > 256))
		{
			throw new InvalidOperationException("A material slot needs a name.");
		}
		ImmutableDictionary<string, ProjectMaterial> immutableDictionary = Materials;
		foreach (ProjectMaterial item in (add ?? Array.Empty<ProjectMaterial>()).Select((ProjectMaterial m) => m.Validated()))
		{
			immutableDictionary = immutableDictionary.SetItem(item.Id, item);
		}
		if (materialId != null && !immutableDictionary.ContainsKey(materialId))
		{
			throw new InvalidOperationException("Unknown project material: " + materialId);
		}
		ChangeSet changeSet = Project.Changes with
		{
			Materials = immutableDictionary
		};
		List<string> list = new List<string>();
		foreach (string item2 in ids.Distinct(StringComparer.Ordinal))
		{
			if (!CanWearMaterials(item2, out string reason))
			{
				throw new InvalidOperationException(reason);
			}
			ScenePlacement scenePlacement = GetObject(item2);
			AuthoredPlacement added = scenePlacement.Added;
			if ((object)added != null)
			{
				ImmutableArray<SlotMaterial> immutableArray = slotNames.Aggregate(added.Materials, (ImmutableArray<SlotMaterial> slots, string slot) => Assign(slots, slot, materialId));
				if (immutableArray != added.Materials)
				{
					changeSet = changeSet with
					{
						Added = changeSet.Added.SetItem(item2, added with
						{
							Materials = immutableArray
						})
					};
				}
				list.Add(item2);
				continue;
			}
			if (materialId == null)
			{
				list.Add(item2);
				continue;
			}
			SourcePlacement original = scenePlacement.Original;
			string text = "a:" + Guid.NewGuid().ToString("N");
			AuthoredPlacement value = new AuthoredPlacement(text, scenePlacement.Name, original.Mesh, scenePlacement.Transform.Validated())
			{
				Template = ((original.Source.InstanceIndex >= 0) ? null : original.Source),
				Replaces = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { item2 }),
				Occluder = ((original.Source.InstanceIndex >= 0) ? null : original.Occluder),
				Materials = slotNames.Aggregate(ImmutableArray<SlotMaterial>.Empty, (ImmutableArray<SlotMaterial> slots, string slot) => Assign(slots, slot, materialId))
			};
			changeSet.Modified.TryGetValue(item2, out PlacementEdit value2);
			changeSet = changeSet with
			{
				Modified = changeSet.Modified.SetItem(item2, new PlacementEdit(original.Source, value2?.Transform, Deleted: true)),
				Added = changeSet.Added.Add(text, value)
			};
			OutlinerEntry entry = (changeSet.Outliner ?? ProjectOutliner.Empty).Entries.GetValueOrDefault(item2);
			if ((object)entry != null)
			{
				changeSet = changeSet with
				{
					Outliner = (changeSet.Outliner ?? ProjectOutliner.Empty).Update(new _003C_003Ez__ReadOnlySingleElementList<string>(text), (OutlinerEntry _) => entry)
				};
			}
			list.Add(text);
		}
		if (changeSet != Project.Changes)
		{
			Execute((materialId == null) ? "Restore mesh material" : "Apply material", changeSet);
		}
		return list;
	}

	public IReadOnlyList<string> AddBatch(IEnumerable<AuthoredPlacement> objects, IEnumerable<AuthoredElement> elements, IEnumerable<AuthoredCollision> collisions, IReadOnlyCollection<ProjectMaterial> materials, string name)
	{
		List<AuthoredPlacement> list = objects.ToList();
		List<ProjectMaterial> list2 = (from m in materials.Where((ProjectMaterial m) => !Materials.ContainsKey(m.Id)).DistinctBy((ProjectMaterial m) => m.Id)
			select m.Validated()).ToList();
		HashSet<string> known = Materials.Keys.Concat(list2.Select((ProjectMaterial m) => m.Id)).ToHashSet(StringComparer.Ordinal);
		foreach (AuthoredPlacement item in list)
		{
			if (!item.Materials.IsDefaultOrEmpty && item.Materials.Any((SlotMaterial s) => !known.Contains(s.Material)))
			{
				throw new InvalidOperationException("An added object wears a material the project does not have.");
			}
		}
		if (list2.Count == 0)
		{
			return AddBatch(list, elements, collisions, name);
		}
		int count = _undo.Count;
		SetMaterials(list2, name);
		IReadOnlyList<string> readOnlyList;
		try
		{
			readOnlyList = AddBatch(list, elements, collisions, name);
		}
		catch
		{
			DropLastStep(count);
			throw;
		}
		if (readOnlyList.Count == 0)
		{
			DropLastStep(count);
			return readOnlyList;
		}
		EditCommand editCommand = _undo.Pop();
		EditCommand editCommand2 = _undo.Pop();
		_undo.Push(new EditCommand(name, editCommand2.Before, editCommand.After, editCommand2.SourcesBefore, editCommand.SourcesAfter)
		{
			SelectionBefore = editCommand2.SelectionBefore,
			SelectionAfter = editCommand.SelectionAfter
		});
		return readOnlyList;
	}

	private void DropLastStep(int depth)
	{
		if (_undo.Count > depth)
		{
			Undo();
			_redo.TryPop(out EditCommand _);
		}
	}

	public int ClearMaterials(IEnumerable<string> ids)
	{
		ImmutableDictionary<string, AuthoredPlacement> immutableDictionary = Project.Changes.Added;
		int num = 0;
		foreach (string item in ids.Distinct(StringComparer.Ordinal))
		{
			if (immutableDictionary.TryGetValue(item, out var value) && !value.Materials.IsDefaultOrEmpty)
			{
				immutableDictionary = immutableDictionary.SetItem(item, value with
				{
					Materials = ImmutableArray<SlotMaterial>.Empty
				});
				num++;
			}
		}
		if (num > 0)
		{
			Execute("Restore mesh materials", Project.Changes with
			{
				Added = immutableDictionary
			});
		}
		return num;
	}

	private static ImmutableArray<SlotMaterial> Assign(ImmutableArray<SlotMaterial> slots, string slot, string? material)
	{
		ImmutableArray<SlotMaterial> immutableArray = (slots.IsDefault ? ImmutableArray<SlotMaterial>.Empty : slots);
		if (immutableArray.FirstOrDefault((SlotMaterial s) => s.Slot == slot)?.Material == material)
		{
			return slots;
		}
		IEnumerable<SlotMaterial> enumerable = immutableArray.Where((SlotMaterial s) => s.Slot != slot);
		return ImmutableCollectionsMarshal.AsImmutableArray(((material == null) ? enumerable : enumerable.Append(new SlotMaterial(slot, material))).OrderBy((SlotMaterial s) => s.Slot, StringComparer.Ordinal).ToArray());
	}

	private static void ValidateMaterials(ProjectData project)
	{
		ImmutableDictionary<string, ProjectMaterial> immutableDictionary = project.Changes.Materials ?? ImmutableDictionary<string, ProjectMaterial>.Empty;
		foreach (var (text2, projectMaterial2) in immutableDictionary)
		{
			if (text2 != projectMaterial2.Id)
			{
				throw new InvalidDataException("Material has an invalid identity.");
			}
			projectMaterial2.Validated();
		}
		foreach (AuthoredPlacement value in project.Changes.Added.Values)
		{
			if (value.Materials.IsDefaultOrEmpty)
			{
				continue;
			}
			if (value.Materials.Select((SlotMaterial s) => s.Slot).Distinct(StringComparer.Ordinal).Count() != value.Materials.Length)
			{
				throw new InvalidDataException("A mesh slot wears two materials.");
			}
			foreach (SlotMaterial material in value.Materials)
			{
				if (string.IsNullOrWhiteSpace(material.Slot) || !immutableDictionary.ContainsKey(material.Material))
				{
					throw new InvalidDataException("A mesh slot wears a material the project does not have.");
				}
			}
		}
	}

	public bool CanEditMesh(string id, out string reason)
	{
		return CanWearMaterials(id, out reason);
	}

	public string BeginMeshEdit(string id)
	{
		if (!CanEditMesh(id, out string reason))
		{
			throw new InvalidOperationException(reason);
		}
		ScenePlacement scenePlacement = GetObject(id);
		ChangeSet changes = Project.Changes;
		AuthoredPlacement added = scenePlacement.Added;
		if ((object)added != null)
		{
			if ((object)added.MeshEdit != null)
			{
				return id;
			}
			Execute("Edit mesh", changes with
			{
				Added = changes.Added.SetItem(id, added with
				{
					MeshEdit = new MeshEditDefinition(id, scenePlacement.Name, added.Mesh)
				})
			}, placeNew: false);
			return id;
		}
		SourcePlacement original = scenePlacement.Original;
		string text = "a:" + Guid.NewGuid().ToString("N");
		bool flag = original.Source.InstanceIndex >= 0;
		AuthoredPlacement authoredPlacement = new AuthoredPlacement(text, scenePlacement.Name, original.Mesh, scenePlacement.Transform.Validated())
		{
			Template = (flag ? null : original.Source),
			Replaces = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { id }),
			Occluder = (flag ? null : original.Occluder)
		};
		float maxStreamingDistance = original.MaxStreamingDistance;
		authoredPlacement.StreamingDistance = ((maxStreamingDistance > 0f && maxStreamingDistance <= 10000f) ? new float?(original.MaxStreamingDistance) : ((float?)null));
		authoredPlacement.MeshEdit = new MeshEditDefinition(text, scenePlacement.Name, original.Mesh);
		AuthoredPlacement value = authoredPlacement;
		changes.Modified.TryGetValue(id, out PlacementEdit value2);
		changes = changes with
		{
			Modified = changes.Modified.SetItem(id, new PlacementEdit(original.Source, value2?.Transform, Deleted: true)),
			Added = changes.Added.Add(text, value)
		};
		OutlinerEntry entry = (changes.Outliner ?? ProjectOutliner.Empty).Entries.GetValueOrDefault(id);
		if ((object)entry != null)
		{
			changes = changes with
			{
				Outliner = (changes.Outliner ?? ProjectOutliner.Empty).Update(new _003C_003Ez__ReadOnlySingleElementList<string>(text), (OutlinerEntry _) => entry)
			};
		}
		Execute("Edit mesh", changes, placeNew: false);
		return text;
	}

	public void EditMesh(string id, IReadOnlyList<MeshEditOp> ops, string? name = null)
	{
		if (ops.Count == 0)
		{
			return;
		}
		MeshEditDefinition meshEditDefinition;
		if (Project.Changes.Added.TryGetValue(id, out AuthoredPlacement value))
		{
			MeshEditDefinition meshEdit = value.MeshEdit;
			if ((object)meshEdit != null)
			{
				if (ops.Count == 1 && ops[0] is UvCornersOp uvCornersOp && !meshEdit.Ops.IsDefaultOrEmpty)
				{
					ImmutableArray<MeshEditOp> ops2 = meshEdit.Ops;
					if (ops2[ops2.Length - 1] is UvCornersOp uvCornersOp2 && uvCornersOp2.Channel == uvCornersOp.Channel)
					{
						meshEditDefinition = meshEdit with
						{
							Ops = meshEdit.Ops.SetItem(meshEdit.Ops.Length - 1, UvCornersOp.Merge(uvCornersOp2, uvCornersOp))
						};
						goto IL_00e5;
					}
				}
				meshEditDefinition = meshEdit with
				{
					Ops = meshEdit.Ops.AddRange(ops)
				};
				goto IL_00e5;
			}
		}
		throw new InvalidOperationException("This object's mesh is not being edited.");
		IL_00e5:
		MeshEditDefinition meshEditDefinition2 = meshEditDefinition;
		MeshEdits.Validate(meshEditDefinition2, value.Mesh);
		Execute(name ?? ops[0].Describe(), Project.Changes with
		{
			Added = Project.Changes.Added.SetItem(id, value with
			{
				MeshEdit = meshEditDefinition2
			})
		}, placeNew: false);
	}

	public void SetMeshEdit(string id, MeshEditDefinition? edit, string name)
	{
		if (!Project.Changes.Added.TryGetValue(id, out AuthoredPlacement value))
		{
			throw new InvalidOperationException("Only project objects carry a mesh edit.");
		}
		if ((object)edit != null)
		{
			MeshEdits.Validate(edit, value.Mesh);
		}
		if (!object.Equals(value.MeshEdit, edit))
		{
			Execute(name, Project.Changes with
			{
				Added = Project.Changes.Added.SetItem(id, value with
				{
					MeshEdit = edit
				})
			}, placeNew: false);
		}
	}

	public string AddNavZone(NavZone zone, string name = "Add navigation zone")
	{
		NavZone navZone = zone.Validated();
		if (NavZones.ContainsKey(navZone.Id))
		{
			throw new InvalidOperationException("A navigation zone with this identity already exists.");
		}
		Execute(name, Project.Changes with
		{
			NavZones = NavZones.Add(navZone.Id, navZone)
		}, placeNew: false);
		return navZone.Id;
	}

	public IReadOnlyList<string> AddNavZones(IEnumerable<NavZone> zones, string name = "Add navigation zones")
	{
		ImmutableDictionary<string, NavZone> immutableDictionary = NavZones;
		List<string> list = new List<string>();
		foreach (NavZone zone in zones)
		{
			NavZone navZone = zone.Validated();
			if (immutableDictionary.ContainsKey(navZone.Id))
			{
				throw new InvalidOperationException("A navigation zone with this identity already exists.");
			}
			immutableDictionary = immutableDictionary.Add(navZone.Id, navZone);
			list.Add(navZone.Id);
		}
		if (list.Count > 0)
		{
			Execute(name, Project.Changes with
			{
				NavZones = immutableDictionary
			}, placeNew: false);
		}
		return list;
	}

	public void UpdateNavZone(NavZone zone, string name = "Edit navigation zone")
	{
		NavZone navZone = zone.Validated();
		if (!NavZones.TryGetValue(navZone.Id, out NavZone value))
		{
			throw new InvalidOperationException("The navigation zone no longer exists.");
		}
		if (!(value == navZone))
		{
			Execute(name, Project.Changes with
			{
				NavZones = NavZones.SetItem(navZone.Id, navZone)
			}, placeNew: false);
		}
	}

	public void RemoveNavZones(IEnumerable<string> ids, string name = "Delete navigation zone")
	{
		ImmutableDictionary<string, NavZone> immutableDictionary = NavZones.RemoveRange(ids);
		if (immutableDictionary != NavZones)
		{
			Execute(name, Project.Changes with
			{
				NavZones = immutableDictionary
			}, placeNew: false);
		}
	}

	public void SetNavTiles(IReadOnlyDictionary<string, NavTileData?> tiles)
	{
		RefuseWhenReadOnly();
		ImmutableDictionary<string, NavTileData> immutableDictionary = NavTiles;
		foreach (var (key, navTileData2) in tiles)
		{
			NavTileKey.Parse(key);
			immutableDictionary = (((object)navTileData2 == null) ? immutableDictionary.Remove(key) : immutableDictionary.SetItem(key, navTileData2));
		}
		if (immutableDictionary != NavTiles)
		{
			ProjectData project = Project;
			Project = Project with
			{
				Changes = Project.Changes with
				{
					NavTiles = immutableDictionary
				}
			};
			Revision++;
			Edited?.Invoke(project, Project, "Navigation");
		}
	}

	private static void ValidateNavigation(ProjectData project)
	{
		string key;
		foreach (KeyValuePair<string, NavZone> item in project.Changes.NavZones ?? ImmutableDictionary<string, NavZone>.Empty)
		{
			item.Deconstruct(out key, out var value);
			string text = key;
			NavZone navZone = value;
			if ((object)navZone == null || text != navZone.Id)
			{
				throw new InvalidDataException("A navigation zone has an invalid identity.");
			}
			navZone.Validated();
		}
		foreach (KeyValuePair<string, NavTileData> item2 in project.Changes.NavTiles ?? ImmutableDictionary<string, NavTileData>.Empty)
		{
			item2.Deconstruct(out key, out var value2);
			string key2 = key;
			NavTileData navTileData = value2;
			byte[] array = navTileData?.Data;
			if (array == null || array.Length <= 0 || navTileData.Source == null)
			{
				throw new InvalidDataException("A navigation tile has no data.");
			}
			NavTileKey navTileKey;
			NavTile navTile;
			try
			{
				navTileKey = NavTileKey.Parse(key2);
				navTile = navTileData.Read();
			}
			catch (Exception ex) when ((ex is FormatException || ex is InvalidDataException || ex is EndOfStreamException) ? true : false)
			{
				throw new InvalidDataException("A navigation tile's data is unreadable: " + ex.Message, ex);
			}
			if (navTile.X != navTileKey.X || navTile.Y != navTileKey.Y || navTile.Agent != navTileKey.Agent)
			{
				throw new InvalidDataException("A navigation tile's data belongs to another tile.");
			}
		}
	}

	public void LinkNifProp(string interactionId, string field, string targetId)
	{
		AuthoredElement authoredElement = RequireEditable(interactionId).Element ?? throw new InvalidOperationException("Select an NIF interaction.");
		NifInteraction nifInteraction = authoredElement.Properties.Interaction ?? throw new InvalidOperationException("Select an NIF interaction.");
		if (!NifCatalog.Get(nifInteraction.Type).Fields.Any((NifField f) => f.Key == field && f.Kind == "reference"))
		{
			throw new InvalidDataException("Unknown NIF prop field.");
		}
		ScenePlacement scenePlacement = RequireEditable(targetId);
		ChangeSet changeSet = Project.Changes;
		bool flag = (object)scenePlacement.Element != null;
		if (flag)
		{
			ElementKind kind = scenePlacement.Element.Properties.Kind;
			bool flag2 = (uint)(kind - 5) <= 1u;
			flag = !flag2;
		}
		if (flag || ((object)scenePlacement.Element == null && (object)scenePlacement.Added == null))
		{
			throw new InvalidOperationException("Link an authored mesh or entity, or paste an existing game NodeRef.");
		}
		string text = NodeReferences.Of(Project, targetId);
		if (text.Length == 0)
		{
			text = NodeReferences.Generated(Project.Id, targetId, scenePlacement.Name);
			AuthoredPlacement added = scenePlacement.Added;
			changeSet = (((object)added == null) ? (changeSet with
			{
				Elements = changeSet.Elements.SetItem(targetId, scenePlacement.Element with
				{
					NodeReference = text
				})
			}) : (changeSet with
			{
				Added = changeSet.Added.SetItem(targetId, added with
				{
					NodeReference = text
				})
			}));
		}
		string key = field;
		string value = text;
		JsonNodeOptions? options = null;
		NifInteraction interaction = nifInteraction.WithSetting(key, JsonValue.Create(value, options)) with
		{
			ObjectLinks = nifInteraction.ObjectLinks.SetItem(field, targetId)
		};
		changeSet = changeSet with
		{
			Elements = changeSet.Elements.SetItem(interactionId, authoredElement with
			{
				Properties = authoredElement.Properties with
				{
					Interaction = interaction
				}
			})
		};
		NodeReferences.ValidateProject(Project with
		{
			Changes = changeSet
		});
		Execute("Link NIF prop", changeSet);
	}

	public void SetNodeReference(string id, string reference)
	{
		reference = NodeReferences.Validate(reference.Trim());
		ScenePlacement scenePlacement = RequireEditable(id);
		AuthoredElement? element = scenePlacement.Element;
		if ((object)element != null && element.ReplacesNativePopulation)
		{
			throw new InvalidOperationException("A native replacement keeps its original NodeRef. Duplicate it to create a new identity.");
		}
		if (scenePlacement.Element?.NodeReference == reference || scenePlacement.Added?.NodeReference == reference)
		{
			return;
		}
		ChangeSet changes = Project.Changes;
		AuthoredElement element2 = scenePlacement.Element;
		bool flag = (object)element2 != null;
		if (flag)
		{
			ElementKind kind = element2.Properties.Kind;
			bool flag2 = (uint)(kind - 8) <= 3u;
			flag = !flag2;
		}
		if (flag)
		{
			changes = changes with
			{
				Elements = changes.Elements.SetItem(id, element2 with
				{
					NodeReference = reference
				})
			};
		}
		else
		{
			AuthoredPlacement added = scenePlacement.Added;
			if ((object)added == null)
			{
				throw new InvalidOperationException("NodeRefs can be assigned to project meshes and game-node elements. Existing game references are read-only.");
			}
			changes = changes with
			{
				Added = changes.Added.SetItem(id, added with
				{
					NodeReference = reference
				})
			};
		}
		NodeReferences.ValidateProject(Project with
		{
			Changes = changes
		});
		Execute("Set NodeRef", changes);
	}

	public ProjectNote AddNote(NoteKind kind, string text, IEnumerable<Vector3> points, IEnumerable<string>? objectIds = null)
	{
		List<Vector3> points2 = points.ToList();
		List<string> list = objectIds?.Where((string id) => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList() ?? new List<string>();
		ValidateNote(kind, text, points2, list);
		ProjectNote projectNote = ProjectNote.Create(ProjectNote.NextId(Notes.Keys), kind, text, points2, list);
		Execute("Add note", Project.Changes with
		{
			Notes = Notes.SetItem(projectNote.Id, projectNote)
		}, placeNew: false);
		return projectNote;
	}

	public void ResolveNote(string id, string reply)
	{
		if (!Notes.TryGetValue(id, out ProjectNote value))
		{
			throw new InvalidOperationException("Unknown note: " + id);
		}
		string text = (reply ?? "").Trim();
		if (text.Length == 0)
		{
			throw new ArgumentException("A reply is required to resolve a note.", "reply");
		}
		Execute("Resolve note", Project.Changes with
		{
			Notes = Notes.SetItem(id, value with
			{
				Resolved = true,
				Reply = text
			})
		}, placeNew: false);
	}

	public void ReopenNote(string id)
	{
		if (!Notes.TryGetValue(id, out ProjectNote value))
		{
			throw new InvalidOperationException("Unknown note: " + id);
		}
		Execute("Reopen note", Project.Changes with
		{
			Notes = Notes.SetItem(id, value with
			{
				Resolved = false,
				Reply = ""
			})
		}, placeNew: false);
	}

	public void RemoveNote(string id)
	{
		if (Notes.ContainsKey(id))
		{
			Execute("Delete note", Project.Changes with
			{
				Notes = Notes.Remove(id)
			}, placeNew: false);
		}
	}

	private static void ValidateNote(NoteKind kind, string text, IReadOnlyCollection<Vector3> points, IReadOnlyCollection<string> ids)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			throw new ArgumentException("A note needs a text.", "text");
		}
		switch (kind)
		{
		case NoteKind.Point:
			if (points.Count != 1)
			{
				throw new ArgumentException("A point note holds one point.");
			}
			break;
		case NoteKind.Objects:
			if (ids.Count == 0)
			{
				throw new ArgumentException("An objects note holds at least one object.");
			}
			break;
		case NoteKind.Line:
			if (points.Count < 2)
			{
				throw new ArgumentException("A line note holds two points at least.");
			}
			break;
		case NoteKind.Box:
			if (points.Count != 2)
			{
				throw new ArgumentException("A box note holds two opposite corners.");
			}
			break;
		}
		if (points.Any((Vector3 p) => !float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)))
		{
			throw new ArgumentException("A note point must be finite.");
		}
	}

	public string AssignPopulationWorkspot(string residentId, string spotId, int entryIndex = 0, int phaseIndex = 0, int periodIndex = 0)
	{
		ScenePlacement scenePlacement = RequireEditable(residentId);
		ScenePlacement scenePlacement2 = RequireEditable(spotId);
		if (scenePlacement.Deleted || scenePlacement2.Deleted || (object)scenePlacement2.ElementProperties?.Workspot == null)
		{
			throw new InvalidOperationException("Choose an existing workspot.");
		}
		ElementProperties elementProperties = scenePlacement.ElementProperties ?? throw new InvalidOperationException("Choose a resident or community.");
		string text;
		if ((object)scenePlacement2.Element != null)
		{
			text = "";
		}
		else
		{
			ulong? num = scenePlacement2.Original?.PopulationId;
			if (!num.HasValue || num.GetValueOrDefault() == 0)
			{
				throw new InvalidOperationException("The workspot has no global reference.");
			}
			text = $"NodeRef.x{scenePlacement2.Original.PopulationId:X}";
		}
		string text2 = text;
		ImmutableArray<string> immutableArray = (((object)scenePlacement2.Element == null) ? ImmutableArray<string>.Empty : ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { spotId }));
		ImmutableArray<string> immutableArray2 = ((text2.Length == 0) ? ImmutableArray<string>.Empty : ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { text2 }));
		bool flag = (object)elementProperties.Npc != null;
		NpcSpawnSettings npc = elementProperties.Npc;
		if ((object)npc != null)
		{
			elementProperties = new ElementProperties(ElementKind.Community)
			{
				Community = new CommunitySettings
				{
					Entries = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityEntry[1]
					{
						new CommunityEntry
						{
							CharacterRecord = npc.CharacterRecord,
							ActiveOnStart = npc.SpawnOnStart,
							SpawnInView = npc.SpawnInView,
							Phases = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityPhase[1]
							{
								new CommunityPhase
								{
									AlwaysSpawned = npc.AlwaysSpawned,
									PrefetchAppearance = npc.PrefetchAppearance,
									Appearances = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { (elementProperties.Appearance.Length == 0) ? "default" : elementProperties.Appearance }),
									Periods = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityPeriod[1]
									{
										new CommunityPeriod
										{
											SpotIds = immutableArray,
											ExternalSpotRefs = immutableArray2
										}
									})
								}
							})
						}
					})
				}
			};
		}
		else
		{
			CommunitySettings community = elementProperties.Community;
			if ((object)community == null)
			{
				throw new InvalidOperationException("Choose a resident or community.");
			}
			if (entryIndex < 0 || entryIndex >= community.Entries.Length)
			{
				throw new InvalidOperationException("The resident entry no longer exists.");
			}
			CommunityEntry communityEntry = community.Entries[entryIndex];
			if (phaseIndex < 0 || phaseIndex >= communityEntry.Phases.Length)
			{
				throw new InvalidOperationException("The phase no longer exists.");
			}
			CommunityPhase communityPhase = communityEntry.Phases[phaseIndex];
			if (periodIndex < 0 || periodIndex >= communityPhase.Periods.Length)
			{
				throw new InvalidOperationException("The schedule no longer exists.");
			}
			CommunityPeriod communityPeriod = communityPhase.Periods[periodIndex];
			communityPeriod = communityPeriod with
			{
				SpotIds = ImmutableCollectionsMarshal.AsImmutableArray(communityPeriod.SpotIds.Union(immutableArray).ToArray()),
				ExternalSpotRefs = ImmutableCollectionsMarshal.AsImmutableArray(communityPeriod.ExternalSpotRefs.Union(immutableArray2).ToArray())
			};
			communityPhase = communityPhase with
			{
				Periods = communityPhase.Periods.SetItem(periodIndex, communityPeriod)
			};
			communityEntry = communityEntry with
			{
				Phases = communityEntry.Phases.SetItem(phaseIndex, communityPhase)
			};
			elementProperties = elementProperties with
			{
				Community = community with
				{
					Entries = community.Entries.SetItem(entryIndex, communityEntry)
				}
			};
		}
		ChangeSet changeSet = Project.Changes;
		AuthoredElement authoredElement = scenePlacement.Element ?? new AuthoredElement(AuthoredElement.NewId(), scenePlacement.Name, elementProperties, scenePlacement.Transform)
		{
			Template = scenePlacement.Original.Source,
			NativePopulationId = scenePlacement.Original.PopulationId,
			Replaces = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { scenePlacement.Id })
		};
		SourcePlacement original = scenePlacement.Original;
		if ((object)original != null)
		{
			changeSet = changeSet with
			{
				Modified = changeSet.Modified.SetItem(scenePlacement.Id, new PlacementEdit(original.Source, changeSet.Modified.GetValueOrDefault(scenePlacement.Id)?.Transform, Deleted: true))
			};
		}
		authoredElement = (authoredElement with
		{
			Properties = elementProperties,
			Template = (flag ? null : authoredElement.Template),
			NativePopulationId = (flag ? 0 : authoredElement.NativePopulationId),
			Transform = (flag ? (authoredElement.Transform with
			{
				Scale = Vector3.One
			}) : authoredElement.Transform)
		}).Validated();
		Execute("Assign population activity", changeSet with
		{
			Elements = changeSet.Elements.SetItem(authoredElement.Id, authoredElement)
		});
		return authoredElement.Id;
	}

	public string AssignNpcWorkspot(string npcId, string spotId)
	{
		PopulationRules.SpotReference(Project, spotId);
		if (Project.Changes.Elements.TryGetValue(npcId, out AuthoredElement value))
		{
			NpcSpawnSettings npc = value.Properties.Npc;
			if ((object)npc != null)
			{
				CommunityEntry communityEntry = new CommunityEntry
				{
					CharacterRecord = npc.CharacterRecord,
					ActiveOnStart = npc.SpawnOnStart,
					SpawnInView = npc.SpawnInView,
					Phases = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityPhase[1]
					{
						new CommunityPhase
						{
							AlwaysSpawned = npc.AlwaysSpawned,
							PrefetchAppearance = npc.PrefetchAppearance,
							Appearances = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { (value.Properties.Appearance.Length > 0) ? value.Properties.Appearance : "default" }),
							Periods = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityPeriod[1]
							{
								new CommunityPeriod
								{
									SpotIds = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { spotId })
								}
							})
						}
					})
				};
				AuthoredElement value2 = (value with
				{
					Properties = new ElementProperties(ElementKind.Community)
					{
						Community = new CommunitySettings
						{
							Entries = ImmutableCollectionsMarshal.AsImmutableArray(new CommunityEntry[1] { communityEntry })
						}
					},
					Template = null,
					NativePopulationId = 0uL
				}).Validated();
				Execute("Assign NPC activity", Project.Changes with
				{
					Elements = Project.Changes.Elements.SetItem(npcId, value2)
				});
				return npcId;
			}
		}
		throw new InvalidOperationException("Select a project NPC to assign an activity.");
	}

	public void LinkCommunityWorkspot(string communityId, int entryIndex, int phaseIndex, int periodIndex, string spotId, bool remove = false)
	{
		if (!remove)
		{
			PopulationRules.SpotReference(Project, spotId);
		}
		if (Project.Changes.Elements.TryGetValue(communityId, out AuthoredElement value))
		{
			CommunitySettings community = value.Properties.Community;
			if ((object)community != null)
			{
				if (entryIndex < 0 || entryIndex >= community.Entries.Length)
				{
					throw new InvalidOperationException("The community entry no longer exists.");
				}
				CommunityEntry communityEntry = community.Entries[entryIndex];
				if (phaseIndex < 0 || phaseIndex >= communityEntry.Phases.Length)
				{
					throw new InvalidOperationException("The community phase no longer exists.");
				}
				CommunityPhase communityPhase = communityEntry.Phases[phaseIndex];
				if (periodIndex < 0 || periodIndex >= communityPhase.Periods.Length)
				{
					throw new InvalidOperationException("The schedule no longer exists.");
				}
				CommunityPeriod communityPeriod = communityPhase.Periods[periodIndex];
				ImmutableArray<string> spotIds;
				if (remove)
				{
					spotIds = communityPeriod.SpotIds.Remove(spotId);
				}
				else
				{
					spotIds = (communityPeriod.SpotIds.Contains(spotId) ? communityPeriod.SpotIds : communityPeriod.SpotIds.Add(spotId));
				}
				communityPeriod = communityPeriod with
				{
					SpotIds = spotIds
				};
				communityPhase = communityPhase with
				{
					Periods = communityPhase.Periods.SetItem(periodIndex, communityPeriod)
				};
				communityEntry = communityEntry with
				{
					Phases = communityEntry.Phases.SetItem(phaseIndex, communityPhase)
				};
				UpdateElement(value with
				{
					Properties = value.Properties with
					{
						Community = community with
						{
							Entries = community.Entries.SetItem(entryIndex, communityEntry)
						}
					}
				}, remove ? "Remove activity assignment" : "Assign community activity");
				return;
			}
		}
		throw new InvalidOperationException("Select a project community to assign workspots.");
	}

	private IEnumerable<(string Id, ImmutableArray<string> Replaces)> Replacements()
	{
		return Project.Changes.Added.Values.Select((AuthoredPlacement a) => (Id: a.Id, Replaces: a.Replaces)).Concat(Project.Changes.Elements.Values.Select((AuthoredElement a) => (Id: a.Id, Replaces: a.Replaces))).Concat(Project.Changes.Collisions.Values.Select((AuthoredCollision a) => (Id: a.Id, Replaces: a.Replaces)))
			.Concat(Project.Changes.Roads.Values.Select((RoadDefinition a) => (Id: a.Id, Replaces: a.Replaces)));
	}

	public bool CanRestoreOriginal(string id)
	{
		if (!Project.Changes.Modified.ContainsKey(id))
		{
			return Replacements().Any(((string Id, ImmutableArray<string> Replaces) a) => a.Id == id && !a.Replaces.IsDefaultOrEmpty);
		}
		return true;
	}

	public IReadOnlyList<string> RestoreOriginal(IEnumerable<string> ids)
	{
		RefuseWhenReadOnly();
		HashSet<string> hashSet = ids.Where(CanRestoreOriginal).ToHashSet(StringComparer.Ordinal);
		if (hashSet.Count == 0)
		{
			return Array.Empty<string>();
		}
		HashSet<string> hashSet2 = hashSet.Where(Project.Changes.Modified.ContainsKey).ToHashSet(StringComparer.Ordinal);
		HashSet<string> hashSet3 = new HashSet<string>(StringComparer.Ordinal);
		(string, ImmutableArray<string>)[] array = (from a in Replacements()
			where !a.Replaces.IsDefaultOrEmpty
			select a).ToArray();
		bool flag;
		do
		{
			flag = false;
			(string, ImmutableArray<string>)[] array2 = array;
			for (int num = 0; num < array2.Length; num++)
			{
				var (item, immutableArray) = array2[num];
				if (!hashSet3.Contains(item) && (hashSet.Contains(item) || immutableArray.Any(hashSet2.Contains)))
				{
					hashSet3.Add(item);
					hashSet2.UnionWith(immutableArray);
					flag = true;
				}
			}
			string[] array3 = hashSet2.ToArray();
			foreach (string id in array3)
			{
				foreach (string item2 in LinkedTo(id).Concat(CollisionOf(id)).Concat(OccludersOf(id)))
				{
					if (Project.Changes.Modified.ContainsKey(item2) && hashSet2.Add(item2))
					{
						flag = true;
					}
				}
			}
			foreach (AuthoredCollision value in Project.Changes.Collisions.Values)
			{
				string attachedTo = value.AttachedTo;
				if (attachedTo != null && (hashSet3.Contains(attachedTo) || hashSet2.Contains(attachedTo)) && hashSet3.Add(value.Id))
				{
					hashSet2.UnionWith(value.Replaces.IsDefault ? ImmutableArray<string>.Empty : value.Replaces);
					flag = true;
				}
			}
		}
		while (flag);
		ChangeSet changes = Project.Changes;
		ProjectOutliner projectOutliner = changes.Outliner ?? ProjectOutliner.Empty;
		ChangeSet changeSet = changes with
		{
			Modified = changes.Modified.RemoveRange(hashSet2),
			Added = changes.Added.RemoveRange(hashSet3),
			Elements = changes.Elements.RemoveRange(hashSet3),
			Collisions = changes.Collisions.RemoveRange(hashSet3),
			Roads = changes.Roads.RemoveRange(hashSet3),
			Outliner = projectOutliner with
			{
				Entries = projectOutliner.Entries.RemoveRange(hashSet3.Concat(hashSet2))
			}
		};
		ValidateProject(Project with
		{
			Changes = changeSet
		});
		Execute("Restore original game objects", changeSet, placeNew: false);
		return hashSet2.ToArray();
	}
}
