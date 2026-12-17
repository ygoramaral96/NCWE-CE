// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;

namespace NCWE.Core;

public static class NifProjectFormat
{
	public const string ProjectDirectory = "bin/x64/plugins/cyber_engine_tweaks/mods/nativeInteractions/projects";

	public static JsonObject Export(ProjectData project, bool requireReferences = true)
	{
		NodeReferences.ValidateProject(project);
		return new JsonObject
		{
			["name"] = project.Name,
			["removals"] = new JsonArray(),
			["interactions"] = new JsonArray(((IEnumerable<AuthoredElement>)project.Changes.Elements.Values.Where((AuthoredElement e) => e.Properties.Kind == ElementKind.NativeInteraction).OrderBy((AuthoredElement e) => e.Id, StringComparer.Ordinal)).Select((Func<AuthoredElement, JsonNode>)((AuthoredElement e) => e.Properties.Interaction.Export(e, project, requireReferences))).ToArray())
		};
	}

	public static AuthoredElement[] Import(string json)
	{
		if (json.Length > 16777216)
		{
			throw new InvalidDataException("NIF project exceeds 16 MiB.");
		}
		JsonObject jsonObject = (JsonNode.Parse(json) as JsonObject) ?? throw new InvalidDataException("Expected an NIF project object.");
		if (jsonObject["removals"] is JsonArray { Count: >0 } || jsonObject["removals"] is JsonObject { Count: >0 })
		{
			throw new InvalidDataException("This NIF project contains interaction removals. Import a project without removals; they cannot yet be represented in NCWE.");
		}
		JsonArray obj = (jsonObject["interactions"] as JsonArray) ?? throw new InvalidDataException("The NIF project has no interactions array.");
		if (obj.Count > 10000)
		{
			throw new InvalidDataException("Too many NIF interactions.");
		}
		return obj.Select((JsonNode n) =>
		{
			JsonObject jsonObject3 = (n?.DeepClone() as JsonObject) ?? throw new InvalidDataException("Invalid NIF interaction.");
			string obj2 = jsonObject3["modulePath"]?.GetValue<string>() ?? "";
			if (!obj2.StartsWith("interactions/", StringComparison.Ordinal))
			{
				throw new InvalidDataException("Invalid NIF interaction module.");
			}
			NifType nifType = NifCatalog.Get(obj2.Substring(13));
			Vector3 vector = ReadVector(jsonObject3["worldIconPosition"]);
			Vector3 vector2 = (nifType.Workspot ? ReadVector(jsonObject3["workspotPosition"]) : vector);
			Quaternion quaternion = (nifType.Workspot ? ReadAngles(jsonObject3["workspotRotation"]).ToQuaternion() : Quaternion.Identity);
			NifInteraction nifInteraction = new NifInteraction(nifType.Id)
			{
				IconOffset = Vector3.Transform(vector - vector2, Quaternion.Inverse(quaternion)),
				IconRange = (jsonObject3["worldIconRange"]?.GetValue<float>() ?? 5f),
				InteractionRange = (jsonObject3["interactionRange"]?.GetValue<float>() ?? 1.5f),
				InteractionAngle = (jsonObject3["interactionAngle"]?.GetValue<float>() ?? 80f)
			};
			string name = jsonObject3["name"]?.GetValue<string>() ?? nifType.Name;
			string[] array = new string[9] { "modulePath", "name", "worldIconPosition", "workspotPosition", "workspotRotation", "worldIconRange", "interactionRange", "interactionAngle", "choiceUniqueID" };
			foreach (string propertyName in array)
			{
				jsonObject3.Remove(propertyName);
			}
			nifInteraction = (nifInteraction with
			{
				SettingsJson = jsonObject3.ToJsonString()
			}).Validated();
			return new AuthoredElement(AuthoredElement.NewId(), name, new ElementProperties(ElementKind.NativeInteraction)
			{
				Interaction = nifInteraction
			}, new PlacementTransform(vector2, quaternion, Vector3.One)).Validated();
		}).ToArray();
	}

	private static Vector3 ReadVector(JsonNode? p)
	{
		if (p != null)
		{
			return new Vector3(p["x"].GetValue<float>(), p["y"].GetValue<float>(), p["z"].GetValue<float>());
		}
		throw new InvalidDataException("Missing NIF position.");
	}

	private static EulerAngles ReadAngles(JsonNode? p)
	{
		if (p != null)
		{
			return new EulerAngles(p["yaw"].GetValue<float>(), p["pitch"].GetValue<float>(), p["roll"].GetValue<float>());
		}
		throw new InvalidDataException("Missing NIF workspot rotation.");
	}
}
