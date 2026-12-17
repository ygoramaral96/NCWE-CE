// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed class MaterialColors(GameArchiveIndex index)
{
	private readonly ConcurrentDictionary<ulong, System.Numerics.Vector3?> _setups = new ConcurrentDictionary<ulong, System.Numerics.Vector3?>();

	private readonly ConcurrentDictionary<ulong, System.Numerics.Vector3?> _instances = new ConcurrentDictionary<ulong, System.Numerics.Vector3?>();

	private readonly ConcurrentDictionary<ulong, IReadOnlyDictionary<string, System.Numerics.Vector3>> _templates = new ConcurrentDictionary<ulong, IReadOnlyDictionary<string, System.Numerics.Vector3>>();

	public System.Numerics.Vector3? ForInstance(CMaterialInstance? instance, int depth = 0)
	{
		if (instance == null || depth > 4)
		{
			return null;
		}
		foreach (CKeyValuePair value in instance.Values)
		{
			if ((value.Key.ToString() ?? "") == "MultilayerSetup" && value.Value is IRedRef redRef)
			{
				return Setup(redRef.DepotPath.GetRedHash());
			}
		}
		foreach (CKeyValuePair value2 in instance.Values)
		{
			string text = value2.Key.ToString() ?? "";
			if (text == "BaseColorScale" && value2.Value is WolvenKit.RED4.Types.Vector4 vector)
			{
				return Clamp(new System.Numerics.Vector3(vector.X, vector.Y, vector.Z));
			}
			bool flag;
			switch (text)
			{
			case "color":
			case "Color":
			case "BaseColor":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag && value2.Value is CColor cColor)
			{
				return new System.Numerics.Vector3((float)(int)(byte)cColor.Red / 255f, (float)(int)(byte)cColor.Green / 255f, (float)(int)(byte)cColor.Blue / 255f);
			}
		}
		ResourcePath depotPath = instance.BaseMaterial.DepotPath;
		string resolvedText = depotPath.GetResolvedText();
		if (resolvedText != null && resolvedText.EndsWith(".mi", StringComparison.OrdinalIgnoreCase))
		{
			return External(depotPath.GetRedHash(), depth + 1);
		}
		return null;
	}

	public System.Numerics.Vector3? External(ulong hash, int depth = 0)
	{
		if (hash == 0L || depth > 4)
		{
			return null;
		}
		if (_instances.TryGetValue(hash, out var value))
		{
			return value;
		}
		System.Numerics.Vector3? vector = null;
		try
		{
			vector = Read(hash, (CR2WFile file) => ForInstance(file.RootChunk as CMaterialInstance, depth));
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is FileNotFoundException) ? true : false)
		{
		}
		return _instances[hash] = vector;
	}

	private System.Numerics.Vector3? Setup(ulong hash)
	{
		if (_setups.TryGetValue(hash, out var value))
		{
			return value;
		}
		System.Numerics.Vector3? vector = null;
		try
		{
			vector = Read(hash, (CR2WFile file) =>
			{
				if (!(file.RootChunk is Multilayer_Setup multilayer_Setup) || multilayer_Setup.Layers.Count == 0)
				{
					return (System.Numerics.Vector3?)null;
				}
				Multilayer_Layer multilayer_Layer = multilayer_Setup.Layers[0];
				IReadOnlyDictionary<string, System.Numerics.Vector3> readOnlyDictionary = Template(multilayer_Layer.Material.DepotPath.GetRedHash());
				string key = multilayer_Layer.ColorScale.ToString() ?? "";
				System.Numerics.Vector3 value2;
				return (!readOnlyDictionary.TryGetValue(key, out value2)) ? ((System.Numerics.Vector3?)null) : new System.Numerics.Vector3?(Clamp(value2));
			});
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is FileNotFoundException) ? true : false)
		{
		}
		return _setups[hash] = vector;
	}

	private IReadOnlyDictionary<string, System.Numerics.Vector3> Template(ulong hash)
	{
		if (_templates.TryGetValue(hash, out IReadOnlyDictionary<string, System.Numerics.Vector3> value))
		{
			return value;
		}
		IReadOnlyDictionary<string, System.Numerics.Vector3> readOnlyDictionary = new Dictionary<string, System.Numerics.Vector3>();
		try
		{
			readOnlyDictionary = Read(hash, (Func<CR2WFile, IReadOnlyDictionary<string, System.Numerics.Vector3>?>)((CR2WFile file) =>
			{
				Dictionary<string, System.Numerics.Vector3> dictionary = new Dictionary<string, System.Numerics.Vector3>();
				if (file.RootChunk is Multilayer_LayerTemplate { Overrides: { } overrides })
				{
					foreach (Multilayer_LayerTemplateOverridesColor item in overrides.ColorScale)
					{
						if (item.V.Count >= 3)
						{
							dictionary[item.N.ToString() ?? ""] = new System.Numerics.Vector3(item.V[0], item.V[1], item.V[2]);
						}
					}
				}
				return dictionary;
			})) ?? readOnlyDictionary;
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException || ex is FileNotFoundException) ? true : false)
		{
		}
		return _templates[hash] = readOnlyDictionary;
	}

	private T? Read<T>(ulong hash, Func<CR2WFile, T?> convert)
	{
		FileEntry entry = index.EntryOrNull(hash) ?? throw new FileNotFoundException($"Resource {hash} is not in the archive profile.");
		using MemoryStream input = index.ExtractEntry(entry, default);
		using CR2WReader cR2WReader = new CR2WReader(input);
		cR2WReader.ParsingError += SectorReader.TolerateSectorParsingError;
		if (cR2WReader.ReadFile(out CR2WFile file) != EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException("CR2W read failed.");
		}
		using (file)
		{
			return convert(file);
		}
	}

	public static System.Numerics.Vector3? GuessFromNames(string slotName, string? baseMaterial, string? meshPath = null)
	{
		string text = slotName.ToLowerInvariant();
		string text2 = (baseMaterial ?? "").ToLowerInvariant();
		string text3 = (meshPath ?? "").ToLowerInvariant();
		if (text.Contains("bark") || text.Contains("trunk") || text.Contains("stem") || text.Contains("wood") || text.Contains("branch"))
		{
			return new System.Numerics.Vector3(0.24f, 0.16f, 0.1f);
		}
		if (text.Contains("leaf") || text.Contains("leaves") || text.Contains("frond") || text.Contains("grass") || text.Contains("bush") || text.Contains("shrub") || text.Contains("needle") || text.Contains("foliage") || text.Contains("atlas") || text.Contains("billboard") || text2.Contains("speedtree") || text2.Contains("vegetation"))
		{
			return new System.Numerics.Vector3(0.13f, 0.2f, 0.07f);
		}
		if (text3.Contains("\\vegetation\\"))
		{
			if (!text3.Contains("dry") && !text3.Contains("fall") && !text3.Contains("dead"))
			{
				return new System.Numerics.Vector3(0.13f, 0.2f, 0.07f);
			}
			return new System.Numerics.Vector3(0.3f, 0.25f, 0.15f);
		}
		return null;
	}

	private static System.Numerics.Vector3 Clamp(System.Numerics.Vector3 v)
	{
		return System.Numerics.Vector3.Clamp(v, System.Numerics.Vector3.Zero, new System.Numerics.Vector3(1.5f));
	}
}
