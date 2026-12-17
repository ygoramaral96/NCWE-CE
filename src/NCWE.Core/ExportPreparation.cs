// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public static class ExportPreparation
{
	public const string BendedNodeType = "worldBendedMeshNode";

	public static bool IsBended(string nodeType)
	{
		switch (nodeType)
		{
		case "worldBendedMeshNode":
		case "worldCableMeshNode":
		case "worldCookedBendedMeshNode":
		case "worldCookedCableMeshNode":
			return true;
		default:
			return false;
		}
	}

	public static ImmutableArray<string> Validate(ProjectData project, IReadOnlyDictionary<ulong, SectorSnapshot> currentSources)
	{
		EditorDocument.ValidateProject(project);
		ImmutableArray<string>.Builder builder = ImmutableArray.CreateBuilder<string>();
		foreach (AuthoredElement item in project.Changes.Elements.Values.Where((AuthoredElement e) => e.Properties.Kind == ElementKind.NativeInteraction))
		{
			try
			{
				item.Properties.Interaction.Export(item, project);
			}
			catch (InvalidDataException ex)
			{
				builder.Add(ex.Message);
			}
		}
		foreach (ResourceIdentity value5 in project.Sources.Values)
		{
			if (!currentSources.TryGetValue(value5.Hash, out SectorSnapshot value))
			{
				builder.Add("Missing source sector: " + value5.Path);
			}
			else if (value5.Fingerprint != value.Resource.Fingerprint)
			{
				builder.Add("Source fingerprint changed: " + value5.Path);
			}
		}
		foreach (KeyValuePair<string, PlacementEdit> item2 in project.Changes.Modified)
		{
			var (id, placementEdit2) = item2;
			if (!currentSources.TryGetValue(placementEdit2.Source.Sector.Hash, out SectorSnapshot value2))
			{
				continue;
			}
			SourcePlacement sourcePlacement = (NodeFamilies.IsCollision(placementEdit2.Source.NodeType) ? value2.Find(id) : value2.Placements.FirstOrDefault((SourcePlacement p) => p.Id == id));
			if ((object)sourcePlacement == null || sourcePlacement.Source != placementEdit2.Source)
			{
				builder.Add("Source identity or placement guards changed: " + id);
				continue;
			}
			if (!sourcePlacement.CanEdit && (!placementEdit2.Deleted || !IsBended(sourcePlacement.Source.NodeType)))
			{
				builder.Add("Unsupported edit: " + id + ": " + sourcePlacement.Diagnostic);
				continue;
			}
			if (!placementEdit2.DisabledShapes.IsDefaultOrEmpty)
			{
				CollisionActorRecord actor = sourcePlacement.Collision;
				if ((object)actor == null || placementEdit2.DisabledShapes.Any((int i) => i >= actor.Shapes.Length))
				{
					builder.Add("Collision shapes switched off no longer exist: " + id);
					continue;
				}
			}
			if (sourcePlacement.IsCollisionActor)
			{
				PlacementTransform? transform = placementEdit2.Transform;
				if (transform.HasValue && Vector3.Distance(transform.GetValueOrDefault().Scale, sourcePlacement.Transform.Scale) > 0.0001f)
				{
					builder.Add("Game collision cannot be scaled: " + id);
				}
			}
		}
		foreach (AuthoredElement value6 in project.Changes.Elements.Values)
		{
			SourceAnchor template = value6.Template;
			if ((object)template != null && (!currentSources.TryGetValue(template.Sector.Hash, out SectorSnapshot value3) || !value3.Placements.Any((SourcePlacement p) => p.Source == template)))
			{
				builder.Add($"Element \"{value6.Name}\": its template node changed or is gone ({template.ObjectId}).");
			}
		}
		foreach (AuthoredPlacement value7 in project.Changes.Added.Values)
		{
			SourceAnchor template2 = value7.Template;
			if ((object)template2 != null && (!currentSources.TryGetValue(template2.Sector.Hash, out SectorSnapshot value4) || !value4.Placements.Any((SourcePlacement p) => p.Source == template2)))
			{
				builder.Add($"Mesh \"{value7.Name}\": the game node it copies changed or is gone ({template2.ObjectId}).");
			}
		}
		foreach (RoadDefinition value8 in project.Changes.Roads.Values)
		{
			if (!value8.IsCable && RoadBending.AxisOf(value8.Template.Path) != RoadBending.Axis.Y)
			{
				builder.Add($"Road \"{value8.Name}\" uses the street-tool shape {Path.GetFileNameWithoutExtension(value8.Template.Path)}, which the game cannot bend. Choose a road type with game textures for it.");
			}
		}
		return builder.ToImmutable();
	}
}
