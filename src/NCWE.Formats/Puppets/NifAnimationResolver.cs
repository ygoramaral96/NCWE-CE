// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using NCWE.Core;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.CR2W.JSON;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Puppets;

public sealed class NifAnimationResolver(GameArchiveIndex index)
{
	private readonly ConcurrentDictionary<string, JsonNode> _workspots = new ConcurrentDictionary<string, JsonNode>(StringComparer.Ordinal);

	private readonly ConcurrentDictionary<string, string[]> _bankNames = new ConcurrentDictionary<string, string[]>(StringComparer.Ordinal);

	public NifAnimationOptions ResolveWorkspot(string path, PuppetBody body, CancellationToken cancellation = default(CancellationToken))
	{
		return Resolve(null, body, new NifPreviewScene(path, Array.Empty<NifPreviewBank>(), Array.Empty<NifSceneClip>(), new NifSceneWorkspot[1]
		{
			new NifSceneWorkspot("root", path, new NifPreviewOffset(new float[3], new float[4] { 0f, 0f, 0f, 1f }), Array.Empty<uint>())
		}), cancellation);
	}

	public NifAnimationOptions Resolve(NifInteraction? interaction, PuppetBody body, NifPreviewScene? scene = null, CancellationToken cancellation = default(CancellationToken))
	{
		if ((object)scene == null)
		{
			scene = NifPreviewCatalog.Reference(interaction?.Type ?? throw new ArgumentNullException("interaction"));
		}
		List<NifAnimationOption> result = new List<NifAnimationOption>();
		List<string> diagnostics = new List<string>();
		List<NifPreviewBank> availableBanks = scene.Banks.ToList();
		JsonObject settings = interaction?.Settings() ?? new JsonObject();
		IEnumerable<NifSceneWorkspot> source = scene.Workspots.AsEnumerable();
		if (interaction?.Type == "couch")
		{
			string id = (settings["sitType"]?.GetValue<int>() ?? 1) switch
			{
				2 => "170", 
				3 => "176", 
				_ => "36", 
			};
			source = source.Where((NifSceneWorkspot w) => w.Id == id);
		}
		foreach (NifSceneWorkspot item in source.OrderBy((NifSceneWorkspot w) => w.Offset.Transform.Position.LengthSquared()))
		{
			cancellation.ThrowIfCancellationRequested();
			if (!Allowed(item.Resource))
			{
				continue;
			}
			JsonNode orAdd = _workspots.GetOrAdd(item.Resource, (string text7) =>
			{
				using CR2WFile cR2WFile = index.ReadFile(text7) ?? throw new FileNotFoundException("Workspot is missing: " + text7);
				if (!(cR2WFile.RootChunk is workWorkspotResource workWorkspotResource2) || workWorkspotResource2.WorkspotTree.Chunk == null)
				{
					throw new InvalidDataException("Invalid workspot: " + text7);
				}
				return JsonNode.Parse(RedJsonSerializer.Serialize(workWorkspotResource2.WorkspotTree.Chunk));
			});
			JsonObject[] all = (from n in NifSceneReader.Walk(orAdd)
				where n["$type"]?.ToString().StartsWith("work", StringComparison.Ordinal) ?? false
				select n).ToArray();
			JsonObject[] array = item.Entries.Select((uint num3) => all.FirstOrDefault((JsonObject n) => n["id"] is JsonObject jsonObject2 && NifSceneReader.Number(jsonObject2["id"]) == (double)num3)).OfType<JsonObject>().ToArray();
			if (array.Length == 0)
			{
				if (item.Entries.Length != 0)
				{
					diagnostics.Add("Requested workspot entry is absent in this game version; showing its available poses: " + item.Resource);
				}
				array = ((!(orAdd["rootEntry"]?["Data"] is JsonObject jsonObject)) ? Array.Empty<JsonObject>() : new JsonObject[1] { jsonObject });
			}
			string text = PuppetProfiles.Cyberpunk(body).Rigs[0];
			string text2 = ((body == PuppetBody.Female) ? "base\\characters\\entities\\player\\player_woman_skeleton.rig" : "base\\characters\\entities\\player\\player_man_skeleton.rig");
			foreach (JsonNode item2 in orAdd["finalAnimsets"]?.AsArray() ?? new JsonArray())
			{
				string text3 = NifSceneReader.Text(item2?["rig"]?["DepotPath"]);
				if (text3 != text && text3 != text2)
				{
					continue;
				}
				foreach (JsonNode item3 in (item2?["animations"]?["cinematics"]?.AsArray() ?? new JsonArray()).Concat(item2?["animations"]?["gameplay"]?.AsArray() ?? new JsonArray()))
				{
					string path = NifSceneReader.Text(item3?["animSet"]?["DepotPath"]);
					if (path.EndsWith(".anims", StringComparison.OrdinalIgnoreCase) && !availableBanks.Any((NifPreviewBank b) => b.Path == path))
					{
						availableBanks.Add(new NifPreviewBank(path, (int)NifSceneReader.Number(item3?["priority"]), Array.Empty<string>()));
					}
				}
			}
			JsonObject[] array2 = array;
			for (int num = 0; num < array2.Length; num++)
			{
				foreach (JsonObject item4 in NifSceneReader.Walk(array2[num]))
				{
					string text4 = item4["$type"]?.ToString() ?? "";
					string[] array3 = new string[2] { "idleAnim", "animName" };
					foreach (string text5 in array3)
					{
						string text6 = NifSceneReader.Text(item4[text5]);
						if (NifSceneReader.ValidName(text6) && Allowed(text6))
						{
							string phase;
							if (text5 == "idleAnim")
							{
								phase = "Idle";
							}
							else if (text4.Contains("Entry"))
							{
								phase = "Enter";
							}
							else
							{
								phase = (text4.Contains("Exit") ? "Exit" : "Workspot");
							}
							Add("workspot:" + item.Id + ":" + text6, text6, item.Resource, item.Offset.Transform, phase);
						}
					}
				}
			}
		}
		NifSceneClip[] clips = scene.Clips;
		foreach (NifSceneClip nifSceneClip in clips)
		{
			if (Allowed(nifSceneClip.Animation))
			{
				Add(nifSceneClip.Id, nifSceneClip.Animation, "", nifSceneClip.Offset.Transform, "Scene", nifSceneClip);
			}
		}
		return new NifAnimationOptions(result.ToArray(), diagnostics.Distinct().ToArray());
		void Add(string id2, string name, string workspot, PlacementTransform offset, string phase2, NifSceneClip? clip = null)
		{
			NifPreviewBank[] source2 = (from b in availableBanks
				where index.Contains(b.Path)
				orderby GenderScore(b.Path, body) descending, b.Priority descending
				select b).ToArray();
			NifPreviewBank bank = source2.FirstOrDefault((NifPreviewBank b) => b.Animations.Contains(name, StringComparer.Ordinal));
			if ((object)bank == null)
			{
				bank = source2.FirstOrDefault((NifPreviewBank b) => !b.Path.Contains("\\facial\\", StringComparison.OrdinalIgnoreCase) && BankNames(b.Path).Contains(name, StringComparer.Ordinal));
			}
			if ((object)bank == null)
			{
				diagnostics.Add("Animation source is unavailable: " + name);
			}
			else if (!result.Any((NifAnimationOption o) => o.Animation == name && o.Bank == bank.Path && o.Offset == offset))
			{
				result.Add(new NifAnimationOption(id2, name, bank.Path, workspot, offset, phase2, clip?.Duration ?? 0f, clip?.ClipFront ?? 0f, clip?.ClipEnd ?? 0f, clip?.Stretch ?? 1f, clip?.RootMotion ?? true));
			}
		}
		bool Allowed(string name)
		{
			JsonNode? jsonNode = settings["enableSmoke"];
			if (jsonNode == null || jsonNode.GetValue<bool>() || (!name.Contains("smok", StringComparison.OrdinalIgnoreCase) && !name.Contains("cigarette", StringComparison.OrdinalIgnoreCase)))
			{
				JsonNode? jsonNode2 = settings["enableDrink"];
				if (jsonNode2 != null && !jsonNode2.GetValue<bool>())
				{
					if (!name.Contains("drink", StringComparison.OrdinalIgnoreCase))
					{
						return !name.Contains("sip", StringComparison.OrdinalIgnoreCase);
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	private string[] BankNames(string path)
	{
		return _bankNames.GetOrAdd(path, (string resource) =>
		{
			using CR2WFile cR2WFile = index.ReadFile(resource);
			return (cR2WFile?.RootChunk is animAnimSet { Animations: var animations }) ? animations.Select((CHandle<animAnimSetEntry> a) => a.Chunk?.Animation.Chunk?.Name.ToString() ?? "").ToArray() : Array.Empty<string>();
		});
	}

	private static int GenderScore(string path, PuppetBody body)
	{
		bool flag = path.Contains("female", StringComparison.OrdinalIgnoreCase) || path.Contains("_wa_", StringComparison.OrdinalIgnoreCase);
		bool flag2 = !flag && (path.Contains("male", StringComparison.OrdinalIgnoreCase) || path.Contains("_ma_", StringComparison.OrdinalIgnoreCase));
		return ((((body == PuppetBody.Female) & flag) || ((body == PuppetBody.Male) & flag2)) ? 100 : ((flag2 | flag) ? (-100) : 0)) + (path.Contains("player", StringComparison.OrdinalIgnoreCase) ? 10 : 0);
	}
}
