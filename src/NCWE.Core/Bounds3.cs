// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public readonly record struct Bounds3(Vector3 Min, Vector3 Max)
{
	[JsonIgnore]
	public Vector3 Center => Min * 0.5f + Max * 0.5f;

	[JsonIgnore]
	public Vector3 Size => Max - Min;

	[JsonIgnore]
	public float Radius => Math.Max(Size.Length() * 0.5f, 0.01f);

	public static Bounds3 From(IEnumerable<Vector3> points)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		foreach (Vector3 point in points)
		{
			if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
			{
				throw new InvalidDataException("Mesh contains non-finite coordinates.");
			}
			vector = Vector3.Min(vector, point);
			vector2 = Vector3.Max(vector2, point);
		}
		if (!float.IsFinite(vector.X))
		{
			throw new InvalidDataException("Mesh has no vertices.");
		}
		return new Bounds3(vector, vector2);
	}
}
