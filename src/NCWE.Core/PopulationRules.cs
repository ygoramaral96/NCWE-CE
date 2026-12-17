// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public static class PopulationRules
{
	public static readonly ImmutableArray<string> Hours;

	public static bool IsPopulation(ElementKind kind)
	{
		if ((uint)(kind - 12) <= 3u)
		{
			return true;
		}
		return false;
	}

	public static bool Unscaled(ElementKind kind)
	{
		if ((uint)(kind - 12) <= 2u)
		{
			return true;
		}
		return false;
	}

	public static void Policy(PopulationOverride value)
	{
		if (!Enum.IsDefined(value))
		{
			throw new InvalidDataException("Unknown spawn policy.");
		}
	}

	public static void Name(string value)
	{
		if (string.IsNullOrWhiteSpace(value) || value.Length > 255 || value.Any(char.IsControl) || value != value.Trim())
		{
			throw new InvalidDataException("Population names must have 1 to 255 characters without surrounding spaces or control characters.");
		}
	}

	public static void Record(string value)
	{
		if (!ZoneSettings.IsRecord(value))
		{
			throw new InvalidDataException("An NPC needs a Character record, for example Character.Judy.");
		}
	}

	public static string Reference(string value, bool required = false)
	{
		if (value.StartsWith("NodeRef.x", StringComparison.Ordinal) && ulong.TryParse(value.AsSpan(9), NumberStyles.HexNumber, null, out var result) && result != 0L)
		{
			return value;
		}
		if (required && value.Length == 0)
		{
			throw new InvalidDataException("A workspot reference cannot be empty.");
		}
		return NodeReferences.Validate(value);
	}

	internal static ImmutableArray<string> List(ImmutableArray<string> values)
	{
		if (!values.IsDefault)
		{
			return ImmutableCollectionsMarshal.AsImmutableArray((from v in values
				select v.Trim() into v
				where v.Length > 0
				select v).Distinct(StringComparer.Ordinal).ToArray());
		}
		return ImmutableArray<string>.Empty;
	}

	internal static ImmutableArray<string> Names(ImmutableArray<string> values)
	{
		ImmutableArray<string> result = List(values);
		if (result.Length > 4096)
		{
			throw new InvalidDataException("Too many population names.");
		}
		foreach (string item in result)
		{
			Name(item);
		}
		return result;
	}

	internal static void Unique(IEnumerable<string> names, string what)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (string name in names)
		{
			if (!hashSet.Add(name))
			{
				throw new InvalidDataException("Duplicate community " + what + ": " + name);
			}
		}
	}

	public static string SpotReference(ProjectData project, string id)
	{
		if (!project.Changes.Elements.TryGetValue(id, out AuthoredElement value) || value.Properties.Kind != ElementKind.Workspot)
		{
			throw new InvalidDataException("Linked workspot no longer exists: " + id);
		}
		return NodeReferences.Of(project, id);
	}

	public static void ValidateMasters(ProjectData project)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (AuthoredElement item in project.Changes.Elements.Values.Where((AuthoredElement e) => (object)e.Properties.Workspot != null))
		{
			HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
			string text = item.Id;
			while (text.Length > 0 && !hashSet.Contains(text))
			{
				if (!hashSet2.Add(text))
				{
					throw new InvalidDataException("Workspot master links form a cycle: " + item.Name);
				}
				SpotReference(project, text);
				text = project.Changes.Elements[text].Properties.Workspot.MasterSpotId;
			}
			hashSet.UnionWith(hashSet2);
		}
	}

	public static ImmutableArray<string> Resolve(ProjectData project, CommunityPeriod period, bool inherited = false)
	{
		List<string> list = new List<string>();
		foreach (string spotId in period.SpotIds)
		{
			list.Add(SpotReference(project, spotId));
		}
		list.AddRange(period.ExternalSpotRefs);
		foreach (string marking in period.Markings)
		{
			AuthoredElement[] array = project.Changes.Elements.Values.Where((AuthoredElement e) => e.Properties.Kind == ElementKind.Workspot && e.Properties.Workspot.Markings.Contains(marking)).OrderBy((AuthoredElement e) => e.Id, StringComparer.Ordinal).ToArray();
			if (array.Length == 0 && (!inherited || (list.Count == 0 && period.Quantity > 0)))
			{
				throw new InvalidDataException("No workspot has the marking: " + marking);
			}
			list.AddRange(array.Select((AuthoredElement e) => NodeReferences.Of(project, e.Id)));
		}
		if (period.Quantity > 0 && list.Count == 0)
		{
			throw new InvalidDataException($"The {period.Hour} schedule spawns {period.Quantity} NPCs but has no workspots.");
		}
		return ImmutableCollectionsMarshal.AsImmutableArray(list.Distinct(StringComparer.Ordinal).ToArray());
	}

	public static ElementProperties Remap(ElementProperties properties, IReadOnlyDictionary<string, string> copies, IReadOnlyDictionary<string, string>? references = null)
	{
		WorkspotSettings workspot = properties.Workspot;
		if ((object)workspot != null)
		{
			properties = properties with
			{
				Workspot = workspot with
				{
					MasterSpotId = copies.GetValueOrDefault(workspot.MasterSpotId, workspot.MasterSpotId),
					MasterNodeRef = Ref(workspot.MasterNodeRef),
					LookAtNodeRef = Ref(workspot.LookAtNodeRef)
				}
			};
		}
		CommunitySettings community = properties.Community;
		if ((object)community != null)
		{
			properties = properties with
			{
				Community = community with
				{
					SpawnSetReference = "",
					Entries = ImmutableCollectionsMarshal.AsImmutableArray(community.Entries.Select((CommunityEntry e) => e with
					{
						Phases = ImmutableCollectionsMarshal.AsImmutableArray(e.Phases.Select((CommunityPhase p) => p with
						{
							Periods = ImmutableCollectionsMarshal.AsImmutableArray(p.Periods.Select((CommunityPeriod t) => t with
							{
								SpotIds = ImmutableCollectionsMarshal.AsImmutableArray(t.SpotIds.Select((string id) => copies.GetValueOrDefault(id, id)).ToArray()),
								ExternalSpotRefs = ImmutableCollectionsMarshal.AsImmutableArray(t.ExternalSpotRefs.Select(Ref).ToArray())
							}).ToArray())
						}).ToArray())
					}).ToArray())
				}
			};
		}
		return properties;
		string Ref(string reference)
		{
			return references?.GetValueOrDefault(reference, reference) ?? reference;
		}
	}

	static PopulationRules()
	{
		List<string> list = new List<string>();
		list.Add("Morning");
		list.Add("Day");
		list.Add("Evening");
		list.Add("Night");
		list.Add("Midnight");
		list.AddRange(from h in Enumerable.Range(1, 23)
			select (h != 12) ? $"_{h}_00" : "_12_00___Noon");
		Hours = ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray());
	}
}
