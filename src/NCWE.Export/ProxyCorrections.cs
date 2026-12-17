// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Formats;
using WolvenKit.Common.FNV1A;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Types;

namespace NCWE.Export;

public static class ProxyCorrections
{
	private static readonly Regex SectorName = new Regex("^(?<prefix>.*exterior_)(?<x>-?\\d+)_(?<y>-?\\d+)_(?<z>-?\\d+)_(?<l>\\d+)(?<suffix>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const int MaxLevelsUp = 3;

	public static ImmutableArray<ProxyCorrection> Plan(IEnumerable<DeletedNode> deleted, IEnumerable<ProxyNode> proxies)
	{
		Dictionary<ulong, int> dictionary = new Dictionary<ulong, int>();
		foreach (DeletedNode item in deleted)
		{
			if (item.LinkRef != 0L && item.Count > 0)
			{
				dictionary[item.LinkRef] = dictionary.GetValueOrDefault(item.LinkRef) + item.Count;
			}
		}
		ImmutableArray<ProxyCorrection>.Builder builder = ImmutableArray.CreateBuilder<ProxyCorrection>();
		foreach (ProxyNode proxy in proxies)
		{
			if (proxy.UnderProxy > 0 && dictionary.TryGetValue(proxy.NodeRef, out var value))
			{
				int num = Math.Min(value, proxy.UnderProxy);
				builder.Add(new ProxyCorrection(proxy.SectorPath, proxy.SectorHash, proxy.ExpectedNodes, proxy.NodeIndex, proxy.NodeType, proxy.NodeRef, -num));
			}
		}
		return builder.ToImmutable();
	}

	public static async Task<ImmutableArray<ProxyCorrection>> ComputeAsync(ProjectData project, GameArchiveIndex index, CancellationToken cancellation)
	{
		List<DeletedNode> deleted = new List<DeletedNode>();
		List<IGrouping<ulong, PlacementEdit>> list = (from e in project.Changes.Modified.Values
			where e.Deleted && !NodeFamilies.IsCollision(e.Source.NodeType) && !NodeFamilies.IsCookedNode(e.Source.NodeType)
			group e by e.Source.Sector.Hash).ToList();
		foreach (IGrouping<ulong, PlacementEdit> group in list)
		{
			List<DeletedNode> collection = index.ReadStreamingSector(group.Key, (worldStreamingSector sector) =>
			{
				worldNodeDataBuffer worldNodeDataBuffer2 = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
				Dictionary<int, ulong> linkByNode = new Dictionary<int, ulong>();
				for (int i = 0; i < worldNodeDataBuffer2.Count; i++)
				{
					linkByNode.TryAdd(worldNodeDataBuffer2[i].NodeIndex(), worldNodeDataBuffer2[i].ProxyRef());
				}
				return (from e in @group
					group e by e.Source.NodeIndex into g
					select new DeletedNode(linkByNode.GetValueOrDefault(g.Key), g.Count())).ToList();
			}) ?? throw new InvalidDataException("Cannot read the sector " + group.First().Source.Sector.Path + " to update its proxies.");
			deleted.AddRange(collection);
		}
		HashSet<ulong> wanted = (from d in deleted
			where d.LinkRef != 0
			select d.LinkRef).ToHashSet();
		if (wanted.Count == 0)
		{
			return ImmutableArray<ProxyCorrection>.Empty;
		}
		List<ProxyNode> proxies = new List<ProxyNode>();
		foreach (IGrouping<ulong, PlacementEdit> item in list)
		{
			string path = item.First().Source.Sector.Path;
			foreach (var candidate in CandidateSectors(path, index))
			{
				cancellation.ThrowIfCancellationRequested();
				List<ProxyNode> found = index.ReadStreamingSector(candidate.Hash, (worldStreamingSector sector) => ProxiesIn(sector, wanted)) ?? new List<ProxyNode>();
				if (found.Count != 0)
				{
					int expected = (await index.LoadSectorAsync(candidate.Hash, cancellation, 268435456L)).NodeCount;
					proxies.AddRange(found.Select((ProxyNode p) => p with
					{
						SectorPath = candidate.Path,
						SectorHash = candidate.Hash,
						ExpectedNodes = expected
					}));
				}
			}
		}
		return Plan(deleted, proxies.DistinctBy((ProxyNode p) => (SectorHash: p.SectorHash, NodeIndex: p.NodeIndex))).ToImmutableArray();
	}

	private static IEnumerable<(string Path, ulong Hash)> CandidateSectors(string sectorPath, GameArchiveIndex index)
	{
		Match match = SectorName.Match(sectorPath);
		if (!match.Success)
		{
			yield break;
		}
		int x = int.Parse(match.Groups["x"].Value);
		int y = int.Parse(match.Groups["y"].Value);
		int level = int.Parse(match.Groups["l"].Value);
		for (int up = 0; up <= 3; up++)
		{
			int num = 1 << up;
			int value = (int)Math.Floor((double)x / (double)num);
			int value2 = (int)Math.Floor((double)y / (double)num);
			string text = $"{match.Groups["prefix"].Value}{value}_{value2}_{match.Groups["z"].Value}_{level + up}{match.Groups["suffix"].Value}";
			ulong num2 = FNV1A64HashAlgorithm.HashString(text);
			if ((object)index.Find(num2) != null)
			{
				yield return (Path: text, Hash: num2);
			}
		}
	}

	private static List<ProxyNode> ProxiesIn(worldStreamingSector sector, HashSet<ulong> wanted)
	{
		worldNodeDataBuffer worldNodeDataBuffer2 = (worldNodeDataBuffer)sector.NodeData.Buffer.Data;
		List<ProxyNode> list = new List<ProxyNode>();
		for (int i = 0; i < worldNodeDataBuffer2.Count; i++)
		{
			ulong num = worldNodeDataBuffer2[i].GlobalRef();
			if (num == 0L || !wanted.Contains(num))
			{
				continue;
			}
			worldNode chunk = sector.Nodes[worldNodeDataBuffer2[i].NodeIndex()].Chunk;
			if (chunk != null && chunk.GetType().Name.EndsWith("ProxyMeshNode", StringComparison.Ordinal))
			{
				object obj = chunk.GetType().GetProperty("NbNodesUnderProxy")?.GetValue(chunk);
				if (obj != null)
				{
					int underProxy = ((obj is CUInt32 cUInt) ? ((int)(uint)cUInt) : Convert.ToInt32(obj));
					list.Add(new ProxyNode(string.Empty, 0uL, 0, i, chunk.GetType().Name, num, underProxy));
				}
			}
		}
		return list;
	}
}
