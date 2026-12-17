// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record ProjectNote(string Id, NoteKind Kind, string Text, ImmutableArray<Vector3> Points, ImmutableArray<string> ObjectIds, bool Resolved = false, string Reply = "")
{
	public int Number
	{
		get
		{
			if (!int.TryParse(Id.AsSpan(1), out var result))
			{
				return 0;
			}
			return result;
		}
	}

	public static ProjectNote Create(string id, NoteKind kind, string text, IEnumerable<Vector3> points, IEnumerable<string>? objectIds = null)
	{
		return new ProjectNote(id, kind, text.Trim(), ImmutableCollectionsMarshal.AsImmutableArray(points.ToArray()), ImmutableCollectionsMarshal.AsImmutableArray((objectIds ?? Array.Empty<string>()).ToArray()));
	}

	public (Vector3 Min, Vector3 Max)? Bounds()
	{
		if (Points.Length == 0)
		{
			return null;
		}
		Vector3 vector = Points[0];
		Vector3 vector2 = Points[0];
		foreach (Vector3 point in Points)
		{
			vector = Vector3.Min(vector, point);
			vector2 = Vector3.Max(vector2, point);
		}
		return (vector, vector2);
	}

	public static string NextId(IEnumerable<string> existing)
	{
		int num = 0;
		foreach (string item in existing)
		{
			num = Math.Max(num, int.TryParse(item.AsSpan(1), out var result) ? result : 0);
		}
		return "n" + (num + 1);
	}
}
