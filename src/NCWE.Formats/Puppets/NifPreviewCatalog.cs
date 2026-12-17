// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NCWE.Core;

namespace NCWE.Formats.Puppets;

public static class NifPreviewCatalog
{
	private static readonly Lazy<IReadOnlyDictionary<string, NifPreviewScene>> Scenes = new Lazy<IReadOnlyDictionary<string, NifPreviewScene>>(() =>
	{
		using Stream utf8Json = typeof(NifPreviewCatalog).Assembly.GetManifestResourceStream("NCWE.Formats.Puppets.NativeInteractionScenes.json") ?? throw new FileNotFoundException("NIF preview definitions are missing.");
		return JsonSerializer.Deserialize<NifPreviewScene[]>(utf8Json).ToDictionary((NifPreviewScene s) => s.Scene, StringComparer.Ordinal);
	});

	public static string ScenePath(string type)
	{
		return "nif\\quest\\" + type switch
		{
			"couch" => "sit_tv", 
			"chair" => "sit", 
			"bar" => "sit_drink_smoke", 
			"bed" => "sleep", 
			"netrunnerChair" => "netrunner_chair", 
			_ => NifCatalog.Get(type).Id, 
		} + ".scene";
	}

	public static NifPreviewScene Reference(string type)
	{
		return Scenes.Value[ScenePath(type)];
	}
}
