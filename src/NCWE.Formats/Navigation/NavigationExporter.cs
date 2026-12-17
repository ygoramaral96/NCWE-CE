// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NCWE.Core.Navigation;
using NCWE.Formats.CustomMeshes;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Archive.IO;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Navigation;

public static class NavigationExporter
{
	public static NavigationExport Build(GameArchiveIndex index, IReadOnlyDictionary<string, NavTileData> tiles, CancellationToken cancellation = default(CancellationToken))
	{
		List<string> list = new List<string>();
		Dictionary<string, List<(NavTileKey, string, int, NavTile, byte[], float)>> dictionary = new Dictionary<string, List<(NavTileKey, string, int, NavTile, byte[], float)>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<(NavAgent, int, int), NavBlock> dictionary2 = new Dictionary<(NavAgent, int, int), NavBlock>();
		string key;
		foreach (KeyValuePair<string, NavTileData> item2 in tiles.OrderBy((KeyValuePair<string, NavTileData> t) => t.Key, StringComparer.Ordinal))
		{
			item2.Deconstruct(out key, out var value);
			string key2 = key;
			NavTileData navTileData = value;
			cancellation.ThrowIfCancellationRequested();
			NavTileKey navTileKey = NavTileKey.Parse(key2);
			var (num, num2) = navTileKey.Block;
			if (!dictionary2.TryGetValue((navTileKey.Agent, num, num2), out var value2))
			{
				value2 = (dictionary2[(navTileKey.Agent, num, num2)] = GameNavigation.Read(index, navTileKey.Agent, num, num2));
			}
			byte[] array = navTileData.Bytes();
			NavTile navTile = NavTile.Read(array);
			NavBlockPart navBlockPart = null;
			int item = -1;
			foreach (NavBlockPart part in value2.Parts)
			{
				foreach (NavBlockTile tile in part.Tiles)
				{
					if (tile.Key == navTileKey)
					{
						navBlockPart = part;
						item = tile.DataIndex;
					}
				}
			}
			if ((object)navBlockPart == null)
			{
				if (value2.Parts.IsEmpty)
				{
					list.Add($"tile {navTileKey.X}; {navTileKey.Y} ({((navTileKey.Agent == NavAgent.Vehicle) ? "vehicles" : "people")}): the game has no navigation there to add it to");
					continue;
				}
				if (navTile.GroundCount == 0)
				{
					continue;
				}
				navBlockPart = value2.Parts[0];
			}
			if (!dictionary.TryGetValue(navBlockPart.SectorPath, out var value3))
			{
				value3 = (dictionary[navBlockPart.SectorPath] = new List<(NavTileKey, string, int, NavTile, byte[], float)>());
			}
			value3.Add((navTileKey, navBlockPart.ResourcePath, item, navTile, array, navBlockPart.Centre.Z));
		}
		List<CookedFile> list3 = new List<CookedFile>();
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		foreach (KeyValuePair<string, List<(NavTileKey, string, int, NavTile, byte[], float)>> item3 in dictionary.OrderBy((KeyValuePair<string, List<(NavTileKey Key, string Resource, int DataIndex, NavTile Tile, byte[] Bytes, float Centre)>> s) => s.Key, StringComparer.OrdinalIgnoreCase))
		{
			item3.Deconstruct(out key, out var value4);
			string text = key;
			List<(NavTileKey, string, int, NavTile, byte[], float)> source = value4;
			cancellation.ThrowIfCancellationRequested();
			using CR2WFile file = index.ReadFile(text) ?? throw new InvalidDataException("The navigation sector is no longer in the game: " + text);
			List<(string, int, int, byte[])> list4 = new List<(string, int, int, byte[])>();
			foreach (IGrouping<string, (NavTileKey, string, int, NavTile, byte[], float)> item4 in source.GroupBy(((NavTileKey Key, string Resource, int DataIndex, NavTile Tile, byte[] Bytes, float Centre) c) => c.Resource, StringComparer.OrdinalIgnoreCase))
			{
				worldNavigationTileResource worldNavigationTileResource2 = GameNavigation.Find(file, item4.Key) ?? throw new InvalidDataException("The navigation resource is no longer in its sector: " + item4.Key);
				List<int> list5 = new List<int>();
				foreach (var item5 in item4)
				{
					bool flag = item5.Item4.GroundCount == 0;
					if (item5.Item3 >= 0)
					{
						worldNavigationTileData worldNavigationTileData2 = worldNavigationTileResource2.TilesData[item5.Item3];
						if ((int)worldNavigationTileData2.TileX != item5.Item1.X || (int)worldNavigationTileData2.TileY != item5.Item1.Y)
						{
							throw new InvalidDataException($"The game's navigation changed: tile {item5.Item1.X}; {item5.Item1.Y} is not where it was.");
						}
						if (flag)
						{
							list5.Add(item5.Item3);
							num4++;
							continue;
						}
						worldNavigationTileResource2.TileBuffers[(int)(uint)worldNavigationTileData2.BufferIndex] = new DataBuffer(item5.Item5);
						list4.Add((item4.Key, item5.Item1.X, item5.Item1.Y, item5.Item5));
						num3++;
					}
					else
					{
						worldNavigationTileResource2.TileBuffers.Add(new DataBuffer(item5.Item5));
						worldNavigationTileResource2.TilesData.Add(new worldNavigationTileData
						{
							TileX = item5.Item1.X,
							TileY = item5.Item1.Y,
							TileIndex = (uint)Place(item5.Item1.X, item5.Item1.Y),
							BufferIndex = (uint)(worldNavigationTileResource2.TileBuffers.Count - 1),
							AgentSize = ((item5.Item1.Agent == NavAgent.Vehicle) ? Enums.NavGenAgentSize.Vehicle : Enums.NavGenAgentSize.Human),
							TileRef = 9223372036854775807uL
						});
						list4.Add((item4.Key, item5.Item1.X, item5.Item1.Y, item5.Item5));
						num5++;
					}
					Cover(worldNavigationTileResource2, item5.Item4, item5.Item6);
				}
				foreach (int item6 in list5.OrderDescending())
				{
					int buffer = (int)(uint)worldNavigationTileResource2.TilesData[item6].BufferIndex;
					worldNavigationTileResource2.TilesData.RemoveAt(item6);
					if (worldNavigationTileResource2.TilesData.Any((worldNavigationTileData t) => (uint)t.BufferIndex == buffer))
					{
						continue;
					}
					worldNavigationTileResource2.TileBuffers.RemoveAt(buffer);
					foreach (worldNavigationTileData tilesDatum in worldNavigationTileResource2.TilesData)
					{
						if ((uint)tilesDatum.BufferIndex > buffer)
						{
							tilesDatum.BufferIndex = (uint)tilesDatum.BufferIndex - 1;
						}
					}
				}
			}
			using MemoryStream memoryStream = new MemoryStream();
			using (CR2WWriter cR2WWriter = new CR2WWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
			{
				cR2WWriter.WriteFile(file);
			}
			byte[] bytes = memoryStream.ToArray();
			Verify(text, bytes, list4);
			list3.Add(new CookedFile(text, bytes));
		}
		return new NavigationExport(list3, num3, num4, num5, list);
	}

	public static int Place(int tileX, int tileY)
	{
		return (tileX - NavTile.Block(tileX) * 5) * 5 + tileY - NavTile.Block(tileY) * 5;
	}

	private static void Cover(worldNavigationTileResource resource, NavTile tile, float centre)
	{
		if (tile.Vertices.Length != 0)
		{
			Box localBoundingBox = resource.LocalBoundingBox;
			float num = MathF.Max(MathF.Abs(localBoundingBox.Max.Z), MathF.Abs(localBoundingBox.Min.Z));
			float num2 = MathF.Max(tile.Maximum.Z - centre, centre - tile.Minimum.Z);
			if (!(num2 <= num + 0.001f))
			{
				localBoundingBox.Min.Z = 0f - num2;
				localBoundingBox.Max.Z = num2;
			}
		}
	}

	private static void Verify(string path, byte[] bytes, List<(string Resource, int X, int Y, byte[] Bytes)> expected)
	{
		using MemoryStream input = new MemoryStream(bytes);
		using CR2WReader cR2WReader = new CR2WReader(input);
		if (cR2WReader.ReadFile(out CR2WFile file) != EFileReadErrorCodes.NoError || file == null)
		{
			throw new InvalidDataException("The navigation sector written does not read back: " + path);
		}
		using (file)
		{
			if (!(file.RootChunk is worldStreamingSector worldStreamingSector2) || worldStreamingSector2.Nodes.Count == 0)
			{
				throw new InvalidDataException("The navigation sector written lost its nodes: " + path);
			}
			foreach (var item5 in expected)
			{
				string item = item5.Resource;
				int item2 = item5.X;
				int item3 = item5.Y;
				byte[] item4 = item5.Bytes;
				worldNavigationTileResource worldNavigationTileResource2 = GameNavigation.Find(file, item) ?? throw new InvalidDataException("The navigation sector written lost a resource: " + item);
				bool flag = false;
				foreach (worldNavigationTileData tilesDatum in worldNavigationTileResource2.TilesData)
				{
					if ((int)tilesDatum.TileX == item2 && (int)tilesDatum.TileY == item3 && ((ReadOnlySpan<byte>)worldNavigationTileResource2.TileBuffers[(int)(uint)tilesDatum.BufferIndex].Buffer.GetBytes().AsSpan()).SequenceEqual((ReadOnlySpan<byte>)item4))
					{
						flag = true;
					}
				}
				if (!flag)
				{
					throw new InvalidDataException($"The navigation sector written does not hold tile {item2}; {item3} as made: {path}");
				}
			}
		}
	}
}
