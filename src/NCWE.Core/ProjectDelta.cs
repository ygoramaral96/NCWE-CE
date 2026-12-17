// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NCWE.Core.Navigation;
using NCWE.Core.Terrain;

namespace NCWE.Core;

public sealed record ProjectDelta
{
	private sealed class ExactUInt64Converter : JsonConverter<ulong>
	{
		public override ulong Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
		{
			if (reader.TokenType != JsonTokenType.String)
			{
				return reader.GetUInt64();
			}
			return ulong.Parse(reader.GetString(), NumberStyles.None, CultureInfo.InvariantCulture);
		}

		public override void Write(Utf8JsonWriter writer, ulong value, JsonSerializerOptions options)
		{
			writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
		}

		public override ulong ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
		{
			return ulong.Parse(reader.GetString(), NumberStyles.None, CultureInfo.InvariantCulture);
		}

		public override void WriteAsPropertyName(Utf8JsonWriter writer, ulong value, JsonSerializerOptions options)
		{
			writer.WritePropertyName(value.ToString(CultureInfo.InvariantCulture));
		}
	}

	private sealed class ExactInt64Converter : JsonConverter<long>
	{
		public override long Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
		{
			if (reader.TokenType != JsonTokenType.String)
			{
				return reader.GetInt64();
			}
			return long.Parse(reader.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
		}

		public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
		{
			writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
		}

		public override long ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
		{
			return long.Parse(reader.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
		}

		public override void WriteAsPropertyName(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
		{
			writer.WritePropertyName(value.ToString(CultureInfo.InvariantCulture));
		}
	}

	public string? Name { get; init; }

	public ImmutableDictionary<string, PlacementEdit?> Modified { get; init; } = ImmutableDictionary<string, PlacementEdit>.Empty;

	public ImmutableDictionary<string, AuthoredPlacement?> Added { get; init; } = ImmutableDictionary<string, AuthoredPlacement>.Empty;

	public ImmutableDictionary<string, RoadDefinition?> Roads { get; init; } = ImmutableDictionary<string, RoadDefinition>.Empty;

	public ImmutableDictionary<string, AuthoredElement?> Elements { get; init; } = ImmutableDictionary<string, AuthoredElement>.Empty;

	public ImmutableDictionary<string, AuthoredCollision?> Collisions { get; init; } = ImmutableDictionary<string, AuthoredCollision>.Empty;

	public ImmutableDictionary<string, TrafficLaneEdit?> Traffic { get; init; } = ImmutableDictionary<string, TrafficLaneEdit>.Empty;

	public ImmutableDictionary<string, CrowdProfile?> CrowdProfiles { get; init; } = ImmutableDictionary<string, CrowdProfile>.Empty;

	public ImmutableDictionary<string, ElevatorDefinition?> Elevators { get; init; } = ImmutableDictionary<string, ElevatorDefinition>.Empty;

	public ImmutableDictionary<string, TerrainCellData?> Terrain { get; init; } = ImmutableDictionary<string, TerrainCellData>.Empty;

	public ImmutableDictionary<string, ProjectMaterial?> Materials { get; init; } = ImmutableDictionary<string, ProjectMaterial>.Empty;

	public ImmutableDictionary<string, ProjectNote?> Notes { get; init; } = ImmutableDictionary<string, ProjectNote>.Empty;

	public ImmutableDictionary<string, NavZone?> NavZones { get; init; } = ImmutableDictionary<string, NavZone>.Empty;

	public ImmutableDictionary<string, NavTileData?> NavTiles { get; init; } = ImmutableDictionary<string, NavTileData>.Empty;

	public ImmutableDictionary<string, OutlinerFolder?> Folders { get; init; } = ImmutableDictionary<string, OutlinerFolder>.Empty;

	public ImmutableDictionary<string, OutlinerEntry?> Entries { get; init; } = ImmutableDictionary<string, OutlinerEntry>.Empty;

	public ImmutableDictionary<ulong, ResourceIdentity> Sources { get; init; } = ImmutableDictionary<ulong, ResourceIdentity>.Empty;

	[JsonIgnore]
	public bool IsEmpty
	{
		get
		{
			if (Name == null && Modified.IsEmpty && Added.IsEmpty && Roads.IsEmpty && Elements.IsEmpty && Collisions.IsEmpty && Traffic.IsEmpty && CrowdProfiles.IsEmpty && Elevators.IsEmpty && Terrain.IsEmpty && Materials.IsEmpty && Notes.IsEmpty && NavZones.IsEmpty && NavTiles.IsEmpty && Folders.IsEmpty && Entries.IsEmpty)
			{
				return Sources.IsEmpty;
			}
			return false;
		}
	}

	[JsonIgnore]
	public int Count => ((Name != null) ? 1 : 0) + Modified.Count + Added.Count + Roads.Count + Elements.Count + Collisions.Count + Traffic.Count + Elevators.Count + Terrain.Count + Materials.Count + Notes.Count + CrowdProfiles.Count + NavZones.Count + NavTiles.Count + Folders.Count + Entries.Count + Sources.Count;

	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions(ProjectStorage.JsonOptions)
	{
		WriteIndented = false,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		Converters = 
		{
			(JsonConverter)new ExactUInt64Converter(),
			(JsonConverter)new ExactInt64Converter()
		}
	};

	public static ProjectDelta Between(ProjectData before, ProjectData after)
	{
		ChangeSet changes = before.Changes;
		ChangeSet changes2 = after.Changes;
		ProjectOutliner projectOutliner = changes.Outliner ?? ProjectOutliner.Empty;
		ProjectOutliner projectOutliner2 = changes2.Outliner ?? ProjectOutliner.Empty;
		return new ProjectDelta
		{
			Name = ((before.Name == after.Name) ? null : after.Name),
			Modified = Diff(changes.Modified, changes2.Modified),
			Added = Diff(changes.Added, changes2.Added),
			Roads = Diff(changes.Roads, changes2.Roads),
			Elements = Diff(changes.Elements, changes2.Elements),
			Collisions = Diff(changes.Collisions, changes2.Collisions),
			Traffic = Diff(changes.Traffic, changes2.Traffic),
			CrowdProfiles = Diff(changes.CrowdProfiles, changes2.CrowdProfiles),
			Elevators = Diff(changes.Elevators, changes2.Elevators),
			Terrain = Diff(changes.Terrain, changes2.Terrain),
			Materials = Diff(changes.Materials, changes2.Materials),
			Notes = Diff(changes.Notes, changes2.Notes),
			NavZones = Diff(changes.NavZones, changes2.NavZones),
			NavTiles = Diff(changes.NavTiles, changes2.NavTiles),
			Folders = Diff(projectOutliner.Folders, projectOutliner2.Folders),
			Entries = Diff(projectOutliner.Entries, projectOutliner2.Entries),
			Sources = ((before.Sources == after.Sources) ? ImmutableDictionary<ulong, ResourceIdentity>.Empty : after.Sources.Where((KeyValuePair<ulong, ResourceIdentity> s) => !before.Sources.TryGetValue(s.Key, out ResourceIdentity value) || value != s.Value).ToImmutableDictionary())
		};
	}

	private static ImmutableDictionary<string, T?> Diff<T>(ImmutableDictionary<string, T>? before, ImmutableDictionary<string, T>? after) where T : class
	{
		if (before == null)
		{
			before = ImmutableDictionary<string, T>.Empty;
		}
		if (after == null)
		{
			after = ImmutableDictionary<string, T>.Empty;
		}
		if (before == after)
		{
			return ImmutableDictionary<string, T>.Empty;
		}
		ImmutableDictionary<string, T>.Builder builder = ImmutableDictionary.CreateBuilder<string, T>(StringComparer.Ordinal);
		foreach (var (key, val2) in after)
		{
			if (!before.TryGetValue(key, out T value) || (value != val2 && !value.Equals(val2)))
			{
				builder[key] = val2;
			}
		}
		foreach (string key2 in before.Keys)
		{
			if (!after.ContainsKey(key2))
			{
				builder[key2] = null;
			}
		}
		return builder.ToImmutable();
	}

	public ProjectData ApplyTo(ProjectData project)
	{
		return project with
		{
			Name = (Name ?? project.Name),
			Changes = ApplyTo(project.Changes, null),
			Sources = (Sources.IsEmpty ? project.Sources : project.Sources.SetItems(Sources))
		};
	}

	public ChangeSet ApplyTo(ChangeSet changes, ProjectDelta? skip)
	{
		ProjectOutliner projectOutliner = changes.Outliner ?? ProjectOutliner.Empty;
		ImmutableDictionary<string, OutlinerFolder> immutableDictionary = Apply(projectOutliner.Folders, Folders, skip?.Folders);
		ImmutableDictionary<string, OutlinerEntry> immutableDictionary2 = Apply(projectOutliner.Entries, Entries, skip?.Entries);
		ProjectOutliner outliner = ((immutableDictionary == projectOutliner.Folders && immutableDictionary2 == projectOutliner.Entries) ? projectOutliner : new ProjectOutliner(immutableDictionary, immutableDictionary2).Repaired());
		return changes with
		{
			Modified = Apply(changes.Modified, Modified, skip?.Modified),
			Added = Apply(changes.Added, Added, skip?.Added),
			Roads = Apply(changes.Roads, Roads, skip?.Roads),
			Elements = Apply(changes.Elements, Elements, skip?.Elements),
			Collisions = Apply(changes.Collisions, Collisions, skip?.Collisions),
			Traffic = Apply(changes.Traffic, Traffic, skip?.Traffic),
			CrowdProfiles = Apply(changes.CrowdProfiles, CrowdProfiles, skip?.CrowdProfiles),
			Elevators = Apply(changes.Elevators, Elevators, skip?.Elevators),
			Terrain = Apply(changes.Terrain, Terrain, skip?.Terrain),
			Materials = Apply(changes.Materials, Materials, skip?.Materials),
			Notes = Apply(changes.Notes, Notes, skip?.Notes),
			NavZones = Apply(changes.NavZones, NavZones, skip?.NavZones),
			NavTiles = Apply(changes.NavTiles, NavTiles, skip?.NavTiles),
			Outliner = outliner
		};
	}

	private static ImmutableDictionary<string, T> Apply<T>(ImmutableDictionary<string, T>? target, ImmutableDictionary<string, T?> changes, ImmutableDictionary<string, T?>? skip) where T : class
	{
		if (target == null)
		{
			target = ImmutableDictionary<string, T>.Empty;
		}
		if (changes.IsEmpty)
		{
			return target;
		}
		ImmutableDictionary<string, T>.Builder builder = target.ToBuilder();
		foreach (var (key, val2) in changes)
		{
			if (skip == null || !skip.ContainsKey(key))
			{
				if (val2 == null)
				{
					builder.Remove(key);
				}
				else
				{
					builder[key] = val2;
				}
			}
		}
		return builder.ToImmutable();
	}

	public ProjectDelta Except(IEnumerable<ProjectDelta> others)
	{
		ProjectDelta projectDelta = this;
		foreach (ProjectDelta other in others)
		{
			projectDelta = projectDelta with
			{
				Name = ((other.Name == null) ? projectDelta.Name : null),
				Modified = Without(projectDelta.Modified, other.Modified),
				Added = Without(projectDelta.Added, other.Added),
				Roads = Without(projectDelta.Roads, other.Roads),
				Elements = Without(projectDelta.Elements, other.Elements),
				Collisions = Without(projectDelta.Collisions, other.Collisions),
				Traffic = Without(projectDelta.Traffic, other.Traffic),
				Elevators = Without(projectDelta.Elevators, other.Elevators),
				Terrain = Without(projectDelta.Terrain, other.Terrain),
				Materials = Without(projectDelta.Materials, other.Materials),
				Notes = Without(projectDelta.Notes, other.Notes),
				CrowdProfiles = Without(projectDelta.CrowdProfiles, other.CrowdProfiles),
				NavZones = Without(projectDelta.NavZones, other.NavZones),
				NavTiles = Without(projectDelta.NavTiles, other.NavTiles),
				Folders = Without(projectDelta.Folders, other.Folders),
				Entries = Without(projectDelta.Entries, other.Entries)
			};
		}
		return projectDelta;
	}

	private static ImmutableDictionary<string, T?> Without<T>(ImmutableDictionary<string, T?> entries, ImmutableDictionary<string, T?> others) where T : class
	{
		if (!entries.IsEmpty && !others.IsEmpty)
		{
			return entries.RemoveRange(others.Keys);
		}
		return entries;
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static ProjectDelta FromJson(string json)
	{
		return JsonSerializer.Deserialize<ProjectDelta>(json, Json) ?? new ProjectDelta();
	}

	public static ProjectDelta FromJson(JsonElement json)
	{
		return json.Deserialize<ProjectDelta>(Json) ?? new ProjectDelta();
	}

	public IReadOnlyList<ProjectDelta> Split(int maxBytes)
	{
		if (Count <= 1 || Encoding.UTF8.GetByteCount(ToJson()) <= maxBytes)
		{
			return new _003C_003Ez__ReadOnlySingleElementList<ProjectDelta>(this);
		}
		List<ProjectDelta> pieces = new List<ProjectDelta>();
		ProjectDelta current = new ProjectDelta
		{
			Name = Name,
			Sources = Sources
		};
		int size = Encoding.UTF8.GetByteCount(current.ToJson());
		Add<OutlinerFolder>(Folders, (ProjectDelta d) => d.Folders, (ProjectDelta d, ImmutableDictionary<string, OutlinerFolder?> v) => d with
		{
			Folders = v
		});
		Add<ProjectMaterial>(Materials, (ProjectDelta d) => d.Materials, (ProjectDelta d, ImmutableDictionary<string, ProjectMaterial?> v) => d with
		{
			Materials = v
		});
		Add<ProjectNote>(Notes, (ProjectDelta d) => d.Notes, (ProjectDelta d, ImmutableDictionary<string, ProjectNote?> v) => d with
		{
			Notes = v
		});
		Add<PlacementEdit>(Modified, (ProjectDelta d) => d.Modified, (ProjectDelta d, ImmutableDictionary<string, PlacementEdit?> v) => d with
		{
			Modified = v
		});
		Add<AuthoredPlacement>(Added, (ProjectDelta d) => d.Added, (ProjectDelta d, ImmutableDictionary<string, AuthoredPlacement?> v) => d with
		{
			Added = v
		});
		Add<RoadDefinition>(Roads, (ProjectDelta d) => d.Roads, (ProjectDelta d, ImmutableDictionary<string, RoadDefinition?> v) => d with
		{
			Roads = v
		});
		Add<AuthoredElement>(Elements, (ProjectDelta d) => d.Elements, (ProjectDelta d, ImmutableDictionary<string, AuthoredElement?> v) => d with
		{
			Elements = v
		});
		Add<AuthoredCollision>(Collisions, (ProjectDelta d) => d.Collisions, (ProjectDelta d, ImmutableDictionary<string, AuthoredCollision?> v) => d with
		{
			Collisions = v
		});
		Add<CrowdProfile>(CrowdProfiles, (ProjectDelta d) => d.CrowdProfiles, (ProjectDelta d, ImmutableDictionary<string, CrowdProfile?> v) => d with
		{
			CrowdProfiles = v
		});
		Add<TrafficLaneEdit>(Traffic, (ProjectDelta d) => d.Traffic, (ProjectDelta d, ImmutableDictionary<string, TrafficLaneEdit?> v) => d with
		{
			Traffic = v
		});
		Add<ElevatorDefinition>(Elevators, (ProjectDelta d) => d.Elevators, (ProjectDelta d, ImmutableDictionary<string, ElevatorDefinition?> v) => d with
		{
			Elevators = v
		});
		Add<TerrainCellData>(Terrain, (ProjectDelta d) => d.Terrain, (ProjectDelta d, ImmutableDictionary<string, TerrainCellData?> v) => d with
		{
			Terrain = v
		});
		Add<NavZone>(NavZones, (ProjectDelta d) => d.NavZones, (ProjectDelta d, ImmutableDictionary<string, NavZone?> v) => d with
		{
			NavZones = v
		});
		Add<NavTileData>(NavTiles, (ProjectDelta d) => d.NavTiles, (ProjectDelta d, ImmutableDictionary<string, NavTileData?> v) => d with
		{
			NavTiles = v
		});
		Add<OutlinerEntry>(Entries, (ProjectDelta d) => d.Entries, (ProjectDelta d, ImmutableDictionary<string, OutlinerEntry?> v) => d with
		{
			Entries = v
		});
		Flush();
		return pieces;
		void Add<T>(ImmutableDictionary<string, T?> entries, Func<ProjectDelta, ImmutableDictionary<string, T?>> get, Func<ProjectDelta, ImmutableDictionary<string, T?>, ProjectDelta> set) where T : class
		{
			foreach (var (text2, value) in entries)
			{
				int num = Encoding.UTF8.GetByteCount(text2) + Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(value, Json)) + 8;
				if (size + num > maxBytes && !current.IsEmpty)
				{
					Flush();
				}
				current = set(current, get(current).SetItem(text2, value));
				size += num;
			}
		}
		void Flush()
		{
			if (!current.IsEmpty)
			{
				pieces.Add(current);
			}
			current = new ProjectDelta();
			size = 2;
		}
	}
}
