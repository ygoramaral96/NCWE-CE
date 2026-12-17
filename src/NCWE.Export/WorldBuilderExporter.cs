// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using NCWE.Core;

namespace NCWE.Export;

public static class WorldBuilderExporter
{
	public const string ImporterVersion = "1.0.4";

	public const string TargetImporter = "CP77_entSpawner import_object_spawner.wscript 1.0.4 (commit d9680f4d7caaaf001c214e4614cc6d68cceeb0d3)";

	private const float PrimaryRange = 120f;

	private const float SecondaryRange = 100f;

	private const int Uk10 = 1024;

	private const int Uk11 = 512;

	private const float StreamingMargin = 150f;

	public static string GroupName(string projectName)
	{
		string text = InvalidName().Replace(projectName.Trim().ToLowerInvariant(), "_").Trim('_');
		if (text.Length != 0)
		{
			if (text.Length <= 48)
			{
				return text;
			}
			return text.Substring(0, 48);
		}
		return "ncwe_world";
	}

	public static JsonObject Build(ProjectData project, Func<MeshReference, bool>? resolves = null)
	{
		EditorDocument.ValidateProject(project);
		AuthoredPlacement[] array = project.Changes.Added.Values.OrderBy((AuthoredPlacement a) => a.Id, StringComparer.Ordinal).ToArray();
		if (array.Length == 0)
		{
			throw new InvalidOperationException("World Builder export needs at least one added object; it cannot express edits to existing placements.");
		}
		AuthoredPlacement[] array2 = array;
		foreach (AuthoredPlacement authoredPlacement in array2)
		{
			if (resolves != null && !resolves(authoredPlacement.Mesh))
			{
				throw new FileNotFoundException("Added mesh is not present in this archive profile: " + authoredPlacement.Mesh.Path);
			}
		}
		string text = GroupName(project.Name);
		Vector3 v = array.Select((AuthoredPlacement a) => a.Transform.Position).Aggregate(Vector3.Min) - new Vector3(150f);
		Vector3 v2 = array.Select((AuthoredPlacement a) => a.Transform.Position).Aggregate(Vector3.Max) + new Vector3(150f);
		JsonArray jsonArray = new JsonArray();
		array2 = array;
		foreach (AuthoredPlacement authoredPlacement2 in array2)
		{
			PlacementTransform placementTransform = authoredPlacement2.Transform.Validated();
			jsonArray.Add(new JsonObject
			{
				["type"] = "worldMeshNode",
				["name"] = authoredPlacement2.Name,
				["position"] = Vector(placementTransform.Position),
				["streamingRefPoint"] = Vector(placementTransform.Position),
				["rotation"] = new JsonObject
				{
					["i"] = placementTransform.Rotation.X,
					["j"] = placementTransform.Rotation.Y,
					["k"] = placementTransform.Rotation.Z,
					["r"] = placementTransform.Rotation.W
				},
				["scale"] = Vector(placementTransform.Scale),
				["primaryRange"] = 120f,
				["secondaryRange"] = 100f,
				["uk10"] = 1024,
				["uk11"] = 512,
				["nodeRef"] = authoredPlacement2.NodeReference,
				["data"] = new JsonObject
				{
					["mesh"] = new JsonObject { ["DepotPath"] = new JsonObject
					{
						["$storage"] = "string",
						["$value"] = authoredPlacement2.Mesh.Path
					} },
					["meshAppearance"] = new JsonObject
					{
						["$storage"] = "string",
						["$value"] = (string.IsNullOrEmpty(authoredPlacement2.Mesh.Appearance) ? "default" : authoredPlacement2.Mesh.Appearance)
					}
				}
			});
		}
		return new JsonObject
		{
			["version"] = "1.0.4",
			["name"] = text,
			["xlFormat"] = 0,
			["sectors"] = new JsonArray((JsonNode)new JsonObject
			{
				["name"] = text + "_0",
				["category"] = "Exterior",
				["level"] = 1,
				["min"] = Vector(v),
				["max"] = Vector(v2),
				["variantIndices"] = new JsonArray((JsonNode)0),
				["nodes"] = jsonArray
			})
		};
	}

	public static WorldBuilderReport Write(ProjectData project, string outputDirectory, string gameDirectory, Func<MeshReference, bool>? resolves = null)
	{
		string fullPath = Path.GetFullPath(outputDirectory);
		string value = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDirectory)) + Path.DirectorySeparatorChar;
		if ((fullPath + Path.DirectorySeparatorChar).StartsWith(value, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("Choose an export folder outside the game installation.");
		}
		JsonObject jsonObject = Build(project, resolves);
		string value2 = jsonObject["name"].GetValue<string>();
		Directory.CreateDirectory(fullPath);
		string text = Path.Combine(fullPath, value2 + "_exported.json");
		string text2 = text + ".tmp";
		File.WriteAllText(text2, jsonObject.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		File.Move(text2, text, overwrite: true);
		int num = project.Changes.Modified.Values.Count((PlacementEdit m) => !m.Deleted);
		int num2 = project.Changes.Modified.Values.Count((PlacementEdit m) => m.Deleted);
		List<string> list = new List<string> { "Only added static meshes are exported, as worldMeshNode entries in one Exterior level-1 sector.", "Run the entSpawner import script inside WolvenKit to build the sectors, block and .xl file; NCWE does not pack them for this backend.", "Compatibility with the importer is structural until verified in WolvenKit." };
		if (num + num2 > 0)
		{
			list.Insert(0, $"Skipped {num} moved and {num2} deleted vanilla placements: World Builder cannot patch existing sectors. Use the ArchiveXL export for them.");
		}
		int num3 = project.Changes.Added.Values.Count((AuthoredPlacement a) => !a.Materials.IsDefaultOrEmpty);
		if (num3 > 0)
		{
			list.Insert(0, $"{num3} mesh(es) wear project materials: this backend exports them with their own materials. Use the ArchiveXL or Open77 export to keep the materials.");
		}
		return new WorldBuilderReport(text, value2, project.Changes.Added.Count, num, num2, "CP77_entSpawner import_object_spawner.wscript 1.0.4 (commit d9680f4d7caaaf001c214e4614cc6d68cceeb0d3)", list.ToArray());
	}

	private static JsonObject Vector(Vector3 v)
	{
		return new JsonObject
		{
			["x"] = v.X,
			["y"] = v.Y,
			["z"] = v.Z
		};
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex InvalidName()
	{
		return _003CRegexGenerator_g_003EF0F7DC0F4783753F0F51C7DFCC862E633E3238AFB536CD293F30EE3F6BFB884F4__InvalidName_4.Instance;
	}
}
