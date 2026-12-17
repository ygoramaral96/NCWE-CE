// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NCWE.Core;

namespace NCWE.Formats.Traffic;

public sealed class TrafficSpatialData
{
	public List<(TrafficLaneId Id, int Lane)> Identities { get; } = new List<(TrafficLaneId, int)>();

	public List<(List<ushort> Lanes, int Tail)> Groups { get; } = new List<(List<ushort>, int)>();

	public byte[] Rest { get; set; } = Array.Empty<byte>();

	public static TrafficSpatialData Parse(byte[] data)
	{
		TrafficSpatialData trafficSpatialData = new TrafficSpatialData();
		using BinaryReader binaryReader = new BinaryReader(new MemoryStream(data));
		int num = binaryReader.ReadInt32();
		if (num < 0 || 4 + 15L * (long)num > data.Length)
		{
			throw new InvalidDataException("Unexpected traffic spatial data.");
		}
		for (int i = 0; i < num; i++)
		{
			ulong node = binaryReader.ReadUInt64();
			ushort lane = binaryReader.ReadUInt16();
			ushort sequence = binaryReader.ReadUInt16();
			bool reversed = binaryReader.ReadByte() != 0;
			int item = binaryReader.ReadUInt16();
			trafficSpatialData.Identities.Add((new TrafficLaneId(node, lane, sequence, reversed), item));
		}
		int num2 = ReadVlq(binaryReader);
		if (num2 < 0 || num2 > 1000000)
		{
			throw new InvalidDataException("Unexpected traffic spatial groups.");
		}
		for (int j = 0; j < num2; j++)
		{
			int num3 = ReadVlq(binaryReader);
			if (num3 < 0 || num3 > 65536)
			{
				throw new InvalidDataException("Unexpected traffic spatial group size.");
			}
			List<ushort> list = new List<ushort>(num3);
			for (int k = 0; k < num3; k++)
			{
				list.Add(binaryReader.ReadUInt16());
			}
			trafficSpatialData.Groups.Add((list, binaryReader.ReadInt32()));
		}
		trafficSpatialData.Rest = binaryReader.ReadBytes((int)(data.Length - binaryReader.BaseStream.Position));
		return trafficSpatialData;
	}

	public byte[] Write()
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.UTF8, leaveOpen: true))
		{
			binaryWriter.Write(Identities.Count);
			foreach (var (trafficLaneId, num) in Identities)
			{
				binaryWriter.Write(trafficLaneId.Node);
				binaryWriter.Write(trafficLaneId.Lane);
				binaryWriter.Write(trafficLaneId.Sequence);
				binaryWriter.Write(trafficLaneId.Reversed ? ((byte)1) : ((byte)0));
				binaryWriter.Write(checked((ushort)num));
			}
			WriteVlq(binaryWriter, Groups.Count);
			foreach (var (list, value) in Groups)
			{
				WriteVlq(binaryWriter, list.Count);
				foreach (ushort item in list)
				{
					binaryWriter.Write(item);
				}
				binaryWriter.Write(value);
			}
			binaryWriter.Write(Rest);
		}
		return memoryStream.ToArray();
	}

	public void JoinGroupsOf(int lane, IReadOnlyCollection<int> neighbours)
	{
		if (neighbours.Count == 0)
		{
			return;
		}
		HashSet<ushort> hashSet = neighbours.Select((int n) => (ushort)n).ToHashSet();
		ushort item = checked((ushort)lane);
		foreach (var group in Groups)
		{
			List<ushort> item2 = group.Lanes;
			if (item2.Any(hashSet.Contains))
			{
				int num = item2.BinarySearch(item);
				if (num < 0)
				{
					item2.Insert(~num, item);
				}
			}
		}
	}

	internal static int ReadVlq(BinaryReader reader)
	{
		byte b = reader.ReadByte();
		bool flag = (b & 0x80) != 0;
		int num = b & 0x3F;
		int num2 = 6;
		bool flag2 = (b & 0x40) != 0;
		while (flag2)
		{
			b = reader.ReadByte();
			num |= (b & 0x7F) << num2;
			num2 += 7;
			flag2 = (b & 0x80) != 0;
		}
		if (!flag)
		{
			return num;
		}
		return -num;
	}

	internal static void WriteVlq(BinaryWriter writer, int value)
	{
		bool flag = value < 0;
		uint num = (uint)Math.Abs((long)value);
		byte b = (byte)(num & 0x3F);
		if (flag)
		{
			b |= 0x80;
		}
		num >>= 6;
		if (num != 0)
		{
			b |= 0x40;
		}
		writer.Write(b);
		while (num != 0)
		{
			byte b2 = (byte)(num & 0x7F);
			num >>= 7;
			if (num != 0)
			{
				b2 |= 0x80;
			}
			writer.Write(b2);
		}
	}
}
