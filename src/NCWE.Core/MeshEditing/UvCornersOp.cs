// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core.MeshEditing;

public sealed record UvCornersOp(ImmutableArray<UvFaceCorners> Parts, int Channel = 0, string Label = "") : MeshEditOp
{
	public override string Describe()
	{
		if (Label.Length <= 0)
		{
			return $"Edit the UVs of {Parts.Sum((UvFaceCorners p) => (!p.Faces.IsDefault) ? p.Faces.Length : 0)} faces";
		}
		return Label;
	}

	public static UvCornersOp Merge(UvCornersOp first, UvCornersOp then)
	{
		SortedDictionary<int, SortedDictionary<int, (Vector2, Vector2, Vector2)>> sortedDictionary = new SortedDictionary<int, SortedDictionary<int, (Vector2, Vector2, Vector2)>>();
		UvCornersOp[] array = new UvCornersOp[2] { first, then };
		foreach (UvCornersOp uvCornersOp in array)
		{
			foreach (UvFaceCorners item in uvCornersOp.Parts.IsDefault ? ImmutableArray<UvFaceCorners>.Empty : uvCornersOp.Parts)
			{
				if (!item.Faces.IsDefault && !item.Uvs.IsDefault && item.Uvs.Length >= item.Faces.Length * 3)
				{
					if (!sortedDictionary.TryGetValue(item.Part, out var value))
					{
						value = (sortedDictionary[item.Part] = new SortedDictionary<int, (Vector2, Vector2, Vector2)>());
					}
					for (int j = 0; j < item.Faces.Length; j++)
					{
						value[item.Faces[j]] = (item.Uvs[j * 3], item.Uvs[j * 3 + 1], item.Uvs[j * 3 + 2]);
					}
				}
			}
		}
		return new UvCornersOp(ImmutableCollectionsMarshal.AsImmutableArray(sortedDictionary.Select((KeyValuePair<int, SortedDictionary<int, (Vector2, Vector2, Vector2)>> p) => new UvFaceCorners(p.Key, ImmutableCollectionsMarshal.AsImmutableArray(p.Value.Keys.ToArray()), ImmutableCollectionsMarshal.AsImmutableArray(p.Value.Values.SelectMany(((Vector2, Vector2, Vector2) t) => new Vector2[3] { t.Item1, t.Item2, t.Item3 }).ToArray()))).ToArray()), then.Channel, then.Label);
	}
}
