// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NCWE.Core.Fx;

public sealed class VfxAsset
{
	public const int CurrentVersion = 1;

	public const int MaxEmitters = 32;

	public const int MaxModules = 48;

	public const int MaxBursts = 16;

	public const int MaxKeys = 64;

	public const int MaxLights = 8;

	public const int MaxSounds = 16;

	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		Converters = { (JsonConverter)new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	public static readonly JsonSerializerOptions CompactJson = new JsonSerializerOptions(Json)
	{
		WriteIndented = false
	};

	public int Version { get; set; } = 1;

	public string Id { get; set; } = "";

	public string Name { get; set; } = "New effect";

	public float Length { get; set; } = 2f;

	public bool Loop { get; set; } = true;

	public float LoopStart { get; set; }

	public float LoopEnd { get; set; }

	public float Prewarm { get; set; }

	public float AutoHideDistance { get; set; } = 50f;

	public List<VfxEmitter> Emitters { get; set; } = new List<VfxEmitter>();

	public List<VfxLight> Lights { get; set; } = new List<VfxLight>();

	public List<VfxSound> Sounds { get; set; } = new List<VfxSound>();

	public string Source { get; set; } = "";

	public string Notes { get; set; } = "";

	public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;

	public DateTimeOffset Modified { get; set; } = DateTimeOffset.UtcNow;

	public string ToJson(bool indented = true)
	{
		return JsonSerializer.Serialize(this, indented ? Json : CompactJson);
	}

	public static VfxAsset FromJson(string json)
	{
		return (JsonSerializer.Deserialize<VfxAsset>(json, Json) ?? throw new InvalidDataException("Not an effect.")).Validated();
	}

	public VfxAsset Clone()
	{
		return FromJson(ToJson(indented: false));
	}

	public VfxAsset Validated()
	{
		Name = (string.IsNullOrWhiteSpace(Name) ? "Effect" : Name.Trim());
		if (Name.Length > 120)
		{
			Name = Name.Substring(0, 120);
		}
		Length = Clamp(Length, 0.05f, 120f, 2f);
		LoopStart = Clamp(LoopStart, 0f, Length, 0f);
		LoopEnd = ((LoopEnd <= LoopStart) ? 0f : Clamp(LoopEnd, LoopStart, Length, 0f));
		Prewarm = Clamp(Prewarm, 0f, 30f, 0f);
		AutoHideDistance = Clamp(AutoHideDistance, 1f, 2000f, 50f);
		if (Emitters == null)
		{
			List<VfxEmitter> list = (Emitters = new List<VfxEmitter>());
		}
		if (Lights == null)
		{
			List<VfxLight> list3 = (Lights = new List<VfxLight>());
		}
		if (Sounds == null)
		{
			List<VfxSound> list5 = (Sounds = new List<VfxSound>());
		}
		if (Emitters.Count > 32)
		{
			Emitters.RemoveRange(32, Emitters.Count - 32);
		}
		if (Lights.Count > 8)
		{
			Lights.RemoveRange(8, Lights.Count - 8);
		}
		if (Sounds.Count > 16)
		{
			Sounds.RemoveRange(16, Sounds.Count - 16);
		}
		Emitters.RemoveAll((VfxEmitter e) => e == null);
		Lights.RemoveAll((VfxLight l) => l == null);
		Sounds.RemoveAll((VfxSound s) => s == null);
		foreach (VfxEmitter emitter in Emitters)
		{
			emitter.Validate();
		}
		foreach (VfxLight light in Lights)
		{
			light.Validate(Length);
		}
		foreach (VfxSound sound in Sounds)
		{
			sound.Event = (sound.Event ?? "").Trim();
			sound.Begin = Clamp(sound.Begin, 0f, Length, 0f);
		}
		if (Source == null)
		{
			string text = (Source = "");
		}
		if (Notes == null)
		{
			string text = (Notes = "");
		}
		Version = 1;
		return this;
	}

	internal static float Clamp(float v, float min, float max, float fallback)
	{
		if (!float.IsFinite(v))
		{
			return fallback;
		}
		return Math.Clamp(v, min, max);
	}

	public string UniqueEmitterName(string wanted, VfxEmitter? except = null)
	{
		string name = (string.IsNullOrWhiteSpace(wanted) ? "Emitter" : wanted.Trim());
		if (!Emitters.Any((VfxEmitter e) => e != except && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
		{
			return name;
		}
		int n = 2;
		while (Emitters.Any((VfxEmitter e) => e != except && e.Name.Equals($"{name} {n}", StringComparison.OrdinalIgnoreCase)))
		{
			n++;
		}
		return $"{name} {n}";
	}
}
