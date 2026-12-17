// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public sealed class SectorSpatialIndex
{
	private readonly record struct Item(StreamingDescriptor Descriptor, int Order);

	private readonly record struct Node(Bounds3 Bounds, int Start, int Count, int Left, int Right);

	private readonly Item[] _items;

	private readonly Node[] _nodes;

	public int Count => _items.Length;

	public int ExcludedInvalidBounds { get; }

	public SectorSpatialIndex(IEnumerable<StreamingDescriptor> descriptors)
	{
		Item[] array = descriptors.Select((StreamingDescriptor d, int i) => new Item(d, i)).ToArray();
		_items = array.Where((Item i) => i.Descriptor.HasValidBounds).ToArray();
		ExcludedInvalidBounds = array.Length - _items.Length;
		List<Node> nodes = new List<Node>();
		if (_items.Length != 0)
		{
			Build(0, _items.Length);
		}
		_nodes = nodes.ToArray();
		int Build(int start, int count)
		{
			Bounds3 bounds = _items[start].Descriptor.GameBounds;
			Vector3 vector = bounds.Center;
			Vector3 value = vector;
			for (int i = start + 1; i < start + count; i++)
			{
				Bounds3 gameBounds = _items[i].Descriptor.GameBounds;
				bounds = new Bounds3(Vector3.Min(bounds.Min, gameBounds.Min), Vector3.Max(bounds.Max, gameBounds.Max));
				vector = Vector3.Min(vector, gameBounds.Center);
				value = Vector3.Max(value, gameBounds.Center);
			}
			int count2 = nodes.Count;
			nodes.Add(default);
			if (count <= 16)
			{
				nodes[count2] = new Node(bounds, start, count, -1, -1);
				return count2;
			}
			double num = (double)value.X - (double)vector.X;
			double num2 = (double)value.Y - (double)vector.Y;
			double num3 = (double)value.Z - (double)vector.Z;
			int axis = ((!(num >= num2) || !(num >= num3)) ? ((num2 >= num3) ? 1 : 2) : 0);
			Array.Sort(_items, start, count, Comparer<Item>.Create((Item a, Item b) =>
			{
				int num5 = a.Descriptor.GameBounds.Center[axis].CompareTo(b.Descriptor.GameBounds.Center[axis]);
				return (num5 == 0) ? a.Order.CompareTo(b.Order) : num5;
			}));
			int num4 = count / 2;
			int left = Build(start, num4);
			int right = Build(start + num4, count - num4);
			nodes[count2] = new Node(bounds, 0, 0, left, right);
			return count2;
		}
	}

	public SectorQuery Query(Vector3 gamePosition, float radius, int maximumResults, Func<StreamingDescriptor, bool>? include = null)
	{
		bool flag = !float.IsFinite(gamePosition.X) || !float.IsFinite(gamePosition.Y) || !float.IsFinite(gamePosition.Z) || !float.IsFinite(radius) || radius < 0f;
		if (!flag)
		{
			bool flag2 = ((maximumResults < 1 || maximumResults > 100000) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentOutOfRangeException("radius", "Use a finite position/radius and 1–100000 results.");
		}
		if (_nodes.Length == 0)
		{
			return new SectorQuery(ImmutableArray<StreamingDescriptor>.Empty, 0, 0);
		}
		double num = (double)radius * (double)radius;
		PriorityQueue<(Item, double), (double, int)> priorityQueue = new PriorityQueue<(Item, double), (double, int)>();
		Stack<int> stack = new Stack<int>();
		stack.Push(0);
		int num2 = 0;
		int num3 = 0;
		int result;
		while (stack.TryPop(out result))
		{
			Node node = _nodes[result];
			num3++;
			if (DistanceSquared(gamePosition, node.Bounds) > num)
			{
				continue;
			}
			if (node.Count == 0)
			{
				stack.Push(node.Right);
				stack.Push(node.Left);
				continue;
			}
			for (int i = node.Start; i < node.Start + node.Count; i++)
			{
				Item item = _items[i];
				double num4 = DistanceSquared(gamePosition, item.Descriptor.GameBounds);
				if (!(num4 > num) && (include == null || include(item.Descriptor)))
				{
					num2++;
					priorityQueue.Enqueue((item, num4), (0.0 - num4, -item.Order));
					if (priorityQueue.Count > maximumResults)
					{
						priorityQueue.Dequeue();
					}
				}
			}
		}
		return new SectorQuery((from v in priorityQueue.UnorderedItems.Select((((Item Item, double Distance) Element, (double Distance, int Order) Priority) v) => v.Element)
			orderby v.Distance, v.Item.Order
			select v.Item.Descriptor).ToImmutableArray(), num2, num3);
	}

	public static double DistanceSquared(Vector3 point, Bounds3 bounds)
	{
		double num = (double)point.X - (double)Math.Clamp(point.X, bounds.Min.X, bounds.Max.X);
		double num2 = (double)point.Y - (double)Math.Clamp(point.Y, bounds.Min.Y, bounds.Max.Y);
		double num3 = (double)point.Z - (double)Math.Clamp(point.Z, bounds.Min.Z, bounds.Max.Z);
		return num * num + num2 * num2 + num3 * num3;
	}
}
