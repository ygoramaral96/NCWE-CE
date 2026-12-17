// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using System.Text.Json.Serialization;
using NCWE.Core;

namespace NCWE.Formats.Puppets;

public sealed record NifPreviewOffset(float[] Position, float[] Rotation)
{
	[JsonIgnore]
	public PlacementTransform Transform => new PlacementTransform(new Vector3(Position[0], Position[1], Position[2]), new Quaternion(Rotation[0], Rotation[1], Rotation[2], Rotation[3]), Vector3.One);
}
