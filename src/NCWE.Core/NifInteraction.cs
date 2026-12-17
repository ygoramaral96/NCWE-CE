// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;

namespace NCWE.Core;

public sealed record NifInteraction(string Type)
{
	public Vector3 IconOffset { get; init; } = new Vector3(0f, 0f, 0.5f);

	public float IconRange { get; init; } = 5f;

	public float InteractionRange { get; init; } = 1.5f;

	public float InteractionAngle { get; init; } = 80f;

	public string SettingsJson { get; init; } = "{}";

	public ImmutableDictionary<string, string> ObjectLinks { get; init; } = ImmutableDictionary<string, string>.Empty;

	public JsonObject Settings()
	{
		JsonObject jsonObject = (JsonNode.Parse(SettingsJson) as JsonObject) ?? throw new InvalidDataException("NIF settings must be a JSON object.");
		NifField[] fields = NifCatalog.Get(Type).Fields;
		foreach (NifField nifField in fields)
		{
			if (!jsonObject.ContainsKey(nifField.Key))
			{
				jsonObject[nifField.Key] = JsonNode.Parse(nifField.Default);
			}
		}
		return jsonObject;
	}

	public NifInteraction WithSetting(string key, JsonNode? value)
	{
		return this with
		{
			SettingsJson = Set(Settings(), key, value).ToJsonString(),
			ObjectLinks = ObjectLinks.Remove(key)
		};
	}

	private static JsonObject Set(JsonObject data, string key, JsonNode? value)
	{
		data[key] = value?.DeepClone();
		return data;
	}

	public NifInteraction Validated()
	{
		if (!float.IsFinite(IconOffset.LengthSquared()) || !float.IsFinite(IconRange) || !float.IsFinite(InteractionRange) || !float.IsFinite(InteractionAngle) || IconRange <= 0f || IconRange > 1000f || InteractionRange <= 0f || InteractionRange > 1000f || InteractionAngle <= 0f || InteractionAngle > 180f)
		{
			throw new InvalidDataException("NIF ranges must be between 0 and 1,000 m and the interaction angle between 0 and 180 degrees.");
		}
		if (SettingsJson.Length > 65536)
		{
			throw new InvalidDataException("NIF interaction settings exceed 64 KiB.");
		}
		JsonObject jsonObject = Settings();
		NifField[] fields = NifCatalog.Get(Type).Fields;
		foreach (NifField nifField in fields)
		{
			JsonNode jsonNode = jsonObject[nifField.Key];
			if (nifField.Kind == "reference")
			{
				NodeReferences.Validate(jsonNode?.GetValue<string>() ?? "");
			}
			if (nifField.Kind == "boolean")
			{
				jsonNode.GetValue<bool>();
			}
			string kind = nifField.Kind;
			bool flag = ((kind == "number" || kind == "choice") ? true : false);
			if (flag && (!double.IsFinite(jsonNode.GetValue<double>()) || jsonNode.GetValue<double>() < nifField.Min || jsonNode.GetValue<double>() > nifField.Max || (nifField.Kind == "choice" && jsonNode.GetValue<double>() != Math.Truncate(jsonNode.GetValue<double>()))))
			{
				throw new InvalidDataException($"{nifField.Label} must be between {nifField.Min} and {nifField.Max}.");
			}
		}
		foreach (string key in ObjectLinks.Keys)
		{
			if (!NifCatalog.Get(Type).Fields.Any((NifField f) => f.Key == key && f.Kind == "reference"))
			{
				throw new InvalidDataException("Unknown NIF prop link: " + key);
			}
		}
		return this;
	}

	public JsonObject Export(AuthoredElement element, ProjectData project, bool requireReferences = true)
	{
		Validated();
		JsonObject jsonObject = Settings();
		NifType nifType = NifCatalog.Get(Type);
		foreach (NifField item in nifType.Fields.Where((NifField f) => f.Kind == "reference"))
		{
			if (ObjectLinks.TryGetValue(item.Key, out string value))
			{
				string text = NodeReferences.Of(project, value);
				if (text.Length == 0)
				{
					throw new InvalidDataException(element.Name + ": linked " + item.Label + " is missing or has no NodeRef.");
				}
				jsonObject[item.Key] = text;
			}
			bool flag = item.Required && (item.When == null || (jsonObject[item.When]?.GetValue<bool>() ?? false));
			if ((requireReferences & flag) && string.IsNullOrWhiteSpace(jsonObject[item.Key]?.GetValue<string>()))
			{
				throw new InvalidDataException(element.Name + ": assign the " + item.Label + " NodeRef before exporting NIF.");
			}
		}
		jsonObject["modulePath"] = "interactions/" + Type;
		jsonObject["name"] = element.Name;
		jsonObject["worldIconRange"] = IconRange;
		jsonObject["interactionRange"] = InteractionRange;
		jsonObject["interactionAngle"] = InteractionAngle;
		jsonObject["worldIconPosition"] = Vector(element.Transform.Position + Vector3.Transform(IconOffset, element.Transform.Rotation));
		jsonObject["choiceUniqueID"] = -1;
		if (nifType.Workspot)
		{
			jsonObject["workspotPosition"] = Vector(element.Transform.Position);
			EulerAngles eulerAngles = EulerAngles.FromQuaternion(element.Transform.Rotation);
			jsonObject["workspotRotation"] = new JsonObject
			{
				["roll"] = eulerAngles.Roll,
				["pitch"] = eulerAngles.Pitch,
				["yaw"] = eulerAngles.Yaw
			};
		}
		return jsonObject;
	}

	internal static JsonObject Vector(Vector3 p)
	{
		return new JsonObject
		{
			["x"] = p.X,
			["y"] = p.Y,
			["z"] = p.Z
		};
	}
}
