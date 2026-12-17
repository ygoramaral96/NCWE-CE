// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using WolvenKit.Common.Services;
using WolvenKit.Core.CRC;
using WolvenKit.RED4.TweakDB;
using WolvenKit.RED4.TweakDB.Helper;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed record PopulationCatalog(ImmutableArray<PopulationCharacter> Characters, ImmutableArray<PopulationWorkspot> Workspots)
{
	public static PopulationCatalog Load(GameArchiveIndex index, CancellationToken cancellation = default(CancellationToken), Action<string>? progress = null)
	{
		progress?.Invoke("Loading character names…");
		TweakDBStringHelper tweakDBStringHelper = new TweakDBStringHelper();
		using (Stream stream = typeof(TweakDBService).Assembly.GetManifestResourceStream("WolvenKit.Common.Resources.tweakdbstr.kark"))
		{
			if (stream != null)
			{
				tweakDBStringHelper.LoadFromStream(stream);
			}
		}
		Dictionary<ulong, PopulationCharacter> dictionary = new Dictionary<ulong, PopulationCharacter>();
		string[] array = new string[2] { "tweakdb.bin", "tweakdb_ep1.bin" };
		foreach (string text in array)
		{
			string text2 = Path.Combine(index.GameDirectory, "r6", "cache", text);
			if (!File.Exists(text2))
			{
				continue;
			}
			progress?.Invoke("Reading " + text + "…");
			using FileStream input = File.OpenRead(text2);
			using TweakDBReader tweakDBReader = new TweakDBReader(input);
			tweakDBReader.ReadFile(out TweakDB db);
			if (db == null)
			{
				throw new InvalidDataException("Cannot read the game's NPC records: " + text2);
			}
			int num = 0;
			progress?.Invoke($"Reading {db.Records.Count:N0} records from {text}…");
			foreach (var record2 in db.Records)
			{
				var (id, type) = record2;
				if (++num % 25000 == 0)
				{
					progress?.Invoke($"{num:N0}/{db.Records.Count:N0} records · {dictionary.Count:N0} characters");
				}
				cancellation.ThrowIfCancellationRequested();
				if (type != typeof(gamedataCharacter_Record))
				{
					continue;
				}
				string record = tweakDBStringHelper.GetString(id) ?? PopulationNodes.RecordText(id);
				if (Flat("entityTemplatePath") is CResourceAsyncReference<CResource> { DepotPath: var depotPath })
				{
					string text3 = depotPath.GetResolvedText() ?? "";
					if (text3.Length != 0 && index.Contains(text3))
					{
						string text4 = ((Flat("appearanceName") is CName value) ? PopulationNodes.Text(value) : "default");
						CArray<CName> obj = Flat("crowdAppearanceNames") as CArray<CName>;
						ImmutableArray<string> appearances = (((obj != null) ? obj.Select(PopulationNodes.Text) : null) ?? Array.Empty<string>()).Append((text4.Length > 0) ? text4 : "default").Distinct().ToImmutableArray();
						bool crowd = Flat("isCrowd") is CBool cBool && (bool)cBool;
						dictionary[id] = new PopulationCharacter(record, text3, (text4.Length > 0) ? text4 : "default", appearances, crowd);
					}
				}
				IRedType? Flat(string field)
				{
					byte[] bytes = Encoding.ASCII.GetBytes("." + field);
					ulong num2 = id;
					ulong id2 = (ulong)(Crc32Algorithm.Append((uint)num2, bytes) + ((long)(num2 >> 32) + (long)bytes.Length << 32));
					return db.Flats.GetValue(id2);
				}
			}
		}
		return new PopulationCatalog(ImmutableCollectionsMarshal.AsImmutableArray(dictionary.Values.OrderBy((PopulationCharacter c) => c.Record, StringComparer.OrdinalIgnoreCase).ToArray()), ImmutableCollectionsMarshal.AsImmutableArray((from p in index.PathsWithExtension(".workspot").Order(StringComparer.OrdinalIgnoreCase)
			select new PopulationWorkspot(p)).ToArray()));
	}
}
