// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace NCWE.Formats.GameAudio;

public sealed class WwiseHierarchy
{
	public const uint SupportedVersion = 150u;

	private const int VolumeProperty = 0;

	private const int LoopProperty = 84;

	private readonly Dictionary<uint, byte[]> _tails = new Dictionary<uint, byte[]>();

	private bool _linked;

	public Dictionary<uint, uint[]> Events { get; } = new Dictionary<uint, uint[]>();

	public Dictionary<uint, WwiseAction> Actions { get; } = new Dictionary<uint, WwiseAction>();

	public Dictionary<uint, WwiseNode> Nodes { get; } = new Dictionary<uint, WwiseNode>();

	public Dictionary<uint, (int Bank, int Offset, int Length)> Embedded { get; } = new Dictionary<uint, (int, int, int)>();

	public int Banks { get; private set; }

	public List<string> Diagnostics { get; } = new List<string>();

	public bool Add(string name, ReadOnlySpan<byte> bank)
	{
		int item = Banks++;
		int num = 0;
		int num2 = -1;
		List<(uint, int, int)> list = new List<(uint, int, int)>();
		uint num3 = 0u;
		while (num + 8 <= bank.Length)
		{
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(bank.Slice(num));
			int num5 = BinaryPrimitives.ReadInt32LittleEndian(bank.Slice(num + 4));
			int num6 = num + 8;
			if (num5 < 0 || num6 + num5 > bank.Length)
			{
				Diagnostics.Add(name + ": truncated section");
				break;
			}
			ReadOnlySpan<byte> readOnlySpan = bank.Slice(num6, num5);
			switch (num4)
			{
			case 1145588546u:
				num3 = BinaryPrimitives.ReadUInt32LittleEndian(readOnlySpan);
				if (num3 != 150)
				{
					Diagnostics.Add($"{name}: bank version {num3} is not read (expected {150u})");
					return false;
				}
				break;
			case 1480870212u:
			{
				for (int i = 0; i + 12 <= num5; i += 12)
				{
					list.Add((BinaryPrimitives.ReadUInt32LittleEndian(readOnlySpan.Slice(i)), BinaryPrimitives.ReadInt32LittleEndian(readOnlySpan.Slice(i + 4)), BinaryPrimitives.ReadInt32LittleEndian(readOnlySpan.Slice(i + 8))));
				}
				break;
			}
			case 1096040772u:
				num2 = num6;
				break;
			case 1129466184u:
				ReadObjects(name, readOnlySpan);
				break;
			}
			num = num6 + num5;
		}
		if (num2 >= 0)
		{
			foreach (var (key, num7, item2) in list)
			{
				Embedded.TryAdd(key, (item, num2 + num7, item2));
			}
		}
		return true;
	}

	private void ReadObjects(string name, ReadOnlySpan<byte> section)
	{
		int num = BinaryPrimitives.ReadInt32LittleEndian(section);
		int num2 = 4;
		for (int i = 0; i < num; i++)
		{
			if (num2 + 9 > section.Length)
			{
				break;
			}
			byte b = section[num2];
			int num3 = BinaryPrimitives.ReadInt32LittleEndian(section.Slice(num2 + 1));
			if (num3 < 4 || num2 + 5 + num3 > section.Length)
			{
				Diagnostics.Add(name + ": truncated object");
				break;
			}
			ReadOnlySpan<byte> readOnlySpan = section.Slice(num2 + 5, num3);
			uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(readOnlySpan);
			try
			{
				ReadObject((WwiseKind)b, num4, readOnlySpan);
			}
			catch (Exception ex) when ((ex is ArgumentOutOfRangeException || ex is IndexOutOfRangeException || ex is OverflowException) ? true : false)
			{
				Diagnostics.Add($"{name}: object {num4} ({(WwiseKind)b}) could not be read");
			}
			num2 += 5 + num3;
		}
	}

