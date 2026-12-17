// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NCWE.Core.Animation;

public sealed record AnimAsset
{
	public string Id { get; set; } = "";

	public string Name { get; init; } = "New animation";

	public int Version { get; init; } = 1;

	public DateTimeOffset Created { get; set; }

	public DateTimeOffset Modified { get; set; }

	public AnimSourceKind Kind { get; init; } = AnimSourceKind.Empty;

	public string SourceFile { get; init; } = "";

	public string SourceClip { get; init; } = "";

	public string GameResource { get; init; } = "";

	public string GameAnimation { get; init; } = "";

	public float EmptyDuration { get; init; } = 2f;

	public Dictionary<string, string>? Mapping { get; init; }

	public AnimSettings Settings { get; init; } = new AnimSettings();

	public AnimKey[] Keys { get; init; } = Array.Empty<AnimKey>();

	public string Notes { get; init; } = "";

	public string ClipId
	{
		get
		{
			string text = (CustomMeshPaths.IsValidId(Id) ? Id : CustomMeshPaths.NewId(Name, "anim"));
			if (!char.IsAsciiLetter(text[0]) && text[0] != '_')
			{
				return "a_" + text;
			}
			return text;
		}
	}

	public const int CurrentVersion = 1;

	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		IncludeFields = true,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static AnimAsset FromJson(string json)
	{
		return (JsonSerializer.Deserialize<AnimAsset>(json, Json) ?? throw new InvalidDataException("Empty animation.")).Validated();
	}

	public AnimAsset Copy()
	{
		return FromJson(ToJson()) with
		{
			Id = Id,
			Created = Created,
			Modified = Modified
		};
	}

	public AnimAsset Validated()
	{
		if (Version > 1)
		{
			throw new InvalidDataException("This animation was made by a newer NCWE.");
		}
		if (string.IsNullOrWhiteSpace(Name) || Name.Length > 120)
		{
			throw new InvalidDataException("An animation's name must have 1 to 120 characters.");
		}
		if (Kind == AnimSourceKind.File && (SourceFile.Length == 0 || Path.GetFileName(SourceFile) != SourceFile))
		{
			throw new InvalidDataException("The animation's source file is missing.");
		}
		if (Kind == AnimSourceKind.Game && (GameResource.Length == 0 || GameAnimation.Length == 0))
		{
			throw new InvalidDataException("The animation's game source is missing.");
		}
		bool flag = Kind == AnimSourceKind.Empty;
		if (flag)
		{
			bool flag2 = !float.IsFinite(EmptyDuration);
			if (!flag2)
			{
				float emptyDuration = EmptyDuration;
				bool flag3 = ((emptyDuration < 0.05f || emptyDuration > 600f) ? true : false);
				flag2 = flag3;
			}
			flag = flag2;
		}
		if (flag)
		{
			throw new InvalidDataException("A new animation lasts 0.05 to 600 seconds.");
		}
		Settings.Validated();
		if (Keys.Length > 20000 || Keys.Any((AnimKey k) => (object)k == null || !float.IsFinite(k.Time + k.Rotation.X + k.Rotation.Y + k.Rotation.Z + k.Move.X + k.Move.Y + k.Move.Z) || k.Time < 0f || string.IsNullOrWhiteSpace(k.Bone)))
		{
			throw new InvalidDataException("A key pose is not valid.");
		}
		return this;
	}
}
