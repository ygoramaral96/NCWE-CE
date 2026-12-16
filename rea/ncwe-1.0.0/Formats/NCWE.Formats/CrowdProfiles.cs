using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NCWE.Core;
using NCWE.Formats.CustomMeshes;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class CrowdProfiles
{
	public const string RegistryPath = "base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector";

	public static CR2WFile ReadSector(byte[] bytes)
	{
		using MemoryStream input = new MemoryStream(bytes);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += (ParsingErrorEventArgs error) => error is InvalidDefaultValueEventArgs;
		if (cR2WReader.ReadFile(out CR2WFile file) != EFileReadErrorCodes.NoError || !(file?.RootChunk is worldStreamingSector))
		{
			throw new InvalidDataException("Cannot read the native population registry.");
		}
		return file;
	}

	public static gameCrowdCreationDataRegistry Registry(worldStreamingSector sector)
	{
		return (from n in sector.Nodes.Select((CHandle<worldNode> n) => n.Chunk).OfType<worldCommunityRegistryNode>()
			select n.CrowdCreationRegistry?.Chunk).Single((gameCrowdCreationDataRegistry r) => r != null && r.CreationData.Count > 0);
	}

	public static ImmutableArray<NativeCrowdProfile> Load(GameArchiveIndex index)
	{
		using CR2WFile cR2WFile = ReadSector(index.ReadBytes("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector") ?? throw new FileNotFoundException("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector"));
		return ImmutableCollectionsMarshal.AsImmutableArray(Registry((worldStreamingSector)cR2WFile.RootChunk).CreationData.Select((gameCrowdCreationData p, int i) => new NativeCrowdProfile(i, p.TimePeriods.FirstOrDefault()?.CrowdType.ToString() ?? "Pedestrian", Read(p, i))).ToArray());
	}

	public static string Fingerprint(gameCrowdCreationData value)
	{
		return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value.TimePeriods.Select((gameCrowdPhaseTimePeriod p) => new
		{
			Hour = p.Hour.ToString(),
			Kind = p.CrowdType.ToString(),
			Merge = p.MergeMode.ToString(),
			Density = (float)p.Density_52,
			Preset = (ulong)p.Density_56,
			UsePreset = (bool)p.UseDensityPreset,
			Usage = (float)p.WorkspotsUsage,
			Characters = p.CharactersData.Select((gameCrowdTemplateCharacterData c) => new
			{
				Record = (ulong)c.CharacterRecordId,
				Weight = (float)c.Weight
			}),
			Reduced = p.ReducedCharactersData.Select((gameCrowdTemplateCharacterData c) => new
			{
				Record = (ulong)c.CharacterRecordId,
				Weight = (float)c.Weight
			})
		}))));
	}

	public static CrowdProfile Read(gameCrowdCreationData value, int index)
	{
		return new CrowdProfile($"crowd:game:{index}", $"Profile {index}")
		{
			SourceIndex = index,
			TemplateIndex = index,
			SourceFingerprint = Fingerprint(value),
			Periods = ImmutableCollectionsMarshal.AsImmutableArray(value.TimePeriods.Select((gameCrowdPhaseTimePeriod p) => new CrowdProfilePeriod
			{
				Density = p.Density_52,
				DensityPreset = PopulationNodes.Text(p.Density_56),
				UseDensityPreset = p.UseDensityPreset,
				WorkspotsUsage = p.WorkspotsUsage,
				Override = ((Enums.gameCrowdCreationDataMergeMode)p.MergeMode == Enums.gameCrowdCreationDataMergeMode.Override),
				Characters = ImmutableCollectionsMarshal.AsImmutableArray(p.CharactersData.Select((gameCrowdTemplateCharacterData c) => new CrowdCharacter(PopulationNodes.RecordText(c.CharacterRecordId), c.Weight)).ToArray()),
				ReducedCharacters = ImmutableCollectionsMarshal.AsImmutableArray(p.ReducedCharactersData.Select((gameCrowdTemplateCharacterData c) => new CrowdCharacter(PopulationNodes.RecordText(c.CharacterRecordId), c.Weight)).ToArray())
			}).ToArray())
		};
	}

	public static gameCrowdCreationData Write(CrowdProfile profile, gameCrowdCreationData template)
	{
		profile.Validated();
		gameCrowdCreationData gameCrowdCreationData2 = (gameCrowdCreationData)template.DeepCopy();
		if (gameCrowdCreationData2.TimePeriods.Count != 4)
		{
			throw new InvalidDataException("The native crowd profile does not contain four daily periods.");
		}
		for (int i = 0; i < 4; i++)
		{
			CrowdProfilePeriod crowdProfilePeriod = profile.Periods[i];
			gameCrowdPhaseTimePeriod gameCrowdPhaseTimePeriod2 = gameCrowdCreationData2.TimePeriods[i];
			gameCrowdPhaseTimePeriod2.Density_52 = crowdProfilePeriod.Density;
			gameCrowdPhaseTimePeriod2.Density_56 = PopulationNodes.Name(crowdProfilePeriod.DensityPreset);
			gameCrowdPhaseTimePeriod2.UseDensityPreset = crowdProfilePeriod.UseDensityPreset;
			gameCrowdPhaseTimePeriod2.WorkspotsUsage = crowdProfilePeriod.WorkspotsUsage;
			gameCrowdPhaseTimePeriod2.MergeMode = (crowdProfilePeriod.Override ? Enums.gameCrowdCreationDataMergeMode.Override : Enums.gameCrowdCreationDataMergeMode.Average);
			gameCrowdPhaseTimePeriod gameCrowdPhaseTimePeriod3 = gameCrowdPhaseTimePeriod2;
			CArray<gameCrowdTemplateCharacterData> cArray = new CArray<gameCrowdTemplateCharacterData>();
			foreach (gameCrowdTemplateCharacterData item in crowdProfilePeriod.Characters.Select((CrowdCharacter c) => new gameCrowdTemplateCharacterData
			{
				CharacterRecordId = PopulationNodes.Record(c.Record),
				Weight = c.Weight
			}))
			{
				cArray.Add(item);
			}
			gameCrowdPhaseTimePeriod3.CharactersData = cArray;
			gameCrowdPhaseTimePeriod3 = gameCrowdPhaseTimePeriod2;
			cArray = new CArray<gameCrowdTemplateCharacterData>();
			foreach (gameCrowdTemplateCharacterData item2 in crowdProfilePeriod.ReducedCharacters.Select((CrowdCharacter c) => new gameCrowdTemplateCharacterData
			{
				CharacterRecordId = PopulationNodes.Record(c.Record),
				Weight = c.Weight
			}))
			{
				cArray.Add(item2);
			}
			gameCrowdPhaseTimePeriod3.ReducedCharactersData = cArray;
		}
		return gameCrowdCreationData2;
	}

	public static IReadOnlyDictionary<string, uint> Apply(worldStreamingSector sector, IEnumerable<CrowdProfile> profiles)
	{
		gameCrowdCreationDataRegistry gameCrowdCreationDataRegistry2 = Registry(sector);
		int count = gameCrowdCreationDataRegistry2.CreationData.Count;
		Dictionary<string, uint> dictionary = new Dictionary<string, uint>(StringComparer.Ordinal);
		gameCrowdCreationData[] array = gameCrowdCreationDataRegistry2.CreationData.ToArray();
		HashSet<int> hashSet = new HashSet<int>();
		foreach (CrowdProfile item in profiles.OrderBy((CrowdProfile p) => p.Id, StringComparer.Ordinal))
		{
			item.Validated();
			int num = item.SourceIndex ?? item.TemplateIndex;
			if (num >= count || (item.SourceFingerprint.Length > 0 && Fingerprint(array[num]) != item.SourceFingerprint))
			{
				throw new InvalidDataException("Crowd profile '" + item.Name + "' no longer matches the game's data. Import it again.");
			}
			gameCrowdCreationData gameCrowdCreationData2 = Write(item, array[num]);
			int num2 = item.SourceIndex ?? gameCrowdCreationDataRegistry2.CreationData.Count;
			if (item.SourceIndex.HasValue)
			{
				if (!hashSet.Add(num2))
				{
					throw new InvalidDataException("Two crowd profiles replace the same game profile.");
				}
				gameCrowdCreationDataRegistry2.CreationData[num2] = gameCrowdCreationData2;
			}
			else
			{
				gameCrowdCreationDataRegistry2.CreationData.Add(gameCrowdCreationData2);
			}
			dictionary.Add(item.Id, (uint)num2);
		}
		return dictionary;
	}

	public static (CookedFile File, IReadOnlyDictionary<string, uint> Indices) Build(GameArchiveIndex index, IEnumerable<CrowdProfile> profiles)
	{
		using CR2WFile cR2WFile = ReadSector(index.ReadBytes("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector") ?? throw new FileNotFoundException("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector"));
		worldStreamingSector worldStreamingSector2 = (worldStreamingSector)cR2WFile.RootChunk;
		IReadOnlyDictionary<string, uint> readOnlyDictionary = Apply(worldStreamingSector2, profiles);
		using MemoryStream memoryStream = new MemoryStream();
		using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			cR2WWriter.WriteFile(cR2WFile);
		}
		byte[] bytes = memoryStream.ToArray();
		using CR2WFile cR2WFile2 = ReadSector(bytes);
		worldStreamingSector worldStreamingSector3 = (worldStreamingSector)cR2WFile2.RootChunk;
		if (worldStreamingSector3.Nodes.Count != worldStreamingSector2.Nodes.Count || Registry(worldStreamingSector3).CreationData.Count != Registry(worldStreamingSector2).CreationData.Count)
		{
			throw new InvalidDataException("The population registry changed during native export.");
		}
		foreach (uint value in readOnlyDictionary.Values)
		{
			if (Fingerprint(Registry(worldStreamingSector3).CreationData[(int)value]) != Fingerprint(Registry(worldStreamingSector2).CreationData[(int)value]))
			{
				throw new InvalidDataException("A crowd profile changed during native export.");
			}
		}
		return (File: new CookedFile("base\\worlds\\03_night_city\\_compiled\\default\\always_loaded_1.streamingsector", bytes), Indices: readOnlyDictionary);
	}

	public static IReadOnlyDictionary<string, TrafficLaneEdit> ResolveRoutes(IReadOnlyDictionary<string, TrafficLaneEdit> lanes, IReadOnlyDictionary<string, uint> indices)
	{
		return lanes.ToDictionary((KeyValuePair<string, TrafficLaneEdit> kv) => kv.Key, (KeyValuePair<string, TrafficLaneEdit> kv) =>
		{
			TrafficLaneEdit trafficLaneEdit = kv.Value with { };
			TrafficLaneState trafficLaneState = kv.Value.State with { };
			CrowdLaneSettings crowd = kv.Value.State.Crowd;
			trafficLaneState.Crowd = (((object)crowd != null) ? (crowd with
			{
				Fragments = ImmutableCollectionsMarshal.AsImmutableArray(crowd.Fragments.Select((CrowdLaneFragment f) =>
				{
					string profileId = f.ProfileId;
					if (profileId != null)
					{
						CrowdLaneFragment crowdLaneFragment = f with { };
						if (!indices.TryGetValue(profileId, out var value))
						{
							throw new InvalidDataException("Missing crowd profile: " + profileId);
						}
						crowdLaneFragment.Profile = value;
						crowdLaneFragment.ProfileId = null;
						return crowdLaneFragment;
					}
					return f;
				}).ToArray())
			}) : null);
			trafficLaneEdit.State = trafficLaneState;
			return trafficLaneEdit;
		});
	}
}