	private void ReadObject(WwiseKind kind, uint id, ReadOnlySpan<byte> d)
	{
		switch (kind)
		{
		case WwiseKind.Event:
		{
			int num11 = d[4];
			uint[] array2 = new uint[num11];
			for (int num12 = 0; num12 < num11; num12++)
			{
				array2[num12] = U32(d, 5 + 4 * num12);
			}
			Events.TryAdd(id, array2);
			break;
		}
		case WwiseKind.Action:
			Actions.TryAdd(id, new WwiseAction(BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(4)), U32(d, 6)));
			break;
		case WwiseKind.Sound:
		{
			int p = 4;
			WwiseSource wwiseSource2 = Source(d, ref p);
			WwiseNode wwiseNode4 = new WwiseNode();
			wwiseNode4.Id = id;
			wwiseNode4.Kind = kind;
			wwiseNode4.Sources = new WwiseSource[1] { wwiseSource2 };
			WwiseNode wwiseNode5 = wwiseNode4;
			Base(d, p, wwiseNode5);
			Nodes.TryAdd(id, wwiseNode5);
			break;
		}
		case WwiseKind.Random:
		case WwiseKind.Switch:
		case WwiseKind.Mixer:
		case WwiseKind.Layer:
		{
			WwiseNode wwiseNode3 = new WwiseNode
			{
				Id = id,
				Kind = kind
			};
			Base(d, 4, wwiseNode3);
			bool flag = Nodes.TryAdd(id, wwiseNode3);
			if (flag)
			{
				bool flag2 = kind - 5 <= (WwiseKind)1;
				flag = flag2;
			}
			if (flag)
			{
				_tails[id] = d.ToArray();
			}
			break;
		}
		case WwiseKind.MusicSegment:
		case WwiseKind.MusicSwitch:
		case WwiseKind.MusicRandom:
		{
			WwiseNode wwiseNode2 = new WwiseNode
			{
				Id = id,
				Kind = kind
			};
			Base(d, 5, wwiseNode2);
			Nodes.TryAdd(id, wwiseNode2);
			break;
		}
		case WwiseKind.MusicTrack:
		{
			int num = 5;
			int num2 = I32(d, num);
			num += 4;
			WwiseSource[] array = new WwiseSource[num2];
			for (int i = 0; i < num2; i++)
			{
				array[i] = Source(d, ref num);
			}
			int num3 = I32(d, num);
			num += 4;
			List<WwiseSource> list = new List<WwiseSource>(num3);
			int num4 = 0;
			while (num4 < num3)
			{
				int subTrack = I32(d, num);
				uint media = U32(d, num + 4);
				double num5 = F64(d, num + 12);
				double num6 = F64(d, num + 20);
				double num7 = F64(d, num + 28);
				double num8 = F64(d, num + 36);
				WwiseSource wwiseSource = Array.Find(array, (WwiseSource s) => s.Media == media);
				if (wwiseSource.Media != 0)
				{
					list.Add(wwiseSource with
					{
						PlayAt = num5 / 1000.0,
						TrimStart = num6 / 1000.0,
						TrimEnd = num7 / 1000.0,
						Duration = num8 / 1000.0,
						SubTrack = subTrack
					});
				}
				num4++;
				num += 44;
			}
			if (num3 > 0)
			{
				num += 4;
			}
			int num9 = I32(d, num);
			num += 4;
			for (int num10 = 0; num10 < num9; num10++)
			{
				num += 12 + I32(d, num + 8) * 12;
			}
			WwiseNode wwiseNode = new WwiseNode
			{
				Id = id,
				Kind = kind,
				Sources = ((list.Count > 0) ? list.ToArray() : array)
			};
			Base(d, num, wwiseNode);
			Nodes.TryAdd(id, wwiseNode);
			break;
		}
		case (WwiseKind)8:
			break;
		}
	}

	private static WwiseSource Source(ReadOnlySpan<byte> d, ref int p)
	{
		uint num = U32(d, p);
		byte stream = d[p + 4];
		uint media = U32(d, p + 5);
		p += 14;
		if ((num & 0xF) == 2)
		{
			p += 4 + I32(d, p);
		}
		return new WwiseSource(media, num, stream);
	}

	private static void Base(ReadOnlySpan<byte> d, int p, WwiseNode node)
	{
		p++;
		int num = d[p++];
		if (num > 0)
		{
			p += 1 + num * 6;
		}
		p++;
		int num2 = d[p++];
		p += num2 * 6;
		p += 4;
		node.Parent = U32(d, p);
		p += 4;
		p++;
		int num3 = d[p++];
		for (int i = 0; i < num3; i++)
		{
			int num4 = p + num3 + 4 * i;
			if (d[p + i] == 0)
			{
				node.Volume = BinaryPrimitives.ReadSingleLittleEndian(d.Slice(num4));
			}
			else if (d[p + i] == 84)
			{
				node.Loop = I32(d, num4);
			}
		}
	}

	public void Link()
	{
		if (_linked)
		{
			return;
		}
		_linked = true;
		Dictionary<uint, List<uint>> dictionary = new Dictionary<uint, List<uint>>();
		foreach (WwiseNode value5 in Nodes.Values)
		{
			if (value5.Parent != 0)
			{
				if (!dictionary.TryGetValue(value5.Parent, out var value))
				{
					value = (dictionary[value5.Parent] = new List<uint>());
				}
				value.Add(value5.Id);
			}
		}
		uint key;
		foreach (KeyValuePair<uint, List<uint>> item in dictionary)
		{
			item.Deconstruct(out key, out var value2);
			uint key2 = key;
			List<uint> list2 = value2;
			if (Nodes.TryGetValue(key2, out WwiseNode value3))
			{
				list2.Sort();
				value3.Children = list2.ToArray();
			}
		}
		foreach (KeyValuePair<uint, byte[]> tail in _tails)
		{
			tail.Deconstruct(out key, out var value4);
			uint id = key;
			byte[] array = value4;
			ReadContainerTail(id, array);
		}
		_tails.Clear();
	}

	private void ReadContainerTail(uint id, ReadOnlySpan<byte> d)
	{
		if (!Nodes.TryGetValue(id, out WwiseNode value) || value.Children.Length == 0)
		{
			return;
		}
		int num = FindChildren(d, value.Children);
		if (num < 0)
		{
			return;
		}
		int num2 = value.Children.Length;
		uint[] array = new uint[num2];
		for (int i = 0; i < num2; i++)
		{
			array[i] = U32(d, num + 4 + 4 * i);
		}
		value.Children = array;
		int num3 = num + 4 + 4 * num2;
		if (value.Kind == WwiseKind.Random && num >= 2)
		{
			value.Sequence = d[num - 2] == 1;
		}
		else
		{
			if (value.Kind != WwiseKind.Switch || num < 10)
			{
				return;
			}
			value.DefaultSwitch = U32(d, num - 5);
			if (num3 + 4 > d.Length)
			{
				return;
			}
			int num4 = I32(d, num3);
			int num5 = num3 + 4;
			if ((num4 < 0 || num4 > 4096) ? true : false)
			{
				return;
			}
			List<(uint, uint[])> list = new List<(uint, uint[])>(num4);
			for (int j = 0; j < num4; j++)
			{
				if (num5 + 8 > d.Length)
				{
					break;
				}
				uint item = U32(d, num5);
				int num6 = I32(d, num5 + 4);
				num5 += 8;
				if (num6 < 0 || num5 + 4 * num6 > d.Length)
				{
					return;
				}
				uint[] array2 = new uint[num6];
				for (int k = 0; k < num6; k++)
				{
					array2[k] = U32(d, num5 + 4 * k);
				}
				num5 += 4 * num6;
				list.Add((item, array2));
			}
			value.Switches = list.ToArray();
		}
	}

	private static int FindChildren(ReadOnlySpan<byte> d, uint[] children)
	{
		int num = children.Length;
		int num2 = 4 + 4 * num;
		HashSet<uint> hashSet = new HashSet<uint>(children);
		for (int num3 = d.Length - num2; num3 >= 12; num3--)
		{
			if (I32(d, num3) == num)
			{
				bool flag = true;
				for (int i = 0; (i < num) & flag; i++)
				{
					flag = hashSet.Contains(U32(d, num3 + 4 + 4 * i));
				}
				if (flag)
				{
					return num3;
				}
			}
		}
		return -1;
	}

	private static uint U32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(p));
	}

	private static int I32(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(d.Slice(p));
	}

	private static double F64(ReadOnlySpan<byte> d, int p)
	{
		return BinaryPrimitives.ReadDoubleLittleEndian(d.Slice(p));
	}

	public static uint Hash(string name)
	{
		uint num = 2166136261u;
		foreach (char c in name)
		{
			num *= 16777619;
			num ^= (byte)char.ToLowerInvariant(c);
		}
		return num;
	}
}
