// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using NCWE.Core.Navigation;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Navigation;

public static class GameNavigation
{
	public const string SectorFolder = "base\\worlds\\03_night_city\\_compiled\\default\\";

	public const string ResourceFolder = "base\\worlds\\03_night_city\\sectors\\_generated\\navigation\\resources\\";

	public const float SectorSize = 256f;

	private const int LowestSector = -2;

	private const int HighestSector = 3;

	public static string ResourcePath(NavAgent agent, int blockX, int blockY)
	{
		IFormatProvider invariantCulture = CultureInfo.InvariantCulture;
		DefaultInterpolatedStringHandler handler = new DefaultInterpolatedStringHandler(21, 4, invariantCulture);
		handler.AppendFormatted("base\\worlds\\03_night_city\\sectors\\_generated\\navigation\\resources\\");
		handler.AppendLiteral("navigation_");
		handler.AppendFormatted(blockX);
		handler.AppendLiteral("_");
		handler.AppendFormatted(blockY);
		handler.AppendLiteral("_");
		handler.AppendFormatted((int)agent);
		handler.AppendLiteral(".navmesh");
		return string.Create(invariantCulture, ref handler);
	}

	public static string SectorPath(int x, int y, int z)
	{
		IFormatProvider invariantCulture = CultureInfo.InvariantCulture;
		DefaultInterpolatedStringHandler handler = new DefaultInterpolatedStringHandler(31, 4, invariantCulture);
		handler.AppendFormatted("base\\worlds\\03_night_city\\_compiled\\default\\");
		handler.AppendLiteral("navigation_");
		handler.AppendFormatted(x);
		handler.AppendLiteral("_");
		handler.AppendFormatted(y);
		handler.AppendLiteral("_");
		handler.AppendFormatted(z);
		handler.AppendLiteral("_3.streamingsector");
		return string.Create(invariantCulture, ref handler);
	}

	public static IEnumerable<string> SectorCandidates(int blockX, int blockY)
	{
		int x = (int)Math.Floor(((float)blockX * 162f + 81f) / 256f);
		int y = (int)Math.Floor(((float)blockY * 162f + 81f) / 256f);
		for (int z = -2; z <= 3; z++)
		{
			yield return SectorPath(x, y, z);
		}
	}

	public static NavBlock Read(GameArchiveIndex index, NavAgent agent, int blockX, int blockY)
	{
		string resourcePath = ResourcePath(agent, blockX, blockY);
		ImmutableArray<NavBlockPart>.Builder builder = ImmutableArray.CreateBuilder<NavBlockPart>();
		Dictionary<(int, int), int> slots = new Dictionary<(int, int), int>();
		foreach (string item in SectorCandidates(blockX, blockY))
		{
			if (!index.Contains(item))
			{
				continue;
			}
			using CR2WFile cR2WFile = index.ReadFile(item);
			if (cR2WFile != null)
			{
				NavBlockPart navBlockPart = Part(cR2WFile, item, resourcePath, agent, slots);
				if ((object)navBlockPart != null)
				{
					builder.Add(navBlockPart);
				}
			}
		}
		return new NavBlock(agent, blockX, blockY, builder.ToImmutable());
	}

	private static NavBlockPart? Part(CR2WFile file, string sectorPath, string resourcePath, NavAgent agent, Dictionary<(int, int), int> slots)
	{
		if (file.RootChunk is worldStreamingSector worldStreamingSector2)
		{
			worldNavigationTileResource worldNavigationTileResource2 = Find(file, resourcePath);
			if (worldNavigationTileResource2 != null)
			{
				int node = NodeOf(worldStreamingSector2, resourcePath);
				System.Numerics.Vector3 centre = System.Numerics.Vector3.Zero;
				if (worldStreamingSector2.NodeData.Buffer.Data is worldNodeDataBuffer source)
				{
					worldCompiledNodeInstanceSetupInfo worldCompiledNodeInstanceSetupInfo2 = source.FirstOrDefault((worldCompiledNodeInstanceSetupInfo s) => s.NodeIndex() == node);
					if (worldCompiledNodeInstanceSetupInfo2 != null)
					{
						centre = new System.Numerics.Vector3(worldCompiledNodeInstanceSetupInfo2.Transform.Position.X, worldCompiledNodeInstanceSetupInfo2.Transform.Position.Y, worldCompiledNodeInstanceSetupInfo2.Transform.Position.Z);
					}
				}
				ImmutableArray<NavBlockTile>.Builder builder = ImmutableArray.CreateBuilder<NavBlockTile>(worldNavigationTileResource2.TilesData.Count);
				for (int num = 0; num < worldNavigationTileResource2.TilesData.Count; num++)
				{
					worldNavigationTileData worldNavigationTileData2 = worldNavigationTileResource2.TilesData[num];
					int num2 = (int)(uint)worldNavigationTileData2.BufferIndex;
					if (num2 < worldNavigationTileResource2.TileBuffers.Count)
					{
						byte[] bytes = worldNavigationTileResource2.TileBuffers[num2].Buffer.GetBytes();
						if (NavTile.IsTile(bytes))
						{
							NavTile navTile = NavTile.Read(bytes);
							int valueOrDefault = slots.GetValueOrDefault((navTile.X, navTile.Y));
							slots[(navTile.X, navTile.Y)] = valueOrDefault + 1;
							builder.Add(new NavBlockTile(new NavTileKey(agent, navTile.X, navTile.Y, valueOrDefault), num, navTile, worldNavigationTileData2.AllVariantIDs.Count > 0 || worldNavigationTileData2.ActiveVariantIDs.Count > 0));
						}
					}
				}
				return new NavBlockPart(sectorPath, resourcePath, node, centre, worldNavigationTileResource2.LocalBoundingBox.Max.Z, builder.ToImmutable());
			}
		}
		return null;
	}

	public static worldNavigationTileResource? Find(CR2WFile file, string resourcePath)
	{
		foreach (ICR2WEmbeddedFile embeddedFile in file.EmbeddedFiles)
		{
			if (embeddedFile.Content is worldNavigationTileResource result && string.Equals(embeddedFile.FileName, resourcePath, StringComparison.OrdinalIgnoreCase))
			{
				return result;
			}
		}
		return null;
	}

	private static int NodeOf(worldStreamingSector sector, string resourcePath)
	{
		for (int i = 0; i < sector.Nodes.Count; i++)
		{
			if (sector.Nodes[i].Chunk is worldNavigationNode { NavigationTileResource: { DepotPath: var depotPath } } && string.Equals(depotPath.GetResolvedText(), resourcePath, StringComparison.OrdinalIgnoreCase))
			{
				return i;
			}
		}
		return -1;
	}
}
