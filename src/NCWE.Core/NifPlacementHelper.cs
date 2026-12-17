// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using NCWE.Core.Import;

namespace NCWE.Core;

public sealed record NifPlacementHelper(string Name, string Type, string GroupJson)
{
	public static NifPlacementHelper[] Read(string json)
	{
		if (json.Length > 16777216)
		{
			throw new InvalidDataException("NIF helper file exceeds 16 MiB.");
		}
		return ((JsonNode.Parse(json)["favorites"] as JsonArray) ?? throw new InvalidDataException("Choose NIF's World Builder favorites JSON (entSpawner/data/favorite/NIF_*.json).")).Select((JsonNode f) =>
		{
			string name = f["name"].GetValue<string>();
			string text = name switch
			{
				"Pool Table" => "biliard", 
				"Bar Whiskey" => "bar", 
				"Yakitori Eating" => "yakitori", 
				_ => NifCatalog.Types.FirstOrDefault((NifType t) => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || t.Id.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id, 
			};
			return (text != null) ? new NifPlacementHelper(name, text, f["data"].ToJsonString()) : null;
		}).OfType<NifPlacementHelper>().ToArray();
	}

	public NifPlacementBundle Place(Guid project, PlacementTransform target, Func<string, ulong> resolve)
	{
		target = target.Validated();
		if (target.Scale != Vector3.One)
		{
			throw new InvalidDataException("NIF alignment helpers must not be scaled.");
		}
		JsonObject jsonObject = JsonNode.Parse(GroupJson).AsObject();
		JsonNode s = Leaves(jsonObject).ToArray().SingleOrDefault((JsonObject n) => n["name"]?.GetValue<string>() == "Workspot_Position_And_Rotation")?["spawnable"] ?? throw new InvalidDataException("NIF helper has no unique Workspot_Position_And_Rotation marker.");
		PlacementTransform origin = Transform(s);
		Quaternion quaternion = Quaternion.Inverse(origin.Rotation);
		Quaternion delta = Quaternion.Normalize(target.Rotation * quaternion);
		StripMarkers(jsonObject);
		WorldImport worldImport = WorldBuilderReader.Read(jsonObject, Name);
		if (worldImport.Skipped.Count > 0)
		{
			throw new InvalidDataException("Unsupported NIF helper objects: " + string.Join(", ", worldImport.Skipped.Keys));
		}
		List<AuthoredPlacement> list = new List<AuthoredPlacement>();
		List<AuthoredElement> list2 = new List<AuthoredElement>();
		List<AuthoredCollision> list3 = new List<AuthoredCollision>();
		ImmutableDictionary<string, string>.Builder builder = ImmutableDictionary.CreateBuilder<string, string>();
		foreach (ImportedObject @object in worldImport.Objects)
		{
			PlacementTransform transform = Move(@object.Transform);
			string text = PropField(Type, @object.Name);
			string text2;
			if (@object.Kind == ImportedKind.Mesh)
			{
				text2 = EditorDocument.NewObjectId();
				string nodeReference = ((text == null) ? "" : NodeReferences.Generated(project, text2, @object.Name));
				list.Add(new AuthoredPlacement(text2, @object.Name, new MeshReference(resolve(@object.Resource), @object.Resource, @object.Appearance), transform)
				{
					NodeReference = nodeReference,
					Occluder = @object.Occluder
				});
			}
			else if (@object.Kind == ImportedKind.Collision)
			{
				text2 = AuthoredCollision.NewId();
				list3.Add(new AuthoredCollision(text2, @object.Name, transform, @object.Shapes));
			}
			else
			{
				if (@object.Resource.Length > 0 && @object.Kind != ImportedKind.Light)
				{
					resolve(@object.Resource);
				}
				ElementProperties elementProperties = @object.Properties;
				if ((object)elementProperties == null)
				{
					elementProperties = new ElementProperties(@object.Kind switch
					{
						ImportedKind.Entity => ElementKind.Entity, 
						ImportedKind.Particle => ElementKind.Particle, 
						ImportedKind.Effect => ElementKind.Effect, 
						ImportedKind.Decal => ElementKind.Decal, 
						ImportedKind.Light => ElementKind.Light, 
						ImportedKind.Occluder => ElementKind.Occluder, 
						_ => throw new InvalidDataException("Unsupported NIF helper element: " + @object.Kind), 
					})
					{
						Resource = @object.Resource,
						Appearance = @object.Appearance
					};
				}
				ElementProperties properties = elementProperties;
				text2 = AuthoredElement.NewId();
				string nodeReference = ((text == null) ? "" : NodeReferences.Generated(project, text2, @object.Name));
				list2.Add(new AuthoredElement(text2, @object.Name, properties, transform)
				{
					NodeReference = nodeReference
				}.Validated());
			}
			if (text != null && !builder.TryAdd(text, text2))
			{
				throw new InvalidDataException("Ambiguous NIF helper prop: " + text);
			}
		}
		string text3 = AuthoredElement.NewId();
		NifInteraction nifInteraction = new NifInteraction(Type)
		{
			ObjectLinks = builder.ToImmutable()
		};
		AuthoredElement authoredElement = new AuthoredElement(text3, Name, new ElementProperties(ElementKind.NativeInteraction)
		{
			Interaction = nifInteraction
		}, target).Validated();
		list2.Add(authoredElement);
		ProjectData project2 = ProjectData.Create("NIF helper") with
		{
			Id = project,
			Changes = ChangeSet.Empty with
			{
				Added = list.ToImmutableDictionary((AuthoredPlacement o) => o.Id),
				Elements = list2.ToImmutableDictionary((AuthoredElement e) => e.Id)
			}
		};
		nifInteraction.Export(authoredElement, project2);
		return new NifPlacementBundle(list.ToArray(), list2.ToArray(), list3.ToArray(), text3);
		PlacementTransform Move(PlacementTransform t)
		{
			return t with
			{
				Position = target.Position + Vector3.Transform(t.Position - origin.Position, delta),
				Rotation = Quaternion.Normalize(delta * t.Rotation)
			};
		}
	}

	private static string? PropField(string type, string name)
	{
		string text = name.ToLowerInvariant();
		return type switch
		{
			"coffee" => text.Contains("mug") ? "coffeeMugRef" : (text.Contains("machine") ? "coffeeMachineRef" : null), 
			"tea" => text.Contains("teacup") ? "teacupRef" : (text.Contains("teapot") ? "teapotRef" : null), 
			"biliard" => text.Contains("cueball") ? "cueBallRef" : (text.StartsWith("ball_") ? "ballRef" : (text.StartsWith("stick_") ? "stickRef" : null)), 
			"mirror" => text.StartsWith("mirror_device") ? "mirrorDeviceRef" : (text.StartsWith("mirror_mesh") ? "mirrorMeshRef" : null), 
			"shower" => text.Contains("assign_noderef") ? "showerRef" : null, 
			"bar" => text.Contains("assign_noderef") ? "glassRef" : null, 
			"incense" => text.Contains("assign_noderef") ? "incenseRef" : null, 
			"guitar" => text.Contains("guitar") ? "guitarRef" : null, 
			"iguana" => text.Contains("assign_noderef") ? "iguanaRef" : null, 
			"yakitori" => text.Contains("assign_noderef") ? "stickRef" : null, 
			"basketball" => text.Contains("assign_noderef") ? "basketballRef" : null, 
			_ => null, 
		};
	}

	private static IEnumerable<JsonObject> Leaves(JsonObject n)
	{
		if (n["spawnable"] is JsonObject)
		{
			yield return n;
		}
		foreach (JsonObject item in ((n["childs"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>())
		{
			foreach (JsonObject item2 in Leaves(item))
			{
				yield return item2;
			}
		}
	}

	private static void StripMarkers(JsonObject n)
	{
		if (!(n["childs"] is JsonArray jsonArray))
		{
			return;
		}
		for (int num = jsonArray.Count - 1; num >= 0; num--)
		{
			if (jsonArray[num] is JsonObject jsonObject)
			{
				if (jsonObject["spawnable"]?["modulePath"]?.GetValue<string>() == "meta/staticMarker")
				{
					jsonArray.RemoveAt(num);
				}
				else
				{
					StripMarkers(jsonObject);
				}
			}
		}
	}

	private static PlacementTransform Transform(JsonNode s)
	{
		JsonNode jsonNode = s["position"];
		JsonNode jsonNode2 = s["rotation"];
		return new PlacementTransform(new Vector3(jsonNode["x"].GetValue<float>(), jsonNode["y"].GetValue<float>(), jsonNode["z"].GetValue<float>()), new EulerAngles(jsonNode2["yaw"].GetValue<float>(), jsonNode2["pitch"].GetValue<float>(), jsonNode2["roll"].GetValue<float>()).ToQuaternion(), Vector3.One);
	}
}
