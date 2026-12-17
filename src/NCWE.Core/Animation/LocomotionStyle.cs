// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NCWE.Core.Animation.Locomotion;

namespace NCWE.Core.Animation;

public sealed record LocomotionStyle
{
	public string Id { get; set; } = "";

	public DateTimeOffset Modified { get; set; }

	public LocomotionGraph Graph { get; init; } = LocomotionGraph.Starter();

	public Open77Target Open77 { get; init; } = new Open77Target();

	public string Name => Graph.Name;

	[JsonIgnore]
	public bool IsClipPackage
	{
		get
		{
			if (Graph.Transitions.Length == 0 && Graph.States.Length == 1)
			{
				return Graph.States[0].Motion.Type == "native";
			}
			return false;
		}
	}

	[JsonIgnore]
	public string ResourceName => "open77_locomotion_" + Graph.Id;

	public string Stamp(Func<string, AnimAsset?> animation)
	{
		StringBuilder stringBuilder = new StringBuilder(Graph.ToJson());
		LocomotionClip[] clips = Graph.Clips;
		foreach (LocomotionClip locomotionClip in clips)
		{
			stringBuilder.Append('|').Append(locomotionClip.Animation).Append('@')
				.Append(animation(locomotionClip.Animation)?.Modified.ToUnixTimeMilliseconds() ?? 0);
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).Substring(0, 16);
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, AnimAsset.Json);
	}

	public static LocomotionStyle FromJson(string json)
	{
		return JsonSerializer.Deserialize<LocomotionStyle>(json, AnimAsset.Json) ?? throw new InvalidDataException("Empty locomotion style.");
	}

	public LocomotionStyle Copy()
	{
		return FromJson(ToJson()) with
		{
			Id = Id,
			Modified = Modified
		};
	}
}
